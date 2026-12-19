namespace FindBack.Matching;

/// <summary>
/// TF-IDF weighting (Salton &amp; Buckley, 1988) over a small corpus of report texts, with smoothed IDF
/// idf(t) = ln((1 + N) / (1 + df(t))) + 1 so that weights remain defined for tiny blocked candidate sets.
/// </summary>
public sealed class TfIdfIndex
{
    private readonly Dictionary<string, int> _documentFrequency = new(StringComparer.Ordinal);
    private int _documentCount;

    public int DocumentCount => _documentCount;

    public void AddDocument(IEnumerable<string> tokens)
    {
        _documentCount++;
        foreach (var t in tokens.Distinct(StringComparer.Ordinal))
        {
            _documentFrequency[t] = _documentFrequency.TryGetValue(t, out var df) ? df + 1 : 1;
        }
    }

    public double Idf(string token)
    {
        _documentFrequency.TryGetValue(token, out var df);
        return Math.Log((1.0 + _documentCount) / (1.0 + df)) + 1.0;
    }

    /// <summary>Builds a sparse TF-IDF vector using sub-linear term frequency (1 + ln tf).</summary>
    public Dictionary<string, double> Vectorize(IReadOnlyList<string> tokens)
    {
        var tf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in tokens) tf[t] = tf.TryGetValue(t, out var c) ? c + 1 : 1;
        var vector = new Dictionary<string, double>(tf.Count, StringComparer.Ordinal);
        foreach (var (term, count) in tf) vector[term] = (1.0 + Math.Log(count)) * Idf(term);
        return vector;
    }

    public static double Cosine(IReadOnlyDictionary<string, double> a, IReadOnlyDictionary<string, double> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0.0;
        var (small, large) = a.Count <= b.Count ? (a, b) : (b, a);
        double dot = 0;
        foreach (var (term, w) in small)
        {
            if (large.TryGetValue(term, out var w2)) dot += w * w2;
        }

        if (dot == 0) return 0.0;
        var normA = Math.Sqrt(a.Values.Sum(v => v * v));
        var normB = Math.Sqrt(b.Values.Sum(v => v * v));
        if (normA == 0 || normB == 0) return 0.0;
        return Math.Min(1.0, dot / (normA * normB));
    }
}
