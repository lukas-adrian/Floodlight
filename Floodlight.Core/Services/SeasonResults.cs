using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Results and scorers of the running season. SaveGameService writes them into the save.
/// </summary>
public class SeasonResults
{
    // Small leagues play four rounds, so the same pairing exists more than once per season
    private readonly Dictionary<(int HomeId, int AwayId, int Matchday), MatchRecord> _results = new();
    private readonly Dictionary<int, TopScorerEntry> _scorers = new();

    /// <summary>Highest matchday with a result, 0 before the first one.</summary>
    public int LastMatchday { get; private set; }

    public IEnumerable<TopScorerEntry> TopScorers => _scorers.Values
        .Where(s => s.Goals > 0)
        .OrderByDescending(s => s.Goals)
        .ThenByDescending(s => s.Assists)
        .ThenBy(s => s.Player.ShortName);

    public TopScorerEntry? GetStats(Player player) => _scorers.GetValueOrDefault(player.Id);

    /// <summary>Everybody who has played, unsorted.</summary>
    public IEnumerable<TopScorerEntry> AllScorers => _scorers.Values;

    /// <summary>Takes over a result from a save.</summary>
    public void Restore(MatchRecord record)
    {
        _results[(record.HomeTeamId, record.AwayTeamId, record.Matchday)] = record;
        LastMatchday = Math.Max(LastMatchday, record.Matchday);
    }

    /// <summary>Takes over the statistics of a player from a save.</summary>
    public void Restore(TopScorerEntry scorer) => _scorers[scorer.Player.Id] = scorer;

    /// <summary>The finished match, or null if it has not been played yet.</summary>
    public MatchRecord? GetResult(Team home, Team away, int matchday) =>
        _results.GetValueOrDefault((home.Id, away.Id, matchday));

    /// <summary>Books a complete matchday, called once at full time.</summary>
    public void RecordMatchDay(LiveMatchState state, int matchday)
    {
        if (TryRecord(state.Home.Team, state.Away.Team, state.HomeGoals, state.AwayGoals, state.Events, matchday, CreateReport(state)))
        {
            foreach (var squad in new[] { state.Home, state.Away })
            {
                foreach (var slot in squad.PitchPlayers.Where(p => p.MinutesPlayed > 0))
                {
                    var entry = GetEntry(slot.Player, squad.Team);
                    entry.Matches++;
                    if (MatchNoteCalculator.HasNote(slot))
                    {
                        entry.RatingSum += MatchNoteCalculator.Calculate(state, squad, slot);
                        entry.RatingCount++;
                    }
                    entry.YellowCards += slot.YellowCards;
                    if (slot.RedCard) entry.RedCards++;
                    int conceded = squad == state.Home ? state.AwayGoals : state.HomeGoals;
                    if (slot.AssignedPosition == Position.GK && conceded == 0) entry.CleanSheets++;
                }
            }
        }

        foreach (var side in state.SideMatches)
        {
            if (!TryRecord(side.HomeTeam, side.AwayTeam, side.HomeGoals, side.AwayGoals, side.AllEvents, matchday,
                    MatchReport.Create(side.AllEvents, side.Incidents))) continue;
            AddMatch(side.HomeLineup, side.HomeTeam, side.AwayGoals);
            AddMatch(side.AwayLineup, side.AwayTeam, side.HomeGoals);
            AddCards(side.HomeTeam, side.AwayTeam, side.Incidents);
        }
    }

    /// <summary>Books a match of the BatchSimEngine.</summary>
    public void Record(MatchSquad home, MatchSquad away, MatchResultSimple result, int matchday)
    {
        if (!TryAdd(home.Team, away.Team, result.HomeGoals, result.AwayGoals, matchday, MatchReport.Create(result))) return;

        foreach (var goal in result.Events.Where(e => e.Type == MatchEventTypeSimple.Goal))
            AddGoal(goal.IsHomeTeam ? home.Team : away.Team, goal.MainPlayer, goal.SecondaryPlayer);
        AddMatch(home.PitchPlayers, home.Team, result.AwayGoals);
        AddMatch(away.PitchPlayers, away.Team, result.HomeGoals);
        AddCards(home.Team, away.Team, result.Incidents);
    }

    public static MatchReport CreateReport(LiveMatchState state) => MatchReport.Create(state,
        (squad, slot) => MatchNoteCalculator.HasNote(slot) ? MatchNoteCalculator.Calculate(state, squad, slot) : 0);

    private void AddMatch(IEnumerable<Player> lineup, Team team, int conceded)
    {
        foreach (var player in lineup)
        {
            var entry = GetEntry(player, team);
            entry.Matches++;
            if (player.Position == Position.GK && conceded == 0) entry.CleanSheets++;
        }
    }

    private void AddCards(Team home, Team away, List<MatchIncident> incidents)
    {
        foreach (var card in incidents.Where(i => i.Type != MatchEventType.Injury))
        {
            var entry = GetEntry(card.Player, card.IsHomeTeam ? home : away);
            if (card.Type != MatchEventType.RedCard) entry.YellowCards++;
            if (card.IsSentOff) entry.RedCards++;
        }
    }

    private void AddGoal(Team team, Player? scorer, Player? assister)
    {
        if (scorer != null) GetEntry(scorer, team).Goals++;
        if (assister != null) GetEntry(assister, team).Assists++;
    }

    private bool TryRecord(Team home, Team away, int homeGoals, int awayGoals, List<MatchEvent> events, int matchday, MatchReport report)
    {
        if (!TryAdd(home, away, homeGoals, awayGoals, matchday, report)) return false;

        foreach (var goal in events.Where(e => e.Type == MatchEventType.Goal))
            AddGoal(goal.IsHomeTeam ? home : away, goal.MainPlayer, goal.SecondaryPlayer);
        return true;
    }

    /// <summary>False if the match already has a result.</summary>
    private bool TryAdd(Team home, Team away, int homeGoals, int awayGoals, int matchday, MatchReport report)
    {
        var record = new MatchRecord
        {
            HomeTeam   = home,
            AwayTeam   = away,
            HomeTeamId = home.Id,
            AwayTeamId = away.Id,
            HomeGoals  = homeGoals,
            AwayGoals  = awayGoals,
            Matchday   = matchday,
            Report     = report.Write(),
            IsPlayed   = true
        };
        if (!_results.TryAdd((home.Id, away.Id, matchday), record)) return false;

        LastMatchday = Math.Max(LastMatchday, matchday);
        return true;
    }

    private TopScorerEntry GetEntry(Player player, Team team)
    {
        if (!_scorers.TryGetValue(player.Id, out var entry))
        {
            entry = new TopScorerEntry { Player = player, Team = team };
            _scorers.Add(player.Id, entry);
        }
        // The new club after a transfer
        entry.Team = team;
        return entry;
    }
}
