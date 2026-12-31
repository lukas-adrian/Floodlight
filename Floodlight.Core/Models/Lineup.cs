using System.Collections.Generic;

namespace Floodlight.Core.Models;

public class Lineup
{
    public string FormationName { get; set; } = "4-4-2";
    public List<LineupSlot> Pitch { get; set; } = new();
    public List<int> Bench { get; set; } = new(); // List of Player IDs
}

public class LineupSlot
{
    public int PlayerId { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public TacticalZone Zone { get; set; }
}
