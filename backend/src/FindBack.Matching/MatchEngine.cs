namespace FindBack.Matching;

/// <summary>Component similarities; null means the component could not be evaluated (missing data).</summary>
public sealed record ComponentScores(double Category, double Text, double? Location, double Date, double? Attribute);

public sealed record MatchResult
{
    public required MatchDocument Lost { get; init; }
    public required MatchDocument Found { get; init; }
    /// <summary>Composite score in [0,1], renormalised over available components.</summary>
    public required double Score { get; init; }
    public required ComponentScores Components { get; init; }
    /// <summary>Both reports carry the same unique identifier (keyed-hash comparison).</summary>
    public required bool IdentifierMatch { get; init; }
    public required LocationComparison Location { get; init; }
    public required AttributeComparison Attributes { get; init; }
    /// <summary>Signed number of days from the lost date to the found date.</summary>
    public required int DaysFromLossToFind { get; init; }
    /// <summary>True when the pair is a candidate: score ≥ θ, or identifier override.</summary>
    public required bool Qualifies { get; init; }

    public MatchDocument Counterpart(ReportKind of) => of == ReportKind.Lost ? Found : Lost;
}

/// <summary>
/// Deterministic, explainable rule- and score-based matcher (proposal §4.4, Figure 4):
/// normalise → block (opposite type, same/related category, bounded date window) → score components →
/// weighted aggregation with renormalisation over available components → threshold → rank.
/// The engine has no side effects; persistence and notification are handled by the application layer.
/// A match is a suggestion for human review, never a determination of ownership.
/// </summary>
public static class MatchEngine
{
    /// <summary>
    /// Candidate blocking. A pair is compared only when the categories are the same or share a parent group
    /// and the found date falls within [lost − tolerance, lost + T_max]. Identifier agreement bypasses blocking
    /// because it is far stronger evidence than any descriptive field.
    /// </summary>
    public static bool InBlock(MatchDocument lost, MatchDocument found, MatchingSettings settings)
    {
        if (lost.Kind != ReportKind.Lost || found.Kind != ReportKind.Found) return false;
        if (IdentifiersAgree(lost, found)) return true;

        var categoryOk = lost.CategoryId == found.CategoryId ||
                         (lost.CategoryGroupId.HasValue && lost.CategoryGroupId == found.CategoryGroupId);
        if (!categoryOk) return false;

        var delta = found.EventDate.DayNumber - lost.EventDate.DayNumber;
        return delta >= -settings.DateToleranceDays && delta <= settings.DateWindowDays;
    }

    public static bool IdentifiersAgree(MatchDocument a, MatchDocument b) =>
        !string.IsNullOrEmpty(a.IdentifierHash) && string.Equals(a.IdentifierHash, b.IdentifierHash, StringComparison.Ordinal);

    /// <summary>Scores one lost/found pair. The TF-IDF index should contain the documents of the comparison set.</summary>
    public static MatchResult Score(MatchDocument lost, MatchDocument found, TfIdfIndex index, MatchingSettings settings)
    {
        if (lost.Kind != ReportKind.Lost || found.Kind != ReportKind.Found)
            throw new ArgumentException("Score expects a lost report and a found report.");

        var sCat = ComponentScorers.Category(lost, found, settings);
        var cosine = TfIdfIndex.Cosine(index.Vectorize(ComponentScorers.TextTokens(lost)), index.Vectorize(ComponentScorers.TextTokens(found)));
        var sText = ComponentScorers.Text(cosine, ComponentScorers.ShortFieldSimilarity(lost, found));
        var loc = ComponentScorers.Location(lost, found, settings);
        var sDate = ComponentScorers.Date(lost.EventDate, found.EventDate, settings);
        var attrs = ComponentScorers.Attributes(lost, found);

        var components = new ComponentScores(sCat, sText, loc.Score, sDate, attrs.Score);
        var score = Aggregate(components, settings);
        var idMatch = IdentifiersAgree(lost, found);

        return new MatchResult
        {
            Lost = lost,
            Found = found,
            Score = score,
            Components = components,
            IdentifierMatch = idMatch,
            Location = loc,
            Attributes = attrs,
            DaysFromLossToFind = found.EventDate.DayNumber - lost.EventDate.DayNumber,
            Qualifies = idMatch || score >= settings.Threshold
        };
    }

    /// <summary>
    /// MatchScore = Σ wᵢ·Sᵢ / Σ wᵢ over the components that are available. Renormalising (rather than scoring a
    /// missing component as 0) prevents incomplete reports from being treated as mismatches (risk register, §8.2).
    /// </summary>
    public static double Aggregate(ComponentScores c, MatchingSettings s)
    {
        double weighted = 0, weights = 0;
        void Add(double? value, double weight)
        {
            if (value is null || weight <= 0) return;
            weighted += weight * Math.Clamp(value.Value, 0.0, 1.0);
            weights += weight;
        }

        Add(c.Category, s.CategoryWeight);
        Add(c.Text, s.TextWeight);
        Add(c.Location, s.LocationWeight);
        Add(c.Date, s.DateWeight);
        Add(c.Attribute, s.AttributeWeight);
        return weights == 0 ? 0.0 : Math.Clamp(weighted / weights, 0.0, 1.0);
    }

    /// <summary>
    /// Scores every opposite-type report in <paramref name="pool"/> that passes blocking, ranked best first.
    /// IDF statistics are computed over the query plus its blocked comparison set.
    /// </summary>
    public static IReadOnlyList<MatchResult> ScoreAll(MatchDocument query, IEnumerable<MatchDocument> pool, MatchingSettings settings)
    {
        var block = pool
            .Where(c => c.Kind != query.Kind)
            .Where(c => query.Kind == ReportKind.Lost ? InBlock(query, c, settings) : InBlock(c, query, settings))
            .ToList();

        var index = new TfIdfIndex();
        index.AddDocument(ComponentScorers.TextTokens(query));
        foreach (var c in block) index.AddDocument(ComponentScorers.TextTokens(c));

        var results = block
            .Select(c => query.Kind == ReportKind.Lost ? Score(query, c, index, settings) : Score(c, query, index, settings))
            .ToList();
        return Rank(results);
    }

    /// <summary>Qualifying candidates for a query report, ranked and truncated to the configured maximum.</summary>
    public static IReadOnlyList<MatchResult> FindCandidates(MatchDocument query, IEnumerable<MatchDocument> pool, MatchingSettings settings) =>
        ScoreAll(query, pool, settings).Where(r => r.Qualifies).Take(settings.MaxCandidatesPerReport).ToList();

    /// <summary>Identifier matches first, then composite score, then date proximity, then id (deterministic).</summary>
    public static IReadOnlyList<MatchResult> Rank(IEnumerable<MatchResult> results) =>
        results
            .OrderByDescending(r => r.IdentifierMatch)
            .ThenByDescending(r => r.Score)
            .ThenByDescending(r => r.Components.Date)
            .ThenBy(r => r.Lost.Id)
            .ThenBy(r => r.Found.Id)
            .ToList();
}
