using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FindBack.Application.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FindBack.Api.Infrastructure;

public sealed class BotProtectionOptions
{
    public const string Section = "BotProtection";

    /// <summary>Require a solved proof-of-work challenge on unauthenticated forms (sign-up, sign-in, codes, reset).</summary>
    public bool ProofOfWorkEnabled { get; set; } = true;

    /// <summary>
    /// Upper bound of the secret number; a client needs on average MaxNumber/2 SHA-256 operations
    /// (measured mean ~143 ms in V8 at the default; Hermes on phones is slower, so measure on devices). Raise under attack.
    /// </summary>
    public int MaxNumber { get; set; } = 50_000;

    public int ChallengeTtlSeconds { get; set; } = 300;

    /// <summary>Minimum seconds between rendering and submitting the script-free account-deletion form.</summary>
    public int MinFormSeconds { get; set; } = 3;

    /// <summary>Requests whose User-Agent contains any of these tokens (case-insensitive) receive 403.</summary>
    public string[] BlockedUserAgents { get; set; } =
    [
        // AI training / answer-engine crawlers (published user-agent tokens).
        "GPTBot", "ChatGPT-User", "OAI-SearchBot", "ClaudeBot", "Claude-Web", "Claude-User", "Claude-SearchBot", "anthropic-ai",
        "CCBot", "Google-Extended", "GoogleOther", "PerplexityBot", "Perplexity-User", "Bytespider", "Amazonbot", "Applebot-Extended",
        "meta-externalagent", "meta-externalfetcher", "FacebookBot", "Diffbot", "cohere-ai", "cohere-training-data-crawler",
        "ImagesiftBot", "Omgilibot", "Omgili", "YouBot", "Timpibot", "AI2Bot", "Ai2Bot-Dolma", "PetalBot", "Scrapy",
        "DuckAssistBot", "MistralAI-User", "Kangaroo Bot", "Webzio-Extended", "VelenPublicWebCrawler", "img2dataset",
        "FirecrawlAgent", "TurnitinBot", "ISSCyberRiskCrawler", "Sidetrade indexer bot", "iaskspider", "PanguBot", "Brightbot",
        // Generic scraping toolkits.
        "python-requests", "python-urllib", "aiohttp", "Go-http-client", "HeadlessChrome", "PhantomJS", "Puppeteer", "Playwright"
    ];

    /// <summary>Exact path prefixes exempt from user-agent blocking (monitoring probes).</summary>
    public string[] UserAgentBlockExemptPaths { get; set; } = ["/health"];
}

public sealed record PowChallenge(string Algorithm, string Challenge, int MaxNumber, string Salt, string Signature);

/// <summary>
/// Self-hosted proof-of-work bot check (ALTCHA-style). The server picks a secret number n ≤ MaxNumber and publishes
/// SHA-256(salt + n) with an HMAC signature; the client brute-forces n. Verification is stateless apart from a
/// replay cache, needs no third-party CAPTCHA, sets no cookies and collects no personal data.
/// </summary>
public sealed class ProofOfWorkService(SecretHasher hasher, IMemoryCache cache, IOptions<BotProtectionOptions> options, TimeProvider clock)
{
    public const string HeaderName = "X-FindBack-Proof";
    public const string HoneypotHeader = "X-FindBack-Hp";

    public PowChallenge Create()
    {
        var o = options.Value;
        var expires = clock.GetUtcNow().ToUnixTimeSeconds() + o.ChallengeTtlSeconds;
        var salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant() + "?expires=" + expires.ToString(CultureInfo.InvariantCulture);
        var number = RandomNumberGenerator.GetInt32(0, o.MaxNumber + 1);
        var challenge = Sha256Hex(salt + number.ToString(CultureInfo.InvariantCulture));
        return new PowChallenge("SHA-256", challenge, o.MaxNumber, salt, hasher.Hash("pow-challenge", challenge));
    }

    public bool Verify(string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || header.Length > 2048) return false;
        Solution? s;
        try
        {
            s = JsonSerializer.Deserialize<Solution>(Encoding.UTF8.GetString(Convert.FromBase64String(header)), JsonOptions);
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return false;
        }

        if (s is null || s.Challenge is null || s.Salt is null || s.Signature is null || s.Algorithm != "SHA-256") return false;
        if (!SecretHasher.FixedTimeEquals(hasher.Hash("pow-challenge", s.Challenge), s.Signature)) return false;

