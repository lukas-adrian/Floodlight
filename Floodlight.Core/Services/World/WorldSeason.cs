using System.Collections.Concurrent;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Fixtures, dates and results of one league in the running season.</summary>
public class LeagueSeason
{
    public required League League { get; init; }
    public required List<(Team Home, Team Away)[]> Fixtures { get; init; }
    public required List<DateTime> Dates { get; init; }
    public SeasonResults Results { get; init; } = new();

    /// <summary>True when every match has a result.</summary>
    public bool IsFinished => Fixtures.Count > 0 && Fixtures.Count >= Dates.Count && GetNextMatchday() == null;

    /// <summary>
    /// Draws the championship round and the relegation round after the last regular matchday.
    /// Returns true if there are new matches.
    /// </summary>
    public bool DrawSplit(Random random)
    {
        int regular = League.RegularMatchdays;
        if (!League.Table.IsSplit || Fixtures.Count != regular || Dates.Count <= regular) return false;
        var entries = League.Table.GetSortedEntries();
        Fixtures.AddRange(FixtureGenerator.GenerateSplit(entries.Where(e => !e.IsInLowerGroup).Select(e => e.Team).ToList(),
            entries.Where(e => e.IsInLowerGroup).Select(e => e.Team).ToList(), League.Split!.Rounds, Fixtures, random));
        return true;
    }

    /// <summary>The table of a save, as soon as the deductions of the association are known.</summary>
    public void RestoreSplit()
    {
        if (League.SplitMatchdays == 0) return;
        League.InitializeTable();
        for (int i = 0; i < Fixtures.Count; i++)
        {
            foreach (var (home, away) in Fixtures[i])
                if (Results.GetResult(home, away, i + 1) is { } result) League.Table.ProcessMatch(home, away, result.HomeGoals, result.AwayGoals);
        }
        if (Fixtures.Count <= League.RegularMatchdays) return;
        // The matches of the upper group come first on every matchday
        int size = League.Split!.GroupSize;
        League.Table.SetUpperGroup(Fixtures.Skip(League.RegularMatchdays).SelectMany(m => m.Take(size / 2))
            .SelectMany(m => new[] { m.Home.Id, m.Away.Id }).ToHashSet());
    }

    /// <summary>First matchday (starting at 1) with a match that has not been played yet.</summary>
    public int? GetNextMatchday()
    {
        // Matchdays are always played completely, so the first match is enough
        for (int i = Results.LastMatchday; i < Fixtures.Count; i++)
        {
            if (Fixtures[i].Any(m => Results.GetResult(m.Home, m.Away, i + 1) == null)) return i + 1;
        }
        return null;
    }
}

/// <summary>
/// The running season of all leagues. The match of the player is played by MatchDayOrchestrator,
/// all other leagues are simulated here with the BatchSimEngine.
/// </summary>
public class WorldSeason
{
    private readonly Dictionary<int, LeagueSeason> _leagues = new();
    // The best lineup is expensive to find and only changes with the strength of the players
    // Missing = injured and banned players the lineup was made without
    private readonly ConcurrentDictionary<int, (MatchSquad Squad, int Missing)> _squads = new();
    // Last day on which the values of a computer team were updated
    private readonly ConcurrentDictionary<int, DateTime> _lastDays = new();
    // Below this freshness of a player the coach looks for a better lineup
    private const double TiredFreshness = 70;
    // A longer break changes nothing any more. Also used for the first match after loading
    private const int MaxRestDays = 7;

    // Teams that had tired players in their last match
    private readonly ConcurrentDictionary<int, bool> _rotated = new();

    /// <summary>Year in which the season starts.</summary>
    public int Year { get; }
    public IReadOnlyCollection<LeagueSeason> Leagues => _leagues.Values;

    /// <summary>All cups of the season, empty for saves from before the cups.</summary>
    public IReadOnlyList<Cup> Cups { get; }
    private readonly IReadOnlyDictionary<int, Team> _teams;

