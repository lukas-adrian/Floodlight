namespace Floodlight.Core.Models;

public enum FanRecruiting
{
    None,
    NextMonth,
    Always
}

/// <summary>What the club does for its fans, part of ClubStadium. The short mood is ClubStadium.FanMood.</summary>
public class ClubFans
{
    // Percent more visitors than usual, goes back slowly
    public double Following { get; set; }

    // For one home match only
    public int FreeTickets { get; set; }
    public DateTime? FreeTicketsDate { get; set; }

    // Euros for everybody who travels to an away match
    public int AwaySubsidy { get; set; }

    public FanRecruiting Recruiting { get; set; }
    // Campaigns shortly before, every one makes the next one more expensive
    public int Campaigns { get; set; }
}
