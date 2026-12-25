using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FindBack.Application.Auth;
using FindBack.Application.Services;
using FindBack.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FindBack.Api.Tests;

/// <summary>Review section 2: telling the real owner from a pretender, and keeping both people's details private.</summary>
public class VerificationTests
{
    [Fact]
    public async Task A_found_report_needs_one_to_three_questions()
    {
        await using var api = await new ApiFixture().StartAsync();
        var bob = await api.PersonAsync("Bob");
        Task<HttpResponseMessage> Post(params string[] q) => bob.PostFoundAsync("Green umbrella", "Large green umbrella with a wooden handle.", questions: q);
        await (await Post()).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Post("  ")).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Post("Question 1?", "Question 2?", "Question 3?", "Question 4?")).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Post("Same one?", "same ONE?")).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        var made = await (await (await Post("Question 1?", "Question 2?", "Question 3?")).ShouldBe(HttpStatusCode.Created)).JsonAsync();
        Assert.Equal(3, made.GetProperty("questions").GetArrayLength());
    }

    [Fact]
    public async Task Every_answer_must_be_judged_as_matching_and_the_claimant_never_sees_the_judgement()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var item = await (await bob.PostFoundAsync("Black leather wallet", "Black leather wallet found on a bench.", questions: ["Which photo is inside?", "Which bank?"])).IdAsync();
        var claim = await (await alice.ClaimAsync(item, answers: ["A black dog", "Not sure"])).IdAsync();

        // The questions are kept as they were asked.
        var answers = (await bob.GetAsync($"/api/claims/{claim}")).GetProperty("answers");
        Assert.Equal(("Which bank?", "Not sure"), (answers[1].GetProperty("question").GetString(), answers[1].GetProperty("answer").GetString()));

        Task<HttpResponseMessage> Accept(params bool?[] m) => bob.PostAsync($"/api/claims/{claim}/accept", new { answerMatches = m });
        await (await bob.PostAsync($"/api/claims/{claim}/accept")).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Accept(true)).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Accept(true, null)).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Accept(true, false)).ShouldBe(HttpStatusCode.Conflict, "answers_do_not_match");
        Assert.Equal("Pending", (await alice.GetAsync($"/api/claims/{claim}")).GetProperty("status").GetString());

        await (await bob.PostAsync($"/api/claims/{claim}/reject", new { answerMatches = new[] { true, false } })).ShouldBe(HttpStatusCode.OK);
        Assert.False((await bob.GetAsync($"/api/claims/{claim}")).GetProperty("answers")[1].GetProperty("matches").GetBoolean());
        foreach (var a in (await alice.GetAsync($"/api/claims/{claim}")).GetProperty("answers").EnumerateArray())
            Assert.Equal(JsonValueKind.Null, a.GetProperty("matches").ValueKind);
        Assert.DoesNotContain("\"matches\":true", (await alice.GetAsync("/api/dashboard")).ToString());
    }

    [Theory]
    [InlineData("SN 1001-a", "Match")]
    [InlineData("SN-9999", "NoMatch")]
    [InlineData(null, "NotGiven")]
    public async Task The_claimants_serial_number_is_compared_but_neither_stored_nor_answered(string? number, string expected)
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var laptop = await (await bob.PostFoundAsync("Grey laptop", "Grey office laptop in a sleeve.", identifier: new { type = "SerialNumber", value = "SN-1001A" }, categoryId: 13)).IdAsync();
        var listing = await alice.GetAsync($"/api/reports/found/{laptop}");
        Assert.True(listing.GetProperty("asksForNumber").GetBoolean());
        Assert.False(listing.GetProperty("hasUniqueIdentifier").GetBoolean());

        var made = await alice.ClaimAsync(laptop, number: number);
        var claim = await made.IdAsync();
        Assert.Equal(JsonValueKind.Null, (await made.JsonAsync()).GetProperty("numberCheck").ValueKind);
        Assert.Equal(expected, (await bob.GetAsync($"/api/claims/{claim}")).GetProperty("numberCheck").GetString());
        var stored = JsonSerializer.Serialize(await api.InDbAsync(db => db.Claims.AsNoTracking().SingleAsync()));
        Assert.DoesNotContain("9999", stored);
        Assert.DoesNotContain("1001", stored);
    }

    [Fact]
    public async Task A_number_cannot_be_compared_when_the_finder_gave_none()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var phone = await (await bob.PostFoundAsync("Blue phone", "Blue phone with a cracked corner.", categoryId: 11)).IdAsync();
        var claim = await (await alice.ClaimAsync(phone, number: "490154203237518")).IdAsync();
        Assert.Equal("NothingToCompare", (await bob.GetAsync($"/api/claims/{claim}")).GetProperty("numberCheck").GetString());
    }

    [Fact]
    public async Task The_receivers_single_use_code_closes_the_report()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice, eve, dan) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"), await api.PersonAsync("Eve"), await api.PersonAsync("Dan"));
        var wallet = await bob.FoundWalletAsync();
        var claim = await (await alice.ClaimAsync(wallet)).IdAsync();
        await (await alice.PostAsync($"/api/claims/{claim}/handover-code")).ShouldBe(HttpStatusCode.Conflict, "no_handover"); // not accepted yet
        await (await bob.AcceptAsync(claim)).ShouldBe(HttpStatusCode.OK);

        await (await bob.PostAsync($"/api/claims/{claim}/handover-code")).ShouldBe(HttpStatusCode.Forbidden); // the finder must not see it
        await (await eve.PostAsync($"/api/claims/{claim}/handover-code")).ShouldBe(HttpStatusCode.NotFound);
        var old = await CodeAsync(alice, claim);
        var code = await CodeAsync(alice, claim);

        // A code of Alice's for another claim does not fit this one.
        var other = await (await dan.PostFoundAsync("Silver ring", "Plain band, engraved.")).IdAsync();
        var otherClaim = await (await alice.ClaimAsync(other)).IdAsync();
        await (await dan.AcceptAsync(otherClaim)).ShouldBe(HttpStatusCode.OK);
        var otherCode = await CodeAsync(alice, otherClaim);

        Task<HttpResponseMessage> Enter(Person p, string c) => p.PostAsync($"/api/claims/{claim}/handover", new { code = c });
        if (old != code) await (await Enter(bob, old)).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        if (otherCode != code) await (await Enter(bob, otherCode)).ShouldBe(HttpStatusCode.BadRequest, "validation_failed");
        await (await Enter(alice, code)).ShouldBe(HttpStatusCode.Forbidden);
        var done = await (await (await Enter(bob, code)).ShouldBe(HttpStatusCode.OK)).JsonAsync();
        Assert.NotNull(done.GetProperty("handedOverAt").GetString());
        await (await Enter(bob, code)).ShouldBe(HttpStatusCode.Conflict, "no_handover");

        Assert.Equal("Recovered", (await bob.GetAsync($"/api/reports/found/{wallet}")).GetProperty("status").GetString());
        Assert.Contains("verified claimant", (await bob.GetAsync($"/api/reports/found/{wallet}/history")).ToString());
        Assert.Equal(1, await api.InDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "claim.handover_confirmed")));
    }

    [Fact]
    public async Task Hand_over_codes_expire_and_cannot_be_guessed()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var claim = await AcceptedAsync(bob, alice);
        Task<HttpResponseMessage> Enter(string c) => bob.PostAsync($"/api/claims/{claim}/handover", new { code = c });
        var code = await CodeAsync(alice, claim);
        for (var i = 0; i < 5; i++) await (await Enter("wrong" + i)).ShouldBe(HttpStatusCode.BadRequest);
        await (await Enter(code)).ShouldBe(HttpStatusCode.BadRequest); // used up by the wrong guesses
        code = await CodeAsync(alice, claim);
        api.Clock.Advance(TimeSpan.FromMinutes(61));
        await (await Enter(code)).ShouldBe(HttpStatusCode.BadRequest);
        await (await Enter(await CodeAsync(alice, claim))).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task On_a_lost_report_the_reporter_shows_the_code_and_the_finder_enters_it()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (owner, finder) = (await api.PersonAsync("Owner"), await api.PersonAsync("Finder"));
        var lost = await (await owner.PostLostAsync("Red scarf", "Woollen scarf with fringes.")).IdAsync();
        var claim = await (await finder.PostAsync("/api/claims", new { itemType = "Lost", itemId = lost, message = "I found a red scarf by the station." })).IdAsync();
        await (await owner.AcceptAsync(claim, answers: 0)).ShouldBe(HttpStatusCode.OK);
        await (await finder.PostAsync($"/api/claims/{claim}/handover-code")).ShouldBe(HttpStatusCode.Forbidden);
        var code = await CodeAsync(owner, claim);
        await (await finder.PostAsync($"/api/claims/{claim}/handover", new { code })).ShouldBe(HttpStatusCode.OK);
        Assert.Equal("Recovered", (await owner.GetAsync($"/api/reports/lost/{lost}")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task People_can_write_to_each_other_without_sharing_any_contact_details()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice, eve) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"), await api.PersonAsync("Eve"));
        var wallet = await bob.FoundWalletAsync();
        var claim = await (await alice.ClaimAsync(wallet, share: "InApp")).IdAsync();
        Task<HttpResponseMessage> Send(Person p, string body) => p.PostAsync($"/api/claims/{claim}/messages", new { body });
        await (await Send(alice, "Hello?")).ShouldBe(HttpStatusCode.Forbidden); // not accepted yet
        await (await bob.AcceptAsync(claim)).ShouldBe(HttpStatusCode.OK);

        var alicesDetails = (await bob.GetAsync($"/api/claims/{claim}/contact")).GetProperty("claimant");
        Assert.Equal(JsonValueKind.Null, alicesDetails.GetProperty("email").ValueKind);
        Assert.Equal(JsonValueKind.Null, alicesDetails.GetProperty("phone").ValueKind);

        await (await Send(alice, "Library desk at noon?")).ShouldBe(HttpStatusCode.Created);
        await (await Send(alice, "I wear a red hat.")).ShouldBe(HttpStatusCode.Created);
        await (await Send(eve, "Me too")).ShouldBe(HttpStatusCode.NotFound);
        await (await eve.Http.GetAsync($"/api/claims/{claim}/messages")).ShouldBe(HttpStatusCode.NotFound);
        var thread = await bob.GetAsync($"/api/claims/{claim}/messages");
        Assert.Equal(["Library desk at noon?", "I wear a red hat."], thread.EnumerateArray().Select(m => m.GetProperty("body").GetString()));
        Assert.False(thread[0].GetProperty("mine").GetBoolean());
        var notices = await api.InDbAsync(db => db.Notifications.Where(n => n.UserId == bob.Id && n.Type == NotificationType.ClaimMessage).ToListAsync());
        Assert.DoesNotContain("noon", Assert.Single(notices).Message);

        await (await bob.PostAsync($"/api/claims/{claim}/release")).ShouldBe(HttpStatusCode.OK);
        await (await Send(alice, "Why?")).ShouldBe(HttpStatusCode.Forbidden);
        await (await bob.Http.DeleteAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.NoContent);
        Assert.Equal(0, await api.InDbAsync(db => db.ClaimMessages.CountAsync()));
    }

    [Fact]
    public async Task Messages_are_capped_and_removed_after_the_sharing_period()
    {
        await using var api = await new ApiFixture(("Abuse:MaxMessagesPerClaimPerDay", "2")).StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"));
        var claim = await AcceptedAsync(bob, alice);
        var sent = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => alice.PostAsync($"/api/claims/{claim}/messages", new { body = $"Message {i}" })));
        Assert.Equal(2, sent.Count(r => r.StatusCode == HttpStatusCode.Created));

        await (await bob.PostAsync($"/api/claims/{claim}/release")).ShouldBe(HttpStatusCode.OK);
        api.Clock.Advance(TimeSpan.FromDays(13));
        await RetentionAsync(api);
        Assert.Equal(2, await api.InDbAsync(db => db.ClaimMessages.CountAsync()));
        api.Clock.Advance(TimeSpan.FromDays(2));
        await RetentionAsync(api);
        Assert.Equal(0, await api.InDbAsync(db => db.ClaimMessages.CountAsync()));
    }

    [Fact]
    public async Task Only_a_verified_phone_number_is_shared()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice", phoneVerified: false));
        var first = await AcceptedAsync(bob, alice);
        Assert.Equal(JsonValueKind.Null, (await bob.GetAsync($"/api/claims/{first}/contact")).GetProperty("claimant").GetProperty("phone").ValueKind);
        Assert.False((await bob.GetAsync($"/api/claims/{first}")).GetProperty("claimantHistory").GetProperty("phoneVerified").GetBoolean());

        await LinkAsync(api, alice, "alice-uid");
        string Token(string uid, string? phone) => api.Firebase.Token(new FirebaseIdentity(uid, alice.Email, true, phone, null, "phone", api.Clock.GetUtcNow()));
        Task<HttpResponseMessage> Verify(string token) => alice.PostAsync("/api/account/phone/verify", new { idToken = token });
        await (await Verify(Token("someone-else", "+9779811111111"))).ShouldBe(HttpStatusCode.BadRequest);
        await (await Verify(Token("alice-uid", null))).ShouldBe(HttpStatusCode.BadRequest);
        var profile = await (await (await Verify(Token("alice-uid", "+9779811111111"))).ShouldBe(HttpStatusCode.OK)).JsonAsync();
        Assert.True(profile.GetProperty("phoneVerified").GetBoolean());

        var ring = await (await bob.PostFoundAsync("Silver ring", "Plain band, engraved.")).IdAsync();
        var second = await (await alice.ClaimAsync(ring)).IdAsync();
        await (await bob.AcceptAsync(second)).ShouldBe(HttpStatusCode.OK);
        Assert.Equal("+9779811111111", (await bob.GetAsync($"/api/claims/{second}/contact")).GetProperty("claimant").GetProperty("phone").GetString());

        // Writing the same number differently keeps it verified; a different one does not.
        async Task<bool> Save(string phone) => (await (await (await alice.Http.PutAsJsonAsync("/api/account", new { fullName = "Alice Tester", phoneNumber = phone })).ShouldBe(HttpStatusCode.OK)).JsonAsync()).GetProperty("phoneVerified").GetBoolean();
        Assert.True(await Save("+977 981-1111111"));
        Assert.False(await Save("+977 982-2222222"));
    }

    [Fact]
    public async Task Photos_of_documents_are_shown_only_to_an_accepted_claimant()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, alice, eve) = (await api.PersonAsync("Bob"), await api.PersonAsync("Alice"), await api.PersonAsync("Eve"));
        var card = await (await bob.PostFoundAsync("Student card", "Student card found near the canteen.", categoryId: 24)).IdAsync();
        var wallet = await bob.FoundWalletAsync();
        var cardPhoto = await PhotoAsync(bob, card);
        await PhotoAsync(bob, wallet);

        var seen = await eve.GetAsync($"/api/reports/found/{card}");
        Assert.Equal(0, seen.GetProperty("images").GetArrayLength());
        Assert.True(seen.GetProperty("photosHidden").GetBoolean());
        await (await eve.Http.GetAsync(cardPhoto)).ShouldBe(HttpStatusCode.NotFound); // knowing the address does not help
        var results = (await eve.GetAsync("/api/search")).GetProperty("items").EnumerateArray().ToDictionary(r => r.GetProperty("id").GetInt32(), r => r.GetProperty("thumbnailUrl").GetString());
        Assert.Null(results[card]);
        Assert.NotNull(results[wallet]);
        Assert.Equal(1, (await eve.GetAsync($"/api/reports/found/{wallet}")).GetProperty("images").GetArrayLength());

        var claim = await (await alice.ClaimAsync(card)).IdAsync();
        await (await alice.Http.GetAsync(cardPhoto)).ShouldBe(HttpStatusCode.NotFound);
        await (await bob.AcceptAsync(claim)).ShouldBe(HttpStatusCode.OK);
        await (await alice.Http.GetAsync(cardPhoto)).ShouldBe(HttpStatusCode.OK);
        Assert.Equal(1, (await alice.GetAsync($"/api/reports/found/{card}")).GetProperty("images").GetArrayLength());
        await (await eve.Http.GetAsync(cardPhoto)).ShouldBe(HttpStatusCode.NotFound);
        await (await bob.Http.GetAsync(cardPhoto)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task New_accounts_have_lower_limits_for_a_day()
    {
        await using var api = await new ApiFixture(("Abuse:ProbationMaxReportsPerDay", "1"), ("Abuse:ProbationMaxPendingClaims", "1")).StartAsync();
        var (bob, eve) = (await api.PersonAsync("Bob"), await api.PersonAsync("Eve", newAccount: true));
        var wallet = await bob.FoundWalletAsync();
        var ring = await (await bob.PostFoundAsync("Silver ring", "Plain band, engraved.")).IdAsync();

        await (await eve.PostLostAsync("Red scarf", "Woollen scarf with fringes.")).ShouldBe(HttpStatusCode.Created);
        await (await eve.PostLostAsync("Yellow bottle", "Metal flask with stickers.")).ShouldBe(HttpStatusCode.Conflict, "report_daily_limit");
        await (await eve.ClaimAsync(wallet)).ShouldBe(HttpStatusCode.Created);
        await (await eve.ClaimAsync(ring)).ShouldBe(HttpStatusCode.Conflict, "claim_limit");
        api.Clock.Advance(TimeSpan.FromHours(25));
        using var scope = api.Services.CreateScope(); // the access token has expired by now, so call the service directly
        var claims = scope.ServiceProvider.GetRequiredService<FindBack.Application.Claims.ClaimService>();
        await claims.CreateAsync(eve.Id, new() { ItemType = ItemType.Found, ItemId = ring, Message = "This is the ring that I lost last week.", Answers = ["Engraved"] }, CancellationToken.None);
    }

    [Fact]
    public async Task Moderators_see_reported_claims_and_can_end_a_fraudulent_one()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (bob, mallory, admin) = (await api.PersonAsync("Bob"), await api.PersonAsync("Mallory"), await api.PersonAsync("Admin", admin: true));
        var wallet = await bob.FoundWalletAsync();
        var claim = await (await mallory.ClaimAsync(wallet)).IdAsync();
        await (await bob.AcceptAsync(claim)).ShouldBe(HttpStatusCode.OK);
        await (await mallory.PostAsync($"/api/claims/{claim}/messages", new { body = "Send it by post, I will pay." })).ShouldBe(HttpStatusCode.Created);

        // Private messages stay private until one of the two asks for help.
        await (await admin.Http.GetAsync($"/api/admin/claims/{claim}/messages")).ShouldBe(HttpStatusCode.Forbidden);
        await (await bob.PostAsync($"/api/claims/{claim}/report", new { reason = "Refuses to meet and wants it posted" })).ShouldBe(HttpStatusCode.OK);
        await (await bob.PostAsync($"/api/claims/{claim}/report", new { reason = "Again" })).ShouldBe(HttpStatusCode.Conflict, "already_reported");
        Assert.DoesNotContain("Refuses to meet", (await mallory.GetAsync($"/api/claims/{claim}")).ToString());

        Assert.Equal(1, (await admin.GetAsync("/api/admin/stats")).GetProperty("reportedClaims").GetInt32());
        var row = (await admin.GetAsync("/api/admin/claims?reportedOnly=true")).GetProperty("items")[0];
        Assert.Equal((claim, mallory.Id, false), (row.GetProperty("id").GetInt32(), row.GetProperty("claimantId").GetGuid(), row.GetProperty("reportedByClaimant").GetBoolean()));
        Assert.Equal(1, (await admin.GetAsync($"/api/admin/claims/{claim}/messages")).GetArrayLength());
        Assert.Equal(1, await api.InDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "claim.messages_read" && a.ActorUserId == admin.Id)));

        await (await bob.PostAsync($"/api/admin/claims/{claim}/review", new { fraudulent = true, note = "Scam" })).ShouldBe(HttpStatusCode.Forbidden);
        await (await admin.PostAsync($"/api/admin/claims/{claim}/review", new { fraudulent = true, note = "Scam pattern" })).ShouldBe(HttpStatusCode.NoContent);
        await (await mallory.Http.GetAsync($"/api/claims/{claim}/contact")).ShouldBe(HttpStatusCode.Forbidden);
        await (await mallory.ClaimAsync(wallet)).ShouldBe(HttpStatusCode.Conflict, "claim_attempts_used");
        Assert.Equal("Active", (await bob.GetAsync($"/api/reports/found/{wallet}")).GetProperty("status").GetString());
        Assert.Equal(0, (await admin.GetAsync("/api/admin/claims?reportedOnly=true")).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await admin.GetAsync($"/api/admin/claims?claimantId={mallory.Id}")).GetProperty("totalCount").GetInt32());
        Assert.Equal(1, (await admin.GetAsync($"/api/admin/claims?itemType=Found&itemId={wallet}")).GetProperty("totalCount").GetInt32());

        // The next finder is warned.
        var ring = await (await bob.PostFoundAsync("Silver ring", "Plain band, engraved.")).IdAsync();
        var next = await (await mallory.ClaimAsync(ring)).IdAsync();
        Assert.Equal(1, (await bob.GetAsync($"/api/claims/{next}")).GetProperty("claimantHistory").GetProperty("claimsFraudulent").GetInt32());
    }

    [Fact]
    public async Task Deleting_a_report_does_not_destroy_the_evidence_of_a_reported_claim()
    {
        await using var api = await new ApiFixture().StartAsync();
        var (scammer, alice, admin) = (await api.PersonAsync("Scammer"), await api.PersonAsync("Alice"), await api.PersonAsync("Admin", admin: true));
        var wallet = await scammer.FoundWalletAsync();
        var claim = await (await alice.ClaimAsync(wallet)).IdAsync();
        await (await scammer.AcceptAsync(claim)).ShouldBe(HttpStatusCode.OK);
        await (await scammer.PostAsync($"/api/claims/{claim}/messages", new { body = "Pay me first." })).ShouldBe(HttpStatusCode.Created);
        await (await alice.PostAsync($"/api/claims/{claim}/report", new { reason = "Asks for money" })).ShouldBe(HttpStatusCode.OK);
        await (await scammer.Http.DeleteAsync($"/api/reports/found/{wallet}")).ShouldBe(HttpStatusCode.NoContent);
        await RetentionAsync(api);
        Assert.Equal(1, (await admin.GetAsync($"/api/admin/claims/{claim}/messages")).GetArrayLength());
        await (await admin.PostAsync($"/api/admin/claims/{claim}/review", new { fraudulent = false, note = "The finder was the problem" })).ShouldBe(HttpStatusCode.NoContent);
        await RetentionAsync(api);
        Assert.Equal(0, await api.InDbAsync(db => db.ClaimMessages.CountAsync()));
    }

    private static async Task<int> AcceptedAsync(Person finder, Person claimant)
    {
        var claim = await (await claimant.ClaimAsync(await finder.FoundWalletAsync())).IdAsync();
        await (await finder.AcceptAsync(claim)).ShouldBe(HttpStatusCode.OK);
        return claim;
    }

    private static async Task<string> CodeAsync(Person p, int claim) =>
        (await (await (await p.PostAsync($"/api/claims/{claim}/handover-code")).ShouldBe(HttpStatusCode.OK)).JsonAsync()).GetProperty("code").GetString()!;

    private static async Task<string> PhotoAsync(Person p, int found)
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var file = new ByteArrayContent(png) { Headers = { ContentType = new MediaTypeHeaderValue("image/png") } };
        var r = await p.Http.PostAsync($"/api/reports/found/{found}/images", new MultipartFormDataContent { { file, "file", "photo.png" } });
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return (await r.JsonAsync()).GetProperty("url").GetString()!;
    }

    private static async Task RetentionAsync(ApiFixture api)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RetentionService>().RunAsync(CancellationToken.None);
    }

    private static async Task LinkAsync(ApiFixture api, Person p, string uid)
    {
        using var scope = api.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(p.Id.ToString());
        Assert.True((await users.AddLoginAsync(user!, new UserLoginInfo(AuthService.FirebaseProvider, uid, "Firebase"))).Succeeded);
    }
}
