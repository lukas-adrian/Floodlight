using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

/// <summary>How often the messages of a group appear.</summary>
public class HumorRarity
{
    public string Id { get; set; } = "";
    // Average number of messages of the whole group, 0.05 = one in 20 years
    public double PerYear { get; set; }
    // The same message does not come back before that, 0 = never again in this game
    public int RepeatAfterYears { get; set; }
}

/// <summary>Who can be hit. Everything is optional.</summary>
public class HumorCondition
{
    // 1 to 12
    public List<int> Months { get; set; } = new();
    public int? MinAge { get; set; }
    public int? MaxAge { get; set; }
    // Only players from another country
    public bool Foreign { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public Position? Position { get; set; }
    // Only within three days after a home match
    public bool AfterHomeMatch { get; set; }
}

public class HumorEffects
{
    // For the player of the message
    public double Motivation { get; set; }
    public double Form { get; set; }
    public double Condition { get; set; }
    public double Freshness { get; set; }
    // Shortest and longest injury in days
    public List<int> InjuryDays { get; set; } = new();
    // For everybody
    public double TeamMotivation { get; set; }
    public double TeamFreshness { get; set; }
    // For a top club, smaller clubs pay and get less
    public long Money { get; set; }
    // Damage to the pitch in percent
    public double Pitch { get; set; }
}

/// <summary>One message. {player}, {player2}, {manager} and {club} are replaced.</summary>
public class HumorEvent
{
    public string Id { get; set; } = "";
    // Id of a rarity, not needed for a message with a date
    public string Rarity { get; set; } = "";
    // Always on this day of the year, "04-01". With more than one message for a day they take turns
    public string Date { get; set; } = "";
    public Dictionary<string, string> Texts { get; set; } = new();
    // An April fool: what comes out afterwards
    public Dictionary<string, string> Reveal { get; set; } = new();
    // Title of the first window, only with a reveal
    public Dictionary<string, string> Title { get; set; } = new();
    // Comes before all others of the same date
    public bool First { get; set; }
    public HumorCondition Condition { get; set; } = new();
    public HumorEffects Effects { get; set; } = new();
}

/// <summary>All messages, read from humor_events.json. Made to be changed by hand.</summary>
public class HumorCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public List<HumorRarity> Rarities { get; set; } = new();
    public List<HumorEvent> Events { get; set; } = new();
    // Answers of an injured player to a visit
    public List<Dictionary<string, string>> Visits { get; set; } = new();
    // The same with a present: flowers, fruit, beer, console, wrong (he does not like it), repeated (the same again)
    public Dictionary<string, List<Dictionary<string, string>>> GiftVisits { get; set; } = new();
    // An injured player waits for a visit, or is offended because nobody came
    public List<Dictionary<string, string>> VisitHints { get; set; } = new();
    public List<Dictionary<string, string>> MissedVisits { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, there are just no messages then.</summary>
    public static HumorCatalog Load(string path)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<HumorCatalog>(File.ReadAllText(path), Options) ?? new();
            catalog.Events.RemoveAll(e => e.Id == "" || e.Texts.Count == 0);
            // A typing mistake here would only mean that the message never appears
            if (catalog.Events.FirstOrDefault(e => e.Date == "" && catalog.Rarities.All(r => r.Id != e.Rarity)) is { } unknown)
                catalog.Error = $"{Path.GetFileName(path)}: \"{unknown.Id}\", rarity \"{unknown.Rarity}\"?";
            return catalog;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new HumorCatalog { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    public static string GetText(Dictionary<string, string> texts) =>
        texts.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text)
            ? text : texts.GetValueOrDefault("en") ?? texts.Values.First();
}

/// <summary>What the manager brings to an injured player.</summary>
public enum VisitGift
{
    None,
    Flowers,
    Fruit,
    Beer,
    Console
}

/// <summary>What the player has already read. Stored as JSON.</summary>
public class HumorState
{
    // Last day with a draw, a day must not count twice after loading
    public DateTime LastDay { get; set; }
    // Id of the message and the last day
    public Dictionary<string, DateTime> Seen { get; set; } = new();
    // Player id and the last visit in hospital
    public Dictionary<int, DateTime> Visits { get; set; } = new();
    // Player id and the first day of the injury
    public Dictionary<int, DateTime> Injured { get; set; } = new();
    // Last event with a decision and what is still to come
    public DateTime LastDecision { get; set; }
    public List<PendingDecision> Pending { get; set; } = new();
}

public class HumorStateRecord
{
    public int Id { get; set; }
    public string Json { get; set; } = "";
}

/// <summary>A message with the names filled in and what it has changed. Reveal = shown in a second window, for April fools.</summary>
public record HumorNews(DateTime Date, string Text, string EffectText, string Reveal = "", string Title = "");