    public ClubFinances Finances { get; }

    /// <summary>Derbies, rivals and friends.</summary>
    public ClubTies Ties { get; init; } = new();

    /// <summary>The cups come first, because the leagues do not play on their dates.</summary>
    public WorldSeason(int year, IReadOnlyDictionary<int, Team>? teams = null, List<Cup>? cups = null)
    {
        Year = year;
        _teams = teams ?? new Dictionary<int, Team>();
        Cups = cups ?? new List<Cup>();
        Finances = new ClubFinances(new DateTime(year, 7, 1));
    }

    /// <summary>Draws the cups and the fixtures of all leagues.</summary>
    public static WorldSeason Start(GameWorld gameWorld, int year)
    {
        var setup = CupSetup.Load(InventedWorldBuilder.IsInvented(gameWorld), gameWorld.CupChanges);
        var cups = new CupFactory(gameWorld, year, Random.Shared).CreateAll(setup);
        var season = new WorldSeason(year, gameWorld.Teams, cups) { Ties = gameWorld.Ties };
        foreach (var league in gameWorld.Leagues.Values) season.Add(league);
        PlayerMarket.Initialize(gameWorld.Leagues.Values.Concat(gameWorld.SideLeagues.Values).SelectMany(l => l.Teams), new DateTime(year, 7, 1), Random.Shared);
        // With the squads and leagues of this moment, later nothing may change by itself
        foreach (var team in gameWorld.Teams.Values) FanBase.Get(team);
        return season;
    }

    /// <summary>fixtures = null draws new ones.</summary>
    public LeagueSeason Add(League league, List<(Team Home, Team Away)[]>? fixtures = null, SeasonResults? results = null)
    {
        var rules = league.Rules ?? throw new InvalidOperationException($"{league.Name} has no rules.");
        fixtures ??= FixtureGenerator.Generate(league.Teams, rules.RoundsPerSeason, Random.Shared);
        // The matches after the division are drawn later, but their dates are already fixed
        int count = fixtures.Count == league.RegularMatchdays ? fixtures.Count + league.SplitMatchdays : fixtures.Count;
        var season = new LeagueSeason
        {
            League   = league,
            Fixtures = fixtures,
            Dates    = SeasonCalendar.GetMatchDates(rules, Year, count, GetCupDates(league)),
            Results  = results ?? new SeasonResults()
        };
        _leagues[league.Id] = season;
        return season;
    }

    public LeagueSeason Get(League league) => _leagues[league.Id];

    /// <summary>Days on which teams of this league can have a cup match.</summary>
    public IReadOnlySet<DateTime> GetCupDates(League league) => Cups.SelectMany(c => c.Rounds)
        .Where(r => r.LeagueIds.Contains(league.Id)).SelectMany(r => r.Dates).ToHashSet();

    /// <summary>Cup matches of a team that are already drawn, in the order of their dates.</summary>
    public List<CupFixture> GetCupFixtures(Team team) => Cups.SelectMany(c => c.Fixtures)
        .Where(f => f.Match.Involves(team.Id)).OrderBy(f => f.Date).ToList();

    public Team GetTeam(int id) => _teams[id];

    /// <summary>A ban in a cup does not matter any more when the club is out.</summary>
    public bool IsServed(Player player, PlayerBan ban) =>
        ban.Matches <= 0 || Cups.FirstOrDefault(c => c.Name == ban.Competition)?.IsOut(player.TeamId ?? 0) == true;

    /// <summary>Injury and all bans that still matter.</summary>
    public string GetStatus(Player player) => PlayerAvailability.GetText(player, b => !IsServed(player, b));

    /// <summary>True when the team has no more matches. A new cup round is always drawn at once.</summary>
    public bool IsFinishedFor(Team team) =>
        Get(team.League).IsFinished && GetCupFixtures(team).All(f => f.Match.IsPlayed);

