using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FindBack.Application.Auth;
using FindBack.Application.Common;
using FindBack.Domain;
using FindBack.Infrastructure.Data;
using FindBack.Infrastructure.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FindBack.Api.Tests;

/// <summary>A clock the tests can move, for cool-downs and expiry.</summary>
public sealed class TestClock : TimeProvider
{
    private TimeSpan _offset;
    public void Advance(TimeSpan by) => _offset += by;
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;
}

/// <summary>
/// The real API on a temporary SQLite database. Only the clock is replaced; the background worker is off and jobs run
/// when a test calls <see cref="RunJobsAsync"/>. Each test creates its own fixture, so tests never share data.
/// </summary>
public sealed class ApiFixture : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly string _folder = Directory.CreateTempSubdirectory("findback-tests-").FullName;
    private readonly Dictionary<string, string> _settings;
    private int _people;

    public TestClock Clock { get; } = new();
    public FakeFirebase Firebase { get; } = new();

    public ApiFixture(params (string Key, string Value)[] settings)
    {
        _settings = new()
        {
            ["Database:Provider"] = "Sqlite",
            ["ConnectionStrings:FindBack"] = $"Data Source={Path.Combine(_folder, "test.db")}",
            ["Database:SeedOnStartup"] = "false",
            ["Jwt:SigningKey"] = "test-signing-key-test-signing-key-test-signing-key",
            ["Security:IdentifierHmacKey"] = "test-identifier-key-test-identifier-key",
            ["Storage:LocalRoot"] = Path.Combine(_folder, "images"),
            ["Email:Provider"] = "File",
            ["Email:OutboxDirectory"] = Path.Combine(_folder, "outbox"),
            ["Jobs:EnableWorker"] = "false",
            ["Logging:Json"] = "false",
            ["Logging:LogLevel:Default"] = "Error",
            ["ReverseProxy:Enabled"] = "false"
        };
        foreach (var (key, value) in settings) _settings[key] = value;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Clock);
            s.AddSingleton<IStartupFilter, RemoteAddressFilter>();
            s.RemoveAll<IFirebaseTokenVerifier>();
            s.AddSingleton<IFirebaseTokenVerifier>(Firebase);
        });
    }

    public async Task<ApiFixture> StartAsync()
    {
        await InDbAsync(async db =>
        {
            await db.Database.EnsureCreatedAsync();
            foreach (var role in new[] { Roles.User, Roles.Admin })
                db.Roles.Add(new IdentityRole<Guid>(role) { Id = Guid.NewGuid(), NormalizedName = role.ToUpperInvariant() });
            await db.SaveChangesAsync();
        });
        return this;
    }

    public async Task<T> InDbAsync<T>(Func<FindBackDbContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<FindBackDbContext>());
    }

    public Task InDbAsync(Func<FindBackDbContext, Task> work) => InDbAsync(async db => { await work(db); return 0; });

    public HttpClient Anonymous()
    {
        var http = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (tests)");
        return http;
    }

    /// <summary>A signed-in person with a real access token. Sign-in itself needs Firebase, so it is skipped.</summary>
    public async Task<Person> PersonAsync(string name, bool admin = false, bool newAccount = false, bool phoneVerified = true)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{name.ToLowerInvariant()}@example.test";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true, FullName = $"{name} Tester",
            PhoneNumber = $"+97798000000{++_people:00}", PhoneNumberConfirmed = phoneVerified, AccountState = AccountState.Active,
            CreatedAt = Clock.GetUtcNow().UtcDateTime.AddDays(newAccount ? 0 : -30)
        };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        string[] roles = admin ? [Roles.User, Roles.Admin] : [Roles.User];
        await users.AddToRolesAsync(user, roles);
        var http = Anonymous();
        var token = scope.ServiceProvider.GetRequiredService<IAccessTokenFactory>().Create(user, roles).Token;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new Person(user.Id, user.FullName, email, user.PhoneNumber, http);
    }

    public async Task RunJobsAsync()
    {
        var jobs = Services.GetRequiredService<JobProcessor>();
        while (await jobs.ProcessDueAsync(CancellationToken.None) > 0) { }
        Assert.Empty(await InDbAsync(db => db.BackgroundJobs.Where(j => j.LastError != null).Select(j => j.LastError).ToListAsync()));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { /* the OS cleans the temp folder */ }
    }

    /// <summary>The in-memory server has no client address; the rate limits and proxy handling need one.</summary>
    private sealed class RemoteAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, n) =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
                return n(ctx);
            });
            next(app);
        };
    }
}

