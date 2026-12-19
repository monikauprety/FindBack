using FindBack.Application.Common;
using FindBack.Domain;

namespace FindBack.Application.Services;

/// <summary>
/// Records administrative actions and significant state changes with actor and timestamp (NFR-10).
/// Callers must pass only identifiers and short codes in <c>details</c> — never report content, contact data,
/// identifiers or free text supplied by users.
/// </summary>
public sealed class AuditService(IAppDbContext db, TimeProvider clock)
{
    public void Record(Guid? actorUserId, string action, string entityType, string entityId, string? details = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = actorUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details is { Length: > 500 } ? details[..500] : details,
            Timestamp = clock.GetUtcNow().UtcDateTime
        });
    }

    public void RecordStatusChange(ItemType type, int itemId, ReportStatusCode? from, ReportStatusCode to, Guid? actor, string? note)
    {
        db.ReportStatusHistory.Add(new ReportStatusHistory
        {
            ItemType = type,
            ItemId = itemId,
            FromStatus = from,
            ToStatus = to,
            ChangedByUserId = actor,
            Note = note is { Length: > 300 } ? note[..300] : note,
            ChangedAt = clock.GetUtcNow().UtcDateTime
        });
    }
}
