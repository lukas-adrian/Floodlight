using System.Text.Json;

namespace Floodlight.Core.Models;

/// <summary>Everything a message can change, and what only a decision of the manager can.</summary>
public class DecisionEffects : HumorEffects
{
    // Times the usual fine of the player
    public double Fine { get; set; }
    // Matches in the league
    public int Suspend { get; set; }
    // Percent more or fewer visitors
    public double FanMood { get; set; }
    public double BoardTrust { get; set; }
    // House rules
    public double Discipline { get; set; }
}

/// <summary>Something that comes some weeks later, only for the same player.</summary>
public class DecisionSequel
{
    public string Id { get; set; } = "";
    // Shortest and longest time
    public List<int> Days { get; set; } = new();
}

public class DecisionOutcome
{
    // Compared to the other outcomes
    public double Weight { get; set; } = 1;
    public Dictionary<string, string> Texts { get; set; } = new();
    public DecisionEffects Effects { get; set; } = new();
    public DecisionSequel? Later { get; set; }
}

public class DecisionChoice
{
    public Dictionary<string, string> Texts { get; set; } = new();
    // One of them happens
    public List<DecisionOutcome> Outcomes { get; set; } = new();
}

/// <summary>An event the manager has to answer. {player}, {manager} and {club} are replaced.</summary>
public class DecisionEvent
{
    public string Id { get; set; } = "";
    // Never on its own, only after another one
    public bool IsSequel { get; set; }
    public Dictionary<string, string> Title { get; set; } = new();
    public Dictionary<string, string> Texts { get; set; } = new();
    public HumorCondition Condition { get; set; } = new();
    // Two to four
    public List<DecisionChoice> Choices { get; set; } = new();
}

/// <summary>All of them, read from decisions.json. Made to be changed by hand.</summary>
public class DecisionCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public double PerYear { get; set; }
    // Days between two of them, sequels do not count
    public int Pause { get; set; } = 30;
    public int RepeatAfterYears { get; set; } = 2;
    public List<DecisionEvent> Events { get; set; } = new();

    // Reason why the file could not be read or an event is left out, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, there are just no decisions then.</summary>
    public static DecisionCatalog Load(string path)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<DecisionCatalog>(File.ReadAllText(path), Options) ?? new();
            var wrong = catalog.Events.Where(e => !IsComplete(e, catalog.Events)).ToList();
            if (wrong.Count > 0) catalog.Error = $"{Path.GetFileName(path)}: {string.Join(", ", wrong.Select(e => $"\"{e.Id}\""))}?";
            catalog.Events.RemoveAll(wrong.Contains);
            return catalog;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new DecisionCatalog { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    private static bool IsComplete(DecisionEvent item, List<DecisionEvent> all) =>
        item.Id != "" && item.Title.Count > 0 && item.Texts.Count > 0 && item.Choices.Count > 0
        && item.Choices.All(c => c.Texts.Count > 0 && c.Outcomes.Count > 0 && c.Outcomes.All(o => o.Texts.Count > 0 && o.Weight > 0
            && (o.Later == null || o.Later.Days.Count > 0 && all.Any(e => e.Id == o.Later.Id && e.IsSequel))));
}

/// <summary>A sequel that is still to come, part of HumorState.</summary>
public class PendingDecision
{
    public string Id { get; set; } = "";
    public DateTime Date { get; set; }
    public int PlayerId { get; set; }
}
