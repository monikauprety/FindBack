using System.Net;
using FindBack.Application.Common;

namespace FindBack.Application.Services;

/// <summary>Plain-text and HTML email templates. All interpolated values are HTML-encoded.</summary>
public sealed class EmailTemplates(Microsoft.Extensions.Options.IOptions<AppUrlOptions> urls)
{
    private readonly AppUrlOptions _app = urls.Value;

    public EmailMessage Verification(string to, string name, string code) => Build(to, "verify-email",
        $"Your {_app.ProductName} verification code",
        $"Hello {name},",
        [$"Your verification code is: {code}", "Enter this code in the app to activate your account. It expires in 30 minutes.",
         "If you did not create an account, you can ignore this email."]);

    public EmailMessage PasswordReset(string to, string name, string code) => Build(to, "password-reset",
        $"Your {_app.ProductName} password reset code",
        $"Hello {name},",
        [$"Your password reset code is: {code}", "Enter this code in the app to choose a new password. It expires in 30 minutes.",
         "If you did not ask to reset your password, you can ignore this email; your password has not been changed."]);

    public EmailMessage ExternalDeletionConfirm(string to, string name, string link) => Build(to, "account-deletion",
        $"Confirm deletion of your {_app.ProductName} account",
        $"Hello {name},",
        ["We received a request to delete your account and associated data.",
         $"To confirm, open this link within 24 hours: {link}",
         "If you did not make this request, ignore this email and your account will not be changed."]);

    public EmailMessage AccountDeleted(string to, string name) => Build(to, "account-deleted",
        $"Your {_app.ProductName} account has been deleted",
        $"Hello {name},",
        ["Your account has been deleted and your personal details have been removed or anonymised as described in the privacy notice.",
         "Some records may persist for a limited period in backups or where retention is required; see the privacy notice for details."]);

    private EmailMessage Build(string to, string template, string subject, string greeting, string[] paragraphs)
    {
        var text = greeting + "\n\n" + string.Join("\n\n", paragraphs) + $"\n\n— {_app.ProductName}";
        var html = "<!doctype html><html><body style=\"font-family:sans-serif;line-height:1.5;color:#1f2937\">" +
                   $"<p>{WebUtility.HtmlEncode(greeting)}</p>" +
                   string.Concat(paragraphs.Select(p => $"<p>{WebUtility.HtmlEncode(p)}</p>")) +
                   $"<p style=\"color:#6b7280\">— {WebUtility.HtmlEncode(_app.ProductName)}</p></body></html>";
        return new EmailMessage(to, subject, text, html, template);
    }
}
