using FindBack.Matching;

namespace FindBack.Evaluation;

/// <summary>Reports to compare, and which lost report belongs to which found report.</summary>
public sealed record Dataset(string Name, List<MatchDocument> Lost, List<MatchDocument> Found, Dictionary<long, long> Truth);

/// <summary>
/// Generates lost and found reports as two different people might write them about the same thing. The same seed always
/// gives the same data. All rates below are the developer's assumptions, not measurements of real reports.
/// </summary>
public static class SyntheticData
{
    private sealed record Kind(int Category, int Sibling, string[] LostWords, string[] FoundWords, string[] Brands, string[] Details);

    private static readonly Kind[] Kinds =
    [
        new(11, 12, ["phone", "mobile phone", "smartphone"], ["smartphone", "cellphone", "phone"], ["Samsung", "Apple", "Xiaomi", "Oppo"], ["cracked screen", "clear case", "ring holder on the back", "sticker of a cat"]),
        new(13, 12, ["laptop", "notebook computer"], ["laptop", "laptop computer"], ["Dell", "Lenovo", "HP", "Acer"], ["stickers on the lid", "missing key", "dent in one corner", "in a sleeve"]),
        new(14, 17, ["earbuds", "headphones"], ["earphones", "wireless earbuds"], ["JBL", "Sony", "Boat"], ["scratched case", "one ear tip missing", "engraved initials"]),
        new(51, 42, ["wallet", "billfold"], ["wallet", "purse"], ["Fossil", "Levis", "Puma"], ["library card inside", "torn coin pocket", "family photo inside", "bus tickets inside"]),
        new(41, 44, ["backpack", "rucksack", "school bag"], ["rucksack", "bag", "backpack"], ["JanSport", "Nike", "Wildcraft"], ["water bottle in the side pocket", "broken zip", "badge on the strap", "umbrella inside"]),
        new(31, 32, ["keys", "house keys", "keyring with keys"], ["bunch of keys", "keys", "keyring"], ["Yale", "Godrej"], ["bottle opener attached", "three keys", "plastic tag", "red ribbon"]),
        new(24, 21, ["student card", "campus card"], ["student id", "id card"], [], ["in a plastic holder", "on a lanyard", "bent corner"]),
        new(52, 53, ["glasses", "spectacles"], ["eyeglasses", "glasses"], ["Ray-Ban", "Titan"], ["in a hard case", "thin metal frame", "scratched lens"]),
        new(55, 54, ["umbrella", "folding umbrella"], ["umbrella"], ["Totes"], ["wooden handle", "one bent rib", "white dots"]),
        new(61, 64, ["jacket", "rain jacket"], ["coat", "jacket"], ["Nike", "Adidas", "Columbia"], ["torn pocket", "hood", "gloves in the pocket"]),
        new(71, 72, ["textbook", "book"], ["book", "textbook"], ["Penguin", "Pearson"], ["name written inside", "highlighted pages", "bookmark inside"]),
        new(53, 17, ["watch", "wrist watch"], ["watch"], ["Casio", "Titan", "Seiko"], ["leather strap", "scratched glass", "stopped"])
    ];

    private static readonly string[][] Colors =
        [["black", "dark"], ["blue", "navy", "dark blue"], ["red", "maroon"], ["grey", "gray", "silver"], ["brown", "tan"], ["green", "olive"], ["white", "cream"], ["pink", "rose"]];

    private static readonly (string Name, string Area, double Lat, double Lon)[] Places =
    [
        ("Central Library", "North Campus", 27.7010, 85.3200), ("Student Union", "North Campus", 27.7030, 85.3220), ("Science Block", "North Campus", 27.7045, 85.3190),
        ("Main Bus Station", "City Centre", 27.7150, 85.3120), ("City Market", "City Centre", 27.7170, 85.3140), ("Old Cinema", "City Centre", 27.7135, 85.3105),
        ("Riverside Park", "Riverside", 27.6900, 85.3000), ("Boat House", "Riverside", 27.6885, 85.3020), ("Sports Complex", "South Campus", 27.6700, 85.3250), ("South Gate", "South Campus", 27.6720, 85.3230)
    ];

