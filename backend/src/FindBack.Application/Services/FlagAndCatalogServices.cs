using System.ComponentModel.DataAnnotations;
using FindBack.Application.Common;
using FindBack.Application.Reports;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Services;

public sealed record CreateFlagRequest
{
    public ItemType ItemType { get; init; }
    [Range(1, int.MaxValue)] public int ItemId { get; init; }
    public FlagReason Reason { get; init; }
    [Required, StringLength(500, MinimumLength = 5)] public string Details { get; init; } = string.Empty;
}

/// <summary>FR-16: users flag reports as inaccurate, offensive, fraudulent or containing unsafe images.</summary>
public sealed class FlagService(
    IAppDbContext db,
    ReportLifecycleService lifecycle,
    AuditService audit,
    NotificationService notifications,
    JobQueue jobs,
    IOptions<AbuseOptions> abuse,
    TimeProvider clock)
{
    public async Task CreateAsync(Guid userId, CreateFlagRequest req, CancellationToken ct)
    {
        if (!Enum.IsDefined(req.Reason) || !Enum.IsDefined(req.ItemType)) throw AppException.Validation(nameof(req.Reason), "Choose a reason.");
        var report = await lifecycle.FindAsync(req.ItemType, req.ItemId, ct: ct);
        if (report is null || (!report.IsPubliclyVisible && report.UserId != userId)) throw AppException.NotFound("The report");
        if (report.UserId == userId) throw AppException.BadRequest("own_report", "You cannot flag your own report.");

        var q = req.ItemType == ItemType.Lost ? db.ReportFlags.Where(f => f.LostItemId == req.ItemId) : db.ReportFlags.Where(f => f.FoundItemId == req.ItemId);
        if (await q.AnyAsync(f => f.ReportedByUserId == userId && f.ReviewStatus == FlagReviewStatus.Pending, ct))
            throw AppException.Conflict("already_flagged", "You have already flagged this report. An administrator will review it.");

        var flag = new ReportFlag
        {
            ReportedByUserId = userId,
            LostItemId = req.ItemType == ItemType.Lost ? req.ItemId : null,
            FoundItemId = req.ItemType == ItemType.Found ? req.ItemId : null,
            Reason = req.Reason,
            Details = req.Details.Trim(),
            ReviewStatus = FlagReviewStatus.Pending,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        db.ReportFlags.Add(flag);
        await db.SaveChangesAsync(ct);
        audit.Record(userId, "flag.created", "ReportFlag", flag.Id.ToString(), req.Reason.ToString());
        await HideIfFlaggedOftenAsync(report, q, ct);
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        await notifications.FlushPushAsync(ct);
    }

    /// <summary>Hides a report flagged by several people until a moderator decides. Reversible, so claims are left alone.</summary>
    private async Task HideIfFlaggedOftenAsync(ItemReport report, IQueryable<ReportFlag> flags, CancellationToken ct)
    {
        if (report.HiddenPendingReview) return;
        // Someone whose flag on this report was already dismissed does not count again.
        var people = await flags.Where(f => f.ReviewStatus == FlagReviewStatus.Pending &&
                !flags.Any(d => d.ReportedByUserId == f.ReportedByUserId && d.ReviewStatus == FlagReviewStatus.Dismissed))
            .Select(f => f.ReportedByUserId).Distinct().CountAsync(ct);
        if (people < abuse.Value.FlagsToHide) return;

        report.HiddenPendingReview = true;
        audit.Record(null, "report.auto_hidden", report.ItemType.ToString(), report.Id.ToString(), $"flags:{people}");
        await notifications.AddAsync(report.UserId, NotificationType.ReportModerated, "A report is hidden while we review it",
            $"Several people reported a problem with \"{ReportLifecycleService.Truncate(report.Title)}\". It is hidden from others until a moderator has looked at it.",
            $"auto-hidden:{report.ItemType}:{report.Id}:{clock.GetUtcNow().UtcDateTime.Ticks}", report.ItemType.ToString(), report.Id.ToString(), ct);
        await jobs.EnqueueMatchAsync(report.ItemType, report.Id, ct); // the matcher withdraws its suggestions
    }
}

/// <summary>Public reference data: categories and curated place suggestions.</summary>
public sealed class CatalogService(IAppDbContext db)
{
    public async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(bool includeInactive, CancellationToken ct)
    {
        var q = db.Categories.AsNoTracking().Include(c => c.Parent).AsQueryable();
        if (!includeInactive) q = q.Where(c => c.IsActive);
        var list = await q.ToListAsync(ct);
        return list.OrderBy(c => c.Parent?.SortOrder ?? c.SortOrder).ThenBy(c => c.ParentId.HasValue).ThenBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(ReportService.ToDto).ToList();
    }

    /// <summary>Curated place suggestions only; user-entered places are not exposed as a browsable list.</summary>
    public async Task<IReadOnlyList<LocationDto>> PlacesAsync(string? query, CancellationToken ct)
    {
        var q = db.Locations.AsNoTracking().Where(l => l.IsCurated);
        var n = TextNormalizer.Normalize(query);
        if (n.Length > 0) q = q.Where(l => l.NormalizedName.Contains(n) || l.NormalizedArea.Contains(n));
        return await q.OrderBy(l => l.Name).Take(30).Select(l => ReportService.ToDto(l)).ToListAsync(ct);
    }
}
