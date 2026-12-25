using System.ComponentModel.DataAnnotations;
using FindBack.Application.Common;
using FindBack.Application.Reports;
using FindBack.Application.Security;
using FindBack.Application.Services;
using FindBack.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Claims;

public sealed record CreateClaimRequest
{
    public ItemType ItemType { get; init; }
    [Range(1, int.MaxValue)] public int ItemId { get; init; }
    public int? MatchId { get; init; }
    [Required, StringLength(1000, MinimumLength = 20, ErrorMessage = "Describe why you believe this is your item (at least 20 characters).")]
    public string Message { get; init; } = string.Empty;
    /// <summary>Answers to the finder's questions, in the same order.</summary>
    public IReadOnlyList<string> Answers { get; init; } = [];
    /// <summary>Serial, IMEI or document number, compared with the one on the found report and then forgotten.</summary>
    [StringLength(80)] public string? Number { get; init; }
    /// <summary>What to share with the reporter if the claim is accepted.</summary>
    public ContactMethod ContactMethod { get; init; } = ContactMethod.InApp;
}

public sealed record ClaimDecisionRequest
{
    /// <summary>For each answer, whether it fits the item. Accepting needs a yes for every one.</summary>
    public IReadOnlyList<bool?>? AnswerMatches { get; init; }
    [StringLength(500)] public string? Note { get; init; }
}

public sealed record ClaimDto(
    int Id, ItemType ItemType, int ItemId, string ItemTitle, ClaimStatus Status, string Message,
    IReadOnlyList<ClaimAnswerDto> Answers, IdentifierCheck? NumberCheck, string? ResponseNote, DateTime CreatedAt, DateTime? RespondedAt, bool IAmClaimant,
    string? ClaimantFirstName, int? MatchId, DateTime? HandedOverAt)
{
    public ClaimantHistoryDto? ClaimantHistory { get; init; }
    /// <summary>The caller receives the item, so they show the hand-over code.</summary>
    public bool ShowsHandoverCode { get; init; }
    /// <summary>The caller hands the item over, so they enter the code.</summary>
    public bool EntersHandoverCode { get; init; }
    /// <summary>The caller asked the moderators to look at this claim.</summary>
    public bool ReportedByMe { get; init; }
}

/// <param name="Matches">The finder's judgement; always null for the claimant.</param>
public sealed record ClaimAnswerDto(string Question, string Answer, bool? Matches);

public sealed record HandoverCodeDto(string Code, DateTime ExpiresAt);

public sealed record HandoverRequest
{
    [Required, StringLength(20)] public string Code { get; init; } = string.Empty;
}

public sealed record ReportClaimRequest
{
    [Required, StringLength(500, MinimumLength = 5)] public string Reason { get; init; } = string.Empty;
}

public sealed record SendMessageRequest
{
    [Required, StringLength(1000, MinimumLength = 1)] public string Body { get; init; } = string.Empty;
}

public sealed record ClaimMessageDto(long Id, bool Mine, string Body, DateTime CreatedAt);

/// <summary>What the reporter sees about a claimant when deciding: how they have claimed before, here and elsewhere.</summary>
public sealed record ClaimantHistoryDto(DateTime MemberSince, bool PhoneVerified, int ClaimsMade, int ClaimsAccepted, int ClaimsRejected,
    int ClaimsFraudulent, int HandoversConfirmed, int OtherOpenClaims,
    IReadOnlyList<EarlierClaimDto> EarlierOnThisReport);

public sealed record EarlierClaimDto(int Id, ClaimStatus Status, IReadOnlyList<ClaimAnswerDto> Answers, DateTime CreatedAt);

public sealed record ContactPartyDto(string Name, string? Email, string? Phone, ContactMethod PreferredContactMethod);

public sealed record ContactExchangeDto(int ClaimId, ContactPartyDto ReportOwner, ContactPartyDto Claimant, string Reminder);

