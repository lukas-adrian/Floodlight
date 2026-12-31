namespace Floodlight.Core.Models;

/// <summary>Board of a club and what it thinks of the manager. Stored as a part of TransferState.</summary>
public class ClubBoard
{
    // 0 = powder keg, 3 = normal, 5 = loyal. Changes slowly over the years
    public double Calm { get; set; } = 3;
    // The value at the start of the game, the board always tends to it a little
    public double UsualCalm { get; set; } = 3;
    public string President { get; set; } = "";

    // 0 to 100, below BoardRoom.DismissalTrust the manager has to go
    public double Trust { get; set; } = 72;
    public DateTime ManagerSince { get; set; }
    // No manager until this day
    public DateTime? VacantUntil { get; set; }
    // In the running season
    public int Dismissals { get; set; }

    // Place in the league the board wants
    public int GoalPlace { get; set; }
    // Place that fits the squad
    public int RealisticPlace { get; set; }

    // Places in the stadium compared to the start, only for computer clubs
    public double StadiumGrowth { get; set; } = 1;

    // Part of the table that has already been judged
    public int JudgedMatches { get; set; }
    public int JudgedPoints { get; set; }
}
