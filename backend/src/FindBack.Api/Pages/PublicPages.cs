using System.Net;
using FindBack.Application.Common;
using FindBack.Application.Security;
using FindBack.Application.Services;
using FindBack.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FindBack.Api.Pages;

/// <summary>
/// Server-rendered public pages:
///  • /account-deletion — external account &amp; data deletion request page for the Google Play listing
///    (works without the app; confirmation by an emailed single-use link).
///  • /privacy — privacy notice TEMPLATE. It contains owner placeholders and is not legal advice.
/// </summary>
public static class PublicPages
{
    public static void MapPublicPages(this WebApplication app)
    {
        app.MapGet("/account-deletion", (IOptions<AppUrlOptions> o, SecretHasher hasher, TimeProvider clock) =>
                Html(o.Value, "Delete your account", RequestForm(o.Value, FormToken(hasher, clock))))
            .AllowAnonymous();

        app.MapPost("/account-deletion", async (HttpRequest request, UserManager<ApplicationUser> users, IAppDbContext db,
                EmailOutbox email, IOptions<AppUrlOptions> o, SecretHasher hasher, TimeProvider clock, IOptions<FindBack.Api.Infrastructure.BotProtectionOptions> bot, CancellationToken ct) =>
            {
                var form = await request.ReadFormAsync(ct);
                var address = form["email"].ToString().Trim();
                // Bot checks for this script-free page: a hidden honeypot field and a signed render timestamp
                // (submissions faster than BotProtection:MinFormSeconds or older than 2 h are ignored). The response is identical either way.
                var humanLike = string.IsNullOrEmpty(form["website"].ToString()) && FormTokenValid(hasher, clock, form["ft"].ToString(), bot.Value.MinFormSeconds);
                if (humanLike && address.Length is > 3 and < 257 && address.Contains('@'))
                {
                    var user = await users.FindByEmailAsync(address);
                    if (user is not null && user.AccountState != AccountState.Deleted)
                    {
                        await email.QueueDeletionLinkAsync(user.Id, ct);
                        await db.SaveChangesAsync(ct);
                        email.Signal();
                    }
                }

                // Same response whether or not an account exists (no account enumeration).
                return Html(o.Value, "Check your email",
                    "<p>If an account exists for that address, we have sent an email with a link to confirm deletion. The link expires in 24 hours.</p>" +
                    "<p>If you no longer have access to that mailbox, contact support (below) from another channel.</p>");
            })
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting("auth");

        app.MapGet("/account-deletion/confirm", (string? token, IOptions<AppUrlOptions> o) =>
                Html(o.Value, "Confirm account deletion",
                    "<p>Pressing the button below permanently deletes your account. Your reports, photos, notifications and contact details are removed or anonymised. " +
                    "This cannot be undone.</p>" +
                    "<form method=\"post\" action=\"/account-deletion/confirm\">" +
                    $"<input type=\"hidden\" name=\"token\" value=\"{WebUtility.HtmlEncode(token ?? string.Empty)}\">" +
                    "<button type=\"submit\" class=\"danger\">Delete my account permanently</button></form>"))
            .AllowAnonymous();

        app.MapPost("/account-deletion/confirm", async (HttpRequest request, OneTimeCodeService codes, AccountDeletionService deletion,
                IOptions<AppUrlOptions> o, CancellationToken ct) =>
            {
                var form = await request.ReadFormAsync(ct);
                var userId = await codes.ConsumeLongTokenAsync(OneTimeCodePurpose.ExternalAccountDeletion, form["token"].ToString(), ct);
                if (userId is null)
                    return Html(o.Value, "Link not valid",
                        "<p>This deletion link is invalid, has expired or has already been used. You can <a href=\"/account-deletion\">request a new link</a>.</p>");
                await deletion.DeleteAccountAsync(userId.Value, userId.Value, "external_web", ct);
                return Html(o.Value, "Account deleted",
                    "<p>Your account has been deleted. Personal data has been removed or anonymised in the live system. " +
                    "Copies in backups expire according to the backup retention schedule described in the privacy notice.</p>");
            })
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting("auth");

        app.MapGet("/privacy", (IOptions<AppUrlOptions> o) => Html(o.Value, "Privacy notice (template)", PrivacyTemplate(o.Value)))
            .AllowAnonymous();
    }

