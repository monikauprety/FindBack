using System.Net;
using FindBack.Api.Infrastructure;
using FindBack.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FindBack.Api.Tests;

/// <summary>Review item B3 (spoofed X-Forwarded-For) and the migration check named in the README.</summary>
public class ProxyAndSchemaTests
{
    [Fact]
    public void B3_The_api_refuses_to_start_behind_an_unnamed_proxy()
    {
        using var api = new ApiFixture(("ReverseProxy:Enabled", "true"));
        var error = Assert.ThrowsAny<Exception>(() => api.Anonymous());
        Assert.Contains("ReverseProxy__KnownProxies", error.ToString());
    }

    [Theory]
    [InlineData("KnownProxies", "10.0.0.5", true)]
    [InlineData("KnownNetworks", "10.0.0.0/24", true)]
    [InlineData("KnownNetworks", "0.0.0.0/0", false)]
    [InlineData("KnownNetworks", "::/0", false)]
    [InlineData("KnownProxies", "proxy.internal", false)]
    [InlineData("KnownProxies", "", false)]
    public void B3_Deployment_checks_require_an_exact_proxy(string key, string value, bool ok)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ReverseProxy:Enabled"] = "true",
            [$"ReverseProxy:{key}:0"] = value
        }).Build();
        Assert.Equal(ok, !DeploymentChecks.Problems(config).Any(p => p.Contains("ReverseProxy")));
    }

    [Theory]
    [InlineData("10.0.0.5", 30)]    // the caller (203.0.113.7) is not the proxy: its header is ignored
    [InlineData("203.0.113.7", 40)] // the caller is the proxy: each forwarded client has its own limit
    public async Task B3_Forwarded_addresses_count_only_from_the_known_proxy(string proxy, int expectedOk)
    {
        await using var api = await new ApiFixture(("ReverseProxy:Enabled", "true"), ("ReverseProxy:KnownProxies:0", proxy)).StartAsync();
        var http = api.Anonymous();
        var ok = 0;
        for (var i = 0; i < 40; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/challenge");
            request.Headers.Add("X-Forwarded-For", $"198.51.100.{i + 1}");
            if ((await http.SendAsync(request)).StatusCode == HttpStatusCode.OK) ok++;
        }

        Assert.Equal(expectedOk, ok);
    }

    [Fact]
    public void Migrations_are_in_sync_with_the_model()
    {
        using var db = new DesignTimeDbContextFactory().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges(), "The model changed without a migration. Run: dotnet ef migrations add <Name>");
    }
}