/// <summary>
/// Claim and contact-initiation workflow (FR-12). Contact details are revealed to the two parties only after the
/// report owner accepts a claim; the platform never verifies ownership or performs handover.
/// </summary>
public sealed class ClaimService(
    IAppDbContext db,
    ReportLifecycleService lifecycle,
    NotificationService notifications,
    AuditService audit,
    JobQueue jobs,
    UserWriteLock writeLock,
    IdentifierProtector identifiers,
    OneTimeCodeService codes,
    IOptions<AbuseOptions> abuse,
    TimeProvider clock)
{
    public const string OwnershipReminder =
        "FindBack does not verify ownership and does not handle items. Before handing anything over, ask the other person to describe details " +
        "that are not on the public listing, meet in a safe public place or use an official lost-property desk, and never send money.";

    public async Task<ClaimDto> CreateAsync(Guid userId, CreateClaimRequest req, CancellationToken ct)
    {
        if (!Enum.IsDefined(req.ItemType)) throw AppException.Validation(nameof(req.ItemType), "Choose a valid report type.");
        using var _ = await writeLock.AcquireAsync(userId, ct);
        var report = await lifecycle.FindAsync(req.ItemType, req.ItemId, ct: ct) ?? throw AppException.NotFound("The report");
        if (!report.IsPubliclyVisible) throw AppException.NotFound("The report");
        if (report.UserId == userId) throw AppException.BadRequest("own_report", "You cannot submit a claim on your own report.");

        if (!Enum.IsDefined(req.ContactMethod)) throw AppException.Validation(nameof(req.ContactMethod), "Choose what to share.");

        var questions = (report as FoundItem)?.Questions ?? [];
        if (req.Answers.Count != questions.Count && questions.Count > 0 || questions.Count > 0 && req.Answers.Any(string.IsNullOrWhiteSpace))
            throw AppException.Validation(nameof(req.Answers), "Answer every question from the finder.");
        if (req.Answers.Any(a => a?.Length > 500)) throw AppException.Validation(nameof(req.Answers), "Keep each answer under 500 characters.");
        var numberCheck = CheckNumber(report, req.Number);

        var now = clock.GetUtcNow().UtcDateTime;
        var earlier = await ClaimsFor(req.ItemType, req.ItemId).AsNoTracking().Where(c => c.ClaimantUserId == userId).ToListAsync(ct);
        switch (ClaimPolicy.Check(earlier, abuse.Value, now))
        {
            case (ClaimEligibility.AlreadyOpen, _):
                throw AppException.Conflict("claim_exists", "You already have an open claim on this report.");
            case (ClaimEligibility.AttemptsUsed, _):
                throw AppException.Conflict("claim_attempts_used", "You cannot claim this report again.");
            case (ClaimEligibility.CoolingDown, { } retryAt):
                throw AppException.Conflict("claim_cooldown",
                    $"Your last claim on this report was not accepted. You can try once more in about {Math.Ceiling((retryAt - now).TotalHours)} hours.");
        }

        var joined = await db.Users.Where(u => u.Id == userId).Select(u => u.CreatedAt).FirstAsync(ct);
        var limit = abuse.Value.OnProbation(joined, now) ? Math.Min(abuse.Value.ProbationMaxPendingClaims, abuse.Value.MaxPendingClaimsPerUser) : abuse.Value.MaxPendingClaimsPerUser;
        if (await db.Claims.CountAsync(c => c.ClaimantUserId == userId && c.Status == ClaimStatus.Pending, ct) >= limit)
            throw AppException.Conflict("claim_limit", "You have too many claims waiting for an answer. Wait for a reply or withdraw one first.");

        if (req.MatchId is { } matchId)
        {
            var validMatch = await db.Matches.AnyAsync(m => m.Id == matchId &&
                (req.ItemType == ItemType.Found ? m.FoundItemId == req.ItemId : m.LostItemId == req.ItemId), ct);
            if (!validMatch) throw AppException.Validation(nameof(req.MatchId), "The match does not belong to this report.");
        }

        var claim = new Claim
        {
            LostItemId = req.ItemType == ItemType.Lost ? report.Id : null,
            FoundItemId = req.ItemType == ItemType.Found ? report.Id : null,
            ClaimantUserId = userId,
            MatchId = req.MatchId,
            Message = req.Message.Trim(),
            Answers = questions.Select((q, i) => new ClaimAnswer { Question = q, Answer = req.Answers[i].Trim() }).ToList(),
            IdentifierCheck = numberCheck,
            ContactMethod = req.ContactMethod,
            Status = ClaimStatus.Pending,
            CreatedAt = now
        };
        db.Claims.Add(claim);
        await db.SaveChangesAsync(ct);

        await notifications.AddAsync(report.UserId, NotificationType.ClaimSubmitted,
            req.ItemType == ItemType.Found ? "Someone believes they own an item you found" : "Someone may have found your item",
            $"A new response was submitted for \"{ReportLifecycleService.Truncate(report.Title)}\". Review it before sharing contact details." +
            (earlier.Count > 0 ? " This person has claimed this report before." : ""),
            $"claim-submitted:{claim.Id}", "Claim", claim.Id.ToString(), ct);
        audit.Record(userId, "claim.submitted", "Claim", claim.Id.ToString());
        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
        return await GetAsync(claim.Id, userId, ct);
    }

    public async Task<IReadOnlyList<ClaimDto>> ForReportAsync(ItemType type, int id, Guid ownerId, CancellationToken ct)
    {
        var report = await lifecycle.FindAsync(type, id, ct: ct);
        if (report is null || report.UserId != ownerId) throw AppException.NotFound("The report");
        return await ProjectAsync(ClaimsFor(type, id).OrderByDescending(c => c.CreatedAt), ownerId, ct);
    }

    /// <summary>Claims the user submitted, plus claims received on the user's reports.</summary>
    public async Task<IReadOnlyList<ClaimDto>> ForUserAsync(Guid userId, CancellationToken ct)
    {
        var myLost = db.LostItems.Where(r => r.UserId == userId).Select(r => (int?)r.Id);
        var myFound = db.FoundItems.Where(r => r.UserId == userId).Select(r => (int?)r.Id);
        var claims = db.Claims
            .Where(c => c.ClaimantUserId == userId || myLost.Contains(c.LostItemId) || myFound.Contains(c.FoundItemId))
            .OrderByDescending(c => c.CreatedAt).Take(100);
        return await ProjectAsync(claims, userId, ct);
    }

    /// <summary>Loads claims with their report titles and claimant names in one query (the desk shows up to 100).</summary>
    private async Task<IReadOnlyList<ClaimDto>> ProjectAsync(IQueryable<Claim> claims, Guid viewerId, CancellationToken ct)
    {
        var rows = await claims.AsNoTracking().Select(c => new
        {
            Claim = c,
            Title = c.LostItem != null ? c.LostItem.Title : c.FoundItem!.Title,
            ClaimantName = db.Users.Where(u => u.Id == c.ClaimantUserId).Select(u => u.FullName).FirstOrDefault()
        }).ToListAsync(ct);

        return rows.Select(r =>
        {
            var isClaimant = r.Claim.ClaimantUserId == viewerId;
            return ToDto(r.Claim, r.Title, isClaimant, isClaimant ? null : FirstName(r.ClaimantName));
        }).ToList();
    }

    private static string? FirstName(string? fullName) => fullName?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

    private static ClaimDto ToDto(Claim c, string title, bool isClaimant, string? firstName) =>
        new(c.Id, c.ItemType, c.ItemId, title, c.Status, c.Message, Answers(c, isClaimant), isClaimant ? null : c.IdentifierCheck, c.ResponseNote,
            c.CreatedAt, c.RespondedAt, isClaimant, firstName, c.MatchId, c.HandedOverAt);

    private static List<ClaimAnswerDto> Answers(Claim c, bool forClaimant) =>
        c.Answers.Select(a => new ClaimAnswerDto(a.Question, a.Answer, forClaimant ? null : a.Matches)).ToList();

    /// <summary>Compares the claimant's number with the one on the found report by HMAC. Only the result is kept.</summary>
    private IdentifierCheck CheckNumber(ItemReport report, string? number)
    {
        if (report is not FoundItem) return IdentifierCheck.NotAsked;
        if (string.IsNullOrWhiteSpace(number))
            return report.UniqueIdentifierHash is not null || CategoryRules.AsksForNumber(report.CategoryId) ? IdentifierCheck.NotGiven : IdentifierCheck.NotAsked;
        if (IdentifierProtector.Validate(IdentifierType.Other, number) is { } error) throw AppException.Validation(nameof(CreateClaimRequest.Number), error);
        if (report.UniqueIdentifierHash is null) return IdentifierCheck.NothingToCompare;
        return SecretHasher.FixedTimeEquals(identifiers.Protect(IdentifierType.Other, number).Hash, report.UniqueIdentifierHash)
            ? IdentifierCheck.Match : IdentifierCheck.NoMatch;
    }

    public async Task<ClaimDto> GetAsync(int claimId, Guid userId, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        var isClaimant = claim.ClaimantUserId == userId;
        if (!isClaimant && report.UserId != userId) throw AppException.NotFound("The claim");
        string? firstName = null;
        if (!isClaimant)
            firstName = FirstName(await db.Users.Where(u => u.Id == claim.ClaimantUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct));

        var handover = CanHandOver(claim, report);
        return ToDto(claim, report.Title, isClaimant, firstName) with
        {
            ShowsHandoverCode = handover && ReceiverOf(claim, report) == userId,
            EntersHandoverCode = handover && ReceiverOf(claim, report) != userId,
            ReportedByMe = claim.ReportedByUserId == userId,
            ClaimantHistory = isClaimant ? null : await HistoryAsync(claim, ct)
        };
    }

    private async Task<ClaimantHistoryDto> HistoryAsync(Claim claim, CancellationToken ct)
    {
        var others = await db.Claims.AsNoTracking().Where(c => c.ClaimantUserId == claim.ClaimantUserId && c.Id != claim.Id)
            .ToListAsync(ct);
        var person = await db.Users.AsNoTracking().FirstAsync(u => u.Id == claim.ClaimantUserId, ct);
        var here = others.Where(c => c.LostItemId == claim.LostItemId && c.FoundItemId == claim.FoundItemId).ToList();
        return new ClaimantHistoryDto(person.CreatedAt, person.PhoneNumberConfirmed, others.Count + 1,
            others.Count(c => c.Status == ClaimStatus.Accepted),
            others.Count(c => c.Status == ClaimStatus.Rejected),
            others.Count(c => c.IsFraudulent),
            others.Count(c => c.HandedOverAt != null),
            others.Except(here).Count(c => c.Status is ClaimStatus.Pending or ClaimStatus.Accepted),
            here.OrderByDescending(c => c.CreatedAt).Select(c => new EarlierClaimDto(c.Id, c.Status, Answers(c, forClaimant: false), c.CreatedAt)).ToList());
    }

    public async Task<ClaimDto> AcceptAsync(int claimId, Guid ownerId, ClaimDecisionRequest req, CancellationToken ct)
    {
        var note = req.Note;
        var (claim, report) = await LoadForOwnerDecisionAsync(claimId, ownerId, ct);
        MarkAnswers(claim, req.AnswerMatches);
        if (claim.Answers.Any(a => a.Matches is null))
            throw AppException.Validation(nameof(req.AnswerMatches), "Say for each answer whether it matches the item.");
        if (claim.Answers.Any(a => a.Matches == false))
            throw AppException.Conflict("answers_do_not_match", "You marked an answer as not matching. Reject the claim, or change the mark if the answer is right after all.");
        // One accepted claim at a time: the reporter's contact details go to one person. If that person withdraws,
        // or the reporter releases them, another pending claim can be accepted.
        if (await ClaimsFor(claim.ItemType, claim.ItemId).AnyAsync(c => c.Status == ClaimStatus.Accepted && c.Id != claim.Id, ct))
            throw AppException.Conflict("claim_already_accepted",
                "You have already accepted another claim on this report. Release that claim first if it did not work out.");
        if (report.HiddenPendingReview)
            throw AppException.Conflict("report_under_review", "Moderators are reviewing this report. You can accept claims again once they have finished.");
        var owner = await db.Users.AsNoTracking().FirstAsync(u => u.Id == ownerId, ct);
        var claimant = await db.Users.AsNoTracking().FirstAsync(u => u.Id == claim.ClaimantUserId, ct);
        if (claimant.AccountState != AccountState.Active)
            throw AppException.Conflict("claimant_inactive", "This person's account is no longer active, so the claim cannot be accepted.");
        var now = clock.GetUtcNow().UtcDateTime;
        claim.Status = ClaimStatus.Accepted;
        (claim.SharedOwnerName, claim.SharedOwnerEmail, claim.SharedOwnerPhone) = ContactToShare(owner, report.PreferredContactMethod);
        (claim.SharedClaimantName, claim.SharedClaimantEmail, claim.SharedClaimantPhone) = ContactToShare(claimant, claim.ContactMethod);
        claim.ResponseNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        claim.RespondedAt = now;
        if (report.StatusCode is ReportStatusCode.Active or ReportStatusCode.Matched)
            await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Claimed, ownerId, "Claim accepted", ct);

        await notifications.AddAsync(claim.ClaimantUserId, NotificationType.ClaimAccepted, "Your claim was accepted",
            $"The reporter of \"{ReportLifecycleService.Truncate(report.Title)}\" accepted your claim. Open it to write to them and to get the code for the hand-over.",
            $"claim-accepted:{claim.Id}", "Claim", claim.Id.ToString(), ct);
        audit.Record(ownerId, "claim.accepted", "Claim", claim.Id.ToString());
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index caught a second acceptance made at the same moment.
            throw AppException.Conflict("claim_already_accepted", "Another claim on this report was accepted at the same time. Reload the page.");
        }

        await notifications.FlushPushAsync(ct);
        return await GetAsync(claimId, ownerId, ct);
    }

    /// <summary>The reporter takes back an acceptance (the person did not reply, or could not describe the item).</summary>
    public async Task<ClaimDto> ReleaseAsync(int claimId, Guid ownerId, string? note, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if (report.UserId != ownerId || report.IsDeleted) throw AppException.NotFound("The claim");
        if (claim.Status != ClaimStatus.Accepted) throw AppException.Conflict("claim_not_accepted", "Only an accepted claim can be released.");

        claim.Close(ClaimStatus.Rejected, clock.GetUtcNow().UtcDateTime);
        claim.ResponseNote = string.IsNullOrWhiteSpace(note) ? claim.ResponseNote : note.Trim();
        await notifications.AddAsync(claim.ClaimantUserId, NotificationType.ClaimRejected, "The reporter released your claim",
            $"The reporter of \"{ReportLifecycleService.Truncate(report.Title)}\" no longer accepts your claim, and contact details are no longer shared.",
            $"claim-released:{claim.Id}", "Claim", claim.Id.ToString(), ct);
        await lifecycle.ReopenIfNoAcceptedClaimAsync(report, claim.Id, ownerId, ct);
        audit.Record(ownerId, "claim.released", "Claim", claim.Id.ToString());
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        await notifications.FlushPushAsync(ct);
        return await GetAsync(claimId, ownerId, ct);
    }

    public async Task<ClaimDto> RejectAsync(int claimId, Guid ownerId, ClaimDecisionRequest req, CancellationToken ct)
    {
        var note = req.Note;
        var (claim, report) = await LoadForOwnerDecisionAsync(claimId, ownerId, ct);
        MarkAnswers(claim, req.AnswerMatches);
        claim.Close(ClaimStatus.Rejected, clock.GetUtcNow().UtcDateTime);
        claim.ResponseNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await notifications.AddAsync(claim.ClaimantUserId, NotificationType.ClaimRejected, "Your claim was not accepted",
            $"The reporter of \"{ReportLifecycleService.Truncate(report.Title)}\" did not accept your claim.",
            $"claim-rejected:{claim.Id}", "Claim", claim.Id.ToString(), ct);
        audit.Record(ownerId, "claim.rejected", "Claim", claim.Id.ToString());
        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
        return await GetAsync(claimId, ownerId, ct);
    }

    public async Task<ClaimDto> WithdrawAsync(int claimId, Guid claimantId, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if (claim.ClaimantUserId != claimantId) throw AppException.NotFound("The claim");
        if (claim.Status is not (ClaimStatus.Pending or ClaimStatus.Accepted))
            throw AppException.Conflict("claim_closed", "This claim is already closed.");
        var wasAccepted = claim.Status == ClaimStatus.Accepted;
        claim.Close(ClaimStatus.Withdrawn, clock.GetUtcNow().UtcDateTime);
        if (wasAccepted && !report.IsDeleted)
        {
            await notifications.AddAsync(report.UserId, NotificationType.ReportStatusChanged, "An accepted claim was withdrawn",
                $"The person whose claim you accepted on \"{ReportLifecycleService.Truncate(report.Title)}\" withdrew it. You can accept another claim.",
                $"claim-withdrawn:{claim.Id}", "Claim", claim.Id.ToString(), ct);
            await lifecycle.ReopenIfNoAcceptedClaimAsync(report, claim.Id, claimantId, ct);
        }

        audit.Record(claimantId, "claim.withdrawn", "Claim", claim.Id.ToString());
        await db.SaveChangesAsync(ct);
        jobs.Signal();
        await notifications.FlushPushAsync(ct);
        return await GetAsync(claimId, claimantId, ct);
    }

    /// <summary>Returns both parties' contact details as they were at acceptance — only to those two parties, only for an accepted
    /// claim on a report that still exists, and only for a limited time after the item was marked as returned.</summary>
    public async Task<ContactExchangeDto> GetContactAsync(int claimId, Guid userId, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if (claim.ClaimantUserId != userId && report.UserId != userId) throw AppException.NotFound("The claim");
        EnsureInContact(claim, report);

        var owner = (Name: claim.SharedOwnerName, Email: claim.SharedOwnerEmail, Phone: claim.SharedOwnerPhone);
        var claimant = (Name: claim.SharedClaimantName, Email: claim.SharedClaimantEmail, Phone: claim.SharedClaimantPhone);
        if (owner.Name is null || claimant.Name is null)
        {
            // Accepted before contact details were copied at acceptance.
            owner = ContactToShare(await db.Users.AsNoTracking().FirstAsync(u => u.Id == report.UserId, ct), report.PreferredContactMethod);
            claimant = ContactToShare(await db.Users.AsNoTracking().FirstAsync(u => u.Id == claim.ClaimantUserId, ct), claim.ContactMethod);
        }

        audit.Record(userId, "claim.contact_viewed", "Claim", claim.Id.ToString());
        await db.SaveChangesAsync(ct);
        return new ContactExchangeDto(claim.Id, Party(owner), Party(claimant), OwnershipReminder);

        static ContactPartyDto Party((string? Name, string? Email, string? Phone) p) => new(p.Name!, p.Email, p.Phone,
            (p.Email, p.Phone) switch
            {
                (null, null) => ContactMethod.InApp,
                (_, null) => ContactMethod.Email,
                (null, _) => ContactMethod.Phone,
                _ => ContactMethod.EmailOrPhone
            });
    }

    private void EnsureInContact(Claim claim, ItemReport report)
    {
        if (claim.Status != ClaimStatus.Accepted)
            throw AppException.Forbidden("You can be in contact only after the reporter accepts the claim.");
        if (report.IsDeleted) throw AppException.Forbidden("The report was deleted, so you are no longer in contact.");
        if (report.ClosedAt is { } closed && clock.GetUtcNow().UtcDateTime >= closed.AddDays(abuse.Value.ContactSharingDaysAfterRecovery))
            throw AppException.Forbidden("The item was marked as returned a while ago, so you are no longer in contact.");
    }

    private static void MarkAnswers(Claim claim, IReadOnlyList<bool?>? marks)
    {
        if (marks is null) return;
        if (marks.Count != claim.Answers.Count) throw AppException.Validation(nameof(ClaimDecisionRequest.AnswerMatches), "Mark each answer once.");
        for (var i = 0; i < marks.Count; i++) claim.Answers[i].Matches = marks[i];
    }

    // ---------- Messages ----------

    /// <summary>The conversation, for the two people of the claim. It stays readable after the claim ends, until the clean-up removes it.</summary>
    public async Task<IReadOnlyList<ClaimMessageDto>> MessagesAsync(int claimId, Guid userId, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if ((claim.ClaimantUserId != userId && report.UserId != userId) || report.IsDeleted) throw AppException.NotFound("The claim");
        var latest = await db.ClaimMessages.AsNoTracking().Where(m => m.ClaimId == claimId).OrderByDescending(m => m.Id).Take(200)
            .Select(m => new ClaimMessageDto(m.Id, m.SenderUserId == userId, m.Body, m.CreatedAt)).ToListAsync(ct);
        latest.Reverse();
        return latest;
    }

    public async Task<ClaimMessageDto> SendMessageAsync(int claimId, Guid userId, string body, CancellationToken ct)
    {
        using var _ = await writeLock.AcquireAsync(userId, ct);
        var (claim, report) = await LoadAsync(claimId, ct);
        if (claim.ClaimantUserId != userId && report.UserId != userId) throw AppException.NotFound("The claim");
        EnsureInContact(claim, report);
        if (string.IsNullOrWhiteSpace(body)) throw AppException.Validation(nameof(SendMessageRequest.Body), "Write a message.");
        var now = clock.GetUtcNow().UtcDateTime;
        var since = now.AddDays(-1);
        if (await db.ClaimMessages.CountAsync(m => m.ClaimId == claimId && m.SenderUserId == userId && m.CreatedAt >= since, ct) >= abuse.Value.MaxMessagesPerClaimPerDay)
            throw AppException.Conflict("message_limit", "You have sent a lot of messages here today. Please try again tomorrow.");

        var message = new ClaimMessage { ClaimId = claimId, SenderUserId = userId, Body = body.Trim(), CreatedAt = now };
        db.ClaimMessages.Add(message);
        // One notice per hour and direction, without the text.
        await notifications.AddAsync(claim.ClaimantUserId == userId ? report.UserId : claim.ClaimantUserId, NotificationType.ClaimMessage,
            "New message", $"You have a new message about \"{ReportLifecycleService.Truncate(report.Title)}\".",
            $"claim-message:{claimId}:{now:yyyyMMddHH}", "Claim", claimId.ToString(), ct);
        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
        return new ClaimMessageDto(message.Id, true, message.Body, message.CreatedAt);
    }

    // ---------- Hand-over ----------

    /// <summary>The person who gets the item: the claimant on a found report, the reporter on a lost report.</summary>
    private static Guid ReceiverOf(Claim claim, ItemReport report) => claim.ItemType == ItemType.Found ? claim.ClaimantUserId : report.UserId;

    private static bool CanHandOver(Claim claim, ItemReport report) =>
        claim.Status == ClaimStatus.Accepted && claim.HandedOverAt is null && !report.IsDeleted && ReportStatuses.IsOpen(report.StatusCode);

    /// <summary>
    /// Creates a single-use code for the receiver to show when they meet. It proves to the giver that the person in
    /// front of them is the one whose claim was accepted. A new code replaces the previous one.
    /// </summary>
    public async Task<HandoverCodeDto> CreateHandoverCodeAsync(int claimId, Guid userId, CancellationToken ct)
    {
        var (claim, report) = await LoadHandoverAsync(claimId, userId, ct);
        if (ReceiverOf(claim, report) != userId) throw AppException.Forbidden("Only the person who receives the item gets a code.");
        var minutes = abuse.Value.HandoverCodeMinutes;
        var code = await codes.IssueAsync(userId, OneTimeCodePurpose.Handover, subject: claimId.ToString(), minutes: minutes, ct: ct);
        return new HandoverCodeDto(code, clock.GetUtcNow().UtcDateTime.AddMinutes(minutes));
    }

    /// <summary>The giver enters the receiver's code, which closes the report as returned to the accepted claimant.</summary>
    public async Task<ClaimDto> ConfirmHandoverAsync(int claimId, Guid userId, string code, CancellationToken ct)
    {
        var (claim, report) = await LoadHandoverAsync(claimId, userId, ct);
        var receiver = ReceiverOf(claim, report);
        if (receiver == userId) throw AppException.Forbidden("The person who hands the item over enters the code.");
        if (!await codes.VerifyAsync(receiver, OneTimeCodePurpose.Handover, code, claimId.ToString(), ct))
        {
            audit.Record(userId, "claim.handover_code_wrong", "Claim", claimId.ToString());
            await db.SaveChangesAsync(ct);
            throw AppException.Validation(nameof(code), "That code is wrong or has expired. Ask them to show a new one, and do not hand the item over without it.");
        }

        claim.HandedOverAt = clock.GetUtcNow().UtcDateTime;
        await lifecycle.ChangeStatusAsync(report, ReportStatusCode.Recovered, userId, "Returned to the verified claimant (hand-over code)", ct);
        await notifications.AddAsync(receiver, NotificationType.ReportStatusChanged, "Hand-over confirmed",
            $"The hand-over of \"{ReportLifecycleService.Truncate(report.Title)}\" was confirmed with your code, and the report is closed.",
            $"handover:{claimId}", "Claim", claimId.ToString(), ct);
        audit.Record(userId, "claim.handover_confirmed", "Claim", claimId.ToString());
        await db.SaveChangesAsync(ct);
        await notifications.FlushPushAsync(ct);
        return await GetAsync(claimId, userId, ct);
    }

    private async Task<(Claim, ItemReport)> LoadHandoverAsync(int claimId, Guid userId, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if (claim.ClaimantUserId != userId && report.UserId != userId) throw AppException.NotFound("The claim");
        if (!CanHandOver(claim, report)) throw AppException.Conflict("no_handover", "A hand-over needs an accepted claim on an open report.");
        return (claim, report);
    }

    // ---------- Asking the moderators ----------

    /// <summary>Either of the two people can ask the moderators to look at a claim. They can then also read its messages.</summary>
    public async Task<ClaimDto> ReportAsync(int claimId, Guid userId, string reason, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if (claim.ClaimantUserId != userId && report.UserId != userId) throw AppException.NotFound("The claim");
        if (claim.ReportedAt is not null) throw AppException.Conflict("already_reported", "The moderators have already been asked to look at this claim.");
        claim.ReportedAt = clock.GetUtcNow().UtcDateTime;
        claim.ReportedByUserId = userId;
        claim.ReportReason = reason.Trim();
        claim.ModeratedAt = null;
        audit.Record(userId, "claim.reported", "Claim", claimId.ToString());
        await db.SaveChangesAsync(ct);
        return await GetAsync(claimId, userId, ct);
    }

    private static (string? Name, string? Email, string? Phone) ContactToShare(ApplicationUser u, ContactMethod method) => (
        u.FullName,
        method is ContactMethod.Email or ContactMethod.EmailOrPhone ? u.Email : null,
        // An unverified number may be someone else's.
        u.PhoneNumberConfirmed && (method is ContactMethod.Phone or ContactMethod.EmailOrPhone) ? u.PhoneNumber : null);

    private IQueryable<Claim> ClaimsFor(ItemType type, int id) =>
        type == ItemType.Lost ? db.Claims.Where(c => c.LostItemId == id) : db.Claims.Where(c => c.FoundItemId == id);

    private async Task<(Claim Claim, ItemReport Report)> LoadAsync(int claimId, CancellationToken ct)
    {
        var claim = await db.Claims.FirstOrDefaultAsync(c => c.Id == claimId, ct) ?? throw AppException.NotFound("The claim");
        var report = await lifecycle.FindAsync(claim.ItemType, claim.ItemId, includeDeleted: true, ct) ?? throw AppException.NotFound("The claim");
        return (claim, report);
    }

    private async Task<(Claim, ItemReport)> LoadForOwnerDecisionAsync(int claimId, Guid ownerId, CancellationToken ct)
    {
        var (claim, report) = await LoadAsync(claimId, ct);
        if (report.UserId != ownerId || report.IsDeleted) throw AppException.NotFound("The claim");
        if (claim.Status != ClaimStatus.Pending) throw AppException.Conflict("claim_closed", "This claim has already been answered or closed.");
        if (!ReportStatuses.IsOpen(report.StatusCode)) throw AppException.Conflict("report_closed", "This report is closed.");
        return (claim, report);
    }
}
