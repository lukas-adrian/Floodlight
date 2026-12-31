using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

public class DetectiveRules
{
    public double Costs { get; set; }
    public double Finds { get; set; }
    public double Wrong { get; set; }
    public Dictionary<string, string> Names { get; set; } = new();
}

/// <summary>Values and texts of house_rules.json.</summary>
public class HouseRulesFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public double Condition { get; set; }
    public double Freshness { get; set; }
    public double Mood { get; set; }
    public double[] Breaches { get; set; } = [];
    public double FoodDamage { get; set; }
    public double NightDamage { get; set; }
    public int ReactionDays { get; set; } = 7;
    public double Press { get; set; }
    public List<DetectiveRules> Detectives { get; set; } = new();
    public List<Dictionary<string, string>> Food { get; set; } = new();
    public List<Dictionary<string, string>> Night { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, the rules change nothing then.</summary>
    public static HouseRulesFile Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<HouseRulesFile>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new HouseRulesFile { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    public static string GetText(Dictionary<string, string> texts) =>
        texts.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text) ? text : texts.GetValueOrDefault("en", "");
}

public enum BreachReaction
{
    Ignore,
    Talk,
    ExtraLaps,
    Fine
}

/// <summary>What the detective or the newspaper has told.</summary>
public class BreachReport
{
    public DateTime Date { get; set; }
    public int PlayerId { get; set; }
    public bool IsFood { get; set; }
    // Number of the text in the file
    public int Text { get; set; }
    public bool IsFromPress { get; set; }
    // The detective has mixed him up with somebody
    public bool IsWrong { get; set; }
    public BreachReaction? Reaction { get; set; }
    // What came out of it
    public string Result { get; set; } = "";
}

/// <summary>Food, curfew and detective, part of ClubStadium.</summary>
public class HouseRules
{
    public const int UsualLevel = 3;

    // 1 = very strict, 5 = everything is allowed
    public int Food { get; set; } = UsualLevel;
    public int Curfew { get; set; } = UsualLevel;
    // Place in the list of the file, 0 = nobody
    public int Detective { get; set; }
    // 0 to 100, 50 is usual. The more, the fewer breaches
    public double Discipline { get; set; } = 50;
    // The last one first
    public List<BreachReport> Reports { get; set; } = new();
}
