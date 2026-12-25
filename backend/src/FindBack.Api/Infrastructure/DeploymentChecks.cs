using System.Net;

namespace FindBack.Api.Infrastructure;

/// <summary>Which proxies may set X-Forwarded-For. The per-IP rate limits depend on this being exact.</summary>
public sealed record ReverseProxySettings(bool Enabled, IReadOnlyList<IPAddress> Addresses, IReadOnlyList<IPNetwork> Networks, IReadOnlyList<string> Problems)
{
    public static ReverseProxySettings Read(IConfiguration config)
    {
        var addresses = new List<IPAddress>();
        var networks = new List<IPNetwork>();
        var problems = new List<string>();
        if (!config.GetValue<bool>("ReverseProxy:Enabled")) return new(false, addresses, networks, problems);

        foreach (var value in config.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
        {
            if (IPAddress.TryParse(value, out var ip)) addresses.Add(ip);
            else problems.Add($"ReverseProxy__KnownProxies contains '{value}', which is not an IP address.");
        }

        foreach (var value in config.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
        {
            if (!IPNetwork.TryParse(value, out var network)) problems.Add($"ReverseProxy__KnownNetworks contains '{value}', which is not a network such as 10.0.0.0/24.");
            else if (network.PrefixLength == 0) problems.Add($"ReverseProxy__KnownNetworks contains '{value}', which trusts every client.");
            else networks.Add(network);
        }

        if (addresses.Count == 0 && networks.Count == 0)
            problems.Add("ReverseProxy__Enabled is true but no proxy is listed, so any client could fake its IP address and bypass the rate limits. " +
                         "Set ReverseProxy__KnownProxies__0 or ReverseProxy__KnownNetworks__0, or ReverseProxy__Enabled=false when clients connect directly.");
        return new(true, addresses, networks, problems);
    }
}

/// <summary>
/// Refuses to start a Staging or Production API whose settings would silently break sign-in or email: no Firebase project, no mail
/// relay, placeholder addresses, missing CORS origins, a web app on a different site from the API (the session
/// cookie would never be sent), or photos stored inside the deployment folder. Every problem is listed at once so
/// the operator can fix them in one pass.
/// </summary>
public static class DeploymentChecks
{
    public static IReadOnlyList<string> Problems(IConfiguration config)
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(config.GetConnectionString("FindBack")))
            problems.Add("ConnectionStrings__FindBack is empty.");

        // Firebase Authentication signs people in; the API needs the project ID to check their tokens.
        if (string.IsNullOrWhiteSpace(config["Firebase:ProjectId"]))
            problems.Add("Firebase__ProjectId is empty, so nobody can sign in.");

        // Email: only the account-deletion link and the "account deleted" notice (Firebase sends the sign-in emails).
        // Email__Provider=File is an explicit choice to run without a relay (see Warnings); anything else needs SMTP.
        if (!EmailDisabled(config))
        {
            if (!string.Equals(config["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
                problems.Add("Email__Provider must be Smtp, or File to run without email for now (deletion emails are then only written to disk).");
            if (string.IsNullOrWhiteSpace(config["Email:SmtpHost"]))
                problems.Add("Email__SmtpHost is empty, so no account-deletion email can be sent. Set the relay, or Email__Provider=File to run without email for now.");
            if (IsPlaceholder(config["Email:FromAddress"]) || !(config["Email:FromAddress"] ?? "").Contains('@'))
                problems.Add("Email__FromAddress must be a real sender address the relay may send for.");
            if (string.Equals(config["Email:SmtpSecurity"], "None", StringComparison.OrdinalIgnoreCase))
                problems.Add("Email__SmtpSecurity=None sends deletion links and personal notices unencrypted; use StartTls or SslOnConnect.");
        }

        // Addresses.
        var api = HttpsUrl(config["App:PublicBaseUrl"], "App__PublicBaseUrl", problems);
        if (IsPlaceholder(config["App:SupportContact"]) || (config["App:SupportContact"] ?? "").Contains("not configured", StringComparison.OrdinalIgnoreCase))
            problems.Add("App__SupportContact must be a real support email or page (shown on the privacy and deletion pages).");

        var web = Origins(config, "Cors:WebOrigins", "Cors__WebOrigins__0", problems);
        Origins(config, "Cors:AdminOrigins", "Cors__AdminOrigins__0", problems);

        // The web app keeps its session in a SameSite=Strict cookie set by the API: both must be on one site.
        if (api is not null)
            foreach (var origin in web)
                if (!SameSite(api.Host, origin.Host))
                    problems.Add($"The web app ({origin.Host}) and the API ({api.Host}) are on different sites, so the sign-in cookie is never sent " +
                                 "and users are signed out on every reload. Use custom domains under one domain, e.g. app.example.com and api.example.com.");

        problems.AddRange(ReverseProxySettings.Read(config).Problems);

        // Photos must live outside the deployment folder, which is replaced (or read-only) on every deploy.
        if (string.Equals(config["Storage:Provider"] ?? "Local", "Local", StringComparison.OrdinalIgnoreCase) &&
            !Path.IsPathRooted(config["Storage:LocalRoot"] ?? ""))
            problems.Add("Storage__LocalRoot must be an absolute path outside the app folder (App Service: /home/data/images).");

        return problems;
    }

    /// <summary>Settings that are allowed but leave a feature off; logged at start-up.</summary>
    public static IReadOnlyList<string> Warnings(IConfiguration config)
    {
        var warnings = new List<string>();
        if (EmailDisabled(config))
            warnings.Add("Email__Provider=File: no email is sent. Account-deletion links requested on the public deletion page are only " +
                         "written to the outbox folder (Email__OutboxDirectory). Set Email__Provider=Smtp and the Email__Smtp* settings before going live.");
        if (string.IsNullOrWhiteSpace(config["Seed:AdminEmail"]))
            warnings.Add("Seed__AdminEmail is empty, so no administrator is created and nobody can use the admin console.");
        return warnings;
    }

    private static bool EmailDisabled(IConfiguration config) =>
        string.Equals(config["Email:Provider"], "File", StringComparison.OrdinalIgnoreCase);

    private static Uri? HttpsUrl(string? value, string name, List<string> problems)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || IsPlaceholder(uri.Host) || uri.IsLoopback)
        {
            problems.Add($"{name} must be the public https address of the API (now '{value}').");
            return null;
        }

        return uri;
    }

    private static List<Uri> Origins(IConfiguration config, string key, string name, List<string> problems)
    {
        var values = config.GetSection(key).Get<string[]>() ?? [];
        if (values.Length == 0) problems.Add($"{name} is not set, so the browser blocks every request from that app.");
        var result = new List<Uri>();
        foreach (var v in values)
        {
            var uri = HttpsUrl(v, name, problems);
            if (uri is not null) result.Add(uri);
        }

        return result;
    }

    private static bool IsPlaceholder(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Contains("example.", StringComparison.OrdinalIgnoreCase) ||
        value.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) || value.Contains('<');

    /// <summary>
    /// Approximate "same site" test: the last two labels must match, and the shared Azure default host names never
    /// count as one site. Real registrable domains need the public suffix list; this catches the common mistakes.
    /// </summary>
    internal static bool SameSite(string a, string b)
    {
        string[] shared = ["azurewebsites.net", "azurestaticapps.net", "azurecontainerapps.io", "cloudapp.azure.com"];
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        if (shared.Any(s => a.EndsWith(s) || b.EndsWith(s))) return a == b;
        static string Tail(string h) => string.Join('.', h.Split('.').TakeLast(2));
        return Tail(a) == Tail(b);
    }
}