        var marker = s.Salt.LastIndexOf("?expires=", StringComparison.Ordinal);
        if (marker < 0 || !long.TryParse(s.Salt[(marker + 9)..], NumberStyles.None, CultureInfo.InvariantCulture, out var expires)) return false;
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        if (expires < now || s.Number < 0 || s.Number > options.Value.MaxNumber) return false;
        if (!string.Equals(Sha256Hex(s.Salt + s.Number.ToString(CultureInfo.InvariantCulture)), s.Challenge, StringComparison.Ordinal)) return false;

        // Single use: a solved challenge cannot be replayed.
        var key = "pow:" + s.Challenge;
        if (cache.TryGetValue(key, out _)) return false;
        cache.Set(key, true, DateTimeOffset.FromUnixTimeSeconds(expires + 5));
        return true;
    }

    public static string Sha256Hex(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record Solution(string? Algorithm, string? Challenge, int Number, string? Salt, string? Signature);
}

/// <summary>Requires a valid, unused proof-of-work solution and an empty honeypot on the decorated endpoint.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireProofOfWorkAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var options = http.RequestServices.GetRequiredService<IOptions<BotProtectionOptions>>().Value;
        var honeypot = http.Request.Headers[ProofOfWorkService.HoneypotHeader].ToString();
        var pow = http.RequestServices.GetRequiredService<ProofOfWorkService>();
        var ok = string.IsNullOrEmpty(honeypot) &&
                 (!options.ProofOfWorkEnabled || pow.Verify(http.Request.Headers[ProofOfWorkService.HeaderName].ToString()));
        if (!ok)
        {
            var problem = new ProblemDetails { Status = 400, Title = "The security check did not complete. Please try again." };
            problem.Extensions["code"] = "bot_check_failed";
            context.Result = new ObjectResult(problem) { StatusCode = 400, ContentTypes = { "application/problem+json" } };
            return;
        }

        await next();
    }
}

/// <summary>Refuses requests from known AI crawlers and scraping toolkits (identified by User-Agent).</summary>
public sealed class CrawlerBlockingMiddleware(RequestDelegate next, IOptions<BotProtectionOptions> options, ILogger<CrawlerBlockingMiddleware> logger)
{
    public Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var o = options.Value;
        if (!o.UserAgentBlockExemptPaths.Any(p => path.StartsWithSegments(p)) && path != "/robots.txt")
        {
            var ua = context.Request.Headers.UserAgent.ToString();
            var token = o.BlockedUserAgents.FirstOrDefault(t => ua.Contains(t, StringComparison.OrdinalIgnoreCase));
            if (token is not null)
            {
                logger.LogInformation("Blocked automated client '{Token}' on {Path}", token, path.Value);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "text/plain; charset=utf-8";
                return context.Response.WriteAsync("Automated access to FindBack is not permitted.");
            }
        }

        return next(context);
    }
}

/// <summary>robots.txt, TDMRep and ai.txt opt-outs for the API host.</summary>
public static class CrawlerPolicyEndpoints
{
    public static void MapCrawlerPolicy(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<BotProtectionOptions>>().Value;
        app.MapGet("/robots.txt", () => Results.Text(RobotsTxt(options, allowRoot: false), "text/plain; charset=utf-8")).AllowAnonymous();
        app.MapGet("/ai.txt", () => Results.Text("# FindBack does not permit AI training or text-and-data mining.\nUser-Agent: *\nDisallow: /\n", "text/plain; charset=utf-8")).AllowAnonymous();
        app.MapGet("/.well-known/tdmrep.json", () => Results.Json(new[] { new Dictionary<string, object> { ["location"] = "/", ["tdm-reservation"] = 1 } })).AllowAnonymous();
    }

    /// <summary>Explicitly names AI crawlers (some honour only named groups), then closes everything for other agents.</summary>
    public static string RobotsTxt(BotProtectionOptions o, bool allowRoot)
    {
        var sb = new StringBuilder("# FindBack: AI training, AI answer engines and dataset crawlers are not permitted.\n");
        foreach (var bot in o.BlockedUserAgents.Where(b => !b.Contains(' ') && !b.Contains("python") && !b.Contains("http") && !b.Contains("Headless")))
            sb.Append("User-agent: ").Append(bot).Append("\nDisallow: /\n\n");
        sb.Append("User-agent: *\n").Append(allowRoot ? "Allow: /$\nDisallow: /\n" : "Disallow: /\n");
        return sb.ToString();
    }
}
