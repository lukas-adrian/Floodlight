namespace Floodlight.Core.Models;

public class MatchEventRecord
{
    public int Id { get; set; }
    public int MatchRecordId { get; set; }
    public int Minute { get; set; }
    public MatchEventType Type { get; set; }
    public bool IsHomeTeam { get; set; }

    // Scorer, carded player, player subbed off
    public int? MainPlayerId { get; set; }

    // Assister, player subbed on
    public int? SecondaryPlayerId { get; set; }

    public MatchRecord MatchRecord { get; set; } = null!;
    public Player? MainPlayer { get; set; }
    public Player? SecondaryPlayer { get; set; }
}