using System.Collections.Generic;
using System.Numerics;

namespace Floodlight.Core.Models;

// The TacticalZone enum is now correctly defined in its own file: TacticalZone.cs

public class FormationSlot
{
    public Vector2 Position { get; set; }
    public TacticalZone Zone { get; set; }
    public Player? AssignedPlayer { get; set; }
}

public class Formation
{
    public string Name { get; set; } = "Custom";
    public List<FormationSlot> Slots { get; set; } = new();

    public Formation()
    {
        // Constructor creates an EMPTY formation.
        // Slots are added by the FormationLibrary or when loading data.
    }
}