    /// <summary>
    /// Plays all open matches up to this date, except those of the given league. A cup match of the
    /// player has to be played before, see PlayCupLeg.
    /// </summary>
    public void Advance(DateTime until, League? except = null)
    {
        // The cups connect the leagues, so everything has to be played in the order of the dates
        while (Cups.Select(c => (Cup: c, Next: c.GetNextLeg())).Where(c => c.Next != null)
                   .Select(c => (c.Cup, c.Next!.Value.Round, c.Next.Value.Leg))
                   .OrderBy(c => c.Round.Dates[c.Leg]).FirstOrDefault() is { Cup: not null } next
               && next.Round.Dates[next.Leg].Date <= until.Date)
        {
            AdvanceLeagues(next.Round.Dates[next.Leg], except);
            PlayCupLeg(next.Cup, next.Round, next.Leg);
            FinishCupLeg(next.Cup, next.Round);
        }
        AdvanceLeagues(until, except);
        Finances.BookUntil(until, this);
    }

    /// <summary>
    /// Plays the open matches of a cup leg. except = match of the player, it is played live.
    /// The returned matches are complete, the live match only has to reveal them.
    /// </summary>
    public List<SideMatchState> PlayCupLeg(Cup cup, CupRound round, int leg, CupMatch? except = null)
    {
        var date = round.Dates[leg];
        var open = round.Legs[leg].Where(m => m != except && !m.IsPlayed).ToList();
        var played = new SideMatchState[open.Count];
        Parallel.For(0, open.Count, i =>
        {
            var home = _teams[open[i].HomeId];
            var away = _teams[open[i].AwayId];
            Rest(home, date);
            Rest(away, date);
            var competition = Competition.For(cup);
            var homeSquad = GetSquad(home, competition);
            var awaySquad = GetSquad(away, competition);
            homeSquad.Tactics = ComputerTactics.Choose(home, away, true, round.IsNeutral);
            awaySquad.Tactics = ComputerTactics.Choose(away, home, false, round.IsNeutral);
            var result = KnockoutMatch.Play(new CupFixture(cup, round, leg, open[i]), homeSquad, awaySquad, cup.CountryCode);
            open[i].Report = MatchReport.Create(result).Write();

            int minutes = open[i].IsExtraTime ? 120 : 90;
            int difference = result.HomeGoals - result.AwayGoals;
            foreach (var player in homeSquad.PitchPlayers) PlayerFitness.ApplyMatch(player, minutes, difference, TacticEffects.GetEffort(homeSquad.Tactics));
            foreach (var player in awaySquad.PitchPlayers) PlayerFitness.ApplyMatch(player, minutes, -difference, TacticEffects.GetEffort(awaySquad.Tactics));
            PlayerAvailability.ApplyMatch(home, away, competition, result.Incidents);

            played[i] = new SideMatchState
            {
                HomeTeam = home, AwayTeam = away,
                HomeLineup = homeSquad.PitchPlayers, AwayLineup = awaySquad.PitchPlayers,
                AllEvents = result.Events.Select(MatchDayOrchestrator.ToMatchEvent).ToList(),
                Incidents = result.Incidents
            };
        });
        // One after the other, the statistics belong to the whole cup
        for (int i = 0; i < played.Length; i++) AddStats(cup, open[i], played[i]);
        return played.ToList();
    }

