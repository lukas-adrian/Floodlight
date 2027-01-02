using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

/// <summary>How much the newspapers care about a club. Only for reading, it changes nothing in the game.</summary>
public enum PressHeat
{
    Quiet,
    Normal,
    SharkPool
}

/// <summary>An article. The big ones get a page of the newspaper, the others are only in the news.</summary>
public class PressStory
{
    public DateTime Date { get; set; }
    public int PlayerId { get; set; }
    // Somebody without a club has left the game world, he is only known until the game is closed
    [JsonIgnore] public Player? Player { get; set; }
    public string Headline { get; set; } = "";
    public string Text { get; set; } = "";
    public string Caption { get; set; } = "";
    public List<PressFact> Facts { get; set; } = new();
    public string Filler { get; set; } = "";
    public bool IsBig { get; set; }
    public bool IsDeparture { get; set; }
}

public record PressFact(string Name, string Value);

/// <summary>League matches and goals for the club, as they were counted the last time.</summary>
public record PressCount(int Matches, int Goals);

/// <summary>What the newspapers already know about the club. Stored with the transfers.</summary>
public class PressState
{
    // Player id
    public Dictionary<int, PressCount> Counts { get; set; } = new();
    // Player id and day of the farewell, so nobody leaves twice
    public Dictionary<int, DateTime> Departed { get; set; } = new();
    // Pages of the summer, they are shown when the new season begins
    public List<PressStory> Waiting { get; set; } = new();
    // The last texts, so they do not come again soon
    public List<string> Shown { get; set; } = new();
}

/// <summary>A text from press.json.</summary>
public class PressText
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public string Kind { get; set; } = "";
    // Only for gossip: "quiet", "normal", "shark", empty = always
    public string Heat { get; set; } = "";
    // Only for gossip: "won", "lost", "draw", empty = on any day
    public string After { get; set; } = "";
    public Dictionary<string, string> Title { get; set; } = new();
    public string En { get; set; } = "";
    public string De { get; set; } = "";

    /// <summary>A mistake in the file must not stop the game, the newspapers are just silent then.</summary>
    public static List<PressText> Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<List<PressText>>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
            return new();
        }
    }

    private static bool IsGerman => Strings.Culture?.TwoLetterISOLanguageName == "de";

    public string GetText() => IsGerman && De != "" ? De : En;

    public string GetTitle() => (IsGerman ? Title.GetValueOrDefault("de") : null) ?? Title.GetValueOrDefault("en") ?? "";
}
