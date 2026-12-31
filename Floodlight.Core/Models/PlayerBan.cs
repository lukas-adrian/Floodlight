namespace Floodlight.Core.Models;

/// <summary>Cards of a player in one competition. A ban only counts in the competition of the card.</summary>
public class PlayerBan
{
    public int Id { get; set; }
    public int PlayerId { get; set; }
    // Name of the competition
    public string Competition { get; set; } = string.Empty;
    public int YellowCards { get; set; }
    // Matches the player still has to miss
    public int Matches { get; set; }
}

/// <summary>League or cup, with the number of yellow cards that lead to a ban.</summary>
public record Competition(string Name, int YellowLimit)
{
    public static readonly Competition League = new("League", 5);

    /// <summary>European cups allow one yellow card more than national ones.</summary>
    public static Competition For(Cup? cup) =>
        cup == null ? League : new Competition(cup.Name, cup.CountryCode == null ? 3 : 2);
}

/// <summary>Card or injury in a match. Length = matches of the ban or days of the injury.</summary>
public record MatchIncident(int Minute, MatchEventType Type, bool IsHomeTeam, Player Player, int Length, string Description)
{
    public bool IsSentOff => Type is MatchEventType.RedCard or MatchEventType.YellowRedCard;
}
