using System.ComponentModel.DataAnnotations;
using FindBack.Domain;

namespace FindBack.Application.Reports;

/// <summary>A place chosen from the suggestions (LocationId) or typed by the user (Name/Area, optional coordinates).</summary>
public sealed record PlaceInput
{
    public int? LocationId { get; init; }
    [StringLength(120)] public string? Name { get; init; }
    [StringLength(120)] public string? AreaOrCity { get; init; }
    [Range(-90, 90)] public double? Latitude { get; init; }
    [Range(-180, 180)] public double? Longitude { get; init; }
}

public sealed record IdentifierInput
{
    public IdentifierType Type { get; init; }
    [Required, StringLength(80)] public string Value { get; init; } = string.Empty;
}

/// <summary>Fields common to lost and found report create/update requests.</summary>
public abstract record ReportInputBase
{
    [Required, StringLength(120, MinimumLength = 3)] public string Title { get; init; } = string.Empty;
    [Range(1, int.MaxValue, ErrorMessage = "Choose a category.")] public int CategoryId { get; init; }
    [Required, StringLength(2000, MinimumLength = 10)] public string Description { get; init; } = string.Empty;
    [StringLength(60)] public string? Color { get; init; }
    [StringLength(60)] public string? Brand { get; init; }
    [StringLength(60)] public string? Model { get; init; }
    [StringLength(60)] public string? Material { get; init; }
    [StringLength(60)] public string? Size { get; init; }
    [StringLength(500)] public string? IdentifyingMarks { get; init; }
    public IdentifierInput? UniqueIdentifier { get; init; }
    /// <summary>On update: true removes a previously stored identifier; ignored when a new identifier is supplied.</summary>
    public bool ClearUniqueIdentifier { get; init; }
    public PlaceInput? Place { get; init; }
    [StringLength(200)] public string? PlaceDetail { get; init; }
    public ContactMethod PreferredContactMethod { get; init; }
}

public sealed record LostReportInput : ReportInputBase
{
    public DateOnly LostDate { get; init; }
}

public sealed record FoundReportInput : ReportInputBase
{
    public DateOnly FoundDate { get; init; }
    public HoldingArrangement HoldingArrangement { get; init; }
    [StringLength(200)] public string? HoldingLocation { get; init; }
    [StringLength(500)] public string? WithheldDetails { get; init; }
    /// <summary>One to three questions that every claimant has to answer.</summary>
    public IReadOnlyList<string> Questions { get; init; } = [];
}

public sealed record CategoryDto(int Id, string Name, string? Description, int? ParentId, string? ParentName, bool IsActive, int SortOrder);

public sealed record LocationDto(int Id, string Name, string? AreaOrCity, double? Latitude, double? Longitude, bool IsCurated);

public sealed record ImageDto(Guid Id, string Url, string ContentType, long SizeBytes, DateTime UploadedAt);

/// <summary>Public-safe summary used in search results and listings. Never contains contact details.</summary>
public sealed record ReportSummaryDto(
    ItemType Type, int Id, string Title, string CategoryName, int CategoryId, string? PlaceName, string? AreaOrCity,
    DateOnly EventDate, ReportStatusCode Status, string? ThumbnailUrl, DateTime CreatedAt, double? Relevance);

/// <summary>
/// Report detail. Owner-only fields (identifier hint, withheld details) are null for other viewers.
/// Contact details are never included; they are exchanged only through an accepted claim (FR-12).
/// </summary>
public sealed record ReportDetailDto
{
    public required ItemType Type { get; init; }
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required CategoryDto Category { get; init; }
    public LocationDto? Location { get; init; }
    public string? PlaceDetail { get; init; }
    public required DateOnly EventDate { get; init; }
    public string? Color { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public string? Material { get; init; }
    public string? Size { get; init; }
    public string? IdentifyingMarks { get; init; }
    public bool HasUniqueIdentifier { get; init; }
    public IdentifierType? UniqueIdentifierType { get; init; }
    public string? UniqueIdentifierHint { get; init; }
    public ContactMethod? PreferredContactMethod { get; init; }
    public HoldingArrangement? HoldingArrangement { get; init; }
    public string? HoldingLocation { get; init; }
    public IReadOnlyList<string> Questions { get; init; } = [];
    /// <summary>Found reports: whether a claimant is asked for the serial, IMEI or document number.</summary>
    public bool AsksForNumber { get; init; }
    public string? WithheldDetails { get; init; }
    public required ReportStatusCode Status { get; init; }
    public required IReadOnlyList<ImageDto> Images { get; init; }
    /// <summary>The report has photos of a document, which only an accepted claimant may see.</summary>
    public bool PhotosHidden { get; init; }
    public required bool IsOwner { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required DateTime UpdatedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
    public string? ModerationNote { get; init; }
    /// <summary>For a non-owner: the caller's own claim on this report, if any.</summary>
    public int? MyClaimId { get; init; }
    public ClaimStatus? MyClaimStatus { get; init; }
    /// <summary>For a non-owner: whether a (new) claim is allowed now, and if not yet, from when.</summary>
    public bool CanClaim { get; init; }
    public DateTime? ClaimRetryAt { get; init; }
    /// <summary>Owner and moderators only: hidden from everyone else until its flags are reviewed.</summary>
    public bool HiddenPendingReview { get; init; }
}

public sealed record StatusHistoryDto(ReportStatusCode? FromStatus, ReportStatusCode ToStatus, string? Note, DateTime ChangedAt, bool ChangedByOwner);

public sealed record MyReportDto(
    ItemType Type, int Id, string Title, string CategoryName, DateOnly EventDate, ReportStatusCode Status,
    string? ThumbnailUrl, int ActiveMatchCount, int PendingClaimCount, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record StatusChangeRequest
{
    [StringLength(300)] public string? Note { get; init; }
}

public enum SearchSort
{
    Relevance = 0,
    Newest = 1,
    Oldest = 2,
    EventDateDesc = 3
}

public sealed record SearchQuery
{
    [StringLength(200)] public string? Q { get; init; }
    public ItemType? Type { get; init; }
    public int? CategoryId { get; init; }
    public int? LocationId { get; init; }
    [StringLength(120)] public string? Area { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public ReportStatusCode? Status { get; init; }
    public SearchSort Sort { get; init; } = SearchSort.Relevance;
    public int? Page { get; init; }
    public int? PageSize { get; init; }
}
