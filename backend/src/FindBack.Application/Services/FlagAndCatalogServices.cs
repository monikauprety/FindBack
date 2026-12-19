using System.ComponentModel.DataAnnotations;
using FindBack.Application.Common;
using FindBack.Application.Reports;
using FindBack.Domain;
using FindBack.Matching;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Services;

public sealed record CreateFlagRequest
{
    public ItemType ItemType { get; init; }
    [Range(1, int.MaxValue)] public int ItemId { get; init; }
    public FlagReason Reason { get; init; }
    [Required, StringLength(500, MinimumLength = 5)] public string Details { get; init; } = string.Empty;
}

/// <summary>FR-16: users flag reports as inaccurate, offensive, fraudulent or containing unsafe images.</summary>
public sealed class FlagService(IAppDbContext db, ReportLifecycleService lifecycle, AuditService audit, TimeProvider clock)
{
    public async Task CreateAsync(Guid userId, CreateFlagRequest req, CancellationToken ct)
    {
        if (!Enum.IsDefined(req.Reason) || !Enum.IsDefined(req.ItemType)) throw AppException.Validation(nameof(req.Reason), "Choose a reason.");
        var report = await lifecycle.FindAsync(req.ItemType, req.ItemId, ct: ct);
        if (report is null || (!ReportStatuses.IsOpen(report.StatusCode) && report.UserId != userId)) throw AppException.NotFound("The report");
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
        await db.SaveChangesAsync(ct);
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
