using FindBack.Application.Common;
using FindBack.Application.Claims;
using FindBack.Application.Matches;
using FindBack.Application.Reports;
using FindBack.Application.Services;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Admin;

/// <summary>
/// Administration and moderation (FR-17, NFR-10). Every mutating action records actor and timestamp in the audit log.
/// Callers are authorised by the API's Admin policy; methods additionally guard against self-lockout.
/// </summary>
public sealed class AdminService(
    IAppDbContext db,
    UserManager<ApplicationUser> users,
    ReportLifecycleService lifecycle,
    AccountDeletionService deletion,
    NotificationService notifications,
    IImageStorage storage,
    AuditService audit,
    JobQueue jobs,
    TimeProvider clock)
{
    // ---------- Users ----------

    public async Task<PagedResult<AdminUserDto>> UsersAsync(string? query, AccountState? state, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var q = db.Users.AsNoTracking().Where(u => u.AccountState != AccountState.Deleted || state == AccountState.Deleted);
        if (state is not null) q = q.Where(u => u.AccountState == state);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToUpperInvariant();
            q = q.Where(u => u.NormalizedEmail!.Contains(term) || u.FullName.ToUpper().Contains(term));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(u => u.CreatedAt).Skip((p - 1) * s).Take(s)
            .Select(u => new
            {
                User = u,
                Lost = db.LostItems.Count(r => r.UserId == u.Id && !r.IsDeleted),
                Found = db.FoundItems.Count(r => r.UserId == u.Id && !r.IsDeleted)
            }).ToListAsync(ct);

        var items = new List<AdminUserDto>();
        foreach (var r in rows)
        {
            var roles = (await users.GetRolesAsync(r.User)).ToList();
            items.Add(new AdminUserDto(r.User.Id, r.User.FullName, r.User.Email!, r.User.PhoneNumber, r.User.AccountState, r.User.EmailConfirmed,
                roles, r.User.CreatedAt, r.User.DeactivationReason, r.Lost, r.Found));
        }

        return new PagedResult<AdminUserDto>(items, p, s, total);
    }

    public async Task DeactivateUserAsync(Guid adminId, Guid userId, string reason, CancellationToken ct)
    {
        if (adminId == userId) throw AppException.BadRequest("self_action", "You cannot deactivate your own account.");
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || user.AccountState == AccountState.Deleted) throw AppException.NotFound("The user");
        if (user.AccountState != AccountState.Deactivated)
        {
            user.AccountState = AccountState.Deactivated;
            user.DeactivatedAt = clock.GetUtcNow().UtcDateTime;
            user.DeactivationReason = reason.Trim();
            await users.UpdateAsync(user);
            await users.UpdateSecurityStampAsync(user); // invalidates outstanding access tokens
            foreach (var t in await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct))
                t.RevokedAt = clock.GetUtcNow().UtcDateTime;
            audit.Record(adminId, "user.deactivated", "User", userId.ToString());
        }

        await RemoveContentAsync(adminId, userId, "Account deactivated", ct);
    }

    /// <summary>Takes down everything the user has live, without touching the account (it may be active or already deactivated).</summary>
    public async Task RemoveUserContentAsync(Guid adminId, Guid userId, string reason, CancellationToken ct)
    {
        if (adminId == userId) throw AppException.BadRequest("self_action", "You cannot remove your own content this way.");
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.AccountState != AccountState.Deleted, ct)) throw AppException.NotFound("The user");
        await RemoveContentAsync(adminId, userId, reason.Trim(), ct);
    }

    private async Task RemoveContentAsync(Guid adminId, Guid userId, string note, CancellationToken ct)
    {
        var removed = await lifecycle.RemoveAllByUserAsync(userId, adminId, note, ct);
        audit.Record(adminId, "user.content_removed", "User", userId.ToString(), $"reports:{removed}");
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        await notifications.FlushPushAsync(ct);
    }

    public async Task ReactivateUserAsync(Guid adminId, Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || user.AccountState == AccountState.Deleted) throw AppException.NotFound("The user");
        if (user.AccountState != AccountState.Deactivated) return;
        user.AccountState = user.EmailConfirmed ? AccountState.Active : AccountState.PendingVerification;
        user.DeactivatedAt = null;
        user.DeactivationReason = null;
        await users.UpdateAsync(user);
        audit.Record(adminId, "user.reactivated", "User", userId.ToString());
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Deletes an account on the user's request received through another channel (e.g. support).</summary>
    public async Task DeleteUserAsync(Guid adminId, Guid userId, CancellationToken ct)
    {
        if (adminId == userId) throw AppException.BadRequest("self_action", "Use the in-app account deletion to delete your own account.");
        await deletion.DeleteAccountAsync(userId, adminId, "admin_on_request", ct);
    }

    // ---------- Reports & images ----------

    public async Task<PagedResult<AdminReportDto>> ReportsAsync(ItemType? type, ReportStatusCode? status, string? query, bool flaggedOnly, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var term = string.IsNullOrWhiteSpace(query) ? null : " " + TextNormalizer.Normalize(query);
        var all = new List<AdminReportDto>();

        if (type is null or ItemType.Lost)
        {
            var q = db.LostItems.AsNoTracking().Where(r => !r.IsDeleted);
            if (status is not null) q = q.Where(r => r.StatusId == (int)status);
            if (term is not null) q = q.Where(r => r.SearchText.Contains(term));
            all.AddRange(await q.Select(r => new AdminReportDto(ItemType.Lost, r.Id, r.Title, r.Category!.Name, (ReportStatusCode)r.StatusId, r.LostDate,
                r.UserId, r.User!.FullName, db.ReportFlags.Count(f => f.LostItemId == r.Id && f.ReviewStatus == FlagReviewStatus.Pending),
                db.ItemImages.Count(i => i.LostItemId == r.Id && !i.IsRemoved), r.CreatedAt, r.IsDeleted)).ToListAsync(ct));
        }

        if (type is null or ItemType.Found)
        {
            var q = db.FoundItems.AsNoTracking().Where(r => !r.IsDeleted);
            if (status is not null) q = q.Where(r => r.StatusId == (int)status);
            if (term is not null) q = q.Where(r => r.SearchText.Contains(term));
            all.AddRange(await q.Select(r => new AdminReportDto(ItemType.Found, r.Id, r.Title, r.Category!.Name, (ReportStatusCode)r.StatusId, r.FoundDate,
                r.UserId, r.User!.FullName, db.ReportFlags.Count(f => f.FoundItemId == r.Id && f.ReviewStatus == FlagReviewStatus.Pending),
                db.ItemImages.Count(i => i.FoundItemId == r.Id && !i.IsRemoved), r.CreatedAt, r.IsDeleted)).ToListAsync(ct));
        }

        // Admin listing volume is moderate; in-memory ordering across both tables keeps the query simple.
        var filtered = flaggedOnly ? all.Where(r => r.PendingFlags > 0) : all;
        var ordered = filtered.OrderByDescending(r => r.PendingFlags > 0).ThenByDescending(r => r.CreatedAt).ToList();
        return new PagedResult<AdminReportDto>(ordered.Skip((p - 1) * s).Take(s).ToList(), p, s, ordered.Count);
    }

    public async Task RemoveReportAsync(Guid adminId, ItemType type, int id, string reason, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct) ?? throw AppException.NotFound("The report");
        if (report.StatusCode == ReportStatusCode.Removed) return;
        report.ModerationNote = reason.Trim();
        await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Removed, adminId, "Removed by moderator", ct);
        await notifications.AddAsync(report.UserId, NotificationType.ReportModerated, "A report was removed by a moderator",
            $"\"{ReportLifecycleService.Truncate(report.Title)}\" was removed. Reason: {ReportLifecycleService.Truncate(reason.Trim(), 200)}",
            $"removed:{type}:{id}:{clock.GetUtcNow().UtcDateTime.Ticks}", type.ToString(), id.ToString(), ct);
        audit.Record(adminId, "report.removed", type.ToString(), id.ToString());
        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
    }

    public async Task RestoreReportAsync(Guid adminId, ItemType type, int id, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct) ?? throw AppException.NotFound("The report");
        if (report.StatusCode != ReportStatusCode.Removed) throw AppException.Conflict("invalid_status", "Only a removed report can be restored.");
        if (!await db.Users.AnyAsync(u => u.Id == report.UserId && u.AccountState == AccountState.Active, ct))
            throw AppException.Conflict("owner_inactive", "The owner's account is not active. Reactivate it before restoring the report.");
        report.ModerationNote = null;
        report.HiddenPendingReview = false;
        await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Active, adminId, "Restored by moderator", ct);
        await notifications.AddAsync(report.UserId, NotificationType.ReportModerated, "A report was restored",
            $"\"{ReportLifecycleService.Truncate(report.Title)}\" was restored by a moderator and is visible again.",
            $"restored:{type}:{id}:{clock.GetUtcNow().UtcDateTime.Ticks}", type.ToString(), id.ToString(), ct);
        audit.Record(adminId, "report.restored", type.ToString(), id.ToString());
        await jobs.EnqueueMatchAsync(type, id, ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
    }

    /// <summary>Removes an unsafe image: the binary is deleted from storage; a metadata row remains for the audit trail.</summary>
    public async Task RemoveImageAsync(Guid adminId, Guid imageId, string reason, CancellationToken ct)
    {
        var image = await db.ItemImages.FirstOrDefaultAsync(i => i.Id == imageId, ct) ?? throw AppException.NotFound("The image");
        if (image.IsRemoved) return;
        await storage.DeleteAsync(image.StorageKey, ct);
        image.IsRemoved = true;
        image.RemovedAt = clock.GetUtcNow().UtcDateTime;
        image.RemovedByUserId = adminId;
        image.RemovalReason = reason.Trim();
        var report = await lifecycle.FindAsync(image.ItemType, image.ItemId, includeDeleted: true, ct);
        if (report is not null)
        {
            await notifications.AddAsync(report.UserId, NotificationType.ReportModerated, "A photo was removed by a moderator",
                $"A photo on \"{ReportLifecycleService.Truncate(report.Title)}\" was removed because it may have shown personal or unsafe content.",
                $"image-removed:{image.Id}", image.ItemType.ToString(), image.ItemId.ToString(), ct);
        }

        audit.Record(adminId, "image.removed", "ItemImage", image.Id.ToString());
        await db.SaveChangesAsync(ct);
    }

    // ---------- Categories & places ----------

    public async Task<CategoryDto> UpsertCategoryAsync(Guid adminId, int? id, CategoryUpsertRequest req, CancellationToken ct)
    {
        var name = req.Name.Trim();
        if (await db.Categories.AnyAsync(c => c.Name == name && c.Id != (id ?? 0), ct))
            throw AppException.Conflict("duplicate_category", "A category with this name already exists.");

        Category? parent = null;
        if (req.ParentId is { } pid)
        {
            parent = await db.Categories.FirstOrDefaultAsync(c => c.Id == pid, ct) ?? throw AppException.Validation(nameof(req.ParentId), "Parent category not found.");
            if (parent.ParentId is not null) throw AppException.Validation(nameof(req.ParentId), "Categories support one level of grouping; choose a top-level parent.");
            if (pid == id) throw AppException.Validation(nameof(req.ParentId), "A category cannot be its own parent.");
        }

        Category category;
        if (id is null)
        {
            category = new Category();
            db.Categories.Add(category);
        }
        else
        {
            category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound("The category");
            if (req.ParentId is not null && await db.Categories.AnyAsync(c => c.ParentId == id, ct))
                throw AppException.Validation(nameof(req.ParentId), "This category has sub-categories, so it must stay at the top level.");
        }

        category.Name = name;
        category.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        category.ParentId = req.ParentId;
        category.IsActive = req.IsActive;
        category.SortOrder = req.SortOrder;
        await db.SaveChangesAsync(ct);
        audit.Record(adminId, id is null ? "category.created" : "category.updated", "Category", category.Id.ToString());
        await db.SaveChangesAsync(ct);
        category.Parent = parent;
        return ReportService.ToDto(category);
    }

    public async Task<IReadOnlyList<LocationDto>> CuratedPlacesAsync(CancellationToken ct) =>
        await db.Locations.AsNoTracking().Where(l => l.IsCurated).OrderBy(l => l.Name).Select(l => ReportService.ToDto(l)).ToListAsync(ct);

    public async Task<LocationDto> UpsertPlaceAsync(Guid adminId, int? id, LocationUpsertRequest req, CancellationToken ct)
    {
        if (req.Latitude.HasValue != req.Longitude.HasValue)
            throw AppException.Validation(nameof(req.Latitude), "Provide both latitude and longitude, or neither.");
        Location loc;
        if (id is null)
        {
            loc = new Location { CreatedAt = clock.GetUtcNow().UtcDateTime };
            db.Locations.Add(loc);
        }
        else
        {
            loc = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw AppException.NotFound("The place");
        }

        loc.Name = req.Name.Trim();
        loc.NormalizedName = TextNormalizer.Normalize(loc.Name);
        loc.AreaOrCity = string.IsNullOrWhiteSpace(req.AreaOrCity) ? null : req.AreaOrCity.Trim();
        loc.NormalizedArea = TextNormalizer.Normalize(loc.AreaOrCity);
        loc.Latitude = req.Latitude;
        loc.Longitude = req.Longitude;
        loc.IsCurated = true;
        if (await db.Locations.AnyAsync(l => l.IsCurated && l.Id != loc.Id && l.NormalizedName == loc.NormalizedName && l.NormalizedArea == loc.NormalizedArea, ct))
            throw AppException.Conflict("duplicate_place", "A place with this name and area already exists.");
        await db.SaveChangesAsync(ct);
        audit.Record(adminId, id is null ? "place.created" : "place.updated", "Location", loc.Id.ToString());
        await db.SaveChangesAsync(ct);
        return ReportService.ToDto(loc);
    }

    // ---------- Claims ----------

    public async Task<PagedResult<AdminClaimDto>> ClaimsAsync(ClaimStatus? status, bool reportedOnly, bool fraudulentOnly, Guid? claimantId, ItemType? itemType, int? itemId,
        int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var q = db.Claims.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(c => c.Status == status);
        if (reportedOnly) q = q.Where(c => c.ReportedAt != null && c.ModeratedAt == null);
        if (fraudulentOnly) q = q.Where(c => c.IsFraudulent);
        if (claimantId is not null) q = q.Where(c => c.ClaimantUserId == claimantId);
        if (itemId is not null) q = q.Where(c => itemType == ItemType.Lost ? c.LostItemId == itemId : c.FoundItemId == itemId);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Skip((p - 1) * s).Take(s).Select(c => new
        {
            Claim = c,
            Claimant = c.Claimant!,
            Title = c.LostItem != null ? c.LostItem.Title : c.FoundItem!.Title,
            Reporter = c.LostItem != null ? c.LostItem.User! : c.FoundItem!.User!,
            Made = db.Claims.Count(o => o.ClaimantUserId == c.ClaimantUserId),
            Rejected = db.Claims.Count(o => o.ClaimantUserId == c.ClaimantUserId && o.Status == ClaimStatus.Rejected),
            Fraudulent = db.Claims.Count(o => o.ClaimantUserId == c.ClaimantUserId && o.IsFraudulent)
        }).ToListAsync(ct);

        return new PagedResult<AdminClaimDto>(rows.Select(r => new AdminClaimDto(r.Claim.Id, r.Claim.ItemType, r.Claim.ItemId, r.Title, r.Claim.Status, r.Claim.CreatedAt,
            r.Claimant.Id, r.Claimant.FullName, r.Claimant.Email!, r.Claimant.AccountState, r.Claimant.PhoneNumberConfirmed, r.Claimant.CreatedAt,
            r.Made, r.Rejected, r.Fraudulent, r.Reporter.Id, r.Reporter.FullName,
            r.Claim.Message, r.Claim.Answers.Select(a => new ClaimAnswerDto(a.Question, a.Answer, a.Matches)).ToList(), r.Claim.IdentifierCheck, r.Claim.HandedOverAt,
            r.Claim.ReportedAt, r.Claim.ReportedByUserId == r.Claimant.Id, r.Claim.ReportReason, r.Claim.ModeratedAt, r.Claim.ModerationNote, r.Claim.IsFraudulent)).ToList(),
            p, s, total);
    }

    /// <summary>Private messages are open to moderators only on a claim that was reported to them, and each look is recorded.</summary>
    public async Task<IReadOnlyList<AdminClaimMessageDto>> ClaimMessagesAsync(Guid adminId, int claimId, CancellationToken ct)
    {
        var claim = await db.Claims.AsNoTracking().FirstOrDefaultAsync(c => c.Id == claimId, ct) ?? throw AppException.NotFound("The claim");
        if (claim.ReportedAt is null) throw AppException.Forbidden("Messages can be read only after one of the two people has reported the claim.");
        audit.Record(adminId, "claim.messages_read", "Claim", claimId.ToString());
        await db.SaveChangesAsync(ct);
        return await db.ClaimMessages.AsNoTracking().Where(m => m.ClaimId == claimId).OrderBy(m => m.Id)
            .Select(m => new AdminClaimMessageDto(m.SenderUserId == claim.ClaimantUserId, m.Body, m.CreatedAt)).ToListAsync(ct);
    }

    /// <summary>Records whether a claim was fraudulent. A fraudulent claim that is still open ends at once.</summary>
    public async Task ReviewClaimAsync(Guid adminId, int claimId, ClaimReviewRequest req, CancellationToken ct)
    {
        var claim = await db.Claims.FirstOrDefaultAsync(c => c.Id == claimId, ct) ?? throw AppException.NotFound("The claim");
        var now = clock.GetUtcNow().UtcDateTime;
        claim.IsFraudulent = req.Fraudulent;
        claim.ModeratedAt = now;
        claim.ModerationNote = req.Note.Trim();
        audit.Record(adminId, req.Fraudulent ? "claim.marked_fraudulent" : "claim.cleared", "Claim", claimId.ToString());
        if (req.Fraudulent && claim.Status is (ClaimStatus.Pending or ClaimStatus.Accepted))
        {
            claim.Close(ClaimStatus.Rejected, now);
            await notifications.AddAsync(claim.ClaimantUserId, NotificationType.ClaimRejected, "Your claim was ended by a moderator",
                "A moderator reviewed one of your claims and ended it.", $"claim-moderated:{claimId}", "Claim", claimId.ToString(), ct);
            if (await lifecycle.FindAsync(claim.ItemType, claim.ItemId, ct: ct) is { } report)
            {
                await notifications.AddAsync(report.UserId, NotificationType.ReportModerated, "A claim on your report was ended",
                    $"A moderator ended a claim on \"{ReportLifecycleService.Truncate(report.Title)}\" because it looked fraudulent. Do not hand the item to that person.",
                    $"claim-moderated:{claimId}", "Claim", claimId.ToString(), ct);
                await lifecycle.ReopenIfNoAcceptedClaimAsync(report, claimId, adminId, ct);
            }
        }

        await db.SaveChangesAsync(ct);
        jobs.Signal();
        await notifications.FlushPushAsync(ct);
    }

    // ---------- Flags ----------

    public async Task<PagedResult<AdminFlagDto>> FlagsAsync(FlagReviewStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var q = db.ReportFlags.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(f => f.ReviewStatus == status);
        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(f => f.ReviewStatus).ThenByDescending(f => f.CreatedAt).Skip((p - 1) * s).Take(s)
            .Select(f => new AdminFlagDto(f.Id,
                f.LostItemId != null ? ItemType.Lost : ItemType.Found,
                f.LostItemId ?? f.FoundItemId ?? 0,
                f.LostItemId != null ? f.LostItem!.Title : f.FoundItem!.Title,
                f.Reason, f.Details, f.ReviewStatus, f.ReviewOutcome, f.CreatedAt, f.ReviewedAt,
                (ReportStatusCode)(f.LostItemId != null ? f.LostItem!.StatusId : f.FoundItem!.StatusId)))
            .ToListAsync(ct);
        return new PagedResult<AdminFlagDto>(items, p, s, total);
    }

    public async Task ReviewFlagAsync(Guid adminId, int flagId, FlagReviewRequest req, CancellationToken ct)
    {
        if (req.Outcome is not (FlagReviewStatus.Upheld or FlagReviewStatus.Dismissed))
            throw AppException.Validation(nameof(req.Outcome), "Choose Upheld or Dismissed.");
        var flag = await db.ReportFlags.FirstOrDefaultAsync(f => f.Id == flagId, ct) ?? throw AppException.NotFound("The flag");
        if (flag.ReviewStatus != FlagReviewStatus.Pending) throw AppException.Conflict("already_reviewed", "This flag has already been reviewed.");
        flag.ReviewStatus = req.Outcome;
        flag.ReviewOutcome = req.Note.Trim();
        flag.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        flag.ReviewedByUserId = adminId;
        audit.Record(adminId, "flag.reviewed", "ReportFlag", flag.Id.ToString(), req.Outcome.ToString());
        await db.SaveChangesAsync(ct);

        if (req.Outcome == FlagReviewStatus.Upheld && req.RemoveReport)
            await RemoveReportAsync(adminId, flag.ItemType, flag.ItemId, req.Note, ct);
        await ShowIfReviewedAsync(adminId, flag.ItemType, flag.ItemId, ct);
    }

    /// <summary>A report hidden by flags comes back once a moderator has reviewed all of them (unless it was removed).</summary>
    private async Task ShowIfReviewedAsync(Guid adminId, ItemType type, int id, CancellationToken ct)
    {
        if (await lifecycle.FindAsync(type, id, ct: ct) is not { HiddenPendingReview: true } report) return;
        if (await db.ReportFlags.AnyAsync(f => f.ReviewStatus == FlagReviewStatus.Pending &&
                (type == ItemType.Lost ? f.LostItemId == id : f.FoundItemId == id), ct)) return;
        report.HiddenPendingReview = false;
        audit.Record(adminId, "report.unhidden", type.ToString(), id.ToString());
        await jobs.EnqueueMatchAsync(type, id, ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
    }

    // ---------- Activity, audit, jobs ----------

    public async Task<StatsDto> StatsAsync(CancellationToken ct)
    {
        var open = ReportStatuses.Open.Select(s => (int)s).ToArray();
        var since = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-29);
        var sinceDt = since.ToDateTime(TimeOnly.MinValue);
        var lostDaily = await db.LostItems.AsNoTracking().Where(r => r.CreatedAt >= sinceDt).Select(r => r.CreatedAt).ToListAsync(ct);
        var foundDaily = await db.FoundItems.AsNoTracking().Where(r => r.CreatedAt >= sinceDt).Select(r => r.CreatedAt).ToListAsync(ct);
        var daily = Enumerable.Range(0, 30).Select(i => since.AddDays(i)).Select(d => new DailyCountDto(d,
            lostDaily.Count(x => DateOnly.FromDateTime(x) == d), foundDaily.Count(x => DateOnly.FromDateTime(x) == d))).ToList();

        return new StatsDto(
            await db.Users.CountAsync(u => u.AccountState != AccountState.Deleted, ct),
            await db.Users.CountAsync(u => u.AccountState == AccountState.Active, ct),
            await db.Users.CountAsync(u => u.AccountState == AccountState.PendingVerification, ct),
            await db.Users.CountAsync(u => u.AccountState == AccountState.Deactivated, ct),
            await db.LostItems.CountAsync(r => !r.IsDeleted && open.Contains(r.StatusId), ct),
            await db.FoundItems.CountAsync(r => !r.IsDeleted && open.Contains(r.StatusId), ct),
            await db.LostItems.CountAsync(r => r.StatusId == (int)ReportStatusCode.Recovered, ct) +
            await db.FoundItems.CountAsync(r => r.StatusId == (int)ReportStatusCode.Recovered, ct),
            await db.LostItems.CountAsync(r => r.StatusId == (int)ReportStatusCode.Removed, ct) +
            await db.FoundItems.CountAsync(r => r.StatusId == (int)ReportStatusCode.Removed, ct),
            await db.Matches.CountAsync(m => m.MatchStatus == MatchState.Suggested, ct),
            await db.Matches.CountAsync(m => m.MatchStatus == MatchState.Confirmed, ct),
            await db.Claims.CountAsync(c => c.Status == ClaimStatus.Pending, ct),
            await db.Claims.CountAsync(c => c.Status == ClaimStatus.Accepted, ct),
            await db.Claims.CountAsync(c => c.ReportedAt != null && c.ModeratedAt == null, ct),
            await db.ReportFlags.CountAsync(f => f.ReviewStatus == FlagReviewStatus.Pending, ct),
            await db.BackgroundJobs.CountAsync(j => j.Status == JobStatus.Failed, ct),
            await db.BackgroundJobs.CountAsync(j => j.Status == JobStatus.Pending, ct),
            daily);
    }

    public async Task<PagedResult<AuditLogDto>> AuditAsync(string? action, string? entityType, string? entityId, Guid? actorId, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var q = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action));
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId)) q = q.Where(a => a.EntityId == entityId);
        if (actorId is not null) q = q.Where(a => a.ActorUserId == actorId);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id).Skip((p - 1) * s).Take(s)
            .Select(a => new AuditLogDto(a.Id, a.ActorUserId, db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.FullName).FirstOrDefault(),
                a.Action, a.EntityType, a.EntityId, a.Details, a.Timestamp))
            .ToListAsync(ct);
        return new PagedResult<AuditLogDto>(items, p, s, total);
    }

    public async Task<PagedResult<JobDto>> JobsAsync(JobStatus? status, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var q = db.BackgroundJobs.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(j => j.Status == status);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(j => j.Id).Skip((p - 1) * s).Take(s)
            .Select(j => new JobDto(j.Id, j.JobType, j.Payload, j.Status, j.Attempts, j.CreatedAt, j.NextAttemptAt, j.CompletedAt, j.LastError))
            .ToListAsync(ct);
        return new PagedResult<JobDto>(items, p, s, total);
    }

    public async Task RetryJobAsync(Guid adminId, long jobId, CancellationToken ct)
    {
        var job = await db.BackgroundJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct) ?? throw AppException.NotFound("The job");
        if (job.Status != JobStatus.Failed) throw AppException.Conflict("invalid_status", "Only failed jobs can be retried.");
        job.Status = JobStatus.Pending;
        job.Attempts = 0;
        job.NextAttemptAt = clock.GetUtcNow().UtcDateTime;
        job.LastError = null;
        audit.Record(adminId, "job.retried", "BackgroundJob", job.Id.ToString());
        await db.SaveChangesAsync(ct);
        jobs.Signal();
    }

    // ---------- Matching configuration ----------

    public async Task<MatchingSettingsDto> MatchingSettingsAsync(CancellationToken ct)
    {
        var row = await db.MatchingConfigurations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1, ct);
        var s = row is null ? MatchingSettings.ProposalDefaults : MatchingSettingsProvider.FromRow(row);
        return ToDto(s, row?.UpdatedAt);
    }

    public async Task<MatchingSettingsDto> UpdateMatchingSettingsAsync(Guid adminId, MatchingSettingsDto dto, CancellationToken ct)
    {
        var settings = new MatchingSettings
        {
            TextWeight = dto.TextWeight,
            CategoryWeight = dto.CategoryWeight,
            LocationWeight = dto.LocationWeight,
            AttributeWeight = dto.AttributeWeight,
            DateWeight = dto.DateWeight,
            Threshold = dto.Threshold,
            DateWindowDays = dto.DateWindowDays,
            DateToleranceDays = dto.DateToleranceDays,
            LocationRadiusKm = dto.LocationRadiusKm,
            RelatedCategoryScore = dto.RelatedCategoryScore,
            MaxCandidatesPerReport = dto.MaxCandidatesPerReport
        };
        var errors = settings.Validate();
        if (errors.Count > 0)
            throw new AppException(400, "validation_failed", "The matching settings are invalid.", new Dictionary<string, string[]> { ["settings"] = errors.ToArray() });

        var row = await db.MatchingConfigurations.FirstOrDefaultAsync(c => c.Id == 1, ct);
        if (row is null)
        {
            row = new MatchingConfiguration { Id = 1 };
            db.MatchingConfigurations.Add(row);
        }

        MatchingSettingsProvider.ApplyToRow(settings, row);
        row.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        row.UpdatedByUserId = adminId;
        audit.Record(adminId, "matching.settings_updated", "MatchingConfiguration", "1", MatchingService.SettingsVersion(settings));
        await jobs.EnqueueAsync(JobTypes.RecomputeAllMatches, "all", ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        return ToDto(settings, row.UpdatedAt);
    }

    private static MatchingSettingsDto ToDto(MatchingSettings s, DateTime? updatedAt) => new()
    {
        TextWeight = s.TextWeight,
        CategoryWeight = s.CategoryWeight,
        LocationWeight = s.LocationWeight,
        AttributeWeight = s.AttributeWeight,
        DateWeight = s.DateWeight,
        Threshold = s.Threshold,
        DateWindowDays = s.DateWindowDays,
        DateToleranceDays = s.DateToleranceDays,
        LocationRadiusKm = s.LocationRadiusKm,
        RelatedCategoryScore = s.RelatedCategoryScore,
        MaxCandidatesPerReport = s.MaxCandidatesPerReport,
        UpdatedAt = updatedAt,
        Version = MatchingService.SettingsVersion(s)
    };
}
