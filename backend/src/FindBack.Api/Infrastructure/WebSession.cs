using FindBack.Application.Auth;

namespace FindBack.Api.Infrastructure;

/// <summary>
/// Browser session mode. When the web app (<c>X-FindBack-Client: web</c>) or the admin console (<c>admin</c>) calls,
/// the refresh token is not returned in the JSON body; it is set as an HttpOnly, SameSite=Strict cookie scoped to
/// /api/auth, so page scripts (and any injected script) can never read it. Each app has its own cookie, so signing in
/// to the console never replaces the web app's session in the same browser. Native clients keep the body-based flow.
/// </summary>
public static class WebSession
{
    public const string ClientHeader = "X-FindBack-Client";
    public const string CookieName = "fb_rt";
    public const string AdminCookieName = "fb_rt_admin";

    private static string Client(HttpRequest request) => request.Headers[ClientHeader].ToString().ToLowerInvariant();

    public static bool IsWebClient(HttpRequest request) => Client(request) is "web" or "admin";

    private static string CookieFor(HttpRequest request) => Client(request) == "admin" ? AdminCookieName : CookieName;

    /// <summary>Moves the refresh token into the cookie for browser clients; returns the body to send.</summary>
    public static AuthResult Apply(HttpContext http, AuthResult result)
    {
        if (!IsWebClient(http.Request)) return result;
        http.Response.Cookies.Append(CookieFor(http.Request), result.RefreshToken, CookieOptions(result.RefreshTokenExpiresAt));
        return result with { RefreshToken = string.Empty };
    }

    public static string? ReadRefreshToken(HttpRequest request, string? bodyToken) =>
        !string.IsNullOrWhiteSpace(bodyToken) ? bodyToken : request.Cookies[CookieFor(request)];

    public static void Clear(HttpContext http)
    {
        var name = CookieFor(http.Request);
        if (IsWebClient(http.Request) || http.Request.Cookies.ContainsKey(name))
            http.Response.Cookies.Delete(name, CookieOptions(null));
    }

    private static CookieOptions CookieOptions(DateTime? expires) => new()
    {
        HttpOnly = true,
        // Browsers treat http://localhost as a secure context, so Secure is safe in local development too.
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expires is null ? null : new DateTimeOffset(DateTime.SpecifyKind(expires.Value, DateTimeKind.Utc)),
        IsEssential = true
    };
}
