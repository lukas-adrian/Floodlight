namespace Floodlight.Core.Models;

public class LeagueTableEntry
{
    public Team Team { get; }
    public int Played { get; set; }
    public int Won { get; set; }
    public int Drawn { get; set; }
    public int Lost { get; set; }
    public int GoalsFor { get; set; }
    public int GoalsAgainst { get; set; }
    public int GoalDifference => GoalsFor - GoalsAgainst;
    // Points taken away by the association
    public int Deduction { get; set; }
    // Points lost when the league was divided into two rounds
    public int SplitDeduction { get; set; }
    // After the division nobody can leave the lower group any more
    public bool IsInLowerGroup { get; set; }
    /// <summary>Points of all matches, also those that were halved.</summary>
    public int EarnedPoints => (Won * 3) + Drawn - Deduction;
    public int Points => EarnedPoints - SplitDeduction;

    public LeagueTableEntry(Team team)
    {
        Team = team;
    }
}
