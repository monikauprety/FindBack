using System.Net;
using System.Net.Http.Json;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FindBack.Api.Tests;

/// <summary>Review items B1 (guessing the private answer) and B2 (contact details after deletion).</summary>
public class ClaimTests
{
    [Fact]
    public async Task Contact_details_are_shared_only_after_acceptance_and_only_with_the_two_parties()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice, eve) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"), await api.PersonAsync("Eve"));
        var wallet = await bob.FoundWalletAsync();

        var listing = (await alice.GetAsync($"/api/reports/found/{wallet}")).ToString();
        Assert.DoesNotContain(bob.Email, listing);
        Assert.DoesNotContain("black dog", listing);

        var claim = await (await alice.ClaimAsync(wallet)).IdAsync();
        await (await alice.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.Forbidden);
        await (await bob.PostAsync($"/api/claims/{claim}/accept")).ShouldBe(HttpStatusCode.OK);

        Assert.Equal(bob.Email, (await alice.GetAsync($"/api/claims/{claim}/contact")).GetProperty("reportOwner").GetProperty("email").GetString());
        Assert.Equal(alice.Phone, (await bob.GetAsync($"/api/claims/{claim}/contact")).GetProperty("claimant").GetProperty("phone").GetString());
        await (await eve.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task B1_The_finders_question_must_be_answered()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, mallory) = (await api.PersonAsync("Bob"), await api.PersonAsync("Mallory"));
        var withQuestion = await bob.FoundWalletAsync();
        await (await mallory.ClaimAsync(withQuestion, null)).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await mallory.ClaimAsync(withQuestion, "   ")).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");

        var withoutQuestion = await (await bob.PostFoundAsync("Green umbrella", "Large green umbrella with a wooden handle.")).IdAsync();
        await (await mallory.ClaimAsync(withoutQuestion, null)).ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task B1_A_rejected_claimant_gets_one_retry_after_a_cooldown_and_no_more()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, mallory) = (await api.PersonAsync("Bob"), await api.PersonAsync("Mallory"));
        var wallet = await bob.FoundWalletAsync();

        var first = await (await mallory.ClaimAsync(wallet, "A photo of my mother")).IdAsync();
        await (await mallory.ClaimAsync(wallet)).ShouldBe(HttpStatusCode.Conflict, "claim_exists");
        await (await bob.PostAsync($"/api/claims/{first}/reject")).ShouldBe(HttpStatusCode.OK);

        await (await mallory.ClaimAsync(wallet, "A photo of a cat")).ShouldBe(HttpStatusCode.Conflict, "claim_cooldown");
        var report = await mallory.GetAsync($"/api/reports/found/{wallet}");
        Assert.False(report.GetProperty("canClaim").GetBoolean());
        Assert.NotNull(report.GetProperty("claimRetryAt").GetString());

        api.Clock.Advance(TimeSpan.FromHours(25));
        Assert.True((await ReadAsync(api, mallory.Id, wallet)).CanClaim);
        var second = await (await mallory.ClaimAsync(wallet, "A photo of a cat")).IdAsync();

        // The finder sees that this is a second guess, and what the first one was.
        var history = (await bob.GetAsync($"/api/claims/{second}")).GetProperty("claimantHistory");
        Assert.Equal(1, history.GetProperty("claimsRejected").GetInt32());
        Assert.Equal("A photo of my mother", history.GetProperty("earlierOnThisReport")[0].GetProperty("verificationAnswer").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await mallory.GetAsync($"/api/claims/{second}")).GetProperty("claimantHistory").ValueKind);

        await (await bob.PostAsync($"/api/claims/{second}/reject")).ShouldBe(HttpStatusCode.OK);
        api.Clock.Advance(TimeSpan.FromDays(30));
        await (await mallory.ClaimAsync(wallet, "A photo of a black dog")).ShouldBe(HttpStatusCode.Conflict, "claim_attempts_used");
    }

    [Fact]
    public async Task B1_Withdrawing_or_being_released_does_not_reset_the_attempts()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, mallory) = (await api.PersonAsync("Bob"), await api.PersonAsync("Mallory"));
        var wallet = await bob.FoundWalletAsync();
        var first = await (await mallory.ClaimAsync(wallet)).IdAsync();
        await (await mallory.PostAsync($"/api/claims/{first}/withdraw")).ShouldBe(HttpStatusCode.OK);
        var second = await (await mallory.ClaimAsync(wallet)).IdAsync();
        await (await bob.PostAsync($"/api/claims/{second}/accept")).ShouldBe(HttpStatusCode.OK);
        await (await bob.PostAsync($"/api/claims/{second}/release")).ShouldBe(HttpStatusCode.OK);
        await (await mallory.ClaimAsync(wallet)).ShouldBe(HttpStatusCode.Conflict, "claim_attempts_used");
        await (await mallory.Http.GetAsync($"/api/claims/{second}/contact")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task B1_Open_claims_are_capped_even_for_parallel_requests()
    {
        await using var api = await new ApiFixture(("Abuse:MaxPendingClaimsPerUser", "2")).StartAsync();
        var mallory = await api.PersonAsync("Mallory");
        var wallets = new List<int>();
        foreach (var name in new[] { "Ann", "Ben", "Cat", "Dan", "Eli" }) wallets.Add(await (await api.PersonAsync(name)).FoundWalletAsync());

        var results = await Task.WhenAll(wallets.Select(w => mallory.ClaimAsync(w)));
        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task B2_Deleting_a_recovered_report_stops_contact_sharing()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var (wallet, claim) = await AcceptedAsync(bob, alice);
        await (await bob.PostAsync($"/api/reports/found/{wallet}/recovered")).ShouldBe(HttpStatusCode.OK);
        await (await alice.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.OK); // still arranging the hand-over

        await (await bob.Http.DeleteAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.NoContent);
        await (await alice.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.Forbidden);
        await (await bob.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.Forbidden);
        var stored = await api.InDbAsync(db => db.Claims.SingleAsync());
        Assert.Equal(ClaimStatus.Cancelled, stored.Status);
        Assert.Null(stored.SharedOwnerEmail);
        Assert.Null(stored.SharedClaimantPhone);
    }

    [Fact]
    public async Task B2_Contact_sharing_expires_after_recovery_and_the_copy_is_erased()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var (wallet, claim) = await AcceptedAsync(bob, alice);
        await (await bob.PostAsync($"/api/reports/found/{wallet}/recovered")).ShouldBe(HttpStatusCode.OK);
        api.Clock.Advance(TimeSpan.FromDays(15));
        await (await alice.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.Forbidden);

        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<FindBack.Application.Services.RetentionService>().RunAsync(CancellationToken.None);
        Assert.Null((await api.InDbAsync(db => db.Claims.SingleAsync())).SharedOwnerName);
        // Erasing the copy must not bring back the live details.
        await (await alice.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task B2_Later_profile_changes_are_not_passed_on()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var (_, claim) = await AcceptedAsync(bob, alice);
        await (await bob.Http.PutAsJsonAsync("/api/account", new { fullName = "Bob Tester", phoneNumber = "+9779811111111" })).ShouldBe(HttpStatusCode.OK);
        Assert.Equal(bob.Phone, (await alice.GetAsync($"/api/claims/{claim}/contact")).GetProperty("reportOwner").GetProperty("phone").GetString());
    }

    [Fact]
    public async Task Only_one_claim_can_be_accepted()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice, eve) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"), await api.PersonAsync("Eve"));
        var (wallet, _) = await AcceptedAsync(bob, alice);
        var other = await (await eve.ClaimAsync(wallet)).IdAsync();
        await (await bob.PostAsync($"/api/claims/{other}/accept")).ShouldBe(HttpStatusCode.Conflict, "claim_already_accepted");
    }

    private static async Task<(int Wallet, int Claim)> AcceptedAsync(Person finder, Person claimant)
    {
        var wallet = await finder.FoundWalletAsync();
        var claim = await (await claimant.ClaimAsync(wallet)).IdAsync();
        await (await finder.PostAsync($"/api/claims/{claim}/accept")).ShouldBe(HttpStatusCode.OK);
        return (wallet, claim);
    }

    private static async Task<FindBack.Application.Reports.ReportDetailDto> ReadAsync(ApiFixture api, Guid viewer, int id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<FindBack.Application.Reports.ReportService>().GetAsync(ItemType.Found, id, viewer, false, CancellationToken.None);
    }
}
