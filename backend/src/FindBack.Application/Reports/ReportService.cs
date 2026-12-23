using FindBack.Application.Claims;
using FindBack.Application.Common;
using FindBack.Application.Images;
using FindBack.Application.Security;
using FindBack.Application.Services;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Reports;

/// <summary>Create, view, edit, withdraw, recover and delete lost/found reports, and manage their images (FR-04–06, 09, 14, 15).</summary>
public sealed class ReportService(
    IAppDbContext db,
    IdentifierProtector identifiers,
    ReportLifecycleService lifecycle,
    JobQueue jobs,
    AuditService audit,
    NotificationService notifications,
    IImageStorage storage,
    IOptions<ImageOptions> imageOptions,
    IOptions<AbuseOptions> abuse,
    UserWriteLock writeLock,
    TimeProvider clock)
{
    public const int MaxQuestions = 3;

    // ---------- Create / update ----------

    public async Task<ReportDetailDto> CreateLostAsync(Guid userId, LostReportInput input, CancellationToken ct)
    {
        ValidateEventDate(input.LostDate, nameof(input.LostDate));
        using var _ = await writeLock.AcquireAsync(userId, ct);
        var report = new LostItem { UserId = userId, LostDate = input.LostDate };
        await ApplyCommonAsync(report, input, isNew: true, ct);
        await EnsureNotSpamAsync(report, ct);
        db.LostItems.Add(report);
        return await FinishCreateAsync(report, userId, ct);
    }

    public async Task<ReportDetailDto> CreateFoundAsync(Guid userId, FoundReportInput input, CancellationToken ct)
    {
        ValidateEventDate(input.FoundDate, nameof(input.FoundDate));
        using var _ = await writeLock.AcquireAsync(userId, ct);
        var report = new FoundItem { UserId = userId, FoundDate = input.FoundDate };
        ApplyFound(report, input);
        await ApplyCommonAsync(report, input, isNew: true, ct);
        await EnsureNotSpamAsync(report, ct);
        db.FoundItems.Add(report);
        return await FinishCreateAsync(report, userId, ct);
    }

    public async Task<ReportDetailDto> UpdateLostAsync(Guid userId, int id, LostReportInput input, CancellationToken ct)
    {
        var report = (LostItem)await RequireOwnedOpenAsync(ItemType.Lost, id, userId, ct);
        ValidateEventDate(input.LostDate, nameof(input.LostDate));
        report.LostDate = input.LostDate;
        await ApplyCommonAsync(report, input, isNew: false, ct);
        return await FinishUpdateAsync(report, userId, ct);
    }

    public async Task<ReportDetailDto> UpdateFoundAsync(Guid userId, int id, FoundReportInput input, CancellationToken ct)
    {
        var report = (FoundItem)await RequireOwnedOpenAsync(ItemType.Found, id, userId, ct);
        ValidateEventDate(input.FoundDate, nameof(input.FoundDate));
        report.FoundDate = input.FoundDate;
        ApplyFound(report, input);
        await ApplyCommonAsync(report, input, isNew: false, ct);
        return await FinishUpdateAsync(report, userId, ct);
    }

    /// <summary>Every report can alert other people, so one person can only have so many, and not the same one twice.</summary>
    private async Task EnsureNotSpamAsync(ItemReport report, CancellationToken ct)
    {
        var o = abuse.Value;
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-1);
        var today = await db.LostItems.CountAsync(r => r.UserId == report.UserId && r.CreatedAt >= since, ct) +
                    await db.FoundItems.CountAsync(r => r.UserId == report.UserId && r.CreatedAt >= since, ct);
        var joined = await db.Users.Where(u => u.Id == report.UserId).Select(u => u.CreatedAt).FirstAsync(ct);
        var isNew = o.OnProbation(joined, since.AddDays(1));
        var limit = isNew ? Math.Min(o.ProbationMaxReportsPerDay, o.MaxReportsPerDay) : o.MaxReportsPerDay;
        if (today >= limit)
            throw AppException.Conflict("report_daily_limit", isNew
                ? $"A new account can file {limit} reports in its first {o.ProbationHours} hours. Please try again later."
                : $"You can file {limit} reports in 24 hours. Please try again later.");
        await EnsureBelowOpenLimitAsync(report.UserId, ct);

        var open = ReportStatuses.Open.Select(s => (int)s).ToArray();
        IQueryable<ItemReport> own = report.ItemType == ItemType.Lost ? db.LostItems : db.FoundItems;
        var candidates = await own.AsNoTracking().Where(r => r.UserId == report.UserId && !r.IsDeleted && open.Contains(r.StatusId))
            .Select(r => new { r.Id, r.SearchText, r.UniqueIdentifierHash }).ToListAsync(ct);
        var words = Words(report.SearchText);
        foreach (var c in candidates)
        {
            // Two different serial numbers are two different things, however alike the descriptions are.
            if (c.UniqueIdentifierHash is not null && report.UniqueIdentifierHash is not null && c.UniqueIdentifierHash != report.UniqueIdentifierHash) continue;
            if (Overlap(words, Words(c.SearchText)) >= o.DuplicateSimilarity)
                throw AppException.Conflict("duplicate_report",
                    $"You already have an open report that says almost the same (no. {c.Id}). Edit that one, or describe what makes this item different.");
        }

        static HashSet<string> Words(string text) => [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries)];

        static double Overlap(HashSet<string> a, HashSet<string> b)
        {
            var shared = a.Count(b.Contains);
            var all = a.Count + b.Count - shared;
            return all == 0 ? 1 : (double)shared / all;
        }
    }

    private async Task EnsureBelowOpenLimitAsync(Guid userId, CancellationToken ct)
    {
        var open = ReportStatuses.Open.Select(s => (int)s).ToArray();
        var count = await db.LostItems.CountAsync(r => r.UserId == userId && !r.IsDeleted && open.Contains(r.StatusId), ct) +
                    await db.FoundItems.CountAsync(r => r.UserId == userId && !r.IsDeleted && open.Contains(r.StatusId), ct);
        if (count >= abuse.Value.MaxOpenReportsPerUser)
            throw AppException.Conflict("report_open_limit", $"You can have {abuse.Value.MaxOpenReportsPerUser} open reports. Close one you no longer need first.");
    }

    private async Task<ReportDetailDto> FinishCreateAsync(ItemReport report, Guid userId, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct); // assigns Id
        audit.RecordStatusChange(report.ItemType, report.Id, null, ReportStatusCode.Active, userId, "Report created");
        await jobs.EnqueueMatchAsync(report.ItemType, report.Id, ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        return await GetAsync(report.ItemType, report.Id, userId, false, ct);
    }

    private async Task<ReportDetailDto> FinishUpdateAsync(ItemReport report, Guid userId, CancellationToken ct)
    {
        report.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        // Amendment triggers re-matching; the matcher updates or invalidates existing candidates (FR-10).
        await jobs.EnqueueMatchAsync(report.ItemType, report.Id, ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        return await GetAsync(report.ItemType, report.Id, userId, false, ct);
    }

    private void ValidateEventDate(DateOnly date, string field)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        // +1 day allows for users ahead of UTC; dates are date-only and interpreted in the reporter's local calendar.
        if (date > today.AddDays(1)) throw AppException.Validation(field, "The date cannot be in the future.");
        if (date < today.AddYears(-5)) throw AppException.Validation(field, "The date must be within the last five years.");
    }

    private static void ApplyFound(FoundItem report, FoundReportInput input)
    {
        if (!Enum.IsDefined(input.HoldingArrangement))
            throw AppException.Validation(nameof(input.HoldingArrangement), "Choose where the item is being held.");
        report.HoldingArrangement = input.HoldingArrangement;
        report.HoldingLocation = Clean(input.HoldingLocation);
        report.WithheldDetails = Clean(input.WithheldDetails);
        var questions = input.Questions.Select(Clean).OfType<string>().ToList();
        if (questions.Count is < 1 or > MaxQuestions)
            throw AppException.Validation(nameof(input.Questions), $"Ask claimants one to {MaxQuestions} questions, so you can tell the real owner from someone guessing.");
        if (questions.Any(q => q.Length is < 5 or > 200))
            throw AppException.Validation(nameof(input.Questions), "Each question must be 5 to 200 characters long.");
        if (questions.Distinct(StringComparer.OrdinalIgnoreCase).Count() < questions.Count)
            throw AppException.Validation(nameof(input.Questions), "Ask each question only once.");
        if (!report.Questions.SequenceEqual(questions)) report.Questions = questions;
    }

    private async Task ApplyCommonAsync(ItemReport report, ReportInputBase input, bool isNew, CancellationToken ct)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == input.CategoryId, ct);
        if (category is null || (!category.IsActive && (isNew || report.CategoryId != input.CategoryId)))
            throw AppException.Validation(nameof(input.CategoryId), "Choose a valid category.");
        if (!Enum.IsDefined(input.PreferredContactMethod))
            throw AppException.Validation(nameof(input.PreferredContactMethod), "Choose a contact method.");

        report.CategoryId = category.Id;
        report.Title = input.Title.Trim();
        report.Description = input.Description.Trim();
        report.Color = Clean(input.Color);
        report.Brand = Clean(input.Brand);
        report.Model = Clean(input.Model);
        report.Material = Clean(input.Material);
        report.Size = Clean(input.Size);
        report.IdentifyingMarks = Clean(input.IdentifyingMarks);
        report.PlaceDetail = Clean(input.PlaceDetail);
        report.PreferredContactMethod = input.PreferredContactMethod;

        if (input.UniqueIdentifier is { } uid && !string.IsNullOrWhiteSpace(uid.Value))
        {
            if (!Enum.IsDefined(uid.Type)) throw AppException.Validation("UniqueIdentifier.Type", "Choose the identifier type.");
            var error = IdentifierProtector.Validate(uid.Type, uid.Value);
            if (error is not null) throw AppException.Validation("UniqueIdentifier.Value", error);
            var p = identifiers.Protect(uid.Type, uid.Value);
            report.UniqueIdentifierType = uid.Type;
            report.UniqueIdentifierHash = p.Hash;
            report.UniqueIdentifierHint = p.Hint;
        }
        else if (input.ClearUniqueIdentifier)
        {
            report.UniqueIdentifierType = null;
            report.UniqueIdentifierHash = report.UniqueIdentifierHint = null;
        }

        await ApplyPlaceAsync(report, input.Place, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (isNew)
        {
            report.CreatedAt = now;
            report.StatusCode = ReportStatusCode.Active;
        }

        report.UpdatedAt = now;
        SearchFields.Apply(report);
    }

    /// <summary>
    /// Curated places are shared. A typed place is stored for this report only: if reports shared it, the first
    /// person to type a name would decide the coordinates for everyone after them.
    /// </summary>
    private async Task ApplyPlaceAsync(ItemReport report, PlaceInput? input, CancellationToken ct)
    {
        var current = report.LocationId is { } currentId ? await db.Locations.FirstOrDefaultAsync(l => l.Id == currentId, ct) : null;
        // The row this report may edit or drop: typed for it, and not still shared with others from before.
        var own = current is { IsCurated: false } && !await lifecycle.IsPlaceSharedAsync(current.Id, report, ct) ? current : null;

        if (input?.LocationId is { } locId)
        {
            // Someone else's typed place is not a valid choice.
            if (locId != report.LocationId && !await db.Locations.AnyAsync(l => l.Id == locId && l.IsCurated, ct))
                throw AppException.Validation("Place.LocationId", "Choose a valid place.");
            if (locId != report.LocationId) Use(await db.Locations.FirstAsync(l => l.Id == locId, ct));
            return;
        }

        // Location is optional (privacy: approximate or no place allowed).
        if (input is null || (string.IsNullOrWhiteSpace(input.Name) && string.IsNullOrWhiteSpace(input.AreaOrCity)))
        {
            Use(null);
            return;
        }

        if (input.Latitude.HasValue != input.Longitude.HasValue)
            throw AppException.Validation("Place", "Provide both latitude and longitude, or neither.");

        var name = (input.Name ?? input.AreaOrCity)!.Trim();
        var area = input.AreaOrCity?.Trim();
        var nName = TextNormalizer.Normalize(name);
        var nArea = TextNormalizer.Normalize(area);
        if (await db.Locations.FirstOrDefaultAsync(l => l.IsCurated && l.NormalizedName == nName && l.NormalizedArea == nArea, ct) is { } curated)
        {
            Use(curated);
            return;
        }

        var place = own ?? new Location { CreatedAt = clock.GetUtcNow().UtcDateTime };
        var sameName = place.NormalizedName == nName && place.NormalizedArea == nArea;
        place.Name = name;
        place.NormalizedName = nName;
        place.AreaOrCity = area;
        place.NormalizedArea = nArea;
        // Coordinates are rounded to ~100 m: enough for proximity scoring without recording a precise point.
        // An edit that keeps the place but sends no coordinates (the web form has none) keeps the ones on file.
        if (input.Latitude is not null || !sameName)
        {
            place.Latitude = input.Latitude is { } lat ? Math.Round(lat, 3) : null;
            place.Longitude = input.Longitude is { } lon ? Math.Round(lon, 3) : null;
        }

        Use(place);

        void Use(Location? next)
        {
            if (next is not null && ReferenceEquals(next, own)) return;
            report.LocationId = next is { Id: > 0 } ? next.Id : null;
            report.Location = next;
            if (own is not null) db.Locations.Remove(own);
        }
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ---------- Read ----------

    public async Task<ReportDetailDto> GetAsync(ItemType type, int id, Guid viewerId, bool viewerIsAdmin, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct) ?? throw AppException.NotFound("The report");
        var isOwner = report.UserId == viewerId;
        if (!isOwner && !viewerIsAdmin && !report.IsPubliclyVisible) throw AppException.NotFound("The report");

        var images = await ImagesQuery(type, id, includeRemoved: viewerIsAdmin)
            .OrderBy(i => i.UploadedAt)
            .Select(i => new ImageDto(i.Id, ImageUrl(i.Id), i.ContentType, i.SizeBytes, i.UploadedAt))
            .ToListAsync(ct);

        List<Claim> myClaims = [];
        if (!isOwner)
        {
            myClaims = await (type == ItemType.Lost
                    ? db.Claims.Where(c => c.LostItemId == id)
                    : db.Claims.Where(c => c.FoundItemId == id))
                .Where(c => c.ClaimantUserId == viewerId)
                .AsNoTracking().OrderByDescending(c => c.CreatedAt).ToListAsync(ct);
        }

        var myClaim = myClaims.FirstOrDefault();
        var (eligibility, retryAt) = ClaimPolicy.Check(myClaims, abuse.Value, clock.GetUtcNow().UtcDateTime);

        var privileged = isOwner || viewerIsAdmin;
        var hidePhotos = !privileged && CategoryRules.HidesPhotos(report.Category!) && myClaim?.Status != ClaimStatus.Accepted;
        var found = report as FoundItem;
        return new ReportDetailDto
        {
            Type = type,
            Id = report.Id,
            Title = report.Title,
            Description = report.Description,
            Category = ToDto(report.Category!),
            Location = report.Location is null ? null : ToDto(report.Location),
            PlaceDetail = report.PlaceDetail,
            EventDate = report.EventDate,
            Color = report.Color,
            Brand = report.Brand,
            Model = report.Model,
            Material = report.Material,
            Size = report.Size,
            IdentifyingMarks = report.IdentifyingMarks,
            HasUniqueIdentifier = privileged && report.UniqueIdentifierHash is not null,
            UniqueIdentifierType = privileged ? report.UniqueIdentifierType : null,
            UniqueIdentifierHint = isOwner ? report.UniqueIdentifierHint : null,
            PreferredContactMethod = privileged ? report.PreferredContactMethod : null,
            HoldingArrangement = found?.HoldingArrangement,
            HoldingLocation = found?.HoldingLocation,
            Questions = found?.Questions ?? [],
            AsksForNumber = found is not null && (CategoryRules.AsksForNumber(found.CategoryId) || found.UniqueIdentifierHash is not null),
            WithheldDetails = privileged ? found?.WithheldDetails : null,
            Status = report.StatusCode,
            Images = hidePhotos ? [] : images,
            PhotosHidden = hidePhotos && images.Count > 0,
            IsOwner = isOwner,
            CreatedAt = report.CreatedAt,
            UpdatedAt = report.UpdatedAt,
            ClosedAt = report.ClosedAt,
            ModerationNote = privileged ? report.ModerationNote : null,
            MyClaimId = myClaim?.Id,
            MyClaimStatus = myClaim?.Status,
            CanClaim = !isOwner && report.IsPubliclyVisible && eligibility == ClaimEligibility.Allowed,
            ClaimRetryAt = retryAt,
            HiddenPendingReview = privileged && report.HiddenPendingReview
        };
    }

    public async Task<IReadOnlyList<MyReportDto>> ListMineAsync(Guid userId, ItemType? type, CancellationToken ct)
    {
        var rows = new List<(MyReportDto Dto, Guid? Thumb)>();
        if (type is null or ItemType.Lost)
        {
            var lost = await db.LostItems.AsNoTracking().Where(r => r.UserId == userId && !r.IsDeleted)
                .Select(r => new
                {
                    r.Id, r.Title, Category = r.Category!.Name, Date = r.LostDate, r.StatusId, r.CreatedAt, r.UpdatedAt,
                    Thumb = db.ItemImages.Where(i => i.LostItemId == r.Id && !i.IsRemoved).OrderBy(i => i.UploadedAt).Select(i => (Guid?)i.Id).FirstOrDefault(),
                    Matches = db.Matches.Count(m => m.LostItemId == r.Id && (m.MatchStatus == MatchState.Suggested || m.MatchStatus == MatchState.Confirmed) && m.LostOwnerResponse != MatchResponse.Dismissed),
                    Claims = db.Claims.Count(c => c.LostItemId == r.Id && c.Status == ClaimStatus.Pending)
                }).ToListAsync(ct);
            rows.AddRange(lost.Select(r => (new MyReportDto(ItemType.Lost, r.Id, r.Title, r.Category, r.Date, (ReportStatusCode)r.StatusId,
                r.Thumb is { } t ? ImageUrl(t) : null, r.Matches, r.Claims, r.CreatedAt, r.UpdatedAt), r.Thumb)));
        }

        if (type is null or ItemType.Found)
        {
            var found = await db.FoundItems.AsNoTracking().Where(r => r.UserId == userId && !r.IsDeleted)
                .Select(r => new
                {
                    r.Id, r.Title, Category = r.Category!.Name, Date = r.FoundDate, r.StatusId, r.CreatedAt, r.UpdatedAt,
                    Thumb = db.ItemImages.Where(i => i.FoundItemId == r.Id && !i.IsRemoved).OrderBy(i => i.UploadedAt).Select(i => (Guid?)i.Id).FirstOrDefault(),
                    Matches = db.Matches.Count(m => m.FoundItemId == r.Id && (m.MatchStatus == MatchState.Suggested || m.MatchStatus == MatchState.Confirmed) && m.FoundOwnerResponse != MatchResponse.Dismissed),
                    Claims = db.Claims.Count(c => c.FoundItemId == r.Id && c.Status == ClaimStatus.Pending)
                }).ToListAsync(ct);
            rows.AddRange(found.Select(r => (new MyReportDto(ItemType.Found, r.Id, r.Title, r.Category, r.Date, (ReportStatusCode)r.StatusId,
                r.Thumb is { } t ? ImageUrl(t) : null, r.Matches, r.Claims, r.CreatedAt, r.UpdatedAt), r.Thumb)));
        }

        return rows.Select(r => r.Dto).OrderByDescending(r => r.UpdatedAt).ToList();
    }

    public async Task<IReadOnlyList<StatusHistoryDto>> HistoryAsync(ItemType type, int id, Guid userId, bool isAdmin, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct) ?? throw AppException.NotFound("The report");
        if (report.UserId != userId && !isAdmin) throw AppException.NotFound("The report");
        var owner = report.UserId;
        return await db.ReportStatusHistory.AsNoTracking()
            .Where(h => h.ItemType == type && h.ItemId == id)
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new StatusHistoryDto(h.FromStatus, h.ToStatus, h.Note, h.ChangedAt, h.ChangedByUserId == owner))
            .ToListAsync(ct);
    }

    // ---------- Status management ----------

    public async Task<ReportDetailDto> WithdrawAsync(ItemType type, int id, Guid userId, string? note, CancellationToken ct)
    {
        var report = await RequireOwnedOpenAsync(type, id, userId, ct);
        await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Withdrawn, userId, note ?? "Withdrawn by owner", ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(type, id, userId, false, ct);
    }

    public async Task<ReportDetailDto> ReactivateAsync(ItemType type, int id, Guid userId, CancellationToken ct)
    {
        using var _ = await writeLock.AcquireAsync(userId, ct);
        var report = await lifecycle.FindAsync(type, id, ct: ct);
        if (report is null || report.UserId != userId) throw AppException.NotFound("The report");
        if (report.StatusCode != ReportStatusCode.Withdrawn)
            throw AppException.Conflict("invalid_status", "Only a withdrawn report can be reopened.");
        await EnsureBelowOpenLimitAsync(userId, ct);
        await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Active, userId, "Reopened by owner", ct);
        await jobs.EnqueueMatchAsync(type, id, ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        return await GetAsync(type, id, userId, false, ct);
    }

    /// <summary>FR-15: closes the report and excludes it from search and matching.</summary>
    public async Task<ReportDetailDto> MarkRecoveredAsync(ItemType type, int id, Guid userId, string? note, CancellationToken ct)
    {
        var report = await RequireOwnedOpenAsync(type, id, userId, ct);
        await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Recovered, userId, note ?? (type == ItemType.Lost ? "Item recovered" : "Item returned"), ct);

        var accepted = await (type == ItemType.Lost ? db.Claims.Where(c => c.LostItemId == id) : db.Claims.Where(c => c.FoundItemId == id))
            .Where(c => c.Status == ClaimStatus.Accepted).Select(c => c.ClaimantUserId).Distinct().ToListAsync(ct);
        foreach (var claimant in accepted)
        {
            await notifications.AddAsync(claimant, NotificationType.ReportStatusChanged, "Report marked as returned",
                $"\"{ReportLifecycleService.Truncate(report.Title)}\" has been marked as recovered/returned and is now closed.",
                $"recovered:{type}:{id}", type.ToString(), id.ToString(), ct);
        }

        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
        return await GetAsync(type, id, userId, false, ct);
    }

    public async Task DeleteAsync(ItemType type, int id, Guid userId, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct);
        if (report is null || report.UserId != userId) throw AppException.NotFound("The report");
        await lifecycle.ScrubAndDeleteAsync(report, userId, "deleted_by_owner", ct);
        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
    }

    private async Task<ItemReport> RequireOwnedOpenAsync(ItemType type, int id, Guid userId, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct);
        // Not-found (rather than forbidden) avoids confirming the existence of other users' closed reports.
        if (report is null || report.UserId != userId) throw AppException.NotFound("The report");
        if (!ReportStatuses.IsOpen(report.StatusCode))
            throw AppException.Conflict("report_closed", "This report is closed and can no longer be changed.");
        return report;
    }

    // ---------- Images ----------

    public async Task<ImageDto> AddImageAsync(ItemType type, int id, Guid userId, byte[] content, CancellationToken ct)
    {
        var report = await RequireOwnedOpenAsync(type, id, userId, ct);
        var opts = imageOptions.Value;
        if (content.LongLength > opts.MaxBytes)
            throw AppException.Validation("file", $"Images must be {opts.MaxBytes / (1024 * 1024)} MB or smaller.");
        var count = await ImagesQuery(type, id, includeRemoved: false).CountAsync(ct);
        if (count >= opts.MaxImagesPerReport)
            throw AppException.Validation("file", $"A report can have at most {opts.MaxImagesPerReport} images.");

        var sanitized = ImageSanitizer.TrySanitize(content, out var error) ?? throw AppException.Validation("file", error!);
        var stored = await storage.SaveAsync(sanitized.Content, sanitized.Extension, ct);
        var image = new ItemImage
        {
            Id = Guid.NewGuid(),
            LostItemId = type == ItemType.Lost ? report.Id : null,
            FoundItemId = type == ItemType.Found ? report.Id : null,
            StorageKey = stored.StorageKey,
            ContentType = sanitized.ContentType,
            SizeBytes = stored.SizeBytes,
            UploadedByUserId = userId,
            UploadedAt = clock.GetUtcNow().UtcDateTime
        };
        db.ItemImages.Add(image);
        report.UpdatedAt = image.UploadedAt;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }

        return new ImageDto(image.Id, ImageUrl(image.Id), image.ContentType, image.SizeBytes, image.UploadedAt);
    }

    public async Task RemoveImageAsync(ItemType type, int id, Guid imageId, Guid userId, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct);
        if (report is null || report.UserId != userId) throw AppException.NotFound("The report");
        var image = await ImagesQuery(type, id, includeRemoved: true).FirstOrDefaultAsync(i => i.Id == imageId, ct)
                    ?? throw AppException.NotFound("The image");
        await storage.DeleteAsync(image.StorageKey, ct);
        db.ItemImages.Remove(image);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Returns the image stream only if the viewer may see the parent report (same rules as report detail).</summary>
    public async Task<(Stream Stream, string ContentType)> OpenImageAsync(Guid imageId, Guid viewerId, bool viewerIsAdmin, CancellationToken ct)
    {
        var image = await db.ItemImages.AsNoTracking().FirstOrDefaultAsync(i => i.Id == imageId, ct) ?? throw AppException.NotFound("The image");
        if (image.IsRemoved && !viewerIsAdmin) throw AppException.NotFound("The image");
        var report = await lifecycle.FindAsync(image.ItemType, image.ItemId, ct: ct) ?? throw AppException.NotFound("The image");
        if (report.UserId != viewerId && !viewerIsAdmin && !report.IsPubliclyVisible) throw AppException.NotFound("The image");
        if (report.UserId != viewerId && !viewerIsAdmin && CategoryRules.HidesPhotos(report.Category!) &&
            !await db.Claims.AnyAsync(c => c.ClaimantUserId == viewerId && c.Status == ClaimStatus.Accepted &&
                (image.LostItemId != null ? c.LostItemId == image.LostItemId : c.FoundItemId == image.FoundItemId), ct))
            throw AppException.NotFound("The image");
        var stream = await storage.OpenReadAsync(image.StorageKey, ct) ?? throw AppException.NotFound("The image");
        return (stream, image.ContentType);
    }

    private IQueryable<ItemImage> ImagesQuery(ItemType type, int id, bool includeRemoved)
    {
        var q = type == ItemType.Lost ? db.ItemImages.Where(i => i.LostItemId == id) : db.ItemImages.Where(i => i.FoundItemId == id);
        return includeRemoved ? q : q.Where(i => !i.IsRemoved);
    }

    public static string ImageUrl(Guid id) => $"/api/images/{id}";

    public static CategoryDto ToDto(Category c) => new(c.Id, c.Name, c.Description, c.ParentId, c.Parent?.Name, c.IsActive, c.SortOrder);

    public static LocationDto ToDto(Location l) => new(l.Id, l.Name, l.AreaOrCity, l.Latitude, l.Longitude, l.IsCurated);
}

/// <summary>Maintains the normalised search columns (canonical tokens, space-delimited for word-prefix matching).</summary>
public static class SearchFields
{
    public static void Apply(ItemReport r)
    {
        r.SearchTitle = Build(r.Title);
        r.SearchText = Build(string.Join(' ', new[] { r.Title, r.Description, r.Color, r.Brand, r.Model, r.Material, r.Size, r.IdentifyingMarks }
            .Where(s => !string.IsNullOrWhiteSpace(s))));
        if (r.SearchText.Length > 4000) r.SearchText = r.SearchText[..4000];
    }

    public static string Build(string? text) => " " + string.Join(' ', TextNormalizer.Tokenize(text)) + " ";
}
