using System.ComponentModel.DataAnnotations;
using FindBack.Application.Claims;
using FindBack.Domain;

namespace FindBack.Application.Admin;

public sealed record AdminUserDto(
    Guid Id, string FullName, string Email, string? PhoneNumber, AccountState AccountState, bool EmailVerified,
    IReadOnlyList<string> Roles, DateTime CreatedAt, string? DeactivationReason, int LostReports, int FoundReports);

public sealed record ReasonRequest
{
    [Required, StringLength(300, MinimumLength = 3)] public string Reason { get; init; } = string.Empty;
}

public sealed record AdminReportDto(
    ItemType Type, int Id, string Title, string CategoryName, ReportStatusCode Status, DateOnly EventDate, Guid OwnerId,
    string OwnerName, int PendingFlags, int ImageCount, DateTime CreatedAt, bool IsDeleted);

public sealed record CategoryUpsertRequest
{
    [Required, StringLength(80, MinimumLength = 2)] public string Name { get; init; } = string.Empty;
    [StringLength(300)] public string? Description { get; init; }
    public int? ParentId { get; init; }
    public bool IsActive { get; init; } = true;
    [Range(0, 10000)] public int SortOrder { get; init; }
}

public sealed record LocationUpsertRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; init; } = string.Empty;
    [StringLength(120)] public string? AreaOrCity { get; init; }
    [Range(-90, 90)] public double? Latitude { get; init; }
    [Range(-180, 180)] public double? Longitude { get; init; }
}

public sealed record AdminFlagDto(
    int Id, ItemType ItemType, int ItemId, string ItemTitle, FlagReason Reason, string Details, FlagReviewStatus ReviewStatus,
    string? ReviewOutcome, DateTime CreatedAt, DateTime? ReviewedAt, ReportStatusCode ItemStatus);

public sealed record AdminClaimDto(
    int Id, ItemType ItemType, int ItemId, string ItemTitle, ClaimStatus Status, DateTime CreatedAt,
    Guid ClaimantId, string ClaimantName, string ClaimantEmail, AccountState ClaimantState, bool ClaimantPhoneVerified, DateTime ClaimantSince,
    int ClaimantClaims, int ClaimantRejected, int ClaimantFraudulent, Guid ReporterId, string ReporterName,
    string Message, IReadOnlyList<ClaimAnswerDto> Answers, IdentifierCheck NumberCheck, DateTime? HandedOverAt,
    DateTime? ReportedAt, bool ReportedByClaimant, string? ReportReason, DateTime? ModeratedAt, string? ModerationNote, bool IsFraudulent);

/// <summary>A message as moderators see it, on a claim that one of the two people reported.</summary>
public sealed record AdminClaimMessageDto(bool FromClaimant, string Body, DateTime CreatedAt);

public sealed record ClaimReviewRequest
{
    public bool Fraudulent { get; init; }
    [Required, StringLength(500, MinimumLength = 3)] public string Note { get; init; } = string.Empty;
}

public sealed record FlagReviewRequest
{
    public FlagReviewStatus Outcome { get; init; }
    [Required, StringLength(500, MinimumLength = 3)] public string Note { get; init; } = string.Empty;
    /// <summary>When upholding, also remove the report from the platform.</summary>
    public bool RemoveReport { get; init; }
}

public sealed record StatsDto(
    int TotalUsers, int ActiveUsers, int PendingVerificationUsers, int DeactivatedUsers,
    int OpenLostReports, int OpenFoundReports, int RecoveredReports, int RemovedReports,
    int ActiveMatches, int ConfirmedMatches, int PendingClaims, int AcceptedClaims, int ReportedClaims, int PendingFlags,
    int FailedJobs, int PendingJobs, IReadOnlyList<DailyCountDto> ReportsLast30Days);

public sealed record DailyCountDto(DateOnly Date, int Lost, int Found);

public sealed record AuditLogDto(long Id, Guid? ActorUserId, string? ActorName, string Action, string EntityType, string EntityId, string? Details, DateTime Timestamp);

public sealed record JobDto(long Id, string JobType, string Payload, JobStatus Status, int Attempts, DateTime CreatedAt, DateTime NextAttemptAt, DateTime? CompletedAt, string? LastError);

public sealed record MatchingSettingsDto
{
    [Range(0, 1)] public double TextWeight { get; init; }
    [Range(0, 1)] public double CategoryWeight { get; init; }
    [Range(0, 1)] public double LocationWeight { get; init; }
    [Range(0, 1)] public double AttributeWeight { get; init; }
    [Range(0, 1)] public double DateWeight { get; init; }
    [Range(0, 1)] public double Threshold { get; init; }
    [Range(1, 3650)] public int DateWindowDays { get; init; }
    [Range(0, 60)] public int DateToleranceDays { get; init; }
    [Range(0.01, 1000)] public double LocationRadiusKm { get; init; }
    [Range(0, 1)] public double RelatedCategoryScore { get; init; }
    [Range(1, 200)] public int MaxCandidatesPerReport { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public string? Version { get; init; }
}
