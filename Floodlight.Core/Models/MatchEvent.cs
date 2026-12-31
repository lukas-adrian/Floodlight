namespace Floodlight.Core.Models;

public class MatchEvent
{
    public int Minute { get; set; }
    public MatchEventType Type { get; set; }
    public bool IsHomeTeam { get; set; }
    public string Description { get; set; } = string.Empty;

    public bool IsManagerAction { get; set; }
    
    public Player? MainPlayer { get; set; }
    public Player? SecondaryPlayer { get; set; }

    // For substitutions: who came on
    public Player? PlayerIn { get; set; }

    // For goals: was it a header? penalty? free kick?
    public bool IsHeader { get; set; }
    public bool IsPenalty { get; set; }
    public bool IsFreekick { get; set; }
}