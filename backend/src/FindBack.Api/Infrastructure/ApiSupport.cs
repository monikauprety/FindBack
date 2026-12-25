using System.Security.Claims;
using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace FindBack.Api.Infrastructure;

/// <summary>Resolves the caller from the validated JWT. Only meaningful on authorised endpoints.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId =>
        Guid.TryParse(Principal?.FindFirstValue("sub"), out var id)
            ? id
            : throw AppException.Unauthorized("unauthenticated", "Please sign in.");

    public bool IsAdmin => Principal?.IsInRole(Roles.Admin) == true;
}

/// <summary>Maps <see cref="AppException"/> to RFC 9457 problem details and hides unexpected exception detail (NFR-05).</summary>
public sealed class ProblemExceptionHandler(IProblemDetailsService problems, ILogger<ProblemExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        ProblemDetails details;
        if (exception is AppException app)
        {
            details = app.Errors is null
                ? new ProblemDetails { Status = app.StatusCode, Title = app.Message }
                : new ValidationProblemDetails(app.Errors) { Status = app.StatusCode, Title = app.Message };
            details.Extensions["code"] = app.Code;
        }
        else if (exception is BadHttpRequestException bad)
        {
            details = new ProblemDetails { Status = bad.StatusCode, Title = "The request could not be processed." };
            details.Extensions["code"] = "bad_request";
        }
        else if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            return true;
        }
        else
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", http.Request.Method, http.Request.Path);
            details = new ProblemDetails { Status = 500, Title = "Something went wrong on our side. Please try again later." };
            details.Extensions["code"] = "server_error";
        }

        http.Response.StatusCode = details.Status ?? 500;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = details, Exception = exception });
    }
}

/// <summary>Baseline security headers (OWASP Secure Headers). HTML pages relax CSP only for inline styles and same-origin forms.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            // Opt out of search indexing, AI training and text-and-data mining (TDMRep, W3C CG).
            h["X-Robots-Tag"] = "noindex, nofollow, noarchive, nosnippet, noimageindex, noai, noimageai";
            h["tdm-reservation"] = "1";
            h["Cross-Origin-Resource-Policy"] = "same-site";
            if (!path.StartsWithSegments("/swagger"))
            {
                var isHtmlPage = path.StartsWithSegments("/account-deletion") || path.StartsWithSegments("/privacy");
                h["Content-Security-Policy"] = isHtmlPage
                    ? "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'"
                    : "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
            }

            if (path.StartsWithSegments("/api")) h["Cache-Control"] = "no-store";
            return Task.CompletedTask;
        });
        return next(context);
    }
}

public static class RouteTypes
{
    /// <summary>Parses the {type} route segment ("lost" or "found").</summary>
    public static ItemType Parse(string type) => type.ToLowerInvariant() switch
    {
        "lost" => ItemType.Lost,
        "found" => ItemType.Found,
        _ => throw AppException.NotFound("The report type")
    };
}

public sealed class RateLimitOptions
{
    public const string Section = "RateLimits";
    /// <summary>Requests per window per client IP on sensitive auth endpoints (login, register, codes, reset).</summary>
    public int AuthPermitLimit { get; set; } = 10;
    public int AuthWindowSeconds { get; set; } = 300;
    /// <summary>Session restores (one per page load) per auth window per client IP.</summary>
    public int RefreshPermitLimit { get; set; } = 300;
    /// <summary>Image uploads per window per user.</summary>
    public int UploadPermitLimit { get; set; } = 30;
    public int UploadWindowSeconds { get; set; } = 600;
    /// <summary>Content-creation actions (reports, claims, flags) per window per user.</summary>
    public int WritePermitLimit { get; set; } = 60;
    public int WriteWindowSeconds { get; set; } = 600;
    /// <summary>Proof-of-work challenges per window per IP.</summary>
    public int ChallengePermitLimit { get; set; } = 30;
    /// <summary>Searches per minute per user (anti-harvesting).</summary>
    public int SearchPerMinute { get; set; } = 60;
    /// <summary>All requests per minute per user/IP.</summary>
    public int GlobalPerMinute { get; set; } = 300;
}
