using System.Collections.Generic;

namespace Floodlight.Core.Models;

public static class TacticalZoneConstants
{
    // Pitch Dimensions: X (0-100), Y (0-200)
    
    public static readonly Dictionary<TacticalZone, ZoneRect> Zones = new()
    {
        { TacticalZone.Goalkeeper, new ZoneRect(40, PitchConstants.LogicalHeight * 0.90f, 20, PitchConstants.LogicalHeight * 0.10f) },
    
        // All 5 defensive zones (use subset based on formation)
        { TacticalZone.LeftFullback, new ZoneRect(0, PitchConstants.LogicalHeight * 0.727f, 20, PitchConstants.LogicalHeight * 0.173f) },
        { TacticalZone.LeftCenterBack, new ZoneRect(20, PitchConstants.LogicalHeight * 0.727f, 20, PitchConstants.LogicalHeight * 0.173f) },
        { TacticalZone.CenterBack, new ZoneRect(40, PitchConstants.LogicalHeight * 0.727f, 20, PitchConstants.LogicalHeight * 0.173f) },
        { TacticalZone.RightCenterBack, new ZoneRect(60, PitchConstants.LogicalHeight * 0.727f, 20, PitchConstants.LogicalHeight * 0.173f) },
        { TacticalZone.RightFullback, new ZoneRect(80, PitchConstants.LogicalHeight * 0.727f, 20, PitchConstants.LogicalHeight * 0.173f) },
    
        { TacticalZone.DefensiveMidfielder, new ZoneRect(25, PitchConstants.LogicalHeight * 0.573f, 50, PitchConstants.LogicalHeight * 0.153f) },
    
        { TacticalZone.LeftMidfielder, new ZoneRect(0, PitchConstants.LogicalHeight * 0.30f, 25, PitchConstants.LogicalHeight * 0.427f) },
        { TacticalZone.CentralMidfielder, new ZoneRect(25, PitchConstants.LogicalHeight * 0.427f, 50, PitchConstants.LogicalHeight * 0.153f) },
        { TacticalZone.RightMidfielder, new ZoneRect(75, PitchConstants.LogicalHeight * 0.30f, 25, PitchConstants.LogicalHeight * 0.427f) },

        { TacticalZone.AttackingMidfielder, new ZoneRect(25, PitchConstants.LogicalHeight * 0.30f, 50, PitchConstants.LogicalHeight * 0.127f) },
    
        { TacticalZone.LeftWinger, new ZoneRect(0, 0, 25, PitchConstants.LogicalHeight * 0.30f) },
        { TacticalZone.RightWinger, new ZoneRect(75, 0, 25, PitchConstants.LogicalHeight * 0.30f) },
    
        { TacticalZone.Striker, new ZoneRect(25, 0, 50, PitchConstants.LogicalHeight * 0.30f) }
    };
}
