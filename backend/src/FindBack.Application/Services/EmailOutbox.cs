using System.Text.Json;
using FindBack.Application.Common;
using FindBack.Application.Security;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Services;

/// <summary>
/// Durable outgoing email. Each email is a row in the BackgroundJobs table, saved in the same unit of work as the
/// change that caused it, so a restart or redeploy never loses a verification or reset email.
/// Emails that carry a secret (verification code, reset code, deletion link) store only the user id: the code is
/// issued when the email is actually sent, so no usable secret is ever written to the jobs table.
/// </summary>
public sealed class EmailOutbox(JobQueue jobs)
{
    public const string Verification = "verify-email";
    public const string PasswordReset = "password-reset";
    public const string DeletionLink = "account-deletion";
    public const string AccountDeleted = "account-deleted";

    public Task QueueVerificationAsync(Guid userId, CancellationToken ct) => QueueAsync(new EmailJob(Verification, userId, null, null), ct);

    public Task QueuePasswordResetAsync(Guid userId, CancellationToken ct) => QueueAsync(new EmailJob(PasswordReset, userId, null, null), ct);

    public Task QueueDeletionLinkAsync(Guid userId, CancellationToken ct) => QueueAsync(new EmailJob(DeletionLink, userId, null, null), ct);

    /// <summary>The account no longer holds the address, so it travels in the job and is masked once sent.</summary>
    public Task QueueAccountDeletedAsync(string to, string name, CancellationToken ct) => QueueAsync(new EmailJob(AccountDeleted, null, to, name), ct);

    /// <summary>Wake the worker after the enclosing SaveChanges has committed.</summary>
    public void Signal() => jobs.Signal();

    private Task QueueAsync(EmailJob job, CancellationToken ct) => jobs.EnqueueAsync(JobTypes.SendEmail, EmailJob.Serialize(job), ct);
}

public sealed record EmailJob(string Kind, Guid? UserId, string? To, string? Name)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(EmailJob job) => JsonSerializer.Serialize(job, Options);

    public static EmailJob? TryParse(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<EmailJob>(payload, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What stays in the jobs table after the email has been handled: the kind and a masked address only.</summary>
    public string Redacted() => Serialize(this with { To = To is null ? null : MaskAddress(To), Name = null });

    public static string MaskAddress(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? "***" : email[0] + "***" + email[at..];
    }
}

/// <summary>Turns an email job into a message, issuing the code or link at send time. Returns null when it no longer applies.</summary>
public sealed class EmailJobComposer(
    IAppDbContext db,
    OneTimeCodeService codes,
    EmailTemplates templates,
    IOptions<AppUrlOptions> urls)
{
    public async Task<EmailMessage?> ComposeAsync(string payload, CancellationToken ct)
    {
        var job = EmailJob.TryParse(payload) ?? throw new InvalidOperationException("Unreadable email job.");
        if (job.Kind == EmailOutbox.AccountDeleted)
            return string.IsNullOrEmpty(job.To) ? null : templates.AccountDeleted(job.To, job.Name ?? "there");

        if (job.UserId is not { } userId) throw new InvalidOperationException("Email job without a user.");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.AccountState == AccountState.Deleted || string.IsNullOrEmpty(user.Email)) return null;

        switch (job.Kind)
        {
            case EmailOutbox.Verification:
                if (user.AccountState != AccountState.PendingVerification) return null;
                return templates.Verification(user.Email, user.FullName, await codes.IssueAsync(user.Id, OneTimeCodePurpose.EmailVerification, ct: ct));
            case EmailOutbox.PasswordReset:
                if (user.AccountState == AccountState.Deactivated) return null;
                return templates.PasswordReset(user.Email, user.FullName, await codes.IssueAsync(user.Id, OneTimeCodePurpose.PasswordReset, ct: ct));
            case EmailOutbox.DeletionLink:
                var token = await codes.IssueAsync(user.Id, OneTimeCodePurpose.ExternalAccountDeletion, longToken: true, ct: ct);
                var link = $"{urls.Value.PublicBaseUrl.TrimEnd('/')}/account-deletion/confirm?token={Uri.EscapeDataString(token)}";
                return templates.ExternalDeletionConfirm(user.Email, user.FullName, link);
            default:
                throw new InvalidOperationException($"Unknown email kind '{job.Kind}'.");
        }
    }
}
