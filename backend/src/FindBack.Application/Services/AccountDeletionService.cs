using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Services;

/// <summary>
/// Deletes an account (in-app, via the external web deletion page, or by an administrator on request).
/// Personal data is removed or anonymised immediately in the live database; reports are scrubbed and their images
/// deleted. Pseudonymous audit entries remain. Backups follow the backup retention schedule (owner decision), so
/// deletion from backups is NOT immediate — this is disclosed in the privacy notice template.
/// </summary>
public sealed class AccountDeletionService(
    IAppDbContext db,
    ReportLifecycleService lifecycle,
    AuditService audit,
    EmailOutbox email,
    TimeProvider clock)
{
    public async Task DeleteAccountAsync(Guid userId, Guid? actor, string channel, CancellationToken ct, bool notify = true)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw AppException.NotFound("The account");
        if (user.AccountState == AccountState.Deleted) return;
        var now = clock.GetUtcNow().UtcDateTime;
        var originalEmail = user.Email;
        var originalName = user.FullName;

        foreach (var r in await db.LostItems.Where(r => r.UserId == userId && !r.IsDeleted).ToListAsync(ct))
            await lifecycle.ScrubAndDeleteAsync(r, actor, "account_deleted", ct);
        foreach (var r in await db.FoundItems.Where(r => r.UserId == userId && !r.IsDeleted).ToListAsync(ct))
            await lifecycle.ScrubAndDeleteAsync(r, actor, "account_deleted", ct);

        await lifecycle.EndClaimsByAsync(userId, ClaimStatus.Withdrawn, actor, ct);
        foreach (var c in await db.Claims.Where(c => c.ClaimantUserId == userId).ToListAsync(ct))
        {
            c.Message = "[removed]";
            c.Answers.Clear();
            c.IdentifierCheck = IdentifierCheck.NotAsked;
            c.RespondedAt ??= now;
        }

        db.ClaimMessages.RemoveRange(await db.ClaimMessages.Where(m => m.SenderUserId == userId &&
            (m.Claim!.ReportedAt == null || m.Claim.ModeratedAt != null)).ToListAsync(ct));
        db.Notifications.RemoveRange(await db.Notifications.Where(n => n.UserId == userId).ToListAsync(ct));
        db.RefreshTokens.RemoveRange(await db.RefreshTokens.Where(t => t.UserId == userId).ToListAsync(ct));
        db.OneTimeCodes.RemoveRange(await db.OneTimeCodes.Where(t => t.UserId == userId).ToListAsync(ct));
        // Unlink the Firebase identity, so signing in with it again starts a new account instead of reaching this one.
        db.UserLogins.RemoveRange(await db.UserLogins.Where(l => l.UserId == userId).ToListAsync(ct));
        foreach (var f in await db.ReportFlags.Where(f => f.ReportedByUserId == userId).ToListAsync(ct))
            f.Details = "[removed]";

        var placeholder = $"deleted-{user.Id:N}@deleted.invalid";
        user.FullName = "Deleted user";
        user.Email = user.UserName = placeholder;
        user.NormalizedEmail = user.NormalizedUserName = placeholder.ToUpperInvariant();
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.PasswordHash = null;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        user.EmailConfirmed = false;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.AccountState = AccountState.Deleted;
        user.DeletedAt = now;

        audit.Record(actor, "account.deleted", "User", user.Id.ToString(), channel);
        if (notify && !string.IsNullOrEmpty(originalEmail)) await email.QueueAccountDeletedAsync(originalEmail, originalName, ct);
        await db.SaveChangesAsync(ct);
        email.Signal();
    }
}
