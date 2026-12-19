using FindBack.Application.Common;
using FindBack.Application.Matches;
using FindBack.Application.Services;
using FindBack.Domain;
using FindBack.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FindBack.Infrastructure.Jobs;

public sealed class JobOptions
{
    public const string Section = "Jobs";
    /// <summary>Run the in-process worker. Exactly ONE API instance should have this enabled; with several, jobs would need row locking or a queue service.</summary>
    public bool EnableWorker { get; set; } = true;
    public int PollSeconds { get; set; } = 5;
    public int MaxAttempts { get; set; } = 5;
    public int BatchSize { get; set; } = 20;
}

/// <summary>Wakes both worker loops (emails and other jobs) as soon as new work is committed.</summary>
public sealed class JobSignal : IJobSignal
{
    private readonly SemaphoreSlim _jobs = new(0, 1);
    private readonly SemaphoreSlim _emails = new(0, 1);

    public void Notify()
    {
        Release(_jobs);
        Release(_emails);
    }

    public Task<bool> WaitAsync(bool emails, TimeSpan timeout, CancellationToken ct) => (emails ? _emails : _jobs).WaitAsync(timeout, ct);

    private static void Release(SemaphoreSlim s)
    {
        try
        {
            if (s.CurrentCount == 0) s.Release();
        }
        catch (SemaphoreFullException)
        {
            // already signalled
        }
    }
}

/// <summary>Claims and executes due jobs. Used by the hosted worker and directly by integration tests.</summary>
public sealed class JobProcessor(IServiceScopeFactory scopes, IOptions<JobOptions> options, TimeProvider clock, ILogger<JobProcessor> logger)
{
    public async Task<int> ProcessDueAsync(CancellationToken ct, string? onlyType = null, string? exceptType = null)
    {
        var processed = 0;
        for (var i = 0; i < options.Value.BatchSize; i++)
        {
            var job = await ClaimNextAsync(onlyType, exceptType, ct);
            if (job is null) break;
            await ExecuteAsync(job.Value, ct);
            processed++;
        }

        return processed;
    }

    /// <summary>Resets jobs left "Running" by a crashed process so they are retried.</summary>
    public async Task RecoverStaleAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FindBackDbContext>();
        var stale = await db.BackgroundJobs.Where(j => j.Status == JobStatus.Running).ToListAsync(ct);
        foreach (var j in stale) j.Status = JobStatus.Pending;
        await db.SaveChangesAsync(ct);
    }

    private async Task<long?> ClaimNextAsync(string? onlyType, string? exceptType, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FindBackDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;
        var due = db.BackgroundJobs.Where(j => j.Status == JobStatus.Pending && j.NextAttemptAt <= now);
        if (onlyType is not null) due = due.Where(j => j.JobType == onlyType);
        if (exceptType is not null) due = due.Where(j => j.JobType != exceptType);
        // Emails first: someone is waiting for a code, while a long re-matching run can wait a few seconds.
        var job = await due
            .OrderBy(j => j.JobType == JobTypes.SendEmail ? 0 : 1).ThenBy(j => j.NextAttemptAt).ThenBy(j => j.Id)
            .FirstOrDefaultAsync(ct);
        if (job is null) return null;
        job.Status = JobStatus.Running;
        job.StartedAt = now;
        job.Attempts++;
        await db.SaveChangesAsync(ct);
        return job.Id;
    }

    private async Task ExecuteAsync(long jobId, CancellationToken ct)
    {
        Exception? failure = null;
        string jobType;
        string payload;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FindBackDbContext>();
            var job = await db.BackgroundJobs.AsNoTracking().FirstAsync(j => j.Id == jobId, ct);
            jobType = job.JobType;
            payload = job.Payload;
            try
            {
                var matching = scope.ServiceProvider.GetRequiredService<MatchingService>();
                switch (job.JobType)
                {
                    case JobTypes.SendEmail:
                        var message = await scope.ServiceProvider.GetRequiredService<EmailJobComposer>().ComposeAsync(job.Payload, ct);
                        if (message is not null) await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(message, ct);
                        break;
                    case JobTypes.MatchReport when JobQueue.TryParseMatchPayload(job.Payload, out var type, out var id):
                        await matching.RunForReportAsync(type, id, ct);
                        break;
                    case JobTypes.RecomputeAllMatches:
                        await matching.RecomputeAllAsync(ct);
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown job type or payload: {job.JobType}");
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failure = ex;
            }
        }

        using var resultScope = scopes.CreateScope();
        var rdb = resultScope.ServiceProvider.GetRequiredService<FindBackDbContext>();
        var entity = await rdb.BackgroundJobs.FirstAsync(j => j.Id == jobId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (failure is null)
        {
            entity.Status = JobStatus.Succeeded;
            entity.CompletedAt = now;
            entity.LastError = null;
            if (jobType == JobTypes.SendEmail) entity.Payload = Redact(payload);
        }
        else
        {
            var error = failure.GetType().Name + ": " + failure.Message;
            entity.LastError = error.Length > 1000 ? error[..1000] : error;
            if (entity.Attempts >= options.Value.MaxAttempts)
            {
                entity.Status = JobStatus.Failed;
                entity.CompletedAt = now;
                if (jobType == JobTypes.SendEmail) entity.Payload = Redact(payload);
                logger.LogError(failure, "Background job {JobId} ({JobType}) failed permanently.", jobId, jobType);
            }
            else
            {
                entity.Status = JobStatus.Pending;
                entity.NextAttemptAt = now.AddSeconds(Math.Pow(2, entity.Attempts) * 10);
                logger.LogWarning(failure, "Background job {JobId} ({JobType}) failed; retry scheduled.", jobId, jobType);
            }
        }

        await rdb.SaveChangesAsync(ct);
    }

    /// <summary>Handled email jobs keep only the kind and a masked address, so the jobs table holds no personal data.</summary>
    private static string Redact(string payload) => EmailJob.TryParse(payload)?.Redacted() ?? "redacted";
}

/// <summary>
/// Hosted worker with two loops: one sends emails, the other runs matching and other jobs, so a long re-matching run
/// never delays a verification code. Each loop claims only its own job types, so no job is picked up twice.
/// </summary>
public sealed class JobWorker(JobProcessor processor, JobSignal signal, IOptions<JobOptions> options, ILogger<JobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.EnableWorker)
        {
            logger.LogInformation("Background job worker disabled on this instance.");
            return;
        }

        await Task.Yield();
        try
        {
            await processor.RecoverStaleAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not recover stale jobs at startup.");
        }

        await Task.WhenAll(
            LoopAsync(emails: true, stoppingToken),
            LoopAsync(emails: false, stoppingToken));
    }

    private async Task LoopAsync(bool emails, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (emails) await processor.ProcessDueAsync(stoppingToken, onlyType: JobTypes.SendEmail);
                else await processor.ProcessDueAsync(stoppingToken, exceptType: JobTypes.SendEmail);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Job processing loop error.");
            }

            try
            {
                await signal.WaitAsync(emails, TimeSpan.FromSeconds(options.Value.PollSeconds), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

/// <summary>Runs the retention rules periodically.</summary>
public sealed class RetentionWorker(IServiceScopeFactory scopes, IOptions<JobOptions> options, ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.EnableWorker) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<RetentionService>().RunAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Retention run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
