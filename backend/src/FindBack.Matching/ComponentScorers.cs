namespace FindBack.Matching;

/// <summary>Result of a location comparison including how it was derived (for user-facing explanations).</summary>
public readonly record struct LocationComparison(double? Score, LocationBasis Basis, double? DistanceKm);

public enum LocationBasis
{
    Unavailable,
    SameLocationRecord,
    Coordinates,
    NameAndArea
}

/// <summary>Result of attribute comparison: proportion agreeing over attributes present in both reports.</summary>
public readonly record struct AttributeComparison(double? Score, IReadOnlyList<string> Agreeing, int Compared);

/// <summary>The individual component similarity functions of the matching model (proposal §4.4.2).</summary>
public static class ComponentScorers
{
    /// <summary>S_cat: 1 for the same category; related score for the same parent group; 0 otherwise.</summary>
    public static double Category(MatchDocument a, MatchDocument b, MatchingSettings settings)
    {
        if (a.CategoryId == b.CategoryId) return 1.0;
        if (a.CategoryGroupId.HasValue && a.CategoryGroupId == b.CategoryGroupId) return settings.RelatedCategoryScore;
        return 0.0;
    }

    /// <summary>
    /// S_date = max(0, 1 − Δ / T_max) where Δ is the absolute number of days between loss and recovery.
    /// If the item was found more than <see cref="MatchingSettings.DateToleranceDays"/> before it was lost, 0.
    /// Inputs are date-only values, so no time-zone conversion is involved.
    /// </summary>
    public static double Date(DateOnly lostDate, DateOnly foundDate, MatchingSettings settings)
    {
        var delta = foundDate.DayNumber - lostDate.DayNumber; // positive: found after lost
        if (delta < -settings.DateToleranceDays) return 0.0;
        var days = Math.Abs(delta);
        return Math.Max(0.0, 1.0 - (double)days / settings.DateWindowDays);
    }

    /// <summary>S_loc as defined in proposal §4.4.2, with a graded name/area fallback when coordinates are missing.</summary>
    public static LocationComparison Location(MatchDocument a, MatchDocument b, MatchingSettings settings)
    {
        if (a.LocationId.HasValue && a.LocationId == b.LocationId)
            return new LocationComparison(1.0, LocationBasis.SameLocationRecord, 0);

        if (a.HasCoordinates && b.HasCoordinates)
        {
            var d = GeoDistance.HaversineKm(a.Latitude!.Value, a.Longitude!.Value, b.Latitude!.Value, b.Longitude!.Value);
            return new LocationComparison(Math.Max(0.0, 1.0 - d / settings.LocationRadiusKm), LocationBasis.Coordinates, d);
        }

        var nameA = TextNormalizer.Tokenize(a.LocationName);
        var nameB = TextNormalizer.Tokenize(b.LocationName);
        var areaA = TextNormalizer.NormalizeShortField(a.LocationArea);
        var areaB = TextNormalizer.NormalizeShortField(b.LocationArea);

        double? nameSim = nameA.Count > 0 && nameB.Count > 0 ? StringSimilarity.MongeElkanSymmetric(nameA, nameB) : null;
        double? areaSim = areaA.Length > 0 && areaB.Length > 0 ? StringSimilarity.NormalizedLevenshteinSimilarity(areaA, areaB) : null;

        double? score = (nameSim, areaSim) switch
        {
            (not null, not null) => 0.6 * nameSim.Value + 0.4 * areaSim.Value,
            (not null, null) => nameSim,
            (null, not null) => areaSim,
            _ => null
        };

        return score is null
            ? new LocationComparison(null, LocationBasis.Unavailable, null)
            : new LocationComparison(score, LocationBasis.NameAndArea, null);
    }

