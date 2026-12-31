namespace Floodlight.Core.Models;

public class PlayerMatchStat
{
    public int Id { get; set; }
    public int MatchRecordId { get; set; }
    public int PlayerId { get; set; }
    public int TeamId { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int YellowCards { get; set; }
    public bool RedCard { get; set; }
    public float MatchRating { get; set; }
    
    public int MinutesPlayed { get; set; }
    public bool WasSubstituted { get; set; }
    public int? SubstitutedAtMinute { get; set; }
    public Position PositionPlayed { get; set; }
    
    public MatchRecord  MatchResult { get; set; }
    public Player Player { get; set; }
}