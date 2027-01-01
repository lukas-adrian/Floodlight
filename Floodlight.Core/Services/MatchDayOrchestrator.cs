using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Entry point for each matchday. Decides which match is the player's live match,
/// pre-sims all others via BatchSimEngine, then hands the live match to LiveMatchEngine.
/// </summary>
public class MatchDayOrchestrator
{
    private readonly LiveMatchEngine _liveEngine = new();
    private readonly ManagerInterventionHandler _interventionHandler = new();
    private readonly OpponentSubstitutions _opponentSubstitutions;
    private readonly ComputerTactics _opponentTactics;
    // Side of the computer-controlled opponent, null = nobody substitutes on his own
    private bool? _isOpponentHome;
    /// <summary>The assistant coach substitutes for the manager, by the same rules as the opponent.</summary>
    public bool IsAssistantInCharge { get; set; }
    // Cup matches do not count for the league table
    private bool _isLeagueMatch = true;

    public MatchDayOrchestrator()
    {
        _opponentSubstitutions = new OpponentSubstitutions(_interventionHandler);
        _opponentTactics = new ComputerTactics(_interventionHandler);
    }

    // -----------------------------------------------------------------------
    // Public API
    // -----------------------------------------------------------------------

    /// <summary>
    /// Prepares a matchday. Call this once before the player starts the live match.
    /// - Resolves config for this league
    /// - Pre-sims all other matches on the matchday
    /// - Initialises LiveMatchEngine ready for TickMinute()
    /// </summary>
    public MatchDayContext PrepareMatchDay(
        List<MatchRecord> matchdayFixtures,
        MatchRecord playerFixture,
        MatchSquad playerHome,
        MatchSquad playerAway,
        League league,
        List<TopScorerEntry> topScorers,
        bool? isManagedTeamHome = null)
    {
        _isOpponentHome = !isManagedTeamHome;

        // Resolve config for this league
        string? countryCode = league.Country?.Code;
        var config = GameConfigResolver.Resolve(countryCode, league.Tier);

        // Pre-sim all other fixtures
        var sideMatches = new List<SideMatchState>();
        foreach (var fixture in matchdayFixtures)
        {
            if (fixture.Id == playerFixture.Id) continue;

            var homeSquad = BuildMinimalSquad(fixture.HomeTeam);
            var awaySquad = BuildMinimalSquad(fixture.AwayTeam);

            homeSquad.Tactics = ComputerTactics.Choose(fixture.HomeTeam, fixture.AwayTeam, true);
            awaySquad.Tactics = ComputerTactics.Choose(fixture.AwayTeam, fixture.HomeTeam, false);

            var engine = new BatchSimEngine();
            var result = engine.SimulateMatch(homeSquad, awaySquad, config);

            var side = new SideMatchState
            {
                MatchRecordId = fixture.Id,
                HomeTeam      = fixture.HomeTeam,
                AwayTeam      = fixture.AwayTeam,
                HomeLineup    = homeSquad.PitchPlayers,
                AwayLineup    = awaySquad.PitchPlayers,
                Incidents     = result.Incidents
            };

            // Store all events — LiveMatchEngine reveals them tick by tick
            foreach (var ev in result.Events)
                side.AllEvents.Add(ToMatchEvent(ev));

            // Pre-calculate final score so we can write it on save
            //side.HomeGoals = result.HomeGoals;
            //side.AwayGoals = result.AwayGoals;

            sideMatches.Add(side);
            fixture.HomeTeam.League?.Table?.ProcessMatch(
                fixture.HomeTeam, fixture.AwayTeam,
                result.HomeGoals, result.AwayGoals);
        }

        // Initialise live engine
        _liveEngine.StartMatch(
            playerHome, playerAway,
            config,
            sideMatches,
            topScorers);
        foreach (var squad in new[] { _liveEngine.GetState().Home, _liveEngine.GetState().Away })
        {
            squad.MaxSubstitutions = league.Substitutions?.MaxSubstitutions ?? LeagueSubstitutions.UsualSubstitutions;
            squad.MaxWindows = league.Substitutions?.MaxWindows ?? LeagueSubstitutions.UsualWindows;
        }

        // Set match record id so MatchResultWriter can find it
        _liveEngine.GetState().MatchRecordId = playerFixture.Id;

        return new MatchDayContext
        {
            Config          = config,
            PlayerFixture   = playerFixture,
            SideMatches     = sideMatches,
            LiveEngine      = _liveEngine,
            Interventions   = _interventionHandler
        };
    }