    private static string FormToken(SecretHasher hasher, TimeProvider clock)
    {
        var ts = clock.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ts + "." + hasher.Hash("deletion-form", ts);
    }

    internal static bool FormTokenValid(SecretHasher hasher, TimeProvider clock, string token, int minSeconds)
    {
        var parts = token.Split('.');
        if (parts.Length != 2 || !long.TryParse(parts[0], out var ts)) return false;
        if (!SecretHasher.FixedTimeEquals(hasher.Hash("deletion-form", parts[0]), parts[1])) return false;
        var age = clock.GetUtcNow().ToUnixTimeSeconds() - ts;
        return age >= minSeconds && age <= 7200;
    }

    private static string RequestForm(AppUrlOptions o, string formToken) =>
        $"<p>Use this page to request deletion of your <strong>{WebUtility.HtmlEncode(o.ProductName)}</strong> account and associated data without using the app. " +
        "You can also delete your account inside the app under <em>Profile → Delete account</em>.</p>" +
        "<h2>What is deleted</h2><ul>" +
        "<li>Your name, email address, phone number and sign-in link.</li>" +
        "<li>Your lost and found reports, their photos and any withheld verification details.</li>" +
        "<li>Your notifications, sessions and pending claims.</li></ul>" +
        "<h2>What may be kept</h2><ul>" +
        "<li>Pseudonymous audit entries (an internal identifier, an action and a time — no contact details) for security and abuse prevention.</li>" +
        "<li>Copies in encrypted backups until they expire under the backup retention schedule.</li></ul>" +
        "<form method=\"post\" action=\"/account-deletion\">" +
        $"<input type=\"hidden\" name=\"ft\" value=\"{WebUtility.HtmlEncode(formToken)}\">" +
        "<div class=\"hp\" aria-hidden=\"true\"><label for=\"website\">Leave this field empty</label><input id=\"website\" name=\"website\" type=\"text\" tabindex=\"-1\" autocomplete=\"off\"></div>" +
        "<label for=\"email\">Email address of your account</label>" +
        "<input id=\"email\" name=\"email\" type=\"email\" required maxlength=\"256\" autocomplete=\"email\">" +
        "<button type=\"submit\">Send confirmation link</button></form>";

    private static string PrivacyTemplate(AppUrlOptions o) =>
        "<p class=\"warn\"><strong>Template — not legal advice.</strong> Fields marked [OWNER] must be completed and the text reviewed by the operator " +
        "(and legal counsel where appropriate) for the operating jurisdiction before publication.</p>" +
        "<h2>Who we are</h2><p>[OWNER: legal name of the operating organisation, address, contact email for privacy questions].</p>" +
        $"<h2>What {WebUtility.HtmlEncode(o.ProductName)} does</h2><p>The service lets registered users report lost and found items, search reports, receive suggested possible matches " +
        "and contact each other after a claim is accepted. It does not verify ownership and does not handle items.</p>" +
        "<h2>Data we collect</h2><ul><li>Account: name, email address, phone number. Passwords and sign-in are handled by Firebase Authentication (Google); the service never receives or stores your password.</li>" +
        "<li>Reports: item descriptions, category, dates, the place you type or choose, optional photos, optional unique identifier (stored only as a keyed hash).</li>" +
        "<li>Activity: claims and the answers in them, messages about an accepted claim, match responses, notifications, flags. A serial or document number given with a claim is compared and not stored.</li><li>Technical: IP address in server logs and for rate limiting [OWNER: log retention period].</li></ul>" +
        "<p>The app does not collect device location automatically. Photos are uploaded only when you choose them; embedded photo metadata (such as GPS tags) is removed on upload.</p>" +
        "<h2>How contact details are shared</h2><p>Contact details are never shown on listings. After the reporter accepts a claim, the two people can write to each other in the service, and each sees only the contact details that the other chose to share. A phone number is shared only if it was verified. Moderators can read these messages only if one of the two people reports the claim. Sharing stops when the claim ends or the report is deleted, and a limited time after the item is marked as returned.</p>" +
        "<h2>Retention</h2><p>Closed reports are anonymised [OWNER: number] days after closure. Read notifications are removed after [OWNER: number] days. " +
        "Backups are kept for [OWNER: period]. Deleted data may persist in backups until they expire.</p>" +
        "<h2>Your choices</h2><p>You can edit or delete reports at any time and delete your account in the app or at <a href=\"/account-deletion\">/account-deletion</a>. " +
        "[OWNER: describe rights available in the operating jurisdiction and how to exercise them.]</p>" +
        "<h2>Security</h2><p>Traffic is encrypted with HTTPS. Access is checked on the server for every request.</p>" +
        "<h2>Changes</h2><p>[OWNER: how users are informed of changes; effective date].</p>";

