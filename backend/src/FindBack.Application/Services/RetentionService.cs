using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Services;

/// <summary>
/// Applies the configured retention rules (proposal §7.4): closed reports older than the retention period are
/// anonymised (content and images removed; category/date/status kept as an anonymous statistical record), read
/// notifications and completed jobs are purged. Periods are deployment decisions, not legal advice.
/// </summary>
public sealed class RetentionService(
    IAppDbContext db,
    ReportLifecycleService lifecycle,
    AccountDeletionService deletion,
    IOptions<RetentionOptions> options,
    IOptions<AbuseOptions> abuse,
    TimeProvider clock,
    ILogger<RetentionService> logger)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var o = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var affected = 0;

        if (o.ClosedReportRetentionDays is { } days and > 0)
        {
            var cutoff = now.AddDays(-days);
            var lost = await db.LostItems.Where(r => !r.IsDeleted && r.ClosedAt != null && r.ClosedAt < cutoff).Take(200).ToListAsync(ct);
            var found = await db.FoundItems.Where(r => !r.IsDeleted && r.ClosedAt != null && r.ClosedAt < cutoff).Take(200).ToListAsync(ct);
            foreach (ItemReport r in lost.Cast<ItemReport>().Concat(found))
            {
                await lifecycle.ScrubAndDeleteAsync(r, null, "retention_period_elapsed", ct);
                affected++;
            }
        }

        // Contact details copied at acceptance are not kept once the sharing period after recovery is over.
        var sharingEnded = now.AddDays(-abuse.Value.ContactSharingDaysAfterRecovery);
        foreach (var c in await db.Claims.Where(c => c.SharedOwnerName != null &&
                     ((c.LostItem != null && c.LostItem.ClosedAt < sharingEnded) || (c.FoundItem != null && c.FoundItem.ClosedAt < sharingEnded)))
                     .Take(1000).ToListAsync(ct))
        {
            c.EraseSharedContact();
            affected++;
        }

        // Messages go at the same time, or after the same period once a claim ended; not while moderators still need them.
        var messages = await db.ClaimMessages.Where(m => (m.Claim!.ReportedAt == null || m.Claim.ModeratedAt != null) &&
                ((m.Claim.Status != ClaimStatus.Accepted && m.Claim.RespondedAt < sharingEnded) ||
                 (m.Claim.LostItem != null && (m.Claim.LostItem.IsDeleted || m.Claim.LostItem.ClosedAt < sharingEnded)) ||
                 (m.Claim.FoundItem != null && (m.Claim.FoundItem.IsDeleted || m.Claim.FoundItem.ClosedAt < sharingEnded))))
            .Take(1000).ToListAsync(ct);
        db.ClaimMessages.RemoveRange(messages);
        affected += messages.Count;

        if (o.ReadNotificationRetentionDays is { } nDays and > 0)
        {
            var cutoff = now.AddDays(-nDays);
            var old = await db.Notifications.Where(n => n.IsRead && n.CreatedAt < cutoff).Take(1000).ToListAsync(ct);
            db.Notifications.RemoveRange(old);
            affected += old.Count;
        }

        if (o.UnverifiedAccountDays is { } uDays and > 0)
        {
            // Accounts that never confirmed their email: frees addresses registered by mistake or by someone else.
            var cutoff = now.AddDays(-uDays);
            var stale = await db.Users.Where(u => u.AccountState == AccountState.PendingVerification && u.CreatedAt < cutoff)
                .Select(u => u.Id).Take(200).ToListAsync(ct);
            foreach (var id in stale)
            {
                await deletion.DeleteAccountAsync(id, null, "unverified_expired", ct, notify: false);
                affected++;
            }
        }

        var jobCutoff = now.AddDays(-o.SucceededJobRetentionDays);
        var jobs = await db.BackgroundJobs.Where(j => j.Status == JobStatus.Succeeded && j.CompletedAt < jobCutoff).Take(1000).ToListAsync(ct);
        db.BackgroundJobs.RemoveRange(jobs);

        var codes = await db.OneTimeCodes.Where(c => c.ExpiresAt < now.AddDays(-1)).Take(1000).ToListAsync(ct);
        db.OneTimeCodes.RemoveRange(codes);
        var tokens = await db.RefreshTokens.Where(t => t.ExpiresAt < now.AddDays(-1)).Take(1000).ToListAsync(ct);
        db.RefreshTokens.RemoveRange(tokens);

        await db.SaveChangesAsync(ct);
        if (affected > 0) logger.LogInformation("Retention run anonymised or purged {Count} records.", affected);
        return affected;
    }
}
