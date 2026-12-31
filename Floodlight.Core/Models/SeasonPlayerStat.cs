namespace Floodlight.Core.Models;

public class SeasonPlayerStat
{
    public int Id { get; set; }
    public int SeasonId { get; set; }
    public int PlayerId { get; set; }
    public int TeamId { get; set; }

    public int MatchesPlayed { get; set; }
    public int MinutesPlayed { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int YellowCards { get; set; }
    public int RedCards { get; set; }
    // Newer than the other columns, see SaveGameService.UpdateSchema
    public int CleanSheets { get; set; }
    public double MatchRatingSum { get; set; }
    public int MatchRatingCount { get; set; }

    // Computed, not stored
    public double AverageMatchRating => MatchRatingCount > 0 ? Math.Round(MatchRatingSum / MatchRatingCount, 2) : 0;

    // Navigation
    public Season? Season { get; set; }
    public Player? Player { get; set; }
    public Team? Team { get; set; }
}