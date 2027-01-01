using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>One sound to play. Level: 1 = the home fans.</summary>
public record SoundCue(SoundKind Kind, string Path, double Level);

/// <summary>Chooses the sounds for one minute of a live match. Nothing here changes the match.</summary>
public class MatchSounds(Team home, Team away, Random random)
{
    // There are fewer fans of the guests
    private const double AwayLevel = 0.6;

    private readonly Dictionary<(Team?, SoundKind), string> _last = new();

    public List<SoundCue> GetCues(LiveMatchState state, IReadOnlyCollection<MatchEvent> events, IEnumerable<AtmosphereLine> lines)
    {
        var cues = new List<SoundCue>();
        void Add(SoundKind kind, bool isHome) => AddFile(kind, Pick(isHome ? home : away, kind), isHome ? 1 : AwayLevel);
        void AddFile(SoundKind kind, string? path, double level)
        {
            if (path != null) cues.Add(new SoundCue(kind, path, level));
        }

        if (state.CurrentMinute == 1) Add(SoundKind.Entrance, true);
        SoundKind? whistle = state.IsFinished ? SoundKind.WhistleEnd
            : state.IsHalfTime || state.IsExtraTimeBreak ? SoundKind.WhistleHalfTime
            : state.CurrentMinute == 1 ? SoundKind.Whistle : null;
        if (whistle is { } kind) AddFile(kind, Pick(null, kind) ?? Pick(null, SoundKind.Whistle), 1);

        foreach (var ev in events)
            switch (ev.Type)
            {
                case MatchEventType.Goal:
                    Add(SoundKind.Goal, ev.IsHomeTeam);
                    // The silence of the guests is not heard, the home fans are
                    if (!ev.IsHomeTeam) Add(SoundKind.Anger, true);
                    break;
                case MatchEventType.OwnGoal:
                    // The scorer belongs to the other team
                    Add(SoundKind.Goal, !ev.IsHomeTeam);
                    break;
                case MatchEventType.Miss:
                    Add(SoundKind.Chance, ev.IsHomeTeam);
                    break;
                case MatchEventType.PenaltyMissed or MatchEventType.RedCard or MatchEventType.YellowRedCard:
                    Add(SoundKind.Anger, ev.IsHomeTeam);
                    break;
            }

        if (state.IsFinished)
        {
            int difference = state.HomeGoals - state.AwayGoals;
            if (difference == 0) difference = (state.HomePenalties ?? 0) - (state.AwayPenalties ?? 0);
            if (difference != 0) Add(difference > 0 ? SoundKind.Victory : SoundKind.Defeat, true);
            return cues;
        }

        // The chants in the text, some of them have their own file
        foreach (var line in lines.Where(l => l.IsChant))
            AddFile(SoundKind.Chant, GetFanFile(line.Sound) ?? Pick(line.IsHomeTeam ? home : away, SoundKind.Chant), line.IsHomeTeam ? 1 : AwayLevel);
        return cues;
    }

    /// <summary>Sounds for a shot in the penalty shootout.</summary>
    public List<SoundCue> GetCues(PenaltyShot shot)
    {
        var kind = shot.IsGoal ? SoundKind.Goal : SoundKind.Anger;
        return Pick(shot.IsHomeTeam ? home : away, kind) is { } path ? [new SoundCue(kind, path, shot.IsHomeTeam ? 1 : AwayLevel)] : [];
    }

    private static string? GetFanFile(string name)
    {
        // The name comes from a file that anybody can change
        string path = Path.Combine(PathService.FanSoundsDirectory, Path.GetFileName(name));
        return name != "" && File.Exists(path) ? path : null;
    }

    /// <summary>Not the same one twice in a row, if there are others.</summary>
    private string? Pick(Team? team, SoundKind kind)
    {
        var files = team == null ? SoundLibrary.GetStandard(kind) : SoundLibrary.Get(team, kind);
        if (files.Count == 0) return null;
        if (files.Count > 1) files.Remove(_last.GetValueOrDefault((team, kind), ""));
        return _last[(team, kind)] = files[random.Next(files.Count)];
    }
}
