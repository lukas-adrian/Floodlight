using System.Collections.Generic;

namespace Floodlight.Core.Models;

/// <summary>
/// Tracks how many times each resultGroupId has been used this season.
/// Used to pick the correct escalating result from CalendarEventDefinition.Results.
/// Lives in the save file (attached to GameWorld or Season).
/// 
/// Usage pattern:
///   index = Min(log.GetUsageCount(groupId), definition.Results.Count - 1)
///   result = definition.Results[index]
///   log.Increment(groupId)  // called after result fires
/// </summary>
public class SeasonEventLog
{
    /// <summary>
    /// Key = resultGroupId (e.g. "saufabend_group", "essen_group")
    /// Value = number of times this group has been used this season.
    /// </summary>
    public Dictionary<string, int> UsageCounts { get; set; } = new();

    /// <summary>Returns how many times this group has fired this season.</summary>
    public int GetUsageCount(string resultGroupId)
    {
        return UsageCounts.TryGetValue(resultGroupId, out var count) ? count : 0;
    }

    /// <summary>Increments the usage count for a group after a result fires.</summary>
    public void Increment(string resultGroupId)
    {
        if (UsageCounts.ContainsKey(resultGroupId))
            UsageCounts[resultGroupId]++;
        else
            UsageCounts[resultGroupId] = 1;
    }

    /// <summary>
    /// Returns the result index to use for the given definition.
    /// Clamped to the last available result so it never goes out of range.
    /// </summary>
    public int GetResultIndex(string resultGroupId, int resultPoolSize)
    {
        if (resultPoolSize <= 0) return 0;
        var count = GetUsageCount(resultGroupId);
        return System.Math.Min(count, resultPoolSize - 1);
    }

    /// <summary>Resets all counts — call at the start of a new season.</summary>
    public void ResetForNewSeason()
    {
        UsageCounts.Clear();
    }
}