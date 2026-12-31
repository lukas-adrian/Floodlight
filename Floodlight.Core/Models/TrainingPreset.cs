using System;
using System.Collections.Generic;

namespace Floodlight.Core.Models;

public class TrainingPreset
{
    public string NameKey { get; set; } = string.Empty;
    public string FallbackName { get; set; } = string.Empty; // New property
    // Saved by the player, FallbackName is what he has written
    public bool IsOwn { get; set; }
    public Dictionary<DayOfWeek, List<string>> Schedule { get; set; } = new();
}

public class TrainingPresetContainer
{
    public List<TrainingPreset> Presets { get; set; } = new();
}
