using Microsoft.AspNetCore.Identity;

namespace FindBack.Domain;

/// <summary>Registered account holder (ERD "User"). Credentials are held by Firebase Authentication; no password is stored.</summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public AccountState AccountState { get; set; } = AccountState.PendingVerification;
    public DateTime CreatedAt { get; set; }
    public DateTime? DeactivatedAt { get; set; }
    public string? DeactivationReason { get; set; }
    public DateTime? DeletedAt { get; set; }
    /// <summary>Version of the privacy/purpose notice the user accepted at registration.</summary>
    public string ConsentVersion { get; set; } = string.Empty;
    public DateTime ConsentAcceptedAt { get; set; }
}

/// <summary>Controlled list of item categories, optionally grouped under a parent for "related category" scoring.</summary>
public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public List<Category> Children { get; set; } = [];
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>Named place with an area/city and optional coordinates.</summary>
public class Location
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public string? AreaOrCity { get; set; }
    public string NormalizedArea { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Curated (admin-maintained) places appear in suggestions and are shared; a user-entered place belongs to one report.</summary>
    public bool IsCurated { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Reference entity for report states (ERD "Status").</summary>
public class ReportStatus
{
    public int Id { get; set; }
    public string StatusName { get; set; } = string.Empty;
    public string AppliesTo { get; set; } = "Both";
}

/// <summary>Fields shared by lost and found reports. Not an entity itself: LostItem and FoundItem map to separate tables.</summary>
public abstract class ItemReport
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public int? LocationId { get; set; }
    public Location? Location { get; set; }
    /// <summary>Free-text detail about where within the location (e.g. "second floor, near lifts").</summary>
    public string? PlaceDetail { get; set; }
    public int StatusId { get; set; } = (int)ReportStatusCode.Active;
    public ReportStatus? Status { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    // Structured identifying characteristics.
    public string? Color { get; set; }
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string? Material { get; set; }
    public string? Size { get; set; }
    public string? IdentifyingMarks { get; set; }

    /// <summary>Optional sensitive unique identifier, stored only as a keyed HMAC for comparison.</summary>
    public IdentifierType? UniqueIdentifierType { get; set; }
    public string? UniqueIdentifierHash { get; set; }
    /// <summary>Masked hint (last characters) shown only to the report owner.</summary>
    public string? UniqueIdentifierHint { get; set; }

    public ContactMethod PreferredContactMethod { get; set; }

    /// <summary>Normalised search fields maintained by the application on every save.</summary>
    public string SearchTitle { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? ModerationNote { get; set; }
    /// <summary>Set when enough different users flag the report; it stays out of search, matching and claims until a moderator reviews the flags.</summary>
    public bool HiddenPendingReview { get; set; }

    /// <summary>Whether people other than the owner and moderators may see the report.</summary>
    public bool IsPubliclyVisible => !IsDeleted && !HiddenPendingReview && ReportStatuses.IsOpen(StatusCode);

    public ReportStatusCode StatusCode
    {
        get => (ReportStatusCode)StatusId;
        set => StatusId = (int)value;
    }

    public abstract ItemType ItemType { get; }
    public abstract DateOnly EventDate { get; }
}

public class LostItem : ItemReport
{
    public DateOnly LostDate { get; set; }
    public override ItemType ItemType => ItemType.Lost;
    public override DateOnly EventDate => LostDate;
}

public class FoundItem : ItemReport
{
    public DateOnly FoundDate { get; set; }
    public HoldingArrangement HoldingArrangement { get; set; }
    /// <summary>Where the item is currently held (public, e.g. "Library front desk").</summary>
    public string? HoldingLocation { get; set; }
    /// <summary>
    /// Identifying detail deliberately withheld from the public listing so a genuine owner can demonstrate
    /// knowledge of it (proposal §7.3). Visible only to the finder and administrators; never used in matching.
    /// </summary>
    public string? WithheldDetails { get; set; }
    /// <summary>One to three questions every claimant must answer (e.g. "What is engraved on the back?").</summary>
    public List<string> Questions { get; set; } = [];
    public override ItemType ItemType => ItemType.Found;
    public override DateOnly EventDate => FoundDate;
}

/// <summary>Image metadata; the binary lives in the image store. Exactly one of LostItemId / FoundItemId is set.</summary>
public class ItemImage
{
    public Guid Id { get; set; }
    public int? LostItemId { get; set; }
    public LostItem? LostItem { get; set; }
    public int? FoundItemId { get; set; }
    public FoundItem? FoundItem { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public Guid UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; }
    public bool IsRemoved { get; set; }
    public Guid? RemovedByUserId { get; set; }
    public DateTime? RemovedAt { get; set; }
    public string? RemovalReason { get; set; }

    public ItemType ItemType => LostItemId.HasValue ? ItemType.Lost : ItemType.Found;
    public int ItemId => LostItemId ?? FoundItemId ?? 0;
}

/// <summary>Candidate correspondence between one lost and one found report.</summary>
public class Match
{
    public int Id { get; set; }
    public int LostItemId { get; set; }
    public LostItem? LostItem { get; set; }
    public int FoundItemId { get; set; }
    public FoundItem? FoundItem { get; set; }
    public double MatchScore { get; set; }
    public double CategoryScore { get; set; }
    public double TextScore { get; set; }
    public double? LocationScore { get; set; }
    public double DateScore { get; set; }
    public double? AttributeScore { get; set; }
    public bool IdentifierMatch { get; set; }
    /// <summary>Serialised list of user-safe evidence items (no withheld or sensitive values).</summary>
    public string EvidenceJson { get; set; } = "[]";
    public MatchState MatchStatus { get; set; }
    public MatchResponse LostOwnerResponse { get; set; }
    public MatchResponse FoundOwnerResponse { get; set; }
    public DateTime GeneratedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    /// <summary>Hash of the settings used, to show which configuration produced the score.</summary>
    public string SettingsVersion { get; set; } = string.Empty;
}

/// <summary>A claim (or contact request) against a report. Contact is exchanged only once Accepted.</summary>
public class Claim
{
    public int Id { get; set; }
    public int? LostItemId { get; set; }
    public LostItem? LostItem { get; set; }
    public int? FoundItemId { get; set; }
    public FoundItem? FoundItem { get; set; }
    public Guid ClaimantUserId { get; set; }
    public ApplicationUser? Claimant { get; set; }
    public int? MatchId { get; set; }
    public string Message { get; set; } = string.Empty;
    /// <summary>The finder's questions as they were when the claim was made, the answers, and how the finder judged them.</summary>
    public List<ClaimAnswer> Answers { get; set; } = [];
    /// <summary>Result of comparing the claimant's serial, IMEI or document number. The number itself is not stored.</summary>
    public IdentifierCheck IdentifierCheck { get; set; }
    /// <summary>What the claimant agreed to share if the claim is accepted.</summary>
    public ContactMethod ContactMethod { get; set; } = ContactMethod.InApp;
    public ClaimStatus Status { get; set; }
    public string? ResponseNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }

    /// <summary>Set when the giver entered the receiver's single-use code at the hand-over.</summary>
    public DateTime? HandedOverAt { get; set; }

    // One of the two people asked the moderators to look at this claim.
    public DateTime? ReportedAt { get; set; }
    public Guid? ReportedByUserId { get; set; }
    public string? ReportReason { get; set; }
    public DateTime? ModeratedAt { get; set; }
    public string? ModerationNote { get; set; }
    /// <summary>A moderator decided that the claimant was trying to get something that is not theirs.</summary>
    public bool IsFraudulent { get; set; }

    // Contact details as they were when the claim was accepted, so later profile changes are not passed on to
    // someone met once. Erased as soon as the claim ends or the sharing period is over.
    public string? SharedOwnerName { get; set; }
    public string? SharedOwnerEmail { get; set; }
    public string? SharedOwnerPhone { get; set; }
    public string? SharedClaimantName { get; set; }
    public string? SharedClaimantEmail { get; set; }
    public string? SharedClaimantPhone { get; set; }

    public ItemType ItemType => LostItemId.HasValue ? ItemType.Lost : ItemType.Found;
    public int ItemId => LostItemId ?? FoundItemId ?? 0;

    /// <summary>Ends the claim and erases the shared contact details. Every transition out of Pending/Accepted goes through here.</summary>
    public void Close(ClaimStatus status, DateTime now)
    {
        Status = status;
        RespondedAt = now;
        EraseSharedContact();
    }

    public void EraseSharedContact() =>
        SharedOwnerName = SharedOwnerEmail = SharedOwnerPhone = SharedClaimantName = SharedClaimantEmail = SharedClaimantPhone = null;
}

/// <summary>One question and answer of a claim, stored as JSON in the claim row.</summary>
public class ClaimAnswer
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    /// <summary>The finder's judgement; null until decided. Never shown to the claimant, who could otherwise guess answer by answer.</summary>
    public bool? Matches { get; set; }
}

/// <summary>A message between the two people of an accepted claim, so neither has to give out a phone number or address.</summary>
public class ClaimMessage
{
    public long Id { get; set; }
    public int ClaimId { get; set; }
    public Claim? Claim { get; set; }
    public Guid SenderUserId { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class Notification
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? RelatedEntityType { get; set; }
    public string? RelatedEntityId { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>Idempotency key: at most one notification per (UserId, DedupeKey).</summary>
    public string DedupeKey { get; set; } = string.Empty;
}

public class ReportFlag
{
    public int Id { get; set; }
    public Guid ReportedByUserId { get; set; }
    public int? LostItemId { get; set; }
    public LostItem? LostItem { get; set; }
    public int? FoundItemId { get; set; }
    public FoundItem? FoundItem { get; set; }
    public FlagReason Reason { get; set; }
    public string Details { get; set; } = string.Empty;
    public FlagReviewStatus ReviewStatus { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewOutcome { get; set; }
    public DateTime CreatedAt { get; set; }

    public ItemType ItemType => LostItemId.HasValue ? ItemType.Lost : ItemType.Found;
    public int ItemId => LostItemId ?? FoundItemId ?? 0;
}

/// <summary>Audit trail for administrative actions and significant status changes. Never stores report content.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? Details { get; set; }
    public DateTime Timestamp { get; set; }
}

/// <summary>History of report status transitions shown to the owner.</summary>
public class ReportStatusHistory
{
    public long Id { get; set; }
    public ItemType ItemType { get; set; }
    public int ItemId { get; set; }
    public ReportStatusCode? FromStatus { get; set; }
    public ReportStatusCode ToStatus { get; set; }
    public Guid? ChangedByUserId { get; set; }
    public string? Note { get; set; }
    public DateTime ChangedAt { get; set; }
}

public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
}

public class OneTimeCode
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public OneTimeCodePurpose Purpose { get; set; }
    /// <summary>What the code is for, when a person can have several (the claim ID of a hand-over code).</summary>
    public string? Subject { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? ConsumedAt { get; set; }
}

/// <summary>Durable background job (matching runs). Observable and retryable from the admin console.</summary>
public class BackgroundJob
{
    public long Id { get; set; }
    public string JobType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public JobStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Single-row table holding the active matching configuration, editable by administrators.</summary>
public class MatchingConfiguration
{
    public int Id { get; set; } = 1;
    public double TextWeight { get; set; }
    public double CategoryWeight { get; set; }
    public double LocationWeight { get; set; }
    public double AttributeWeight { get; set; }
    public double DateWeight { get; set; }
    public double Threshold { get; set; }
    public int DateWindowDays { get; set; }
    public int DateToleranceDays { get; set; }
    public double LocationRadiusKm { get; set; }
    public double RelatedCategoryScore { get; set; }
    public int MaxCandidatesPerReport { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}
