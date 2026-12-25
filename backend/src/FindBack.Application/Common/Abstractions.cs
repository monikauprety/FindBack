using FindBack.Domain;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Common;

/// <summary>Data-access abstraction implemented by the EF Core DbContext in Infrastructure.</summary>
public interface IAppDbContext
{
    DbSet<ApplicationUser> Users { get; }
    DbSet<Category> Categories { get; }
    DbSet<Location> Locations { get; }
    DbSet<ReportStatus> ReportStatuses { get; }
    DbSet<LostItem> LostItems { get; }
    DbSet<FoundItem> FoundItems { get; }
    DbSet<ItemImage> ItemImages { get; }
    DbSet<Match> Matches { get; }
    DbSet<Claim> Claims { get; }
    DbSet<ClaimMessage> ClaimMessages { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<ReportFlag> ReportFlags { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<ReportStatusHistory> ReportStatusHistory { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<OneTimeCode> OneTimeCodes { get; }
    /// <summary>External sign-in links (Identity); FindBack stores the Firebase user ID here.</summary>
    DbSet<Microsoft.AspNetCore.Identity.IdentityUserLogin<Guid>> UserLogins { get; }
    DbSet<BackgroundJob> BackgroundJobs { get; }
    DbSet<MatchingConfiguration> MatchingConfigurations { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The authenticated caller, resolved from the validated access token.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
    bool IsAdmin { get; }
    bool IsAuthenticated { get; }
}

public sealed record EmailMessage(string To, string Subject, string TextBody, string HtmlBody, string Template);

/// <summary>Delivers an email through the configured provider (development log/file outbox, or SMTP).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

public sealed record StoredImage(string StorageKey, long SizeBytes);

/// <summary>Image binary storage abstraction (local file store in development; object storage in production).</summary>
public interface IImageStorage
{
    Task<StoredImage> SaveAsync(byte[] content, string extension, CancellationToken ct);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct);
    Task DeleteAsync(string storageKey, CancellationToken ct);
}

/// <summary>
/// Push delivery abstraction. The default implementation is a no-op: in-app notifications always work and push
/// is only active when a provider (e.g. Firebase Cloud Messaging) is explicitly configured.
/// </summary>
public interface IPushNotificationSender
{
    bool IsEnabled { get; }
    Task SendAsync(Guid userId, string title, string body, CancellationToken ct);
}

/// <summary>Signals the background worker that new work is available (avoids waiting for the next poll).</summary>
public interface IJobSignal
{
    void Notify();
}