    private static void AddStats(Cup cup, CupMatch match, SideMatchState played)
    {
        foreach (var (team, lineup, conceded) in new[]
                 { (played.HomeTeam, played.HomeLineup, match.AwayGoals), (played.AwayTeam, played.AwayLineup, match.HomeGoals) })
        {
            foreach (var player in lineup)
            {
                var stats = cup.GetOrAddStats(player.Id, team.Id);
                stats.Matches++;
                if (player.Position == Position.GK && conceded == 0) stats.CleanSheets++;
            }
        }
        foreach (var goal in played.AllEvents.Where(e => e.Type == MatchEventType.Goal))
        {
            int teamId = goal.IsHomeTeam ? played.HomeTeam.Id : played.AwayTeam.Id;
            if (goal.MainPlayer != null) cup.GetOrAddStats(goal.MainPlayer.Id, teamId).Goals++;
            if (goal.SecondaryPlayer != null) cup.GetOrAddStats(goal.SecondaryPlayer.Id, teamId).Assists++;
        }
        foreach (var card in played.Incidents.Where(i => i.Type != MatchEventType.Injury))
        {
            var stats = cup.GetOrAddStats(card.Player.Id, card.IsHomeTeam ? played.HomeTeam.Id : played.AwayTeam.Id);
            if (card.Type != MatchEventType.RedCard) stats.YellowCards++;
            if (card.IsSentOff) stats.RedCards++;
        }
    }

    /// <summary>League and cups of the running season together.</summary>
    public (int Matches, int Goals, int CleanSheets) GetTotals(Player player)
    {
        int matches = 0, goals = 0, cleanSheets = 0;
        // More than one league after a transfer in the winter
        foreach (var stats in Leagues.Select(l => l.Results.GetStats(player)).OfType<TopScorerEntry>())
        {
            matches += stats.Matches;
            goals += stats.Goals;
            cleanSheets += stats.CleanSheets;
        }
        foreach (var stats in Cups.Select(c => c.GetStats(player.Id)).OfType<CupPlayerStat>())
        {
            matches += stats.Matches;
            goals += stats.Goals;
            cleanSheets += stats.CleanSheets;
        }
        return (matches, goals, cleanSheets);
    }

    /// <summary>Enters the live match of the player and draws the next round.</summary>
    public void RecordCupMatch(CupFixture fixture, LiveMatchState state)
    {
        fixture.Match.HomeGoals = state.HomeGoals;
        fixture.Match.AwayGoals = state.AwayGoals;
        fixture.Match.IsExtraTime = state.IsExtraTime;
        fixture.Match.HomePenalties = state.HomePenalties;
        fixture.Match.AwayPenalties = state.AwayPenalties;
        fixture.Match.Report = SeasonResults.CreateReport(state).Write();
        foreach (var (squad, conceded) in new[] { (state.Home, state.AwayGoals), (state.Away, state.HomeGoals) })
        {
            foreach (var slot in squad.PitchPlayers.Where(p => p.MinutesPlayed > 0))
            {
                var stats = fixture.Cup.GetOrAddStats(slot.Player.Id, squad.Team.Id);
                stats.Matches++;
                stats.Goals += slot.Goals;
                stats.Assists += slot.Assists;
                stats.YellowCards += slot.YellowCards;
                if (slot.RedCard) stats.RedCards++;
                if (slot.AssignedPosition == Position.GK && conceded == 0) stats.CleanSheets++;
            }
        }
        FinishCupLeg(fixture.Cup, fixture.Round);
    }

    /// <summary>Draws the next round if this one is over.</summary>
    public void FinishCupLeg(Cup cup, CupRound round)
    {
        cup.OnLegFinished(round, Random.Shared);
        if (round is { IsQualifying: true, IsFinished: true }) EuropeanCups.DrawLeaguePhases(Cups, _teams, Random.Shared);
    }

    private void AdvanceLeagues(DateTime until, League? except)
    {
        var open = _leagues.Values.Where(l => l.League.Id != except?.Id).ToList();

        // The leagues share no teams, so they can run side by side
        Parallel.ForEach(open, season =>
        {
            var league = season.League;
            var config = GameConfigResolver.Resolve(league.Country?.Code, league.Tier);
            var engine = new BatchSimEngine();

            season.DrawSplit(Random.Shared);
            while (season.GetNextMatchday() is { } matchday && season.Dates[matchday - 1].Date <= until.Date)
            {
                PlayMatchday(season, matchday, engine, config);
                season.DrawSplit(Random.Shared);
            }
        });
    }

