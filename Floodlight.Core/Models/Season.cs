namespace Floodlight.Core.Models;

public class Season
{
    public int Id { get; set; }
    public int LeagueId { get; set; }
    public int Year { get; set; }
    public int CurrentMatchday { get; set; }
    public bool IsFinished { get; set; }
    
    public League League { get; set; }
}