    /// <summary>
    /// Prepares a cup match. sideMatches = the other matches of the round, already complete.
    /// </summary>
    public void PrepareCupMatch(CupFixture fixture, MatchSquad home, MatchSquad away,
        List<SideMatchState> sideMatches, bool isManagedTeamHome)
    {
        _isOpponentHome = !isManagedTeamHome;
        _isLeagueMatch = false;
        _liveEngine.StartMatch(home, away, GameConfigResolver.Resolve(fixture.Cup.CountryCode, null),
            sideMatches, new List<TopScorerEntry>(), KnockoutRules.For(fixture));
    }

    /// <summary>
    /// Advances the live match by one minute.
    /// Returns all events that occurred this minute (goals, cards, subs etc.)
    /// </summary>
    public List<MatchEvent> Tick()
    {
        bool wasFinished = _liveEngine.IsFinished;
        var events = _liveEngine.TickMinute();

        // Side matches are booked in PrepareMatchDay, the live match once at full time
        if (!wasFinished && _liveEngine.IsFinished && _isLeagueMatch)
        {
            var state = _liveEngine.GetState();
            state.Home.Team.League?.Table?.ProcessMatch(
                state.Home.Team, state.Away.Team,
                state.HomeGoals, state.AwayGoals);
        }

        if (!_liveEngine.IsFinished && _isOpponentHome.HasValue)
        {
            var state = _liveEngine.GetState();
            Substitute(state, _isOpponentHome.Value, events);
            if (_opponentTactics.Tick(state, _isOpponentHome.Value))
            {
                events.Add(state.Events.Last());
                _liveEngine.RebuildRemainingSchedule();
            }
            if (IsAssistantInCharge) Substitute(state, !_isOpponentHome.Value, events);
        }

        return events;
    }

    private void Substitute(LiveMatchState state, bool isHome, List<MatchEvent> events)
    {
        int known = state.Events.Count;
        _opponentSubstitutions.ReplaceMissing(state, isHome);
        _opponentSubstitutions.Tick(state, isHome);
        // The handler adds one event for every player who comes on
        events.AddRange(state.Events.Skip(known));
    }

    /// <summary>Exposes the live state for UI binding.</summary>
    public LiveMatchState GetLiveState() => _liveEngine.GetState();

    public bool IsFinished => _liveEngine.IsFinished;

    // -----------------------------------------------------------------------
    // Intervention pass-throughs
    // -----------------------------------------------------------------------

    public (bool Success, string? Reason) MakeSubstitution(
        bool isHome, Player playerOff, Player playerOn, Position? overridePosition = null) =>
        _interventionHandler.MakeSubstitution(
            _liveEngine.GetState(), isHome, playerOff, playerOn, overridePosition);

    public void ChangeTactics(bool isHome, TacticSettings newTactics, string? description = null)
    {
        _interventionHandler.ChangeTactics(_liveEngine.GetState(), isHome, newTactics, description);
        _liveEngine.RebuildRemainingSchedule();
    }

    public void ChangePlayStyle(bool isHome, PlayStyle style)
    {
        _interventionHandler.ChangePlayStyle(_liveEngine.GetState(), isHome, style);
        _liveEngine.RebuildRemainingSchedule();
    }

    public void ChangeSpecialTactic(bool isHome, SpecialTactic tactic)
    {
        _interventionHandler.ChangeSpecialTactic(_liveEngine.GetState(), isHome, tactic);
        _liveEngine.RebuildRemainingSchedule();
    }