/// <summary>Stands in for Google's token check: a test says which identity a token stands for.</summary>
public sealed class FakeFirebase : IFirebaseTokenVerifier
{
    private readonly Dictionary<string, FirebaseIdentity> _known = [];

    public string Token(FirebaseIdentity identity)
    {
        var token = "firebase-token-" + Guid.NewGuid();
        _known[token] = identity;
        return token;
    }

    public Task<FirebaseIdentity> VerifyAsync(string idToken, CancellationToken ct) =>
        _known.TryGetValue(idToken, out var identity) ? Task.FromResult(identity) : throw AppException.Unauthorized("invalid_firebase_token", "Unknown token.");
}

public sealed record Person(Guid Id, string Name, string Email, string Phone, HttpClient Http)
{
    public Task<HttpResponseMessage> PostAsync(string url, object? body = null) => Http.PostAsJsonAsync(url, body ?? new { });

    public async Task<JsonElement> GetAsync(string url)
    {
        var r = await Http.GetAsync(url);
        await r.ShouldBe(HttpStatusCode.OK);
        return await r.JsonAsync();
    }

    public Task<HttpResponseMessage> PostLostAsync(string title, string description, object? place = null, object? identifier = null, int categoryId = 51) =>
        PostAsync("/api/reports/lost", new
        {
            title, description, categoryId, lostDate = Today, preferredContactMethod = "EmailOrPhone", place, uniqueIdentifier = identifier
        });

    public Task<HttpResponseMessage> PostFoundAsync(string title, string description, string? question = null, object? place = null,
        string[]? questions = null, object? identifier = null, int categoryId = 51) =>
        PostAsync("/api/reports/found", new
        {
            title, description, categoryId, foundDate = Today, uniqueIdentifier = identifier, preferredContactMethod = "EmailOrPhone", holdingArrangement = "WithFinder",
            questions = questions ?? [question ?? "What is special about it?"], withheldDetails = "Photo of a black dog inside", place
        });

    public async Task<int> FoundWalletAsync(string? question = "What photo is inside the wallet?") =>
        await (await PostFoundAsync("Black leather wallet", "Black leather wallet found on a bench near the library.", question)).IdAsync();

    public Task<HttpResponseMessage> ClaimAsync(int foundId, string? answer = "A photo of my mother", string[]? answers = null, string? number = null, string share = "EmailOrPhone") =>
        PostAsync("/api/claims", new
        {
            itemType = "Found", itemId = foundId, message = "I believe this is the wallet I lost last week.",
            answers = answers ?? (answer is null ? [] : [answer]), number, contactMethod = share
        });

    /// <summary>Accepts a claim after marking each answer as matching.</summary>
    public Task<HttpResponseMessage> AcceptAsync(int claim, int answers = 1) =>
        PostAsync($"/api/claims/{claim}/accept", new { answerMatches = Enumerable.Repeat(true, answers) });

    private static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd");
}

public static class Responses
{
    public static async Task<HttpResponseMessage> ShouldBe(this HttpResponseMessage r, HttpStatusCode expected, string? code = null)
    {
        var body = r.Content.Headers.ContentType?.MediaType?.Contains("json") == true ? await r.Content.ReadAsStringAsync() : "";
        Assert.True(r.StatusCode == expected, $"Expected {expected}, got {r.StatusCode}: {body}");
        if (code is not null) Assert.Equal(code, JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
        return r;
    }

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    public static async Task<int> IdAsync(this HttpResponseMessage r)
    {
        await r.ShouldBe(HttpStatusCode.Created);
        return (await r.JsonAsync()).GetProperty("id").GetInt32();
    }
}
