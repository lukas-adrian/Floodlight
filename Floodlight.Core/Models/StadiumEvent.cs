using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

/// <summary>Kind of event in the stadium, for example a rock concert. The pitch loses this many percent.</summary>
public class StadiumEventKind
{
    public string Id { get; set; } = "";
    public Dictionary<string, string> Names { get; set; } = new();
    public double PitchDamage { get; set; }

    public string Name => Names.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var name)
        ? name : Names.GetValueOrDefault("en", Id);
}

/// <summary>Band or show. It only asks stadiums which are big enough for its visitors, but not far too big.</summary>
public class StadiumAct
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Visitors { get; set; }
    // What the club gets for the evening
    public long Fee { get; set; }
}

/// <summary>Everybody who can ask for the stadium, read from stadium_events.json. Made to be changed by hand.</summary>
public class StadiumEventCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    // Average number of requests for events from January to December
    public List<double> RequestsPerMonth { get; set; } = new();
    public List<StadiumEventKind> Kinds { get; set; } = new();
    public List<StadiumAct> Acts { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, there are just no requests then.</summary>
    public static StadiumEventCatalog Load(string path)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<StadiumEventCatalog>(File.ReadAllText(path), Options) ?? new();
            catalog.Acts.RemoveAll(a => a.Name == "" || a.Visitors <= 0 || a.Fee < 0);
            return catalog;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new StadiumEventCatalog { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    public string GetKindName(string id) => Kinds.FirstOrDefault(k => k.Id == id)?.Name ?? id;
}

/// <summary>Request or booked event. Keeps its own values, the file can change during a game.</summary>
public class StadiumEvent
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTime Date { get; set; }
    public int Visitors { get; set; }
    public long Fee { get; set; }
    public double PitchDamage { get; set; }
    // The request is withdrawn after this day
    public DateTime AnswerUntil { get; set; }
}
