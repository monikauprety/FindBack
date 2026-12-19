using System.Globalization;
using System.Text;

namespace FindBack.Matching;

/// <summary>
/// Text normalisation for search and matching: case folding, diacritic removal, punctuation normalisation,
/// stop-word removal, a small domain synonym table and light plural stemming. All steps are applied
/// symmetrically to both reports, so they cannot create asymmetric bias.
/// </summary>
public static class TextNormalizer
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        // General English stop words.
        "a", "an", "and", "are", "as", "at", "be", "been", "but", "by", "for", "from", "had", "has", "have", "he",
        "her", "his", "i", "if", "in", "into", "is", "it", "its", "me", "my", "of", "on", "or", "our", "she", "so",
        "that", "the", "their", "them", "there", "these", "they", "this", "those", "to", "was", "we", "were",
        "what", "when", "where", "which", "while", "who", "will", "with", "you", "your", "very", "some", "any",
        "about", "after", "before", "then", "than", "also", "just", "can", "could", "would", "should", "may",
        "might", "not", "no", "one", "all", "has", "did", "do", "does", "inside", "outside", "near", "around",
        // Domain words that carry no discriminating value between a lost and a found report.
        "lost", "found", "lose", "missing", "item", "please", "help", "someone", "somebody", "somewhere",
        "left", "dropped", "picked", "think", "probably", "maybe", "today", "yesterday", "contact", "owner",
        "finder", "thing", "things", "belongs", "belonging", "reward"
    };

    /// <summary>Small curated synonym table mapping variant spellings to a canonical token.</summary>
    private static readonly Dictionary<string, string> Synonyms = new(StringComparer.Ordinal)
    {
        ["grey"] = "gray",
        ["colour"] = "color",
        ["colours"] = "color",
        ["mobile"] = "phone",
        ["cellphone"] = "phone",
        ["smartphone"] = "phone",
        ["handphone"] = "phone",
        ["telephone"] = "phone",
        ["spectacles"] = "glasses",
        ["specs"] = "glasses",
        ["eyeglasses"] = "glasses",
        ["earphones"] = "earbuds",
        ["earphone"] = "earbuds",
        ["headphone"] = "headphones",
        ["rucksack"] = "backpack",
        ["knapsack"] = "backpack",
        ["billfold"] = "wallet",
        ["id"] = "identity",
        ["licence"] = "license",
        ["keyring"] = "keychain",
        ["keyrings"] = "keychain",
        ["navy"] = "blue",
        ["maroon"] = "red",
        ["crimson"] = "red",
        ["golden"] = "gold",
        ["silvery"] = "silver"
    };

    /// <summary>Lower-cases, strips diacritics and replaces punctuation with spaces. Collapses whitespace.</summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var decomposed = input.Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = true;
        foreach (var ch in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                sb.Append(' ');
                lastWasSpace = true;
            }
        }

        return sb.ToString().Trim();
    }

    /// <summary>Tokenises normalised text, removing stop words, applying synonyms and light stemming.</summary>
    public static List<string> Tokenize(string? input)
    {
        var normalized = Normalize(input);
        var result = new List<string>();
        if (normalized.Length == 0) return result;
        foreach (var raw in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (StopWords.Contains(raw)) continue;
            var token = Canonicalize(raw);
            if (token.Length < 2 && !char.IsDigit(token[0])) continue;
            if (StopWords.Contains(token)) continue;
            result.Add(token);
        }

        return result;
    }

    /// <summary>Applies synonym mapping and light plural stemming to a single normalised token.</summary>
    public static string Canonicalize(string token)
    {
        if (Synonyms.TryGetValue(token, out var syn)) return syn;
        var stemmed = Stem(token);
        return Synonyms.TryGetValue(stemmed, out var syn2) ? syn2 : stemmed;
    }

    private static string Stem(string token)
    {
        if (token.Length <= 3 || token.Any(char.IsDigit)) return token;
        if (token.EndsWith("ies", StringComparison.Ordinal) && token.Length > 4) return token[..^3] + "y";
        if (token.EndsWith("ches", StringComparison.Ordinal) || token.EndsWith("shes", StringComparison.Ordinal) ||
            token.EndsWith("xes", StringComparison.Ordinal) || token.EndsWith("sses", StringComparison.Ordinal))
            return token[..^2];
        if (token.EndsWith('s') && !token.EndsWith("ss", StringComparison.Ordinal) &&
            !token.EndsWith("us", StringComparison.Ordinal) && !token.EndsWith("is", StringComparison.Ordinal))
            return token[..^1];
        return token;
    }

    /// <summary>Normalised single string used for comparing short structured values (brand, model, colour).</summary>
    public static string NormalizeShortField(string? input) =>
        string.Join(' ', Tokenize(input));
}
