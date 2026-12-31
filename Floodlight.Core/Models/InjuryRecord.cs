namespace Floodlight.Core.Models;

public enum InjuryCause
{
    Match,
    Training,
    Unknown
}

public enum InjuryType
{
    Knock,
    MusclePull,
    Sprain,
    Fracture,
    Concussion,
    KneeLigament,
    Unknown
}

public class InjuryRecord
{
    public int Id { get; set; }
    public int PlayerId { get; set; }
    public int TeamId { get; set; }

    public InjuryType InjuryType { get; set; }
    public InjuryCause Cause { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime ExpectedReturnDate { get; set; }
    public DateTime? ActualReturnDate { get; set; }

    // Which match caused it (nullable — training injuries have no match)
    public int? MatchRecordId { get; set; }

    // Navigation
    public Player? Player { get; set; }
    public MatchRecord? MatchRecord { get; set; }
}