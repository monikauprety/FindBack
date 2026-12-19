namespace FindBack.Matching;

/// <summary>Character- and token-level string similarity measures (Levenshtein 1966; Monge–Elkan, cf. Cohen et al. 2003).</summary>
public static class StringSimilarity
{
    /// <summary>Classic Levenshtein edit distance (insertions, deletions, substitutions).</summary>
    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[b.Length];
    }

    /// <summary>
    /// Optimal string alignment distance: Levenshtein plus transposition of adjacent characters as a single edit
    /// ("samsnug" → "samsung" = 1), the most common typing error in short names.
    /// </summary>
    public static int OptimalStringAlignment(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        }

        return d[a.Length, b.Length];
    }

    /// <summary>1 − OSA distance / max(len), in [0,1]. Two empty strings are considered identical (1).</summary>
    public static double NormalizedLevenshteinSimilarity(string a, string b)
    {
        var max = Math.Max(a.Length, b.Length);
        if (max == 0) return 1.0;
        return 1.0 - (double)OptimalStringAlignment(a, b) / max;
    }

    /// <summary>
    /// Symmetric Monge–Elkan similarity: each token is paired with its most similar token in the other
    /// set (by normalised Levenshtein similarity); the two directional means are averaged.
    /// </summary>
    public static double MongeElkanSymmetric(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0.0;
        return (Directional(a, b) + Directional(b, a)) / 2.0;

        static double Directional(IReadOnlyList<string> x, IReadOnlyList<string> y)
        {
            double sum = 0;
            foreach (var tx in x)
            {
                double best = 0;
                foreach (var ty in y)
                {
                    var s = NormalizedLevenshteinSimilarity(tx, ty);
                    if (s > best) best = s;
                    if (best >= 1.0) break;
                }

                sum += best;
            }

            return sum / x.Count;
        }
    }
}