    private void PlayMatchday(LeagueSeason season, int matchday, BatchSimEngine engine, GameConfig config)
    {
        foreach (var (home, away) in season.Fixtures[matchday - 1])
        {
            if (season.Results.GetResult(home, away, matchday) != null) continue;

            var date = season.Dates[matchday - 1];
            Rest(home, date);
            Rest(away, date);
            var homeSquad = GetSquad(home, Competition.League);
            var awaySquad = GetSquad(away, Competition.League);
            homeSquad.Tactics = ComputerTactics.Choose(home, away, true);
            awaySquad.Tactics = ComputerTactics.Choose(away, home, false);
            var result = engine.SimulateMatch(homeSquad, awaySquad, config);
            PlayerFitness.ApplyMatch(homeSquad.PitchPlayers, awaySquad.PitchPlayers, result.HomeGoals - result.AwayGoals,
                TacticEffects.GetEffort(homeSquad.Tactics), TacticEffects.GetEffort(awaySquad.Tactics));
            PlayerAvailability.ApplyMatch(home, away, Competition.League, result.Incidents);
            season.Results.Record(homeSquad, awaySquad, result, matchday);
            season.League.Table.ProcessMatch(home, away, result.HomeGoals, result.AwayGoals);
        }
    }

    /// <summary>
    /// Matchdays on which the team of the player has no match, in leagues with an odd number of teams.
    /// Call this before its next match and at the end of the week.
    /// </summary>
    public void PlayFreeMatchdays(Team team, DateTime until)
    {
        var season = Get(team.League);
        for (int i = 0; i < season.Fixtures.Count && season.Dates[i].Date <= until.Date; i++)
        {
            if (season.Fixtures[i].Any(m => m.Home.Id == team.Id || m.Away.Id == team.Id)) continue;
            PlayMatchday(season, i + 1, new BatchSimEngine(), GameConfigResolver.Resolve(team.League.Country?.Code, team.League.Tier));
            season.DrawSplit(Random.Shared);
        }
    }

    /// <summary>Plays the rest of the season in all leagues, also in the one of the player.</summary>
    public void Finish() => Advance(DateTime.MaxValue);

    /// <summary>Call this after the strength or the squads have changed.</summary>
    public void ResetSquads() => _squads.Clear();

    private MatchSquad GetSquad(Team team, Competition competition)
    {
        var missing = new HashCode();
        foreach (var player in team.Players)
            if (!PlayerAvailability.IsAvailable(player, competition)) missing.Add(player.Id);
        int hash = missing.ToHashCode();
        if (_squads.TryGetValue(team.Id, out var known) && known.Missing == hash) return known.Squad;

        var squad = MatchDayOrchestrator.BuildMinimalSquad(team, competition);
        _squads[team.Id] = (squad, hash);
        return squad;
    }

    /// <summary>
    /// Recovery of a computer team since its last match. Also call this for the opponents
    /// before a matchday of the player.
    /// </summary>
    public void Rest(Team team, DateTime date)
    {
        int allDays = _lastDays.TryGetValue(team.Id, out var last)
            ? Math.Max(0, (date.Date - last.Date).Days)
            : MaxRestDays;
        int days = Math.Min(allDays, MaxRestDays);
        _lastDays[team.Id] = date;

        // An injury also heals in a long break
        PlayerAvailability.Heal(team, allDays);
        PlayerAvailability.Train(team, days);

        PlayerFitness.Rest(team, days);
        // Tired players are replaced, and the regular ones return as soon as they are fit again
        if (team.Players.Any(p => p.Freshness < TiredFreshness) || _rotated.ContainsKey(team.Id))
        {
            _squads.TryRemove(team.Id, out _);
            if (team.Players.All(p => p.Freshness >= TiredFreshness)) _rotated.TryRemove(team.Id, out _);
            else _rotated[team.Id] = true;
        }
    }
}
