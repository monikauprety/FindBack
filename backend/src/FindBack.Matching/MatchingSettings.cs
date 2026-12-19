namespace FindBack.Matching;

/// <summary>
/// Tunable parameters of the matching model (proposal §4.4.2–4.4.3, Table 5).
/// The defaults are the proposal's INITIAL EXPERIMENTAL values; they are not validated results.
/// See docs/evaluation/matching-evaluation-results.md for measured behaviour of alternative configurations.
/// </summary>
public sealed record MatchingSettings
{
    /// <summary>w_t – textual similarity weight (proposal initial value 0.30).</summary>
    public double TextWeight { get; init; } = 0.30;
    /// <summary>w_c – category similarity weight (proposal initial value 0.20).</summary>
    public double CategoryWeight { get; init; } = 0.20;
    /// <summary>w_l – location similarity weight (proposal initial value 0.20).</summary>
    public double LocationWeight { get; init; } = 0.20;
    /// <summary>w_a – attribute similarity weight (proposal initial value 0.15).</summary>
    public double AttributeWeight { get; init; } = 0.15;
    /// <summary>w_d – date proximity weight (proposal initial value 0.15).</summary>
    public double DateWeight { get; init; } = 0.15;

    /// <summary>θ – minimum composite score for a candidate to be stored (proposal initial value 0.55).</summary>
    public double Threshold { get; init; } = 0.55;

    /// <summary>T_max – width of the comparison window in days; also the blocking window.</summary>
    public int DateWindowDays { get; init; } = 30;

    /// <summary>Tolerance (days) for a found date that precedes the lost date (imprecise recollection).</summary>
    public int DateToleranceDays { get; init; } = 2;

    /// <summary>D_max – distance in km beyond which location contributes nothing.</summary>
    public double LocationRadiusKm { get; init; } = 5.0;

    /// <summary>S_cat value for different categories that share a parent group.</summary>
    public double RelatedCategoryScore { get; init; } = 0.5;

    /// <summary>Maximum number of candidates retained per report (top-ranked).</summary>
    public int MaxCandidatesPerReport { get; init; } = 20;

    public const double WeightSumTolerance = 0.001;

    public static MatchingSettings ProposalDefaults { get; } = new();

    public double WeightSum => TextWeight + CategoryWeight + LocationWeight + AttributeWeight + DateWeight;

    /// <summary>Returns a list of validation errors; empty when the settings are usable.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        foreach (var (name, w) in new[]
                 {
                     (nameof(TextWeight), TextWeight), (nameof(CategoryWeight), CategoryWeight),
                     (nameof(LocationWeight), LocationWeight), (nameof(AttributeWeight), AttributeWeight),
                     (nameof(DateWeight), DateWeight)
                 })
        {
            if (w < 0 || w > 1 || double.IsNaN(w)) errors.Add($"{name} must be between 0 and 1.");
        }

        if (Math.Abs(WeightSum - 1.0) > WeightSumTolerance)
            errors.Add($"Weights must sum to 1 (currently {WeightSum:0.###}).");
        if (Threshold is < 0 or > 1 || double.IsNaN(Threshold)) errors.Add("Threshold must be between 0 and 1.");
        if (DateWindowDays is < 1 or > 3650) errors.Add("DateWindowDays must be between 1 and 3650.");
        if (DateToleranceDays is < 0 or > 60) errors.Add("DateToleranceDays must be between 0 and 60.");
        if (LocationRadiusKm is <= 0 or > 1000 || double.IsNaN(LocationRadiusKm)) errors.Add("LocationRadiusKm must be greater than 0 and at most 1000.");
        if (RelatedCategoryScore is < 0 or > 1 || double.IsNaN(RelatedCategoryScore)) errors.Add("RelatedCategoryScore must be between 0 and 1.");
        if (MaxCandidatesPerReport is < 1 or > 200) errors.Add("MaxCandidatesPerReport must be between 1 and 200.");
        return errors;
    }
}