    public static Dataset Generate(string name, int seed, int pairs = 120, int lookalikes = 30, int unpaired = 30)
    {
        var rnd = new Random(seed);
        var lost = new List<MatchDocument>();
        var found = new List<MatchDocument>();
        var truth = new Dictionary<long, long>();
        long id = 0;

        for (var i = 0; i < pairs + unpaired; i++)
        {
            var kind = Pick(Kinds);
            var color = Pick(Colors);
            var brand = kind.Brands.Length > 0 ? Pick(kind.Brands) : null;
            var details = kind.Details.OrderBy(_ => rnd.Next()).Take(2).ToArray();
            var place = Pick(Places);
            var day = new DateOnly(2026, 1, 1).AddDays(rnd.Next(300));

            var l = Lost(kind, color, brand, details, place, day);
            lost.Add(l);
            if (i < pairs)
            {
                var delay = rnd.NextDouble() switch { < 0.60 => rnd.Next(0, 4), < 0.85 => rnd.Next(4, 11), < 0.97 => rnd.Next(11, 26), _ => -1 };
                var f = Found(kind, color, brand, details, NearBy(place), day.AddDays(delay));
                found.Add(f);
                truth[l.Id] = f.Id;
            }
            else
            {
                // A found report of something nobody reported as lost.
                var other = Pick(Kinds);
                found.Add(Found(other, Pick(Colors), other.Brands.Length > 0 ? Pick(other.Brands) : null, other.Details.OrderBy(_ => rnd.Next()).Take(2).ToArray(), Pick(Places), new DateOnly(2026, 1, 1).AddDays(rnd.Next(300))));
            }

            // Look-alikes: another person's thing of the same kind and colour, at the same place and time.
            if (i < lookalikes)
            {
                found.Add(Found(kind, color, kind.Brands.Length > 0 ? Pick(kind.Brands) : null, kind.Details.Except(details).Take(1).ToArray(), place, day.AddDays(rnd.Next(0, 3))));
                lost.Add(Lost(Pick(Kinds), Pick(Colors), null, [], Pick(Places), new DateOnly(2026, 1, 1).AddDays(rnd.Next(300))));
            }
        }

        return new Dataset(name, lost, found, truth);

        T Pick<T>(IReadOnlyList<T> list) => list[rnd.Next(list.Count)];
        bool Chance(double p) => rnd.NextDouble() < p;

        (string Name, string Area, double Lat, double Lon)? NearBy((string Name, string Area, double Lat, double Lon) p) => rnd.NextDouble() switch
        {
            < 0.50 => p,
            < 0.80 => Pick(Places.Where(x => x.Area == p.Area).ToList()),
            < 0.90 => Pick(Places),
            _ => null
        };

        MatchDocument Lost(Kind k, string[] color, string? brand, string[] details, (string Name, string Area, double Lat, double Lon) place, DateOnly day)
        {
            var noun = Pick(k.LostWords);
            var shade = color[0];
            var said = Chance(0.15) ? null : brand;
            var title = Chance(0.5) ? $"{shade} {said} {noun}" : $"Lost {noun}";
            var text = Pick(new[] { $"I lost my {shade} {noun} around {day:MMMM d}.", $"My {noun} is {shade}. I think I left it there.", $"Left behind: {noun}, {shade}." }) +
                       string.Concat(details.Select(d => Chance(0.8) ? $" It has: {d}." : ""));
            return Document(ReportKind.Lost, k.Category, title, text, Chance(0.2) ? null : shade, said, details, place, Chance(0.3), day);
        }

        MatchDocument Found(Kind k, string[] color, string? brand, string[] details, (string Name, string Area, double Lat, double Lon)? place, DateOnly day)
        {
            var noun = Pick(k.FoundWords);
            var shade = Pick(color);
            var said = Chance(0.40) ? null : brand is not null && Chance(0.2) ? Typo(brand) : brand;
            var title = Chance(0.5) ? $"{noun} found" : $"Found {shade} {noun}";
            var text = Pick(new[] { $"Found a {shade} {noun} on a bench.", $"Someone left this {noun} behind.", $"Picked up a {noun}, {shade} colour." }) +
                       string.Concat(details.Select(d => Chance(0.45) ? $" {d}." : ""));
            return Document(ReportKind.Found, Chance(0.12) ? k.Sibling : k.Category, title, text, Chance(0.3) ? null : shade, said, details, place, Chance(0.2), day);
        }

        MatchDocument Document(ReportKind kind, int category, string title, string text, string? color, string? brand, string[] details,
            (string Name, string Area, double Lat, double Lon)? place, bool withoutCoordinates, DateOnly day) => new()
        {
            Id = ++id, Kind = kind, CategoryId = category, CategoryGroupId = category / 10, Title = title.Replace("  ", " "), Description = text, Color = color, Brand = brand,
            DistinguishingMarks = details.Length > 0 && Chance(0.3) ? details[0] : null, EventDate = day,
            LocationName = place?.Name, LocationArea = place?.Area,
            Latitude = withoutCoordinates ? null : place?.Lat, Longitude = withoutCoordinates ? null : place?.Lon
        };

        string Typo(string word)
        {
            var at = rnd.Next(1, word.Length - 1);
            var c = word.ToCharArray();
            (c[at], c[at - 1]) = (c[at - 1], c[at]);
            return new string(c);
        }
    }
}
