namespace Floodlight.Core.Models;

/// <summary>
/// Resolves prerequisite strings from events.json into actual runtime conditions.
/// Add new cases here as your game systems grow.
/// 
/// Usage:
///   bool available = CalendarEventPrerequisiteResolver.IsMet("WonLeague", gameWorld);
/// </summary>
public static class CalendarEventPrerequisiteResolver
{
    /// <summary>
    /// Returns true if the given prerequisite condition is currently met.
    /// Null or empty prerequisite always returns true (no condition = always available).
    /// </summary>
    public static bool IsMet(string? prerequisite, GameWorld gameWorld)
    {
        if (string.IsNullOrEmpty(prerequisite))
            return true;

        return prerequisite switch
        {
            "WonLeague"    => gameWorld.CurrentSeasonAchievements.WonLeague,
            "WonCup"       => gameWorld.CurrentSeasonAchievements.WonCup,
            "WonPromotion" => gameWorld.CurrentSeasonAchievements.WonPromotion,
            "IsRelegated"  => gameWorld.CurrentSeasonAchievements.IsRelegated,
            "SeasonOver"   => gameWorld.CurrentSeasonAchievements.IsSeasonOver,
            // Add more as needed:
            // "LostLastFive" => gameWorld.RecentForm.LastFiveLosses >= 5,
            // "IsWinter"     => gameWorld.CurrentDate.Month is 12 or 1 or 2,
            _ => false // Unknown prerequisite = not met (safe default)
        };
    }
}