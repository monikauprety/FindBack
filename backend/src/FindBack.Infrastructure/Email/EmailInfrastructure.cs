using System.Text.RegularExpressions;
using FindBack.Application.Common;
using FindBack.Application.Services;
using FindBack.Domain;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace FindBack.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string Section = "Email";
    /// <summary>"File" (development outbox, default) or "Smtp".</summary>
    public string Provider { get; set; } = "File";
    public string FromAddress { get; set; } = "no-reply@findback.invalid";
    public string FromName { get; set; } = "FindBack";
    public string OutboxDirectory { get; set; } = "App_Data/dev-outbox";
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    /// <summary>"StartTls" (default), "SslOnConnect" or "None" (local mail catcher only).</summary>
    public string SmtpSecurity { get; set; } = "StartTls";
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }
    public int SmtpTimeoutSeconds { get; set; } = 30;
}

/// <summary>Development provider: writes each email to an outbox folder and logs only the template and masked recipient.</summary>
public sealed class FileOutboxEmailSender(IOptions<EmailOptions> options, IHostEnvironment env, ILogger<FileOutboxEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var dir = Path.IsPathRooted(options.Value.OutboxDirectory)
            ? options.Value.OutboxDirectory
            : Path.Combine(env.ContentRootPath, options.Value.OutboxDirectory);
        Directory.CreateDirectory(dir);
        var safeTo = Regex.Replace(message.To, "[^a-zA-Z0-9@._-]", "_");
        var file = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{message.Template}-{safeTo}.txt");
        await File.WriteAllTextAsync(file, $"To: {message.To}\nSubject: {message.Subject}\n\n{message.TextBody}\n", ct);
        logger.LogInformation("Development email '{Template}' for {Recipient} written to the outbox folder.", message.Template, EmailMasking.Mask(message.To));
    }
}

public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var o = options.Value;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();

        // A relay that accepts the connection and then stalls must not hold up every other email behind it.
        using var client = new SmtpClient { Timeout = (int)TimeSpan.FromSeconds(Math.Clamp(o.SmtpTimeoutSeconds, 5, 120)).TotalMilliseconds };
        var security = o.SmtpSecurity switch
        {
            "SslOnConnect" => SecureSocketOptions.SslOnConnect,
            "None" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls
        };
        if (string.IsNullOrWhiteSpace(o.SmtpHost)) throw new InvalidOperationException("Email:SmtpHost is not configured.");
        await client.ConnectAsync(o.SmtpHost, o.SmtpPort, security, ct);
        if (!string.IsNullOrEmpty(o.SmtpUser)) await client.AuthenticateAsync(o.SmtpUser, o.SmtpPassword ?? string.Empty, ct);
        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}

public static class EmailMasking
{
    public static string Mask(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? "***" : email[0] + "***" + email[at..];
    }
}
