using System.Globalization;
using System.Text;
using FindBack.Matching;

namespace FindBack.Evaluation;

/// <summary>
/// Reads lost/found pairs written by people: one row per pair, the two halves written by different people who did not
/// see each other's text. See docs/evaluation/README.md for the columns.
/// </summary>
public static class HumanPairs
{
    public static readonly string[] Columns =
    [
        "pair", "lost_category_id", "lost_title", "lost_description", "lost_color", "lost_brand", "lost_place", "lost_area", "lost_date",
        "found_category_id", "found_title", "found_description", "found_color", "found_brand", "found_place", "found_area", "found_date"
    ];

    public static Dataset? Read(string path)
    {
        if (!File.Exists(path)) return null;
        var rows = Parse(File.ReadAllText(path));
        if (rows.Count == 0 || !rows[0].SequenceEqual(Columns)) throw new InvalidDataException($"The first line of {path} must be: {string.Join(',', Columns)}");
        if (rows.Count == 1) return null;

        var data = new Dataset("human-written pairs", [], [], []);
        for (var i = 1; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.Length != Columns.Length) throw new InvalidDataException($"Row {i + 1} has {r.Length} values instead of {Columns.Length}. Put texts with commas in \"quotes\".");
            data.Lost.Add(Document(i, ReportKind.Lost, r.AsSpan(1, 8), i));
            data.Found.Add(Document(1_000_000 + i, ReportKind.Found, r.AsSpan(9, 8), i));
            data.Truth[i] = 1_000_000 + i;
        }

        return data;
    }

    private static MatchDocument Document(long id, ReportKind kind, ReadOnlySpan<string> r, int row)
    {
        if (!int.TryParse(r[0], out var category) || !DateOnly.TryParseExact(r[7], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new InvalidDataException($"Row {row + 1}: the category must be a number and the date must look like 2026-01-31.");
        return new MatchDocument
        {
            Id = id, Kind = kind, CategoryId = category, CategoryGroupId = category / 10, Title = r[1], Description = r[2],
            Color = Blank(r[3]), Brand = Blank(r[4]), LocationName = Blank(r[5]), LocationArea = Blank(r[6]), EventDate = date
        };
    }

    private static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        text = text.TrimStart('\uFEFF').ReplaceLineEndings("\n");
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted && c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
            else if (c == '"') quoted = !quoted;
            else if (c == ',' && !quoted) EndField();
            else if (c == '\n' && !quoted) EndRow();
            else field.Append(c);
        }

        EndRow();
        return rows;

        void EndField() { row.Add(field.ToString().Trim()); field.Clear(); }
        void EndRow() { EndField(); if (row.Any(f => f.Length > 0)) rows.Add([.. row]); row.Clear(); }
    }
}
