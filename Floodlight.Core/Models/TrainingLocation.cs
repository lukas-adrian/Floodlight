namespace Floodlight.Core.Models;

/// <summary>
/// A selectable location for Trainingslager events.
/// Loaded from training_locations.json.
/// X/Y coordinates are relative positions for future world map rendering.
/// </summary>
public class TrainingLocation
{
    /// <summary>Unique string id, e.g. "mallorca", "austria_tirol".</summary>
    public string Id { get; set; } = string.Empty;

    public Dictionary<string, string> Names { get; set; } = new();
    public string GetName() =>
        Names.TryGetValue(Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var n) ? n : Names.GetValueOrDefault("en", Id);


    /// <summary>Translation key for the description shown in the event picker.</summary>
    public Dictionary<string, string> Descriptions { get; set; } = new();
    public string GetDescription() =>
        Descriptions.TryGetValue(Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var n) ? n : Descriptions.GetValueOrDefault("en", Id);

    /// <summary>Country name (display only, not a foreign key for now).</summary>
    public Dictionary<string, string> Countries { get; set; } = new();
    public string GetCountry() =>
        Countries.TryGetValue(Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var n) ? n : Countries.GetValueOrDefault("en", Id);

    /// <summary>
    /// Relative X position (0.0–1.0) on the future world map image.
    /// Not used in UI yet — stored for forward compatibility.
    /// </summary>
    public float MapX { get; set; }

    /// <summary>
    /// Relative Y position (0.0–1.0) on the future world map image.
    /// Not used in UI yet — stored for forward compatibility.
    /// </summary>
    public float MapY { get; set; }

    /// <summary>
    /// Cost modifier multiplied on top of the base event cost.
    /// 1.0 = no change, 1.5 = 50% more expensive, 0.8 = cheaper.
    /// </summary>
    public float CostMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Optional daily effect modifier for this location.
    /// Multiplied on top of the event's DailyEffects.
    /// E.g. a hot climate location reduces Condition gain by 20% → Multiplier = 0.8.
    /// Null = no modifier (use event defaults as-is).
    /// </summary>
    public float? EffectMultiplier { get; set; }

    /// <summary>What this place is good for, per player and day. Replaces the effects of the event, empty = use those.</summary>
    public List<EventEffect> DailyEffects { get; set; } = new();

    /// <summary>UI accent color for this location in the picker (hex string).</summary>
    public string Color { get; set; } = "#3498db";
}