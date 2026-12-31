using System;

namespace Floodlight.Core.Models;

public class LeagueRules
{
    public int Id { get; set; }
    public string Name { get; set; }
    
    // Scheduling - Start
    public int StartMonth { get; set; } // 1-12
    public int StartWeekOfMonth { get; set; } // 1-4
    public DayOfWeek MatchDay { get; set; }
    
    // Scheduling - Winter Break
    public int WinterBreakStartMonth { get; set; }
    public int WinterBreakStartWeek { get; set; }
    public int WinterBreakEndMonth { get; set; }
    public int WinterBreakEndWeek { get; set; }
    
    // Scheduling - End
    public int EndMonth { get; set; }
    public int EndWeekOfMonth { get; set; }
    
    // Competition Structure
    public int RoundsPerSeason { get; set; } = 2; // 1 = Single, 2 = Double Round Robin
    
    // Points & Spots
    public int PointsForWin { get; set; } = 3;
    public int RelegationSpots { get; set; } = 3;
    public int RelegationPlayoffSpots { get; set; } = 0;
    
    // Squad
    public int MaxForeigners { get; set; } = 99;
    public int MaxBenchPlayers { get; set; } = 7;
}
