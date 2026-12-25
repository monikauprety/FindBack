using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FindBack.Api.Infrastructure;
using FindBack.Api.Pages;
using FindBack.Application;
using FindBack.Application.Auth;
using FindBack.Application.Common;
using FindBack.Domain;
using FindBack.Infrastructure;
using FindBack.Infrastructure.Auth;
using FindBack.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------- Options (secrets come from environment variables / user-secrets / a secret store, never source control) ----------
builder.Services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section))
    .Validate(o => Encoding.UTF8.GetByteCount(o.SigningKey) >= 32, "Jwt:SigningKey must be at least 32 bytes.")
    .ValidateOnStart();
builder.Services.AddOptions<SecurityOptions>().Bind(config.GetSection(SecurityOptions.Section))
    .Validate(o => o.IdentifierHmacKey.Length >= 32, "Security:IdentifierHmacKey must be at least 32 characters.")
    .ValidateOnStart();
builder.Services.Configure<AbuseOptions>(config.GetSection(AbuseOptions.Section));
builder.Services.Configure<ImageOptions>(config.GetSection(ImageOptions.Section));
builder.Services.Configure<RetentionOptions>(config.GetSection(RetentionOptions.Section));
builder.Services.Configure<AppUrlOptions>(config.GetSection(AppUrlOptions.Section));
builder.Services.Configure<RateLimitOptions>(config.GetSection(RateLimitOptions.Section));
builder.Services.Configure<BotProtectionOptions>(config.GetSection(BotProtectionOptions.Section));
builder.Services.Configure<FirebaseOptions>(config.GetSection(FirebaseOptions.Section));
builder.Services.AddSingleton<IFirebaseTokenVerifier, FirebaseTokenVerifier>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ProofOfWorkService>();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// ---------- Controllers, JSON, validation, errors ----------
builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    })
    .ConfigureApiBehaviorOptions(o =>
    {
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var problem = new ValidationProblemDetails(ctx.ModelState)
            {
                Status = 400,
                Title = "One or more fields are invalid."
            };
            problem.Extensions["code"] = "validation_failed";
            return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
        };
    });
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions.Remove("exception");
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
});
builder.Services.AddExceptionHandler<ProblemExceptionHandler>();

// ---------- Authentication & authorisation ----------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((o, jwt) =>
    {
        var j = jwt.Value;
        o.MapInboundClaims = false;
        o.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = j.Issuer,
            ValidateAudience = true,
            ValidAudience = j.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(j.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = ClaimTypes.Role
        };
        o.Events = new JwtBearerEvents
        {
            // Reject tokens of deactivated/deleted users or after the security stamp changed (logout-all, reset).
            OnTokenValidated = async ctx =>
            {
                var sub = ctx.Principal?.FindFirstValue("sub");
                var stamp = ctx.Principal?.FindFirstValue(FindBackClaims.SecurityStamp);
                var db = ctx.HttpContext.RequestServices.GetRequiredService<FindBackDbContext>();
                var user = Guid.TryParse(sub, out var id)
                    ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.AccountState, u.SecurityStamp }).FirstOrDefaultAsync()
                    : null;
                if (user is null || user.AccountState != AccountState.Active || user.SecurityStamp != stamp)
                    ctx.Fail("Session is no longer valid.");
            }
        };
    });

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy("Admin", p => p.RequireAuthenticatedUser().RequireRole(Roles.Admin));

// ---------- Rate limiting (sensitive endpoints) ----------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        // Tell clients how long to wait, so forms can say "try again in 40 seconds" instead of guessing.
        int? retryAfter = ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? (int)Math.Ceiling(wait.TotalSeconds) : null;
        if (retryAfter is not null) ctx.HttpContext.Response.Headers.RetryAfter = retryAfter.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await ctx.HttpContext.Response.WriteAsJsonAsync(new
        {
            status = 429,
            title = "Too many requests. Please wait a moment and try again.",
            code = "rate_limited",
            retryAfterSeconds = retryAfter
        }, ct);
    };
    static string ClientKey(HttpContext c) =>
        c.User.FindFirstValue("sub") ?? c.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    o.AddPolicy("auth", ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = r.AuthPermitLimit, Window = TimeSpan.FromSeconds(r.AuthWindowSeconds) });
    });
    // Every page load restores the session, and many people can share one address. The token itself cannot be guessed.
    o.AddPolicy("refresh", ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = r.RefreshPermitLimit, Window = TimeSpan.FromSeconds(r.AuthWindowSeconds) });
    });
    o.AddPolicy("upload", ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = r.UploadPermitLimit, Window = TimeSpan.FromSeconds(r.UploadWindowSeconds) });
    });
    o.AddPolicy("write", ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = r.WritePermitLimit, Window = TimeSpan.FromSeconds(r.WriteWindowSeconds) });
    });
    o.AddPolicy("challenge", ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = r.ChallengePermitLimit, Window = TimeSpan.FromSeconds(r.AuthWindowSeconds) });
    });
    // Slows bulk harvesting of listings through signed-in accounts.
    o.AddPolicy("search", ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetSlidingWindowLimiter(ClientKey(ctx),
            _ => new SlidingWindowRateLimiterOptions { PermitLimit = r.SearchPerMinute, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6 });
    });
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    {
        var r = ctx.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = r.GlobalPerMinute, Window = TimeSpan.FromMinutes(1) });
    });
});