    public (bool Success, string Text) ApplyPlayerTalk(bool isHome, Player player, PlayerTalkType talk) =>
        _interventionHandler.ApplyPlayerTalk(_liveEngine.GetState(), isHome, player, talk, Random.Shared);

    public (bool Success, string? Reason) ApplyTeamTalk(bool isHome, TeamTalkType talk) =>
        _interventionHandler.ApplyTeamTalk(_liveEngine.GetState(), isHome, talk);

    public (bool Success, string? Reason) ReassignPosition(
        bool isHome, Player player, Position newPosition, TacticalZone newZone,
        System.Numerics.Vector2? pitchPosition = null) =>
        _interventionHandler.ReassignPosition(
            _liveEngine.GetState(), isHome, player, newPosition, newZone, pitchPosition);

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    /// <summary>
    /// Builds a minimal MatchSquad for BatchSimEngine from a Team.
    /// Fills the team's formation with the best fitting healthy player per slot.
    /// The slots are copied, so the shared Team.Formation is never modified.
    /// </summary>
    public static MatchSquad BuildMinimalSquad(Team team, Competition? competition = null)
    {
        competition ??= Competition.League;
        // The "Custom" formation has no slots and cannot be used here
        var formation = team.Formation?.Slots.Count > 0
            ? team.Formation
            : FormationLibrary.GetDefaultFormations().First(f => f.Slots.Count > 0);

        var slots = formation.Slots
            .Select(s => new FormationSlot { Position = s.Position, Zone = s.Zone })
            .ToList();

        var available = team.Players
            .Where(p => PlayerAvailability.IsAvailable(p, competition))
            .ToList();

        // Goalkeeper first, so no outfield slot can take him
        foreach (var slot in slots.OrderByDescending(s => s.Zone == TacticalZone.Goalkeeper))
        {
            bool isKeeperSlot = slot.Zone == TacticalZone.Goalkeeper;
            var target = TacticalZoneMapper.ToPosition(slot.Zone);

            // Keepers only in goal and outfield players only outside, unless nobody else is left
            var best = available
                .OrderByDescending(p => (p.Position == Position.GK) == isKeeperSlot)
                .ThenByDescending(p => p.CalculateMatchRating(target))
                .FirstOrDefault();
            if (best == null) break;

            slot.AssignedPlayer = best;
            available.Remove(best);
        }

        return new MatchSquad
        {
            Team        = team,
            Competition = competition,
            Tactics     = TacticSettings.CreateDefault(),
            Formation   = new Formation { Name = formation.Name, Slots = slots },
            PitchPlayers = slots
                .Where(s => s.AssignedPlayer != null)
                .Select(s => s.AssignedPlayer!)
                .ToList(),
            BenchPlayers = available
                .OrderByDescending(p => p.MainSkill)
                .Take(team.League?.MaxBenchPlayers ?? 7)
                .ToList()
        };
    }

    internal static MatchEvent ToMatchEvent(MatchEventSimple e) =>
        new()
        {
            Minute      = e.Minute,
            Type        = e.Type == MatchEventTypeSimple.Goal
                            ? MatchEventType.Goal
                            : MatchEventType.Commentary,
            IsHomeTeam  = e.IsHomeTeam,
            Description = e.Description,
            MainPlayer  = e.MainPlayer,
            SecondaryPlayer = e.SecondaryPlayer,
            IsPenalty   = e.IsPenalty
        };
}

/// <summary>
/// Returned by PrepareMatchDay — everything the UI and save system need.
/// </summary>
public class MatchDayContext
{
    public GameConfig Config { get; init; } = new();
    public MatchRecord PlayerFixture { get; init; } = null!;
    public List<SideMatchState> SideMatches { get; init; } = new();
    public LiveMatchEngine LiveEngine { get; init; } = null!;
    public ManagerInterventionHandler Interventions { get; init; } = null!;
}