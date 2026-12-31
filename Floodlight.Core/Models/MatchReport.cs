using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Interfaces;

namespace Floodlight.Core.Models;

/// <summary>Goal, card, injury, substitution or missed penalty. Short names, there are thousands of them in a save.</summary>
public class ReportEvent
{
    [JsonPropertyName("m")] public int Minute { get; set; }
    [JsonPropertyName("t")] public MatchEventType Type { get; set; }
    [JsonPropertyName("h")] public bool IsHomeTeam { get; set; }
    [JsonPropertyName("p")] public int PlayerId { get; set; }
    // Assist, or who came on
    [JsonPropertyName("s")] public int SecondPlayerId { get; set; }
    [JsonPropertyName("e")] public bool IsPenalty { get; set; }
}

/// <summary>Only known for the matches of the manager.</summary>
public class ReportPlayer
{
    [JsonPropertyName("p")] public int PlayerId { get; set; }
    [JsonPropertyName("h")] public bool IsHomeTeam { get; set; }
    [JsonPropertyName("o")] public Position Position { get; set; }
    [JsonPropertyName("m")] public int Minutes { get; set; }
    // 0 = too short on the pitch
    [JsonPropertyName("n")] public double Note { get; set; }
}

/// <summary>What is left of a match for the statistics, stored as text with the result.</summary>
public class MatchReport
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    [JsonPropertyName("e")] public List<ReportEvent> Events { get; set; } = new();
    [JsonPropertyName("p")] public List<ReportPlayer>? Players { get; set; }
    // Only stored for the matches of the manager. 0 = not known
    [JsonPropertyName("v")] public int Visitors { get; set; }
    [JsonPropertyName("c")] public int Capacity { get; set; }
    // The visitors of another club
    [JsonPropertyName("g")] public bool IsGuess { get; set; }

    [JsonIgnore] public int HalfTimeHome => Events.Count(e => IsGoal(e) && e.IsHomeTeam && e.Minute <= 45);
    [JsonIgnore] public int HalfTimeAway => Events.Count(e => IsGoal(e) && !e.IsHomeTeam && e.Minute <= 45);

    public static bool IsGoal(ReportEvent e) => e.Type is MatchEventType.Goal or MatchEventType.OwnGoal;

    /// <summary>Null for matches from before the reports.</summary>
    public static MatchReport? Read(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        try
        {
            return JsonSerializer.Deserialize<MatchReport>(text, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string Write() => JsonSerializer.Serialize(this, Options);

    /// <summary>The live match with the notes of all players.</summary>
    public static MatchReport Create(LiveMatchState state, Func<SquadMatchState, PlayerMatchSlot, double> getNote)
    {
        var report = Create(state.Events, []);
        report.Players = new[] { state.Home, state.Away }.SelectMany(squad => squad.PitchPlayers.Where(p => p.MinutesPlayed > 0)
            .Select(p => new ReportPlayer
            {
                PlayerId = p.Player.Id, IsHomeTeam = squad == state.Home, Position = p.AssignedPosition, Minutes = p.MinutesPlayed,
                Note = Math.Round(getNote(squad, p), 1)
            })).ToList();
        return report;
    }

    public static MatchReport Create(MatchResultSimple result) => new()
    {
        Events = result.Events.Where(e => e.Type == MatchEventTypeSimple.Goal).Select(e => new ReportEvent
        {
            Minute = e.Minute, Type = MatchEventType.Goal, IsHomeTeam = e.IsHomeTeam, IsPenalty = e.IsPenalty,
            PlayerId = e.MainPlayer?.Id ?? 0, SecondPlayerId = e.SecondaryPlayer?.Id ?? 0
        }).Concat(result.Incidents.Select(ToEvent)).OrderBy(e => e.Minute).ToList()
    };

    public static MatchReport Create(IEnumerable<MatchEvent> events, IEnumerable<MatchIncident> incidents) => new()
    {
        Events = events.Where(e => e.Type is MatchEventType.Goal or MatchEventType.OwnGoal or MatchEventType.PenaltyMissed or MatchEventType.YellowCard
                or MatchEventType.RedCard or MatchEventType.YellowRedCard or MatchEventType.Injury or MatchEventType.Substitution)
            .Select(e => new ReportEvent
            {
                Minute = e.Minute, Type = e.Type, IsHomeTeam = e.IsHomeTeam, IsPenalty = e.IsPenalty,
                PlayerId = e.MainPlayer?.Id ?? 0, SecondPlayerId = (e.PlayerIn ?? e.SecondaryPlayer)?.Id ?? 0
            }).Concat(incidents.Select(ToEvent)).OrderBy(e => e.Minute).ToList()
    };

    private static ReportEvent ToEvent(MatchIncident incident) => new()
        { Minute = incident.Minute, Type = incident.Type, IsHomeTeam = incident.IsHomeTeam, PlayerId = incident.Player.Id };
}
