namespace FindBack.Matching;

public enum ReportKind
{
    Lost = 0,
    Found = 1
}

/// <summary>
/// The matching engine's view of a report. Only fields that may legitimately be used as evidence are included:
/// withheld/private verification details of found reports are deliberately NOT part of this model so that the
/// matcher cannot be used as an oracle to discover them.
/// </summary>
public sealed record MatchDocument
{
    public required long Id { get; init; }
    public required ReportKind Kind { get; init; }
    public required int CategoryId { get; init; }
    /// <summary>Parent category group, used for "related category" scoring and blocking.</summary>
    public int? CategoryGroupId { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }

    // Structured identifying characteristics.
    public string? Color { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public string? Material { get; init; }
    public string? Size { get; init; }
    public string? DistinguishingMarks { get; init; }

    /// <summary>Date lost (for lost reports) or date found (for found reports); date-only, no time zone.</summary>
    public required DateOnly EventDate { get; init; }

    public int? LocationId { get; init; }
    public string? LocationName { get; init; }
    public string? LocationArea { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }

    /// <summary>Keyed hash (HMAC) of the normalised unique identifier; never the raw value.</summary>
    public string? IdentifierHash { get; init; }

    public bool HasCoordinates => Latitude.HasValue && Longitude.HasValue;
}
