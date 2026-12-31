using System.Text.Json;

namespace Floodlight.Core.Models;

/// <summary>Colours, shirt, crest and sounds of a club.</summary>
public class ClubLook
{
    // Only to find the club in the file
    public string Club { get; set; } = "";
    public string Primary { get; set; } = "#FFFFFF";
    public string Secondary { get; set; } = "#1F2937";
    // plain, stripes, hoops, halves, sash, sleeves
    public string Shirt { get; set; } = "plain";
    public string Away { get; set; } = "#FFFFFF";
    public string AwaySecondary { get; set; } = "#1F2937";
    // round, shield, diamond
    public string Crest { get; set; } = "round";
    // Letters on the crest
    public string Letters { get; set; } = "";
    // Own picture in Data/User/Clubs instead of the drawn crest
    public string CrestFile { get; set; } = "";
    // Own sounds in Data/User/Clubs
    public Dictionary<SoundKind, List<string>> Sounds { get; set; } = new();
}

/// <summary>Looks of all clubs, read from club_looks.json. Clubs without an entry get their own fixed colours.</summary>
public static class ClubLooks
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    private static readonly string[] Colors =
        ["#C8102E", "#0B4EA2", "#0B7A3B", "#F2C200", "#1C1C1E", "#6D1A36", "#5BB4E5", "#E8651A", "#5B2C83", "#14213D"];
    private static readonly string[] Shirts = ["plain", "stripes", "hoops", "halves", "sash", "sleeves"];
    private static readonly string[] Crests = ["round", "shield", "diamond"];

    private static readonly Dictionary<(int Id, string Name), ClubLook> Generated = new();
    private static readonly Lazy<Dictionary<int, ClubLook>> Known = new(() => Load(Services.PathService.ClubLooksPath));

    // Reason why the file could not be read, otherwise empty
    public static string Error { get; private set; } = "";

    public static Dictionary<int, ClubLook> Load(string path)
    {
        try
        {
            Error = "";
            var looks = JsonSerializer.Deserialize<Dictionary<int, ClubLook>>(File.ReadAllText(path), Options) ?? new();
            foreach (var (id, look) in looks) if (look.Letters == "") look.Letters = GetLetters(look.Club);
            return looks;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Error = $"{Path.GetFileName(path)}: {ex.Message}";
            return new();
        }
    }

    public static ClubLook Get(Team team)
    {
        if (team.Setup?.Look is { } own) return own;
        // A second team looks like the first one
        if (Known.Value.TryGetValue(team.Id, out var look) || team.FirstTeamId is { } first && Known.Value.TryGetValue(first, out look)) return look;
        int id = team.FirstTeamId ?? team.Id;
        if (Generated.TryGetValue((id, team.Name), out look)) return look;

        // Always the same for a club. With another database the id can belong to another one
        int primary = id * 7 % Colors.Length;
        bool isWhite = id % 4 == 0;
        look = new ClubLook
        {
            Club = team.Name, Primary = Colors[primary], Secondary = isWhite || Colors[primary] == "#F2C200" ? "#1C1C1E" : "#FFFFFF",
            Shirt = Shirts[id * 5 % 11 % Shirts.Length], Crest = Crests[id % Crests.Length], Letters = GetLetters(team.Name)
        };
        if (look.Primary == look.Secondary) look.Secondary = "#FFFFFF";
        look.Away = look.Secondary;
        look.AwaySecondary = look.Primary;
        return Generated[(id, team.Name)] = look;
    }

    /// <summary>The guests change their shirts when both would look the same.</summary>
    public static bool NeedsAwayShirt(Team home, Team away) => GetDistance(Get(home).Primary, Get(away).Primary) < 120;

    private static double GetDistance(string a, string b)
    {
        static int[] Parse(string c) => c.Length == 7 && int.TryParse(c[1..], System.Globalization.NumberStyles.HexNumber, null, out int v)
            ? [v >> 16, v >> 8 & 255, v & 255] : [0, 0, 0];
        var (x, y) = (Parse(a), Parse(b));
        return Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (x[i] - y[i]) * (x[i] - y[i])));
    }

    /// <summary>Short form for the crest: "SV 07 Example" becomes "SV07E", at most four letters.</summary>
    public static string GetLetters(string name)
    {
        var words = name.Replace("1.", " ").Split([' ', '-', '.', '\''], StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("II" or "B")).ToList();
        string Short(IEnumerable<string> parts) => string.Concat(parts.Select(w =>
            char.IsDigit(w[0]) ? w.Length > 2 ? "" : w : w.Length <= 3 && w.Count(char.IsUpper) >= 2 ? w : w[..1].ToUpperInvariant()));
        string letters = Short(words);
        // Without FC, SV and so on when it gets too long
        if (letters.Length > 4) letters = Short(words.Where(w => char.IsDigit(w[0]) || w.Length > 3 || w.Count(char.IsUpper) < 2));
        if (letters.Length == 1) letters = words.OrderByDescending(w => w.Length).First() is { Length: >= 3 } word ? word[..3].ToUpperInvariant() : letters;
        return letters.Length > 4 ? letters[..4] : letters;
    }
}
