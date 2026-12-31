namespace Floodlight.Core.Models;

public class MatchResult
{
    public int HomeGoals { get; set; }
    public int AwayGoals { get; set; }

    public int HomeShots { get; set; }
    public int AwayShots { get; set; }
    public int HomeShotsOnTarget { get; set; }
    public int AwayShotsOnTarget { get; set; }

    public double HomePossession { get; set; }
    public double AwayPossession { get; set; }

    public List<MatchEvent> Events { get; set; } = new();
}