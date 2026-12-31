namespace Floodlight.Core.Models;

public class MatchRecord
{
    public int Id { get; set; }
    public int SeasonId { get; set; }
    public int Matchday { get; set; }
    public int HomeTeamId { get; set; }
    public int AwayTeamId { get; set; }
    public int HomeGoals { get; set; }
    public int AwayGoals { get; set; }
    public bool IsPlayed { get; set; }
    
    public int HomeShots { get; set; }
    public int AwayShots { get; set; }
    public int HomeShotsOnTarget { get; set; }
    public int AwayShotsOnTarget { get; set; }
    public double HomePossession { get; set; }
    public double AwayPossession { get; set; }
    
    // MatchReport as text, read and written with raw SQL because the start databases do not have the column
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? Report { get; set; }

    public Season Season { get; set; }
    public Team HomeTeam { get; set; }
    public Team AwayTeam { get; set; }
}