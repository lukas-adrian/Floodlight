namespace Floodlight.Core.Models;

/// <summary>
/// Progress of the running game that has no table of its own. Exactly one row per save.
/// </summary>
public class GameState
{
    public int Id { get; set; }

    // The running season. Its fixtures, results and scorers are in the season tables
    public int SeasonId { get; set; }
    public DateTime CurrentDate { get; set; }

    // Lists without queries of their own, stored as JSON
    public string ScheduledEventsJson { get; set; } = "[]";
    public string EventUsageJson { get; set; } = "{}";
    public string TrainingPlanJson { get; set; } = "null";
    public string PlayerSkillsJson { get; set; } = "[]";
}
