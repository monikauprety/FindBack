using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FindBack.Application.Common;
using FindBack.Application.Reports;
using FindBack.Application.Services;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Matches;

public sealed record EvidenceDto(string Code, string Text, double Contribution);

public sealed record MatchDto(
    int Id,
    ItemType MyReportType,
    int MyReportId,
    string MyReportTitle,
    ReportSummaryDto Counterpart,
    double Score,
    string StrengthLabel,
    bool IdentifierMatch,
    IReadOnlyList<EvidenceDto> Evidence,
    MatchState Status,
    MatchResponse MyResponse,
    MatchResponse OtherPartyResponse,
    DateTime GeneratedAt,
    int? MyClaimId);

public sealed record MatchResponseRequest
{
    public MatchResponse Response { get; init; }
}

/// <summary>
/// Persists and serves candidate matches (FR-10, FR-11). Runs in the background worker after a report is created
/// or amended, so submission is never delayed by matching (NFR-01). Results are suggestions for human review.
/// </summary>
public sealed class MatchingService(
    IAppDbContext db,
    MatchingSettingsProvider settingsProvider,
    NotificationService notifications,
    SearchService search,
    AuditService audit,
    IOptions<AbuseOptions> abuse,
    TimeProvider clock,
    ILogger<MatchingService> logger)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Recomputes candidates for one report. Idempotent: safe to retry; never duplicates matches or notifications.</summary>
    public async Task<int> RunForReportAsync(ItemType type, int id, CancellationToken ct)
    {
        var settings = await settingsProvider.GetAsync(ct);
        var version = SettingsVersion(settings);
        var now = clock.GetUtcNow().UtcDateTime;
        ItemReport? report = type == ItemType.Lost
            ? await db.LostItems.Include(r => r.Location).Include(r => r.Category).FirstOrDefaultAsync(r => r.Id == id, ct)
            : await db.FoundItems.Include(r => r.Location).Include(r => r.Category).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return 0;

        var existing = await (type == ItemType.Lost
            ? db.Matches.Where(m => m.LostItemId == id)
            : db.Matches.Where(m => m.FoundItemId == id)).ToListAsync(ct);

        if (!report.IsPubliclyVisible)
        {
            foreach (var m in existing.Where(m => m.MatchStatus is MatchState.Suggested or MatchState.Confirmed))
            {
                m.MatchStatus = MatchState.Invalidated;
                m.UpdatedAt = now;
            }

            await db.SaveChangesAsync(ct);
            return 0;
        }

        var query = ToDocument(report);
        var pool = await LoadPoolAsync(report, settings, ct);
        var scored = MatchEngine.ScoreAll(query, pool, settings);
        var qualifying = scored.Where(r => r.Qualifies).ToList();
        var categoryNames = await db.Categories.ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var byPair = existing.ToDictionary(m => (m.LostItemId, m.FoundItemId));
        var stillQualifying = new HashSet<(int, int)>();
        var created = 0;
        var alerted = new HashSet<(ItemType, int, Guid)>();

        foreach (var (result, rank) in qualifying.Select((r, i) => (r, i)))
        {
            var key = ((int)result.Lost.Id, (int)result.Found.Id);
            stillQualifying.Add(key);
            var evidence = JsonSerializer.Serialize(BuildEvidence(result, settings, categoryNames), Json);

            if (byPair.TryGetValue(key, out var match))
            {
                Apply(match, result, evidence, version, now);
                if (match.MatchStatus == MatchState.Invalidated) match.MatchStatus = MatchState.Suggested;
                continue;
            }

            if (rank >= settings.MaxCandidatesPerReport) continue; // only the top-N new candidates are stored

            match = new Match
            {
                LostItemId = key.Item1,
                FoundItemId = key.Item2,
                MatchStatus = MatchState.Suggested,
                GeneratedAt = now
            };
            Apply(match, result, evidence, version, now);
            db.Matches.Add(match);
            created++;

            var lostOwner = type == ItemType.Lost ? report.UserId : await OwnerAsync(ItemType.Lost, key.Item1, ct);
            var foundOwner = type == ItemType.Found ? report.UserId : await OwnerAsync(ItemType.Found, key.Item2, ct);
            var dedupe = $"match:{key.Item1}:{key.Item2}";
            if (await ShouldAlertAsync(ItemType.Lost, key.Item1, foundOwner, result.IdentifierMatch, alerted, now, ct))
                await notifications.AddAsync(lostOwner, NotificationType.CandidateMatch, "Possible match for your lost item",
                $"A found report may describe \"{ReportLifecycleService.Truncate(result.Lost.Title)}\". Review the evidence and decide whether it could be yours.",
                dedupe, "LostItem", key.Item1.ToString(), ct);
            if (await ShouldAlertAsync(ItemType.Found, key.Item2, lostOwner, result.IdentifierMatch, alerted, now, ct))
                await notifications.AddAsync(foundOwner, NotificationType.CandidateMatch, "Possible match for an item you found",
                $"A lost report may describe \"{ReportLifecycleService.Truncate(result.Found.Title)}\". Review the evidence; a match does not prove ownership.",
                dedupe, "FoundItem", key.Item2.ToString(), ct);
        }

        foreach (var m in existing.Where(m => m.MatchStatus is MatchState.Suggested or MatchState.Confirmed && !stillQualifying.Contains((m.LostItemId, m.FoundItemId))))
        {
            m.MatchStatus = MatchState.Invalidated;
            m.UpdatedAt = now;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (created > 0)
        {
            // A concurrent run inserted the same pair (unique index). The retry will update instead of insert.
            logger.LogInformation("Duplicate candidate pair detected during matching; the job will be retried.");
            throw;
        }

        await notifications.FlushPushAsync(ct);
        return created;
    }

    /// <summary>
    /// Limits alerts, not matches: every match is still listed on the desk. In 24 hours a report's owner is alerted
    /// once per counterpart account (so one account cannot flood them) and a limited number of times in total. An
    /// agreeing serial number always alerts: it is the strongest evidence and cannot be produced by posting at random.
    /// </summary>
    private async Task<bool> ShouldAlertAsync(ItemType type, int reportId, Guid counterpart, bool identifierMatch,
        HashSet<(ItemType, int, Guid)> alerted, DateTime now, CancellationToken ct)
    {
        if (identifierMatch) return true;
        if (!alerted.Add((type, reportId, counterpart))) return false;
        var since = now.AddDays(-1);
        var alreadyFromThem = type == ItemType.Lost
            ? await db.Matches.AnyAsync(m => m.LostItemId == reportId && m.GeneratedAt >= since && m.FoundItem!.UserId == counterpart, ct)
            : await db.Matches.AnyAsync(m => m.FoundItemId == reportId && m.GeneratedAt >= since && m.LostItem!.UserId == counterpart, ct);
        if (alreadyFromThem) return false;

        var entity = type == ItemType.Lost ? "LostItem" : "FoundItem";
        var entityId = reportId.ToString();
        var sent = await db.Notifications.CountAsync(n => n.Type == NotificationType.CandidateMatch && n.RelatedEntityType == entity &&
                                                          n.RelatedEntityId == entityId && n.CreatedAt >= since, ct) +
                   db.Notifications.Local.Count(n => n.Id == 0 && n.Type == NotificationType.CandidateMatch && n.RelatedEntityType == entity && n.RelatedEntityId == entityId);
        return sent < abuse.Value.MaxMatchAlertsPerReportPerDay;
    }

    /// <summary>Re-evaluates every open lost report (each pair contains exactly one lost report).</summary>
    public async Task RecomputeAllAsync(CancellationToken ct)
    {
        var openIds = ReportStatuses.Open.Select(s => (int)s).ToArray();
        var ids = await db.LostItems.Where(r => !r.IsDeleted && openIds.Contains(r.StatusId)).Select(r => r.Id).ToListAsync(ct);
        foreach (var id in ids) await RunForReportAsync(ItemType.Lost, id, ct);
    }

    private static void Apply(Match m, MatchResult r, string evidence, string version, DateTime now)
    {
        m.MatchScore = Math.Round(r.Score, 4);
        m.CategoryScore = Math.Round(r.Components.Category, 4);
        m.TextScore = Math.Round(r.Components.Text, 4);
        m.LocationScore = r.Components.Location is { } l ? Math.Round(l, 4) : null;
        m.DateScore = Math.Round(r.Components.Date, 4);
        m.AttributeScore = r.Components.Attribute is { } a ? Math.Round(a, 4) : null;
        m.IdentifierMatch = r.IdentifierMatch;
        m.EvidenceJson = evidence;
        m.SettingsVersion = version;
        m.UpdatedAt = now;
    }

    private async Task<Guid> OwnerAsync(ItemType type, int id, CancellationToken ct) =>
        type == ItemType.Lost
            ? await db.LostItems.Where(r => r.Id == id).Select(r => r.UserId).FirstAsync(ct)
            : await db.FoundItems.Where(r => r.Id == id).Select(r => r.UserId).FirstAsync(ct);

    /// <summary>
    /// Candidate retrieval with blocking pushed into SQL: opposite type, open, not the same owner, same or related
    /// category and within the date window — plus any report with the same identifier hash.
    /// </summary>
    private async Task<List<MatchDocument>> LoadPoolAsync(ItemReport report, MatchingSettings s, CancellationToken ct)
    {
        var groupId = report.Category!.ParentId ?? report.CategoryId;
        var blockCategories = await db.Categories.Where(c => c.Id == groupId || c.ParentId == groupId || c.Id == report.CategoryId)
            .Select(c => c.Id).ToListAsync(ct);
        var openIds = ReportStatuses.Open.Select(x => (int)x).ToArray();
        var hash = report.UniqueIdentifierHash;
        var owner = report.UserId;
        var categoryGroups = await db.Categories.ToDictionaryAsync(c => c.Id, c => c.ParentId ?? c.Id, ct);

        if (report is LostItem lost)
        {
            var from = lost.LostDate.AddDays(-s.DateToleranceDays);
            var to = lost.LostDate.AddDays(s.DateWindowDays);
            var rows = await db.FoundItems.AsNoTracking().Include(r => r.Location)
                .Where(r => !r.IsDeleted && !r.HiddenPendingReview && openIds.Contains(r.StatusId) && r.UserId != owner)
                .Where(r => (blockCategories.Contains(r.CategoryId) && r.FoundDate >= from && r.FoundDate <= to) ||
                            (hash != null && r.UniqueIdentifierHash == hash))
                .ToListAsync(ct);
            return rows.Select(r => ToDocument(r, categoryGroups)).ToList();
        }
        else
        {
            var found = (FoundItem)report;
            var from = found.FoundDate.AddDays(-s.DateWindowDays);
            var to = found.FoundDate.AddDays(s.DateToleranceDays);
            var rows = await db.LostItems.AsNoTracking().Include(r => r.Location)
                .Where(r => !r.IsDeleted && !r.HiddenPendingReview && openIds.Contains(r.StatusId) && r.UserId != owner)
                .Where(r => (blockCategories.Contains(r.CategoryId) && r.LostDate >= from && r.LostDate <= to) ||
                            (hash != null && r.UniqueIdentifierHash == hash))
                .ToListAsync(ct);
            return rows.Select(r => ToDocument(r, categoryGroups)).ToList();
        }
    }

    private static MatchDocument ToDocument(ItemReport r, IReadOnlyDictionary<int, int>? groups = null) => new()
    {
        Id = r.Id,
        Kind = r.ItemType == ItemType.Lost ? ReportKind.Lost : ReportKind.Found,
        CategoryId = r.CategoryId,
        CategoryGroupId = groups is not null && groups.TryGetValue(r.CategoryId, out var g) ? g : r.Category?.ParentId ?? r.CategoryId,
        Title = r.Title,
        Description = r.Description,
        Color = r.Color,
        Brand = r.Brand,
        Model = r.Model,
        Material = r.Material,
        Size = r.Size,
        DistinguishingMarks = r.IdentifyingMarks,
        // FoundItem.WithheldDetails is intentionally excluded (see MatchDocument remarks).
        EventDate = r.EventDate,
        LocationId = r.LocationId,
        LocationName = r.Location?.Name,
        LocationArea = r.Location?.AreaOrCity,
        Latitude = r.Location?.Latitude,
        Longitude = r.Location?.Longitude,
        IdentifierHash = r.UniqueIdentifierHash
    };

    /// <summary>
    /// User-facing evidence, ordered by contribution. Uses only information already visible on public listings
    /// (category, approximate distance/date, which public attributes agree) — never withheld or identifier values.
    /// </summary>
    internal static List<EvidenceDto> BuildEvidence(MatchResult r, MatchingSettings s, IReadOnlyDictionary<int, string> categoryNames)
    {
        var list = new List<EvidenceDto>();
        if (r.IdentifierMatch)
            list.Add(new("identifier", "Both reports include the same unique identifier (such as a serial number). This is strong evidence, but it is still not proof of ownership.", 1.0));

        var c = r.Components;
        if (c.Category >= 1.0)
            list.Add(new("category", $"Same category: {categoryNames.GetValueOrDefault(r.Lost.CategoryId, "item")}", s.CategoryWeight * c.Category));
        else if (c.Category > 0)
            list.Add(new("category", $"Related categories: {categoryNames.GetValueOrDefault(r.Lost.CategoryId, "item")} and {categoryNames.GetValueOrDefault(r.Found.CategoryId, "item")}", s.CategoryWeight * c.Category));

        var days = Math.Abs(r.DaysFromLossToFind);
        var dateText = r.DaysFromLossToFind switch
        {
            0 => "Lost and found on the same day",
            < 0 => $"Reported found {days} day{(days == 1 ? "" : "s")} before the reported loss date (dates may be approximate)",
            _ => $"Found {days} day{(days == 1 ? "" : "s")} after the reported loss"
        };
        if (c.Date > 0) list.Add(new("date", dateText, s.DateWeight * c.Date));

        if (r.Location.Score is { } loc && loc > 0)
        {
            var text = r.Location.Basis switch
            {
                LocationBasis.SameLocationRecord => "Same place" + (string.IsNullOrEmpty(r.Lost.LocationName) ? "" : $": {r.Lost.LocationName}"),
                LocationBasis.Coordinates when r.Location.DistanceKm < 0.3 => "The places are within a few hundred metres of each other",
                LocationBasis.Coordinates => $"The places are about {r.Location.DistanceKm:0.#} km apart",
                _ => loc >= 0.6 ? "Similar place or area names" : "Partly similar place or area names"
            };
            list.Add(new("location", text, s.LocationWeight * loc));
        }

        if (c.Text >= 0.25)
            list.Add(new("text", c.Text >= 0.5 ? "The descriptions are very similar" : "The descriptions share some distinctive words", s.TextWeight * c.Text));

        if (r.Attributes.Compared > 0 && r.Attributes.Agreeing.Count > 0)
            list.Add(new("attributes",
                $"{r.Attributes.Agreeing.Count} of {r.Attributes.Compared} described details agree ({string.Join(", ", r.Attributes.Agreeing)})",
                s.AttributeWeight * (c.Attribute ?? 0)));

        return list.OrderByDescending(e => e.Contribution).Select(e => e with { Contribution = Math.Round(e.Contribution, 3) }).ToList();
    }

    public static string StrengthLabel(double score, bool identifier) => identifier
        ? "Possible match – identifiers agree"
        : score switch
        {
            >= 0.8 => "Strong possible match",
            >= 0.65 => "Possible match",
            _ => "Weaker possible match"
        };

    public static string SettingsVersion(MatchingSettings s)
    {
        var raw = FormattableString.Invariant(
            $"{s.TextWeight}|{s.CategoryWeight}|{s.LocationWeight}|{s.AttributeWeight}|{s.DateWeight}|{s.Threshold}|{s.DateWindowDays}|{s.DateToleranceDays}|{s.LocationRadiusKm}|{s.RelatedCategoryScore}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..12];
    }

    // ---------- Queries & responses ----------

    public async Task<IReadOnlyList<MatchDto>> ForReportAsync(ItemType type, int id, Guid userId, bool includeDismissed, CancellationToken ct)
    {
        var owns = type == ItemType.Lost
            ? await db.LostItems.AnyAsync(r => r.Id == id && r.UserId == userId && !r.IsDeleted, ct)
            : await db.FoundItems.AnyAsync(r => r.Id == id && r.UserId == userId && !r.IsDeleted, ct);
        if (!owns) throw AppException.NotFound("The report");

        var q = type == ItemType.Lost ? db.Matches.Where(m => m.LostItemId == id) : db.Matches.Where(m => m.FoundItemId == id);
        return await ToDtosAsync(await q.AsNoTracking().ToListAsync(ct), userId, includeDismissed, ct);
    }

    /// <summary>All active candidate matches across the user's own reports (dashboard).</summary>
    public async Task<IReadOnlyList<MatchDto>> ForUserAsync(Guid userId, CancellationToken ct)
    {
        var lostIds = db.LostItems.Where(r => r.UserId == userId && !r.IsDeleted).Select(r => r.Id);
        var foundIds = db.FoundItems.Where(r => r.UserId == userId && !r.IsDeleted).Select(r => r.Id);
        var matches = await db.Matches.AsNoTracking()
            .Where(m => lostIds.Contains(m.LostItemId) || foundIds.Contains(m.FoundItemId))
            .ToListAsync(ct);
        return await ToDtosAsync(matches, userId, includeDismissed: false, ct);
    }

    public async Task<MatchDto> RespondAsync(int matchId, Guid userId, MatchResponse response, CancellationToken ct)
    {
        if (!Enum.IsDefined(response)) throw AppException.Validation(nameof(response), "Choose a valid response.");
        var match = await db.Matches.Include(m => m.LostItem).Include(m => m.FoundItem).FirstOrDefaultAsync(m => m.Id == matchId, ct)
                    ?? throw AppException.NotFound("The match");
        var isLostOwner = match.LostItem!.UserId == userId && !match.LostItem.IsDeleted;
        var isFoundOwner = match.FoundItem!.UserId == userId && !match.FoundItem.IsDeleted;
        if (!isLostOwner && !isFoundOwner) throw AppException.NotFound("The match");
        if (match.MatchStatus == MatchState.Invalidated)
            throw AppException.Conflict("match_invalidated", "This suggestion is no longer valid because one of the reports changed or closed.");

        var now = clock.GetUtcNow().UtcDateTime;
        if (isLostOwner) match.LostOwnerResponse = response;
        else match.FoundOwnerResponse = response;
        match.UpdatedAt = now;

        var previousState = match.MatchStatus;
        match.MatchStatus = (match.LostOwnerResponse, match.FoundOwnerResponse) switch
        {
            (MatchResponse.Confirmed, MatchResponse.Confirmed) => MatchState.Confirmed,
            (MatchResponse.Dismissed, MatchResponse.Dismissed) => MatchState.Dismissed,
            _ => MatchState.Suggested
        };

        var otherOwner = isLostOwner ? match.FoundItem.UserId : match.LostItem.UserId;
        if (response == MatchResponse.Confirmed)
        {
            await notifications.AddAsync(otherOwner, NotificationType.MatchResponse, "The other reporter thinks this may be a match",
                $"Someone reviewed a suggested match with your report \"{ReportLifecycleService.Truncate(isLostOwner ? match.FoundItem.Title : match.LostItem.Title)}\" and marked it as plausible.",
                $"match-confirmed:{match.Id}:{(isLostOwner ? "lost" : "found")}", "Match", match.Id.ToString(), ct);
        }

        if (match.MatchStatus == MatchState.Confirmed && previousState != MatchState.Confirmed)
        {
            foreach (ItemReport r in new ItemReport[] { match.LostItem, match.FoundItem })
            {
                if (r.StatusCode == ReportStatusCode.Active)
                {
                    audit.RecordStatusChange(r.ItemType, r.Id, r.StatusCode, ReportStatusCode.Matched, userId, "Both reporters confirmed a possible match");
                    r.StatusCode = ReportStatusCode.Matched;
                    r.UpdatedAt = now;
                }
            }
        }

        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
        return (await ToDtosAsync([match], userId, includeDismissed: true, ct)).Single();
    }

    private async Task<IReadOnlyList<MatchDto>> ToDtosAsync(List<Match> matches, Guid userId, bool includeDismissed, CancellationToken ct)
    {
        var visible = matches.Where(m => m.MatchStatus is MatchState.Suggested or MatchState.Confirmed || (includeDismissed && m.MatchStatus == MatchState.Dismissed)).ToList();
        if (visible.Count == 0) return [];

        var lostIds = visible.Select(m => m.LostItemId).Distinct().ToList();
        var foundIds = visible.Select(m => m.FoundItemId).Distinct().ToList();
        var lostInfo = await db.LostItems.AsNoTracking().Where(r => lostIds.Contains(r.Id)).Select(r => new { r.Id, r.UserId, r.Title }).ToDictionaryAsync(r => r.Id, ct);
        var foundInfo = await db.FoundItems.AsNoTracking().Where(r => foundIds.Contains(r.Id)).Select(r => new { r.Id, r.UserId, r.Title }).ToDictionaryAsync(r => r.Id, ct);

        var keys = new List<(ItemType, int)>();
        foreach (var m in visible)
        {
            var mineIsLost = lostInfo[m.LostItemId].UserId == userId;
            keys.Add(mineIsLost ? (ItemType.Found, m.FoundItemId) : (ItemType.Lost, m.LostItemId));
        }

        var summaries = await search.LoadSummariesAsync(keys, ct);
        var matchIds = visible.Select(m => (int?)m.Id).ToList();
        var myClaims = await db.Claims.AsNoTracking()
            .Where(c => c.ClaimantUserId == userId && c.MatchId != null && matchIds.Contains(c.MatchId))
            .Select(c => new { c.MatchId, c.Id }).ToListAsync(ct);

        var result = new List<MatchDto>();
        foreach (var m in visible)
        {
            var mineIsLost = lostInfo[m.LostItemId].UserId == userId;
            var myResponse = mineIsLost ? m.LostOwnerResponse : m.FoundOwnerResponse;
            if (!includeDismissed && myResponse == MatchResponse.Dismissed) continue;
            var counterpartKey = mineIsLost ? (ItemType.Found, m.FoundItemId) : (ItemType.Lost, m.LostItemId);
            if (!summaries.TryGetValue(counterpartKey, out var counterpart) || !ReportStatuses.IsOpen(counterpart.Status)) continue;
            var evidence = JsonSerializer.Deserialize<List<EvidenceDto>>(m.EvidenceJson, Json) ?? [];
            result.Add(new MatchDto(
                m.Id,
                mineIsLost ? ItemType.Lost : ItemType.Found,
                mineIsLost ? m.LostItemId : m.FoundItemId,
                mineIsLost ? lostInfo[m.LostItemId].Title : foundInfo[m.FoundItemId].Title,
                counterpart,
                Math.Round(m.MatchScore, 2),
                StrengthLabel(m.MatchScore, m.IdentifierMatch),
                m.IdentifierMatch,
                evidence,
                m.MatchStatus,
                myResponse,
                mineIsLost ? m.FoundOwnerResponse : m.LostOwnerResponse,
                m.GeneratedAt,
                myClaims.FirstOrDefault(c => c.MatchId == m.Id)?.Id));
        }

        return result.OrderByDescending(m => m.IdentifierMatch).ThenByDescending(m => m.Score).ThenByDescending(m => m.GeneratedAt).ToList();
    }
}

/// <summary>Reads the active matching configuration from the database (falls back to proposal defaults).</summary>
public sealed class MatchingSettingsProvider(IAppDbContext db)
{
    public async Task<MatchingSettings> GetAsync(CancellationToken ct)
    {
        var row = await db.MatchingConfigurations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct);
        return row is null ? MatchingSettings.ProposalDefaults : FromRow(row);
    }

    public static MatchingSettings FromRow(MatchingConfiguration c) => new()
    {
        TextWeight = c.TextWeight,
        CategoryWeight = c.CategoryWeight,
        LocationWeight = c.LocationWeight,
        AttributeWeight = c.AttributeWeight,
        DateWeight = c.DateWeight,
        Threshold = c.Threshold,
        DateWindowDays = c.DateWindowDays,
        DateToleranceDays = c.DateToleranceDays,
        LocationRadiusKm = c.LocationRadiusKm,
        RelatedCategoryScore = c.RelatedCategoryScore,
        MaxCandidatesPerReport = c.MaxCandidatesPerReport
    };

    public static void ApplyToRow(MatchingSettings s, MatchingConfiguration c)
    {
        c.TextWeight = s.TextWeight;
        c.CategoryWeight = s.CategoryWeight;
        c.LocationWeight = s.LocationWeight;
        c.AttributeWeight = s.AttributeWeight;
        c.DateWeight = s.DateWeight;
        c.Threshold = s.Threshold;
        c.DateWindowDays = s.DateWindowDays;
        c.DateToleranceDays = s.DateToleranceDays;
        c.LocationRadiusKm = s.LocationRadiusKm;
        c.RelatedCategoryScore = s.RelatedCategoryScore;
        c.MaxCandidatesPerReport = s.MaxCandidatesPerReport;
    }
}
