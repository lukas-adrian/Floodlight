using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

/// <summary>How much text the match shows.</summary>
public enum TickerDetail { Short, Normal, Full }

/// <summary>A chant of the fans or a sentence of the reporter.</summary>
public class MatchText
{
    // One or more, separated by commas. See MatchTextCatalog.Situations
    public string Situation { get; set; } = "";
    // Ids of the clubs whose fans sing it, empty = all
    public List<int> Clubs { get; set; } = new();
    // Minutes
    public int From { get; set; }
    public int To { get; set; } = 120;
    // Jokes: comes rarely
    public bool Rare { get; set; }
    public Dictionary<string, string> Texts { get; set; } = new();
    // File in Data/Sounds/Fans, may be empty
    public string Sound { get; set; } = "";

    public bool Fits(string situation, int clubId, int minute) => minute >= From && minute <= To
        && (Clubs.Count == 0 || Clubs.Contains(clubId))
        && Situation.Split(',', StringSplitOptions.TrimEntries).Contains(situation);
}

/// <summary>Read from fan_chants.json and match_texts.json. Made to be changed by hand.</summary>
public class MatchTextCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>Always seen from the side of one team.</summary>
    public static readonly string[] Situations =
    [
        "kickoff", "goal", "equaliser", "late_goal", "conceded", "own_goal", "miss", "opponent_miss", "penalty_missed", "yellow", "red", "opponent_red", "injury",
        "leading", "high_lead", "level", "behind", "far_behind", "half_leading", "half_level", "half_behind", "won", "drawn", "lost"
    ];

    public List<MatchText> Texts { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the match, there is just no text then.</summary>
    public static MatchTextCatalog Load(string path)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<MatchTextCatalog>(File.ReadAllText(path), Options) ?? new();
            catalog.Texts.RemoveAll(t => t.Texts.Count == 0);
            // A typing mistake here would only mean that the text never appears
            string? unknown = catalog.Texts.SelectMany(t => t.Situation.Split(',', StringSplitOptions.TrimEntries)).FirstOrDefault(s => !Situations.Contains(s));
            if (unknown != null) catalog.Error = $"{Path.GetFileName(path)}: situation \"{unknown}\"?";
            return catalog;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new MatchTextCatalog { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    /// <summary>Null when nothing fits. Songs of the own club come first most of the time.</summary>
    public MatchText? Pick(string situation, int clubId, int minute, IReadOnlyCollection<MatchText> used, Random random)
    {
        var fitting = Texts.Where(t => t.Fits(situation, clubId, minute)).ToList();
        // Not the same one twice in a match while there are others
        if (fitting.Any(t => !used.Contains(t))) fitting.RemoveAll(used.Contains);
        bool isJoke = random.NextDouble() < 0.07;
        if (fitting.Any(t => t.Rare == isJoke)) fitting.RemoveAll(t => t.Rare != isJoke);
        else if (!isJoke) return null;
        var own = fitting.Where(t => t.Clubs.Count > 0).ToList();
        if (own.Count > 0 && random.NextDouble() < 0.7) fitting = own;
        return fitting.Count == 0 ? null : fitting[random.Next(fitting.Count)];
    }

    public static string GetText(MatchText text) => HumorCatalog.GetText(text.Texts);
}
