using System;
using System.Collections.Generic;

namespace Floodlight.Core.Models;

/// <summary>
/// A concrete scheduled event placed on the calendar by the player.
/// This is what gets saved and what SimulateWeek reads each day.
/// </summary>
public class CalendarEventInstance
{
    /// <summary>Unique instance id (Guid) for save/load identity.</summary>
    public string InstanceId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>References CalendarEventDefinition.Id (e.g. "trainingslager").</summary>
    public string DefinitionId { get; set; } = string.Empty;

    /// <summary>First day of the event (inclusive).</summary>
    public DateTime StartDate { get; set; }

    /// <summary>Last day of the event (inclusive).</summary>
    public DateTime EndDate { get; set; }

    /// <summary>Total number of days (EndDate - StartDate + 1).</summary>
    public int DurationDays => (EndDate - StartDate).Days + 1;

    /// <summary>
    /// For Match events: the opponent team ids picked by the player.
    /// Freundschaftsspiel = 1 entry, Turnier = 3 entries.
    /// </summary>
    public List<int> OpponentTeamIds { get; set; } = new();

    /// <summary>The friendly takes place at the opponent. Always false for tournaments.</summary>
    public bool IsAway { get; set; }

    /// <summary>
    /// For Training events with location picker: the chosen location id
    /// from training_locations.json.
    /// </summary>
    public string? LocationId { get; set; }

    /// <summary>Already paid, comes back if the event is deleted before it starts.</summary>
    public long Cost { get; set; }

    /// <summary>
    /// Whether the event has already been resolved (result screen shown).
    /// Prevents double-resolving on reload.
    /// </summary>
    public bool IsResolved { get; set; } = false;

    /// <summary>
    /// Snapshot of which result entry fired (index into Definition.Results).
    /// Stored so the result screen can re-show after a reload.
    /// </summary>
    public int FiredResultIndex { get; set; } = -1;

    /// <summary>Returns true if the given date falls within this event's range.</summary>
    public bool IsActiveOn(DateTime date) =>
        date.Date >= StartDate.Date && date.Date <= EndDate.Date;

    /// <summary>Returns true if this event overlaps with another instance.</summary>
    public bool OverlapsWith(CalendarEventInstance other) =>
        StartDate.Date <= other.EndDate.Date && EndDate.Date >= other.StartDate.Date;
    
    public bool OverlapsWith(DateTime start, DateTime end)
    {
        return StartDate <= end && EndDate >= start;
    }
}