// ---------- CORS (admin console and user web app; the native app does not need CORS) ----------
var corsOrigins = (config.GetSection("Cors:AdminOrigins").Get<string[]>() ?? [])
    .Concat(config.GetSection("Cors:WebOrigins").Get<string[]>() ?? [])
    .Distinct().ToArray();
builder.Services.AddCors(o => o.AddPolicy("clients", p => p.WithOrigins(corsOrigins)
    .WithMethods("GET", "POST", "PUT", "DELETE")
    .WithHeaders("Authorization", "Content-Type", WebSession.ClientHeader, ProofOfWorkService.HeaderName, ProofOfWorkService.HoneypotHeader)
    .AllowCredentials() // the web app's refresh token travels in an HttpOnly, SameSite=Strict cookie
    .SetPreflightMaxAge(TimeSpan.FromHours(1))));

// ---------- Reverse proxy, HTTPS, limits ----------
var proxies = ReverseProxySettings.Read(config);
if (proxies.Enabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        foreach (var proxy in proxies.Addresses) o.KnownProxies.Add(proxy);
        foreach (var network in proxies.Networks) o.KnownIPNetworks.Add(network);
    });
}

builder.Services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(180));
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 8 * 1024 * 1024);

// ---------- Health, OpenAPI ----------
builder.Services.AddHealthChecks().AddDbContextCheck<FindBackDbContext>("database", tags: ["ready"]);
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer((doc, _, _) =>
    {
        doc.Info = new OpenApiInfo
        {
            Title = "FindBack API",
            Version = "v1",
            Description = "Lost-and-found reporting, search, candidate matching, claims, notifications and administration. " +
                          "Candidate matches are suggestions for human review and never establish ownership."
        };
        doc.Components ??= new OpenApiComponents();
        doc.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        doc.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Access token from POST /api/auth/firebase"
        };
        return Task.CompletedTask;
    });
});

if (config.GetValue<bool>("Logging:Json"))
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o => o.IncludeScopes = false);
}

var app = builder.Build();

if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing") &&
    ((config["Jwt:SigningKey"] ?? "").StartsWith("DEV-ONLY") || (config["Security:IdentifierHmacKey"] ?? "").StartsWith("DEV-ONLY")))
    throw new InvalidOperationException("Development placeholder keys must not be used outside Development. Configure real secrets.");

if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    var problems = DeploymentChecks.Problems(config);
    if (problems.Count > 0)
        throw new InvalidOperationException("FindBack is not configured for deployment:" + Environment.NewLine + " - " +
                                            string.Join(Environment.NewLine + " - ", problems) + Environment.NewLine +
                                            "See SETUP.md, section 8, for the settings.");
    foreach (var warning in DeploymentChecks.Warnings(config))
        app.Logger.LogWarning("{DeploymentWarning}", warning);
    if (!config.GetValue("Jobs:EnableWorker", true))
        app.Logger.LogWarning("Jobs:EnableWorker is false on this instance. Emails and matching run only on an instance where it is true.");
}

// With no known proxy, ASP.NET Core would believe X-Forwarded-For from anyone and every per-IP limit could be bypassed.
if (proxies.Problems.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, proxies.Problems));

// ---------- Database migration & seeding ----------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FindBackDbContext>();
    if (db.Database.IsSqlite() && !app.Environment.IsEnvironment("Testing"))
    {
        // Local demo / end-to-end runs only. Migrations target SQL Server, so the SQLite schema is created from the model.
        if (!app.Environment.IsDevelopment())
            throw new InvalidOperationException("Database:Provider=Sqlite is only allowed in Development. Use SQL Server.");
        var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        var folder = Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        await db.Database.EnsureCreatedAsync();
    }
    else if (config.GetValue<bool>("Database:ApplyMigrationsOnStartup") && db.Database.IsSqlServer())
    {
        try
        {
            await db.Database.MigrateAsync();
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (app.Environment.IsDevelopment())
        {
            // Common first-run problem: no SQL Server / LocalDB on the machine. Say how to fix it instead of a bare stack trace.
            app.Logger.LogCritical(ex,
                "Cannot reach SQL Server ({Message}). Install SQL Server Express LocalDB or point ConnectionStrings:FindBack at a server, " +
                "or run without SQL Server: dotnet run --launch-profile sqlite (see SETUP.md, Option C).", ex.Message);
            throw;
        }
    }
    if (config.GetValue("Database:SeedOnStartup", true))
        await scope.ServiceProvider.GetRequiredService<DataSeeder>().SeedAsync();
}

// ---------- Pipeline ----------
if (proxies.Enabled) app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<CrawlerBlockingMiddleware>();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (app.Environment.IsDevelopment() || config.GetValue<bool>("OpenApi:Expose"))
{
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "FindBack API v1");
        o.DocumentTitle = "FindBack API";
    });
}

app.UseCors("clients");
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

if (app.Environment.IsDevelopment() || config.GetValue<bool>("OpenApi:Expose")) app.MapOpenApi().AllowAnonymous();
app.MapControllers();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
app.MapPublicPages();
app.MapCrawlerPolicy();
app.MapGet("/api/challenge", (ProofOfWorkService pow) => pow.Create())
    .AllowAnonymous()
    .RequireRateLimiting("challenge")
    .WithSummary("Proof-of-work bot check for sign-up, sign-in and code forms (send the solution in X-FindBack-Proof).");

app.Run();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
