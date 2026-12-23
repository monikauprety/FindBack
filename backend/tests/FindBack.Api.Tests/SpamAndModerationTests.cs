using System.Net;
using System.Net.Http.Json;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FindBack.Api.Tests;

/// <summary>Review items B4 (spam amplification), B5 (deactivation leaves content live), B7 (shared places) and the admin policy.</summary>
public class SpamAndModerationTests
{
    private const string Text = "Brown leather wallet with a library card, lost near the main gate.";

    [Fact]
    public async Task B4_Identical_and_nearly_identical_reports_are_refused_even_in_parallel()
    {
        await using var api = await new ApiFixture().StartAsync();
        var spammer = await api.PersonAsync("Spammer");
        var burst = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => spammer.PostLostAsync("Lost brown wallet", Text)));
        Assert.Equal(1, burst.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(19, burst.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await (await spammer.PostLostAsync("LOST: brown wallet!!", Text + " Please help")).ShouldBe(HttpStatusCode.Conflict, "duplicate_report");

        // A different item, or someone else's similar one, is fine.
        await (await spammer.PostLostAsync("Blue umbrella", "Small folding umbrella, blue with white dots.")).ShouldBe(HttpStatusCode.Created);
        await (await (await api.PersonAsync("Alice")).PostLostAsync("Lost brown wallet", Text)).ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task B4_Alike_items_with_different_serial_numbers_are_not_duplicates()
    {
        await using var api = await new ApiFixture().StartAsync();
        var alice = await api.PersonAsync("Alice");
        await (await alice.PostLostAsync("Grey laptop", "Grey office laptop in a black sleeve.", identifier: new { type = "SerialNumber", value = "SN-1001" })).ShouldBe(HttpStatusCode.Created);
        await (await alice.PostLostAsync("Grey laptop", "Grey office laptop in a black sleeve.", identifier: new { type = "SerialNumber", value = "SN-1002" })).ShouldBe(HttpStatusCode.Created);
        await (await alice.PostLostAsync("Grey laptop", "Grey office laptop in a black sleeve.", identifier: new { type = "SerialNumber", value = "SN-1002" })).ShouldBe(HttpStatusCode.Conflict, "duplicate_report");
    }

    [Fact]
    public async Task B4_Reports_are_capped_per_day_and_deleting_does_not_reset_the_cap()
    {
        await using var api = await new ApiFixture(("Abuse:MaxReportsPerDay", "3"), ("Abuse:MaxOpenReportsPerUser", "2")).StartAsync();
        var p = await api.PersonAsync("Spammer");
        var first = await (await p.PostLostAsync("Red scarf", "Woollen scarf with fringes.")).IdAsync();
        await (await p.PostLostAsync("Silver ring", "Plain band, engraved.")).ShouldBe(HttpStatusCode.Created);
        await (await p.PostLostAsync("Yellow bottle", "Metal flask with stickers.")).ShouldBe(HttpStatusCode.Conflict, "report_open_limit");
        await (await p.PostAsync($"/api/reports/lost/{first}/withdraw")).ShouldBe(HttpStatusCode.OK);
        await (await p.PostLostAsync("Yellow bottle", "Metal flask with stickers.")).ShouldBe(HttpStatusCode.Created);
        await (await p.PostAsync($"/api/reports/lost/{first}/reactivate")).ShouldBe(HttpStatusCode.Conflict, "report_open_limit");
        await (await p.Http.DeleteAsync($"/api/reports/lost/{first}")).ShouldBe(HttpStatusCode.NoContent);
        await (await p.PostLostAsync("Tennis racket", "Carbon frame, white grip.")).ShouldBe(HttpStatusCode.Conflict, "report_daily_limit");
    }

    [Fact]
    public async Task B4_One_account_causes_one_alert_per_report_and_a_report_gets_a_limited_number()
    {
        await using var api = await new ApiFixture(("Abuse:DuplicateSimilarity", "1.1"), ("Abuse:MaxMatchAlertsPerReportPerDay", "3")).StartAsync();
        var bob = await api.PersonAsync("Bob");
        await (await bob.PostFoundAsync("Lost brown wallet", Text)).ShouldBe(HttpStatusCode.Created);
        await api.RunJobsAsync();
        Task<int> BobsAlerts() => api.InDbAsync(db => db.Notifications.CountAsync(n => n.UserId == bob.Id && n.Type == NotificationType.CandidateMatch));

        var spammer = await api.PersonAsync("Spammer");
        for (var i = 0; i < 6; i++) await (await spammer.PostLostAsync("Lost brown wallet", Text)).ShouldBe(HttpStatusCode.Created);
        await api.RunJobsAsync();
        Assert.Equal(1, await BobsAlerts());
        Assert.Equal(6, await api.InDbAsync(db => db.Matches.CountAsync())); // all still listed

        foreach (var name in new[] { "Ann", "Ben", "Cat", "Dan" })
            await (await (await api.PersonAsync(name)).PostLostAsync("Lost brown wallet", Text)).ShouldBe(HttpStatusCode.Created);
        await api.RunJobsAsync();
        Assert.Equal(3, await BobsAlerts());
    }

    [Fact]
    public async Task B4_Enough_flags_hide_a_report_until_a_moderator_has_reviewed_them()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, admin) = (await api.PersonAsync("Bob"), await api.PersonAsync("Admin", admin: true));
        var wallet = await bob.FoundWalletAsync();
        var people = new List<Person>();
        foreach (var name in new[] { "Ann", "Ben", "Cat" }) people.Add(await api.PersonAsync(name));
        var claim = await (await people[0].ClaimAsync(wallet)).IdAsync();

        foreach (var p in people)
        {
            await (await p.Http.GetAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.OK);
            await (await p.PostAsync("/api/flags", new { itemType = "Found", itemId = wallet, reason = "Fraudulent", details = "Looks like a scam" })).ShouldBe(HttpStatusCode.Created);
        }

        await (await people[1].Http.GetAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.NotFound);
        Assert.Equal(0, (await people[1].GetAsync("/api/search?q=wallet")).GetProperty("totalCount").GetInt32());
        await (await people[1].ClaimAsync(wallet)).ShouldBe(HttpStatusCode.NotFound);
        await (await bob.PostAsync($"/api/claims/{claim}/accept")).ShouldBe(HttpStatusCode.Conflict, "report_under_review");
        Assert.True((await bob.GetAsync($"/api/reports/found/{wallet}")).GetProperty("hiddenPendingReview").GetBoolean());

        foreach (var flag in await api.InDbAsync(db => db.ReportFlags.Select(f => f.Id).ToListAsync()))
            await (await admin.PostAsync($"/api/admin/flags/{flag}/review", new { outcome = "Dismissed", note = "Genuine report" })).ShouldBe(HttpStatusCode.NoContent);
        await (await people[1].Http.GetAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.OK);

        // The same people cannot hide it again.
        foreach (var p in people)
            await (await p.PostAsync("/api/flags", new { itemType = "Found", itemId = wallet, reason = "Fraudulent", details = "Still a scam" })).ShouldBe(HttpStatusCode.Created);
        await (await people[1].Http.GetAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("deactivate")]
    [InlineData("remove-content")]
    public async Task B5_Taking_a_user_down_removes_reports_and_ends_claims(string action)
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, spammer, admin, eve) = (await api.PersonAsync("Bob"), await api.PersonAsync("Spammer"), await api.PersonAsync("Admin", admin: true), await api.PersonAsync("Eve"));
        var report = await (await spammer.PostLostAsync("Lost brown wallet", Text)).IdAsync();
        var accepted = await bob.FoundWalletAsync();
        var pending = await (await bob.PostFoundAsync("Green umbrella", "Large green umbrella with a wooden handle.")).IdAsync();
        var acceptedClaim = await (await spammer.ClaimAsync(accepted)).IdAsync();
        var pendingClaim = await (await spammer.ClaimAsync(pending)).IdAsync();
        await (await bob.PostAsync($"/api/claims/{acceptedClaim}/accept")).ShouldBe(HttpStatusCode.OK);

        await (await admin.PostAsync($"/api/admin/users/{spammer.Id}/{action}", new { reason = "Mass posting" })).ShouldBe(HttpStatusCode.NoContent);

        await (await eve.Http.GetAsync($"/api/reports/lost/{report}")).ShouldBe(HttpStatusCode.NotFound);
        Assert.Equal(0, (await eve.GetAsync("/api/search?q=brown")).GetProperty("totalCount").GetInt32());
        await (await bob.PostAsync($"/api/claims/{pendingClaim}/accept")).ShouldBe(HttpStatusCode.Conflict, "claim_closed");
        await (await bob.Http.GetAsync($"/api/claims/{acceptedClaim}/contact")).ShouldBe(HttpStatusCode.Forbidden);
        Assert.Equal("Active", (await bob.GetAsync($"/api/reports/found/{accepted}")).GetProperty("status").GetString());

        await (await spammer.Http.GetAsync("/api/dashboard")).ShouldBe(action == "deactivate" ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
        var restore = await admin.PostAsync($"/api/admin/reports/lost/{report}/restore");
        await restore.ShouldBe(action == "deactivate" ? HttpStatusCode.Conflict : HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task B7_Typed_places_keep_each_reporters_own_coordinates()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (eve, dan) = (await api.PersonAsync("Eve"), await api.PersonAsync("Dan"));
        object Place(double lat, double lon) => new { name = "Thamel Chowk", areaOrCity = "Kathmandu", latitude = lat, longitude = lon };
        var eves = await (await eve.PostLostAsync("Red scarf", "Woollen scarf with fringes.", Place(-33.86, 151.21))).JsonAsync();
        var dans = await (await dan.PostLostAsync("Silver ring", "Plain band, engraved.", Place(27.715, 85.312))).JsonAsync();
        Assert.Equal(-33.86, eves.GetProperty("location").GetProperty("latitude").GetDouble());
        Assert.Equal(27.715, dans.GetProperty("location").GetProperty("latitude").GetDouble());

        var id = dans.GetProperty("id").GetInt32();
        var evesPlace = eves.GetProperty("location").GetProperty("id").GetInt32();
        object Edit(object? place) => new { title = "Silver ring", description = "Plain band, engraved.", categoryId = 51, lostDate = DateTime.UtcNow.ToString("yyyy-MM-dd"), preferredContactMethod = "Email", place };
        await (await dan.Http.PutAsJsonAsync($"/api/reports/lost/{id}", Edit(new { locationId = evesPlace }))).ShouldBe(HttpStatusCode.BadRequest);

        // The web form sends no coordinates: keeping the name keeps them, changing it drops them. No rows pile up.
        var same = await (await (await dan.Http.PutAsJsonAsync($"/api/reports/lost/{id}", Edit(new { name = "Thamel Chowk", areaOrCity = "Kathmandu" }))).ShouldBe(HttpStatusCode.OK)).JsonAsync();
        Assert.Equal(27.715, same.GetProperty("location").GetProperty("latitude").GetDouble());
        var moved = await (await (await dan.Http.PutAsJsonAsync($"/api/reports/lost/{id}", Edit(new { name = "Patan" }))).ShouldBe(HttpStatusCode.OK)).JsonAsync();
        Assert.Equal(System.Text.Json.JsonValueKind.Null, moved.GetProperty("location").GetProperty("latitude").ValueKind);
        Assert.Equal(2, await api.InDbAsync(db => db.Locations.CountAsync()));

        await (await dan.Http.DeleteAsync($"/api/reports/lost/{id}")).ShouldBe(HttpStatusCode.NoContent);
        Assert.Equal(1, await api.InDbAsync(db => db.Locations.CountAsync()));
    }

    [Fact]
    public async Task B7_Curated_places_are_still_shared()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (dan, admin) = (await api.PersonAsync("Dan"), await api.PersonAsync("Admin", admin: true));
        var typed = await (await dan.PostLostAsync("Red scarf", "Woollen scarf with fringes.", new { name = "Central Library" })).JsonAsync();
        var curated = (await (await (await admin.PostAsync("/api/admin/places", new { name = "Central Library", latitude = 27.7, longitude = 85.3 })).ShouldBe(HttpStatusCode.OK)).JsonAsync()).GetProperty("id").GetInt32();
        await (await admin.PostAsync("/api/admin/places", new { name = "central library" })).ShouldBe(HttpStatusCode.Conflict, "duplicate_place");
        var next = await (await dan.PostLostAsync("Silver ring", "Plain band, engraved.", new { name = "central library" })).JsonAsync();
        Assert.Equal(curated, next.GetProperty("location").GetProperty("id").GetInt32());

        // Editing from a typed place to the curated one drops the typed row.
        var id = typed.GetProperty("id").GetInt32();
        var edited = await (await (await dan.Http.PutAsJsonAsync($"/api/reports/lost/{id}", new { title = "Red scarf", description = "Woollen scarf with fringes.", categoryId = 51, lostDate = DateTime.UtcNow.ToString("yyyy-MM-dd"), preferredContactMethod = "Email", place = new { locationId = curated } })).ShouldBe(HttpStatusCode.OK)).JsonAsync();
        Assert.Equal(curated, edited.GetProperty("location").GetProperty("id").GetInt32());
        Assert.Equal(1, await api.InDbAsync(db => db.Locations.CountAsync()));
    }

    [Fact]
    public async Task Admin_endpoints_refuse_other_users_and_anonymous_callers()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (user, admin) = (await api.PersonAsync("Bob"), await api.PersonAsync("Admin", admin: true));
        foreach (var path in new[] { "stats", "users", "reports", "flags", "audit", "jobs", "matching-settings" })
        {
            await (await user.Http.GetAsync($"/api/admin/{path}")).ShouldBe(HttpStatusCode.Forbidden);
            await (await api.Anonymous().GetAsync($"/api/admin/{path}")).ShouldBe(HttpStatusCode.Unauthorized);
            await (await admin.Http.GetAsync($"/api/admin/{path}")).ShouldBe(HttpStatusCode.OK);
        }

        await (await user.PostAsync($"/api/admin/users/{admin.Id}/remove-content", new { reason = "No reason" })).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Account_deletion_ends_claims_and_reopens_the_other_persons_report()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice, admin) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"), await api.PersonAsync("Admin", admin: true));
        var wallet = await bob.FoundWalletAsync();
        var claim = await (await alice.ClaimAsync(wallet)).IdAsync();
        await (await bob.PostAsync($"/api/claims/{claim}/accept")).ShouldBe(HttpStatusCode.OK);
        await (await admin.PostAsync($"/api/admin/users/{alice.Id}/delete")).ShouldBe(HttpStatusCode.NoContent);
        Assert.Equal("Active", (await bob.GetAsync($"/api/reports/found/{wallet}")).GetProperty("status").GetString());
        Assert.Null((await api.InDbAsync(db => db.Claims.SingleAsync())).SharedClaimantEmail);
    }
}
