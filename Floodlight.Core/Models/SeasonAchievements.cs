namespace Floodlight.Core.Models;

/// <summary>
/// Tracks what the player's team has achieved in the current season.
/// Used by CalendarEventPrerequisiteResolver to gate conditional events.
/// Add to GameWorld as: public SeasonAchievements CurrentSeasonAchievements { get; set; } = new();
/// </summary>
public class SeasonAchievements
{
    public bool WonLeague { get; set; }
    public bool WonCup { get; set; }
    public bool WonPromotion { get; set; }
    public bool IsRelegated { get; set; }
    // No more matches for the own team, only the last week to celebrate is left
    public bool IsSeasonOver { get; set; }
    // Add more as needed (WonSuperCup, etc.)

    public void Reset()
    {
        WonLeague = false;
        WonCup = false;
        WonPromotion = false;
        IsRelegated = false;
        IsSeasonOver = false;
    }
}