using System.Collections.Generic;

namespace Floodlight.Core.Models;

/// <summary>
/// Defines which category an event belongs to.
/// Category drives BOTH training-replace logic AND result screen style.
/// </summary>
public enum EventCategory
{
    Training,   // Replaces training. Result: stat delta summary.
    Match,      // Replaces training. Result: match result screen.
    Social,     // Stacks on top of training. Result: flavor text message.
    Team,       // Stacks on top of training. Result: morale/atmosphere numbers.
    Fans        // Stacks on top of training. Result: flavor text + fan happiness.
}

/// <summary>
/// A single stat effect applied per player per day while the event is active.
/// Field names match Player properties (e.g. "Condition", "Freshness", "Form", "Morale").
/// </summary>
public class EventEffect
{
    /// <summary>Player property name to modify (e.g. "Condition", "Morale").</summary>
    public string Field { get; set; } = string.Empty;

    /// <summary>Delta applied per day. Can be negative.</summary>
    public float Delta { get; set; }
}

/// <summary>
/// One entry in the escalating result pool for a resultGroupId.
/// The pool index used is: Min(timesUsed, Results.Count - 1).
/// </summary>
public class EventResultEntry
{
    /// <summary>Translation key for the flavor/result text shown on the result screen.</summary>
    public string TextKey { get; set; } = string.Empty;

    /// <summary>
    /// Optional extra one-time effects applied only when this result fires
    /// (on top of the daily effects already applied during the event).
    /// </summary>
    public List<EventEffect> BonusEffects { get; set; } = new();
    
    /// <summary>What happened, by language.</summary>
    public Dictionary<string, string> Texts { get; set; } = new();
    public string GetText() => EventExtra.GetText(Texts);

    /// <summary>Something that only happens now and then.</summary>
    public EventExtra? Extra { get; set; }

    public string? FlavorText { get; set; }
    public double MotivationDelta { get; set; }
    public double AtmosphereDelta { get; set; }
    public double FanHappinessDelta { get; set; }
    public Dictionary<int, Dictionary<string, double>> PlayerDeltas { get; set; } = new();

    public double GetPlayerDelta(int playerId, string stat)
    {
        if (PlayerDeltas.TryGetValue(playerId, out var stats))
            if (stats.TryGetValue(stat, out var delta))
                return delta;
        return 0.0;
    }
}

/// <summary>Consequence with a chance: an article in the press or a talent for the youth team.</summary>
public class EventExtra
{
    /// <summary>0 to 1.</summary>
    public double Chance { get; set; }
    /// <summary>A new junior, his name replaces {player} in the text.</summary>
    public bool FindsTalent { get; set; }
    public double FanHappinessDelta { get; set; }
    public List<EventEffect> BonusEffects { get; set; } = new();
    public Dictionary<string, string> Texts { get; set; } = new();
    public string GetText() => GetText(Texts);

    public static string GetText(Dictionary<string, string> texts) =>
        texts.GetValueOrDefault(Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName ?? "en") ?? texts.GetValueOrDefault("en", "");
}

/// <summary>
/// The static definition of a calendar event, loaded from events.json.
/// One definition = one schedulable event type.
/// </summary>
public class CalendarEventDefinition
{
    /// <summary>Unique string id, e.g. "trainingslager", "saufabend".</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Translation key for the display name.</summary>
    public Dictionary<string, string> Names { get; set; } = new();
    public string GetName() =>
        Names.TryGetValue(Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var n) ? n : Names.GetValueOrDefault("en", Id);

    /// <summary>Translation key for the description shown in the event picker.</summary>
    public Dictionary<string, string> Descriptions { get; set; } = new();
    public string GetDescription() =>
        Descriptions.TryGetValue(Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var n) ? n : Descriptions.GetValueOrDefault("en", Id);
    
    /// <summary>Category drives training-replace logic and result screen style.</summary>
    public EventCategory Category { get; set; }

    /// <summary>Minimum duration the player can choose (in days).</summary>
    public int MinDays { get; set; } = 1;

    /// <summary>Maximum duration the player can choose (in days).</summary>
    public int MaxDays { get; set; } = 1;

    /// <summary>Cost in currency units deducted when event is scheduled.</summary>
    public int Cost { get; set; }
    
    public int DefaultDurationDays { get; set; } = 1;

    /// <summary>
    /// Groups events for repeat-penalty escalation.
    /// E.g. all "Essen gehen" variants share one resultGroupId so
    /// overuse escalates across the whole group.
    /// </summary>
    public string ResultGroupId { get; set; } = string.Empty;

    /// <summary>
    /// Escalating result pool. Index = Min(timesGroupUsed, Count - 1).
    /// </summary>
    public List<EventResultEntry> Results { get; set; } = new();

    /// <summary>
    /// Daily effects applied per player for every active day of this event.
    /// </summary>
    public List<EventEffect> DailyEffects { get; set; } = new();

    /// <summary>
    /// Optional prerequisite condition that must be true for this event to appear.
    /// Resolved by CalendarEventPrerequisiteResolver in C#.
    /// Examples: "WonLeague", "WonCup", "WonPromotion"
    /// Null = always available.
    /// </summary>
    public string? Prerequisite { get; set; }

    /// <summary>Only in these months, 1 to 12. Empty = the whole year.</summary>
    public List<int> Months { get; set; } = new();

    /// <summary>A Christmas party or a title is only celebrated once per season.</summary>
    public bool IsOncePerSeason { get; set; }

    /// <summary>
    /// For Category == Match events: how many opponent teams must the player pick?
    /// 1 = Freundschaftsspiel, 3 = Turnier.
    /// </summary>
    public int OpponentCount { get; set; } = 0;

    /// <summary>
    /// For Category == Training events: does this event use a location picker?
    /// </summary>
    public bool HasLocationPicker { get; set; } = false;

    /// <summary>
    /// UI accent color shown in the calendar and event picker (hex string, e.g. "#e67e22").
    /// </summary>
    public string Color { get; set; } = "#888888";
}