    /// <summary>
    /// S_attr: proportion of structured attributes present in BOTH reports that agree. Missing attributes are
    /// not treated as disagreement; if no attribute is present in both, the component is unavailable (null).
    /// </summary>
    public static AttributeComparison Attributes(MatchDocument a, MatchDocument b)
    {
        var agreeing = new List<string>();
        var compared = 0;

        void Compare(string name, string? x, string? y, Func<string, string, bool> agrees)
        {
            var nx = TextNormalizer.NormalizeShortField(x);
            var ny = TextNormalizer.NormalizeShortField(y);
            if (nx.Length == 0 || ny.Length == 0) return;
            compared++;
            if (agrees(nx, ny)) agreeing.Add(name);
        }

        Compare("colour", a.Color, b.Color, ColorsAgree);
        Compare("brand", a.Brand, b.Brand, FuzzyAgree);
        Compare("model", a.Model, b.Model, FuzzyAgree);
        Compare("material", a.Material, b.Material, FuzzyAgree);
        Compare("size", a.Size, b.Size, (x, y) => x == y);

        return compared == 0
            ? new AttributeComparison(null, agreeing, 0)
            : new AttributeComparison((double)agreeing.Count / compared, agreeing, compared);
    }

    /// <summary>Colours agree when they share at least one colour token ("dark blue" vs "blue").</summary>
    internal static bool ColorsAgree(string x, string y)
    {
        var tx = x.Split(' ');
        var ty = y.Split(' ');
        return tx.Intersect(ty, StringComparer.Ordinal).Any(t => t is not ("dark" or "light" or "bright" or "pale"));
    }

    /// <summary>Short free-text values agree if near-identical (≥ 0.8 normalised Levenshtein) or one contains the other.</summary>
    internal static bool FuzzyAgree(string x, string y)
    {
        if (x == y) return true;
        if (x.Length >= 3 && y.Length >= 3 && (x.Contains(y, StringComparison.Ordinal) || y.Contains(x, StringComparison.Ordinal))) return true;
        return StringSimilarity.NormalizedLevenshteinSimilarity(x, y) >= 0.8;
    }

    /// <summary>Concatenated title, description and identifying characteristics used for TF-IDF.</summary>
    public static List<string> TextTokens(MatchDocument d) =>
        TextNormalizer.Tokenize(string.Join(' ', new[]
        {
            d.Title, d.Description, d.Color, d.Brand, d.Model, d.Material, d.Size, d.DistinguishingMarks
        }.Where(s => !string.IsNullOrWhiteSpace(s))));

    /// <summary>
    /// Short-field similarity: symmetric Monge–Elkan over title tokens plus normalised Levenshtein similarity
    /// of brand and model where both are present. Returns null when nothing comparable exists.
    /// </summary>
    public static double? ShortFieldSimilarity(MatchDocument a, MatchDocument b)
    {
        var parts = new List<double>();
        var ta = TextNormalizer.Tokenize(a.Title);
        var tb = TextNormalizer.Tokenize(b.Title);
        if (ta.Count > 0 && tb.Count > 0) parts.Add(StringSimilarity.MongeElkanSymmetric(ta, tb));

        foreach (var (x, y) in new[] { (a.Brand, b.Brand), (a.Model, b.Model) })
        {
            var nx = TextNormalizer.NormalizeShortField(x);
            var ny = TextNormalizer.NormalizeShortField(y);
            if (nx.Length > 0 && ny.Length > 0) parts.Add(StringSimilarity.NormalizedLevenshteinSimilarity(nx, ny));
        }

        return parts.Count == 0 ? null : parts.Average();
    }

    /// <summary>
    /// S_text = max(cos, (cos + short) / 2): TF-IDF cosine, complemented by edit-distance comparison of short
    /// fields so that minor spelling variation in a brand/model/title does not erase a plausible candidate.
    /// The max() ensures the short-field term can only raise, never lower, the cosine evidence.
    /// </summary>
    public static double Text(double cosine, double? shortField) =>
        shortField is null ? cosine : Math.Max(cosine, (cosine + shortField.Value) / 2.0);
}
