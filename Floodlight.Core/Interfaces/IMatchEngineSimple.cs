using Floodlight.Core.Models;
using System.Collections.Generic;

namespace Floodlight.Core.Interfaces;

public interface IMatchEngineSimple
{
    MatchResultSimple SimulateMatch(MatchSquad home, MatchSquad away, GameConfig config, bool isNeutralGround = false);
}

public class MatchResultSimple
{
    public int HomeGoals { get; set; }
    public int AwayGoals { get; set; }
    
    // New Stats
    public int HomeShots { get; set; }
    public int AwayShots { get; set; }
    public int HomeShotsOnTarget { get; set; }
    public int AwayShotsOnTarget { get; set; }
    public double HomePossession { get; set; } // 0.0 to 1.0
    public double AwayPossession { get; set; } // 0.0 to 1.0
    
    public List<MatchEventSimple> Events { get; set; } = new();
    public List<MatchIncident> Incidents { get; set; } = new();
}

public class MatchEventSimple
{
    public int Minute { get; set; }
    public MatchEventTypeSimple Type { get; set; }
    public bool IsHomeTeam { get; set; }
    public string Description { get; set; } = string.Empty;
    
    public Player? MainPlayer { get; set; }      
    public Player? SecondaryPlayer { get; set; }
    public bool IsPenalty { get; set; }
}

public enum MatchEventTypeSimple
{
    Goal,
    Miss,
    Card,
    Substitution,
    Commentary
}
