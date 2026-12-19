using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;

namespace FindBack.Application.Services;

public static class JobTypes
{
    public const string MatchReport = "match-report";
    public const string RecomputeAllMatches = "recompute-all-matches";
    /// <summary>One outgoing email (see <see cref="EmailOutbox"/>).</summary>
    public const string SendEmail = "send-email";
}

/// <summary>
/// Durable job queue backed by the BackgroundJobs table. Jobs are added to the same unit of work as the change
/// that caused them, so a saved report always has its matching job; a pending duplicate is never enqueued twice.
/// </summary>
public sealed class JobQueue(IAppDbContext db, IJobSignal signal, TimeProvider clock)
{
    public async Task EnqueueAsync(string jobType, string payload, CancellationToken ct = default)
    {
        var duplicate = db.BackgroundJobs.Local.Any(j => j.JobType == jobType && j.Payload == payload && j.Status == JobStatus.Pending) ||
                        await db.BackgroundJobs.AnyAsync(j => j.JobType == jobType && j.Payload == payload && j.Status == JobStatus.Pending, ct);
        if (duplicate) return;
        var now = clock.GetUtcNow().UtcDateTime;
        db.BackgroundJobs.Add(new BackgroundJob
        {
            JobType = jobType,
            Payload = payload,
            Status = JobStatus.Pending,
            CreatedAt = now,
            NextAttemptAt = now
        });
    }

    public Task EnqueueMatchAsync(ItemType type, int id, CancellationToken ct = default) =>
        EnqueueAsync(JobTypes.MatchReport, MatchPayload(type, id), ct);

    /// <summary>Wake the worker after the enclosing SaveChanges has committed.</summary>
    public void Signal() => signal.Notify();

    public static string MatchPayload(ItemType type, int id) => $"{type}:{id}";

    public static bool TryParseMatchPayload(string payload, out ItemType type, out int id)
    {
        type = default;
        id = 0;
        var parts = payload.Split(':');
        return parts.Length == 2 && Enum.TryParse(parts[0], out type) && int.TryParse(parts[1], out id);
    }
}
