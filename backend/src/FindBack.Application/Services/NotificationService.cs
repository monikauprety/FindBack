using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FindBack.Application.Services;

public sealed record NotificationDto(
    long Id, NotificationType Type, string Title, string Message, string? RelatedEntityType, string? RelatedEntityId,
    bool IsRead, DateTime CreatedAt);

/// <summary>
/// In-app notifications (FR-13). Each notification carries a dedupe key so that retried background work cannot
/// produce duplicates. Push delivery is attempted only when a push provider is configured.
/// </summary>
public sealed class NotificationService(
    IAppDbContext db,
    IPushNotificationSender push,
    TimeProvider clock,
    ILogger<NotificationService> logger)
{
    private readonly List<(Guid UserId, string Title, string Message)> _pendingPush = [];

    /// <summary>
    /// Adds a notification to the unit of work unless one with the same (user, dedupeKey) already exists.
    /// The caller saves changes. Returns false when it was a duplicate.
    /// </summary>
    public async Task<bool> AddAsync(Guid userId, NotificationType type, string title, string message, string dedupeKey,
        string? relatedType = null, string? relatedId = null, CancellationToken ct = default)
    {
        var tracked = db.Notifications.Local.Any(n => n.UserId == userId && n.DedupeKey == dedupeKey);
        if (tracked || await db.Notifications.AnyAsync(n => n.UserId == userId && n.DedupeKey == dedupeKey, ct))
            return false;

        db.Notifications.Add(new Notification
        {
            UserId = userId,
            Type = type,
            Title = title,
            Message = message,
            DedupeKey = dedupeKey,
            RelatedEntityType = relatedType,
            RelatedEntityId = relatedId,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        });
        if (push.IsEnabled) _pendingPush.Add((userId, title, message));
        return true;
    }

    /// <summary>Best-effort push for notifications added in this scope; failures never affect in-app delivery.</summary>
    public async Task FlushPushAsync(CancellationToken ct = default)
    {
        foreach (var (userId, title, message) in _pendingPush.ToList())
        {
            try
            {
                await push.SendAsync(userId, title, message, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Push delivery failed for a notification; in-app notification is unaffected.");
            }
        }

        _pendingPush.Clear();
    }

    public async Task<PagedResult<NotificationDto>> ListAsync(Guid userId, bool unreadOnly, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, s) = Paging.Normalize(page, pageSize);
        var q = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (unreadOnly) q = q.Where(n => !n.IsRead);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((p - 1) * s).Take(s)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Message, n.RelatedEntityType, n.RelatedEntityId, n.IsRead, n.CreatedAt))
            .ToListAsync(ct);
        return new PagedResult<NotificationDto>(items, p, s, total);
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken ct) =>
        db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead, ct);

    public async Task MarkReadAsync(Guid userId, long id, CancellationToken ct)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct)
                ?? throw AppException.NotFound("The notification");
        n.IsRead = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken ct)
    {
        var unread = await db.Notifications.Where(n => n.UserId == userId && !n.IsRead).ToListAsync(ct);
        foreach (var n in unread) n.IsRead = true;
        await db.SaveChangesAsync(ct);
        return unread.Count;
    }
}