    private static IResult Html(AppUrlOptions o, string title, string body)
    {
        var page = "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
                   $"<title>{WebUtility.HtmlEncode(title)} – {WebUtility.HtmlEncode(o.ProductName)}</title><style>" +
                   "body{font-family:'IBM Plex Sans',system-ui,sans-serif;max-width:640px;margin:0 auto;padding:24px 16px;line-height:1.55;color:#1d2330;background:#f3eee3}" +
                   "header{border-bottom:2px solid #1d2330;padding-bottom:10px;margin-bottom:18px}header b{font-size:1.3rem}header small{display:block;font-family:ui-monospace,monospace;font-size:.72rem;letter-spacing:.14em;text-transform:uppercase;color:#5d6370}" +
                   "h1{font-size:1.6rem;line-height:1.2}h2{font-size:1.05rem;margin-top:1.5rem}label{display:block;font-weight:600;margin:1rem 0 .25rem}" +
                   "input{width:100%;padding:.7rem;border:1px solid #b9ad93;border-radius:6px;font-size:1rem;box-sizing:border-box;background:#fffdf7;color:#1d2330}" +
                   "button{margin-top:1rem;padding:.75rem 1.2rem;border:1.5px solid #1d2330;border-radius:6px;background:#1d2330;color:#f3eee3;font-size:1rem;font-weight:600;cursor:pointer}" +
                   ".hp{position:absolute;left:-10000px;width:1px;height:1px;overflow:hidden}button.danger{background:#a8361a;border-color:#a8361a;color:#fff}" +
                   ".warn{background:#f8ecd2;border-left:4px solid #e2a83d;padding:12px}a{color:#1d2330}footer{margin-top:2rem;border-top:1px solid #b9ad93;padding-top:10px;color:#5d6370;font-size:.9rem}" +
                   ":focus-visible{outline:3px solid #e2a83d;outline-offset:2px}" +
                   "@media (prefers-color-scheme:dark){body{background:#14161b;color:#ece5d6}header{border-color:#ece5d6}input{background:#1f232b;color:#ece5d6;border-color:#4a5060}button{background:#ece5d6;color:#14161b;border-color:#ece5d6}.warn{background:#33291a}a{color:#ece5d6}}" +
                   "</style></head><body>" +
                   $"<header><b>{WebUtility.HtmlEncode(o.ProductName)}</b><small>Lost &amp; found register</small></header>" +
                   $"<h1>{WebUtility.HtmlEncode(title)}</h1>{body}" +
                   $"<footer>{WebUtility.HtmlEncode(o.ProductName)} · Support: {WebUtility.HtmlEncode(o.SupportContact)}</footer></body></html>";
        return Results.Content(page, "text/html; charset=utf-8");
    }
}
