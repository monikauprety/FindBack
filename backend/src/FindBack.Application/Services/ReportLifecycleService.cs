using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Services;

/// <summary>
/// Shared state transitions for reports: closing (recovered/withdrawn/removed), reopening and scrubbing.
/// Closing invalidates open candidate matches and cancels pending claims so closed items leave matching (FR-15).
/// </summary>
public sealed class ReportLifecycleService(
    IAppDbContext db,
    IImageStorage storage,
    AuditService audit,
    NotificationService notifications,
    JobQueue jobs,
    TimeProvider clock)
{
    public async Task<ItemReport?> FindAsync(ItemType type, int id, bool includeDeleted = false, CancellationToken ct = default)
    {
        ItemReport? report = type == ItemType.Lost
            ? await db.LostItems.Include(r => r.Category).Include(r => r.Location).FirstOrDefaultAsync(r => r.Id == id, ct)
            : await db.FoundItems.Include(r => r.Category).Include(r => r.Location).FirstOrDefaultAsync(r => r.Id == id, ct);
        return report is { IsDeleted: true } && !includeDeleted ? null : report;
    }

    public async Task ChangeStatusAsync(ItemReport report, ReportStatusCode to, Guid? actor, string? note, CancellationToken ct)
    {
        var from = report.StatusCode;
        if (from == to) return;
        var now = clock.GetUtcNow().UtcDateTime;
        report.StatusCode = to;
        report.UpdatedAt = now;
        report.ClosedAt = ReportStatuses.IsOpen(to) ? null : now;
        audit.RecordStatusChange(report.ItemType, report.Id, from, to, actor, note);

        if (!ReportStatuses.IsOpen(to))
        {
            await InvalidateMatchesAsync(report, now, ct);
            // "Recovered" keeps an accepted claim: those two people are arranging the hand-over and may still need
            // each other's details. Withdrawn or removed reports close every claim, so no contact stays shared.
            await CloseClaimsAsync(report, includeAccepted: to != ReportStatusCode.Recovered, ct);
        }
    }

    public async Task InvalidateMatchesAsync(ItemReport report, DateTime now, CancellationToken ct)
    {
        var matches = report.ItemType == ItemType.Lost
            ? await db.Matches.Where(m => m.LostItemId == report.Id && (m.MatchStatus == MatchState.Suggested || m.MatchStatus == MatchState.Confirmed)).ToListAsync(ct)
            : await db.Matches.Where(m => m.FoundItemId == report.Id && (m.MatchStatus == MatchState.Suggested || m.MatchStatus == MatchState.Confirmed)).ToListAsync(ct);
        foreach (var m in matches)
        {
            m.MatchStatus = MatchState.Invalidated;
            m.UpdatedAt = now;
        }
    }

    private async Task CloseClaimsAsync(ItemReport report, bool includeAccepted, CancellationToken ct)
    {
        var query = report.ItemType == ItemType.Lost
            ? db.Claims.Where(c => c.LostItemId == report.Id)
            : db.Claims.Where(c => c.FoundItemId == report.Id);
        var claims = await query
            .Where(c => c.Status == ClaimStatus.Pending || (includeAccepted && c.Status == ClaimStatus.Accepted))
            .ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var c in claims)
        {
            var wasAccepted = c.Status == ClaimStatus.Accepted;
            c.Close(ClaimStatus.Cancelled, now);
            await notifications.AddAsync(c.ClaimantUserId, NotificationType.ReportStatusChanged,
                "A report you responded to has closed",
                wasAccepted
                    ? $"The report \"{Truncate(report.Title)}\" was closed by the reporter, so your accepted claim ended and contact details are no longer shared."
                    : $"The report \"{Truncate(report.Title)}\" is no longer open, so your pending claim was closed.",
                $"claim-cancelled:{c.Id}", "Claim", c.Id.ToString(), ct);
        }
    }

    /// <summary>A report marked "claimed" goes back to active when its accepted claim ends, so it is matched and searchable as before.</summary>
    public async Task ReopenIfNoAcceptedClaimAsync(ItemReport report, int endingClaimId, Guid? actor, CancellationToken ct)
    {
        if (report.IsDeleted || report.StatusCode != ReportStatusCode.Claimed) return;
        var claims = report.ItemType == ItemType.Lost
            ? db.Claims.Where(c => c.LostItemId == report.Id)
            : db.Claims.Where(c => c.FoundItemId == report.Id);
        if (await claims.AnyAsync(c => c.Status == ClaimStatus.Accepted && c.Id != endingClaimId, ct)) return;
        await ChangeStatusAsync(report, ReportStatusCode.Active, actor, "Accepted claim ended", ct);
        await jobs.EnqueueMatchAsync(report.ItemType, report.Id, ct);
    }

    /// <summary>Ends every open claim a person has made and reopens the reports whose accepted claim that was.</summary>
    public async Task EndClaimsByAsync(Guid claimantId, ClaimStatus status, Guid? actor, CancellationToken ct)
    {
        var open = await db.Claims.Where(c => c.ClaimantUserId == claimantId &&
            (c.Status == ClaimStatus.Pending || c.Status == ClaimStatus.Accepted)).ToListAsync(ct);
        foreach (var c in open)
        {
            var wasAccepted = c.Status == ClaimStatus.Accepted;
            c.Close(status, clock.GetUtcNow().UtcDateTime);
            if (!wasAccepted || await FindAsync(c.ItemType, c.ItemId, ct: ct) is not { } report) continue;
            await notifications.AddAsync(report.UserId, NotificationType.ReportStatusChanged, "An accepted claim has ended",
                $"The claim you accepted on \"{Truncate(report.Title)}\" ended because that account is no longer active. Contact details are no longer shared.",
                $"claim-ended:{c.Id}", "Claim", c.Id.ToString(), ct);
            await ReopenIfNoAcceptedClaimAsync(report, c.Id, actor, ct);
        }
    }

    /// <summary>
    /// Takes down everything a person has live: open reports become "removed" (a moderator can restore them one by
    /// one; the owner cannot) and open claims are cancelled. Returns the number of reports removed.
    /// </summary>
    public async Task<int> RemoveAllByUserAsync(Guid userId, Guid adminId, string note, CancellationToken ct)
    {
        var open = ReportStatuses.Open.Select(s => (int)s).ToArray();
        var reports = new List<ItemReport>();
        reports.AddRange(await db.LostItems.Where(r => r.UserId == userId && !r.IsDeleted && open.Contains(r.StatusId)).ToListAsync(ct));
        reports.AddRange(await db.FoundItems.Where(r => r.UserId == userId && !r.IsDeleted && open.Contains(r.StatusId)).ToListAsync(ct));
        foreach (var r in reports)
        {
            r.ModerationNote = note;
            await ChangeStatusAsync(r, ReportStatusCode.Removed, adminId, "Removed by moderator", ct);
        }

        await EndClaimsByAsync(userId, ClaimStatus.Cancelled, adminId, ct);
        return reports.Count;
    }

    /// <summary>
    /// Soft-deletes a report and removes its personal content and images. The row (id, dates, category, status)
    /// remains only so that claims, matches and audit records keep referential integrity.
    /// </summary>
    public async Task ScrubAndDeleteAsync(ItemReport report, Guid? actor, string reason, CancellationToken ct)
    {
        if (ReportStatuses.IsOpen(report.StatusCode))
            await ChangeStatusAsync(report, ReportStatusCode.Withdrawn, actor, reason, ct);
        else
            // A recovered report still has its accepted claim: deleting the report must stop the contact sharing too.
            await CloseClaimsAsync(report, includeAccepted: true, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        report.IsDeleted = true;
        report.DeletedAt = now;
        report.Title = "Deleted report";
        report.Description = string.Empty;
        report.Color = report.Brand = report.Model = report.Material = report.Size = report.IdentifyingMarks = null;
        report.UniqueIdentifierHash = report.UniqueIdentifierHint = null;
        report.UniqueIdentifierType = null;
        report.PlaceDetail = null;
        await RemoveOwnPlaceAsync(report, ct);
        report.SearchTitle = report.SearchText = string.Empty;
        if (report is FoundItem f)
        {
            f.WithheldDetails = null;
            f.Questions = [];
            f.HoldingLocation = null;
        }

        await DeleteImagesAsync(report, ct);
        db.ClaimMessages.RemoveRange(await db.ClaimMessages
            .Where(m => report.ItemType == ItemType.Lost ? m.Claim!.LostItemId == report.Id : m.Claim!.FoundItemId == report.Id)
            .Where(m => m.Claim!.ReportedAt == null || m.Claim.ModeratedAt != null) // evidence for the moderators stays until they decide
            .ToListAsync(ct));
        audit.Record(actor, "report.deleted", report.ItemType.ToString(), report.Id.ToString(), reason);
    }

    /// <summary>A typed place belongs to its report (it may be a home address), so it goes with the report. Curated places stay.</summary>
    private async Task RemoveOwnPlaceAsync(ItemReport report, CancellationToken ct)
    {
        if (report.LocationId is not { } locationId) return;
        var place = await db.Locations.FirstOrDefaultAsync(l => l.Id == locationId && !l.IsCurated, ct);
        if (place is null) return;
        report.LocationId = null;
        report.Location = null;
        if (!await IsPlaceSharedAsync(place.Id, report, ct)) db.Locations.Remove(place);
    }

    /// <summary>Reports filed before typed places became private may still share one row.</summary>
    public async Task<bool> IsPlaceSharedAsync(int locationId, ItemReport except, CancellationToken ct)
    {
        var lostId = except.ItemType == ItemType.Lost ? except.Id : 0;
        var foundId = except.ItemType == ItemType.Found ? except.Id : 0;
        return await db.LostItems.AnyAsync(r => r.LocationId == locationId && r.Id != lostId, ct) ||
               await db.FoundItems.AnyAsync(r => r.LocationId == locationId && r.Id != foundId, ct);
    }

    public async Task DeleteImagesAsync(ItemReport report, CancellationToken ct)
    {
        var images = report.ItemType == ItemType.Lost
            ? await db.ItemImages.Where(i => i.LostItemId == report.Id).ToListAsync(ct)
            : await db.ItemImages.Where(i => i.FoundItemId == report.Id).ToListAsync(ct);
        foreach (var img in images)
        {
            await storage.DeleteAsync(img.StorageKey, ct);
            db.ItemImages.Remove(img);
        }
    }

    public static string Truncate(string s, int max = 60) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
