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
            c.Status = ClaimStatus.Cancelled;
            c.RespondedAt = now;
            await notifications.AddAsync(c.ClaimantUserId, NotificationType.ReportStatusChanged,
                "A report you responded to has closed",
                wasAccepted
                    ? $"The report \"{Truncate(report.Title)}\" was closed by the reporter, so your accepted claim ended and contact details are no longer shared."
                    : $"The report \"{Truncate(report.Title)}\" is no longer open, so your pending claim was closed.",
                $"claim-cancelled:{c.Id}", "Claim", c.Id.ToString(), ct);
        }
    }

    /// <summary>
    /// Soft-deletes a report and removes its personal content and images. The row (id, dates, category, status)
    /// remains only so that claims, matches and audit records keep referential integrity.
    /// </summary>
    public async Task ScrubAndDeleteAsync(ItemReport report, Guid? actor, string reason, CancellationToken ct)
    {
        if (ReportStatuses.IsOpen(report.StatusCode))
            await ChangeStatusAsync(report, ReportStatusCode.Withdrawn, actor, reason, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        report.IsDeleted = true;
        report.DeletedAt = now;
        report.Title = "Deleted report";
        report.Description = string.Empty;
        report.Color = report.Brand = report.Model = report.Material = report.Size = report.IdentifyingMarks = null;
        report.UniqueIdentifierHash = report.UniqueIdentifierHint = null;
        report.UniqueIdentifierType = null;
        report.PlaceDetail = null;
        report.SearchTitle = report.SearchText = string.Empty;
        if (report is FoundItem f)
        {
            f.WithheldDetails = null;
            f.VerificationQuestion = null;
            f.HoldingLocation = null;
        }

        await DeleteImagesAsync(report, ct);
        audit.Record(actor, "report.deleted", report.ItemType.ToString(), report.Id.ToString(), reason);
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
