using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services;

/// <summary>
/// Tick-by-tick match engine for the player's own match.
/// One instance per match. Call StartMatch() once, then TickMinute() until IsFinished.
/// </summary>
public class LiveMatchEngine : IMatchEngine
{
    private readonly MatchSimCore _core = new();
    private LiveMatchState _state = new();
    private GameConfig _config = new();
    // Default = league match
    private KnockoutRules _rules = new();

    // Pre-distributed attack schedule: minute → attacking side (true = home)
    private readonly Dictionary<int, List<bool>> _schedule = new();

    public bool IsFinished => _state.IsFinished;

    // -----------------------------------------------------------------------
    // StartMatch
    // -----------------------------------------------------------------------

    public void StartMatch(
        MatchSquad home, MatchSquad away,
        GameConfig config,
        List<SideMatchState> sideMatches,
        List<TopScorerEntry> topScorers,
        KnockoutRules? rules = null)
    {
        _config = config;
        _rules = rules ?? new KnockoutRules();

        _core.ApplyDayForm(home.Team);
        _core.ApplyDayForm(away.Team);

        var homeTactics = home.Tactics ?? TacticSettings.CreateDefault();
        var awayTactics = away.Tactics ?? TacticSettings.CreateDefault();

        var homeGroup = SquadGroup.FromMatchSquad(home);
        var awayGroup = SquadGroup.FromMatchSquad(away);
        (_homeMidfield, _awayMidfield) = GetMidfields(homeGroup, awayGroup, homeTactics, awayTactics);

        // Possession
        double homePoss = _core.CalculatePossession(
            homeGroup.Midfielders, awayGroup.Midfielders,
            isNeutralGround: _rules.IsNeutral, config,
            homeScale: _homeMidfield,
            awayScale: _awayMidfield);

        _state = new LiveMatchState
        {
            MatchRecordId  = 0, // caller sets this after construction if needed
            HomePossession = homePoss,
            AwayPossession = 1.0 - homePoss,
            SideMatches    = sideMatches,
            TopScorers     = topScorers,
            InjuryFactor   = home.InjuryFactor,
            Referee        = home.Referee,
            Home = BuildSquadMatchState(home),
            Away = BuildSquadMatchState(away)
        };

        // Distribute attack slots across minutes 1–90
        BuildSchedule(homePoss, homeTactics, awayTactics, config);
    }

    // -----------------------------------------------------------------------
    // TickMinute
    // -----------------------------------------------------------------------

    public List<MatchEvent> TickMinute()
    {
        if (_state.IsFinished) return new();

        _state.CurrentMinute++;
        _state.IsHalfTime = false;
        var events = new List<MatchEvent>();

        // Reveal side match events up to this minute
        foreach (var side in _state.SideMatches)
        {
            foreach (var ev in side.AllEvents.Where(e => e.Minute == _state.CurrentMinute))
            {
                if (ev.Type == MatchEventType.Goal)
                {
                    if (ev.IsHomeTeam) side.HomeGoals++;
                    else               side.AwayGoals++;
                }
            }
            if (_state.CurrentMinute >= 90)
                side.IsFinished = true;
        }

        // Fatigue tick
        ApplyFatigueTick(_state.Home);
        ApplyFatigueTick(_state.Away);

        foreach (bool isHome in new[] { true, false })
        {
            var ev = RollIncident(isHome);
            if (ev != null) events.Add(ev);
        }

        // Process scheduled attacks for this minute
        if (_schedule.TryGetValue(_state.CurrentMinute, out var attacks))
        {
            foreach (bool isHome in attacks)
            {
                var attSide = isHome ? _state.Home : _state.Away;
                var defSide = isHome ? _state.Away : _state.Home;

                var attTactics = attSide.Tactics;
                var defTactics = defSide.Tactics;
                int lead = (_state.HomeGoals - _state.AwayGoals) * (isHome ? 1 : -1);
                if (TacticEffects.IsWasted(attTactics, defTactics, _state.CurrentMinute, lead, Random.Shared)) continue;
                if (_core.IsTooCautious(_state.CurrentMinute, lead == 0)) continue;

                var attGroup = ToSquadGroup(attSide);
                var defGroup = ToSquadGroup(defSide);
                double offsideMod = OffsideTrap.GetFactor(defGroup, defTactics);

                var result = _core.SimulateAttack(
                    attGroup, defGroup,
                    isHomeTeam: isHome,
                    _state.CurrentMinute,
                    _config,
                    isNeutralGround: _rules.IsNeutral,
                    attTactics, defTactics,
                    defenderOffsideMod: offsideMod,
                    attackerScale: attSide.Momentum * attSide.MoraleMod,
                    defenderScale: defSide.Momentum * defSide.MoraleMod,
                    onAction: CreditAction,
                    penaltyFactor: _state.Referee?.GetPenaltyFactor(isHome) ?? 1.0);

                if (result == null) continue;

                if (isHome) _state.HomeShots++; else _state.AwayShots++;

                if (result.IsOnTarget)
                {
                    if (isHome) _state.HomeShotsOnTarget++;
                    else        _state.AwayShotsOnTarget++;
                }

                if (result.IsGoal)
                {
                    if (isHome) _state.HomeGoals++;
                    else        _state.AwayGoals++;

                    // Credit scorer and assister in PlayerMatchSlot
                    CreditGoal(attSide, result.MainPlayer, result.AssistPlayer);

                    // Update top scorers
                    UpdateTopScorers(result.MainPlayer, result.AssistPlayer, attSide.Team);

                    var ev = ToMatchEvent(result, MatchEventType.Goal);
                    JudgeGoal(ev);
                    _state.Events.Add(ev);
                    events.Add(ev);
                }
                else if (result.IsPenalty)
                {
                    var ev = ToMatchEvent(result, MatchEventType.PenaltyMissed);
                    JudgeGoal(ev);
                    _state.Events.Add(ev);
                    events.Add(ev);
                }
                else if (CancelGoal(result) is { } cancelled)
                {
                    _state.Events.Add(cancelled);
                    events.Add(cancelled);
                }
            }
        }

        // Halftime
        if (_state.CurrentMinute == 45)
            _state.IsHalfTime = true;

        // Full time
        if (_state.CurrentMinute >= _state.EndMinute)
            FinishOrExtend();

        return events;
    }

    /// <summary>Goals and penalties that should not have been given.</summary>
    private void JudgeGoal(MatchEvent ev)
    {
        if (_state.Referee is not { } referee) return;
        var (text, isWrong) = RefereeDecisions.JudgeGoal(referee, ev.IsPenalty, Random.Shared);
        if (text == "") return;
        ev.Description += " " + text;
        if (isWrong) AddMistake(ev.IsHomeTeam, ev.IsPenalty ? Tr.T("penalty without a foul") : Tr.T("goal should not have counted"));
    }

    /// <summary>Only shots that reached the goalkeeper or went wide, set pieces are left out.</summary>
    private MatchEvent? CancelGoal(AttackResult result)
    {
        if (_state.Referee is not { } referee || result is not { KeeperPlayer: not null, MainPlayer: { } scorer, IsFreekick: false }) return null;
        if (RefereeDecisions.CancelGoal(referee, scorer, Random.Shared) is not { } call) return null;
        var ev = ToMatchEvent(result, MatchEventType.GoalCancelled);
        ev.Description = call.Text;
        if (call.IsWrong) AddMistake(!result.IsHomeTeam, Tr.F($"goal by {scorer.ShortName} not given"));
        return ev;
    }

    private void AddMistake(bool isForHome, string text) => _state.Mistakes.Add(new RefereeMistake(_state.CurrentMinute, isForHome, text));

    /// <summary>Card or injury of this minute. The substitution of an injured player is up to the managers.</summary>
    private MatchEvent? RollIncident(bool isHome)
    {
        var squad = isHome ? _state.Home : _state.Away;
        var incident = MatchIncidents.Roll(_state.CurrentMinute, isHome, squad.Tactics,
            (isHome ? _state.Away : _state.Home).Tactics, () => squad.PitchPlayers
            .Where(p => p.IsOnPitch && !p.IsInjured)
            .Select(p => new IncidentCandidate(p.Player, p.AssignedPosition, p.YellowCards > 0, p.Fatigue)).ToList(), _state.InjuryFactor,
            _state.Referee?.GetCardFactor(isHome) ?? 1.0);
        if (incident == null) return null;

        var slot = squad.PitchPlayers.First(p => p.Player == incident.Player);
        if (incident.Type == MatchEventType.Injury)
        {
            slot.IsInjured = true;
            // Nobody can come on for him
            if (squad.GetSubstitutionsLeft(_state) == 0 || squad.BenchPlayers.Count == 0)
                slot.IsOnPitch = false;
        }
        else
        {
            if (incident.Type != MatchEventType.RedCard)
            {
                slot.YellowCards++;
                squad.YellowCards++;
            }
            if (incident.IsSentOff)
            {
                slot.RedCard = true;
                slot.IsOnPitch = false;
                squad.RedCards++;
            }
        }
        _state.Incidents.Add(incident);

        var ev = new MatchEvent
        {
            Minute      = incident.Minute,
            Type        = incident.Type,
            IsHomeTeam  = isHome,
            MainPlayer  = incident.Player,
            Description = incident.Description
        };
        if (incident.Type == MatchEventType.RedCard && _state.Referee is { } referee && RefereeDecisions.JudgeRedCard(referee, Random.Shared) is { Length: > 0 } text)
        {
            ev.Description += " " + text;
            AddMistake(!isHome, Tr.F($"red card for {incident.Player.ShortName} too hard"));
        }
        _state.Events.Add(ev);
        return ev;
    }

    /// <summary>Cup matches without a winner go into extra time and then to penalties.</summary>
    private void FinishOrExtend()
    {
        if (_rules.IsOpen(_state.HomeGoals, _state.AwayGoals))
        {
            if (_rules.HasExtraTime && !_state.IsExtraTime)
            {
                _state.EndMinute = 120;
                // One more substitution for the extra time, and a window for it
                foreach (var squad in new[] { _state.Home, _state.Away })
                {
                    squad.MaxSubstitutions++;
                    if (squad.MaxWindows > 0) squad.MaxWindows++;
                }
                RebuildRemainingSchedule();
                return;
            }
            (_state.HomePenalties, _state.AwayPenalties) = KnockoutMatch.ShootPenalties(ToSquadGroup(_state.Home), ToSquadGroup(_state.Away), Random.Shared, _state.PenaltyShots);
        }
        _state.IsFinished = true;
    }

    public LiveMatchState GetState() => _state;

    /// <summary>
    /// Redistributes the attacks of the remaining minutes with the current tactics.
    /// Call this after a tactic change, past minutes are not touched.
    /// </summary>
    public void RebuildRemainingSchedule()
    {
        if (_state.CurrentMinute >= _state.EndMinute) return;

        UpdatePossession();
        BuildSchedule(_state.HomePossession, _state.Home.Tactics, _state.Away.Tactics,
            _config, _state.CurrentMinute + 1);
    }

    // What is left of each midfield: the pressing of the opponent and too few own players, 1 = all of it
    private double _homeMidfield = 1;
    private double _awayMidfield = 1;

    // An empty midfield still wins a ball now and then
    private const double EmptyMidfield = 0.1;

    private static (double Home, double Away) GetMidfields(SquadGroup home, SquadGroup away, TacticSettings homeTactics, TacticSettings awayTactics) =>
        (Math.Max(EmptyMidfield, PressingStrength.GetFactor(away, awayTactics) * TeamBalance.GetMidfield(home)),
         Math.Max(EmptyMidfield, PressingStrength.GetFactor(home, homeTactics) * TeamBalance.GetMidfield(away)));

    /// <summary>Pressing or a lineup that is changed during the match changes the possession from now on.</summary>
    private void UpdatePossession()
    {
        var (home, away) = GetMidfields(ToSquadGroup(_state.Home), ToSquadGroup(_state.Away), _state.Home.Tactics, _state.Away.Tactics);
        if (home == _homeMidfield && away == _awayMidfield) return;
        _state.HomePossession = _core.ShiftPossession(_state.HomePossession, home / _homeMidfield, away / _awayMidfield);
        _state.AwayPossession = 1.0 - _state.HomePossession;
        (_homeMidfield, _awayMidfield) = (home, away);
    }

    // -----------------------------------------------------------------------
    // Schedule builder
    // -----------------------------------------------------------------------

    /// <summary>
    /// Distributes all attack slots from firstMinute to the end of the match up front.
    /// This means TickMinute() never needs to decide how many attacks happen —
    /// it just processes whatever is scheduled for that minute.
    /// </summary>
    private void BuildSchedule(
        double homePoss,
        TacticSettings homeTactics, TacticSettings awayTactics,
        GameConfig config,
        int firstMinute = 1)
    {
        _schedule.Clear();

        // Only the share of chances that belongs to the remaining minutes
        int lastMinute = _state.EndMinute;
        int total = (int)Math.Round(config.TotalChancesInMatch * (lastMinute + 1 - firstMinute) / 90.0);
        var (homeChances, awayChances) = _core.SplitChances(
            total, homePoss, homeTactics, awayTactics, isNeutralGround: _rules.IsNeutral);

        var allSlots = new List<(int minute, bool isHome)>();
        var usedMinutes = new HashSet<int>();

        void AddSlot(bool isHome)
        {
            int m = _core.PickMinute(usedMinutes, firstMinute, lastMinute);
            usedMinutes.Add(m);
            allSlots.Add((m, isHome));
        }

        for (int i = 0; i < homeChances; i++) AddSlot(isHome: true);
        for (int i = 0; i < awayChances; i++) AddSlot(isHome: false);

        foreach (var (minute, isHome) in allSlots)
        {
            if (!_schedule.ContainsKey(minute))
                _schedule[minute] = new List<bool>();
            _schedule[minute].Add(isHome);
        }
    }

    // -----------------------------------------------------------------------
    // Fatigue
    // -----------------------------------------------------------------------

    private static void ApplyFatigueTick(SquadMatchState squad)
    {
        double effort = TacticEffects.GetEffort(squad.Tactics);
        foreach (var slot in squad.PitchPlayers.Where(p => p.IsOnPitch))
        {
            slot.MinutesPlayed++;
            slot.Effort += effort;
            // 1 % per minute with normal effort
            slot.Fatigue = Math.Clamp(slot.Fatigue + 0.01 * effort, 0.0, 1.0);
        }
    }

    // -----------------------------------------------------------------------
    // Goal crediting
    // -----------------------------------------------------------------------

    /// <summary>Books a good or bad action for the match note of the player.</summary>
    private void CreditAction(SquadSlot actor, double points)
    {
        var slot = _state.Home.PitchPlayers.Concat(_state.Away.PitchPlayers)
            .FirstOrDefault(p => p.Player.Id == actor.Player.Id);
        if (slot != null) slot.ActionScore += points;
    }

    private static void CreditGoal(SquadMatchState squad, Player? scorer, Player? assister)
    {
        if (scorer != null)
        {
            var slot = squad.PitchPlayers.FirstOrDefault(p => p.Player.Id == scorer.Id);
            if (slot != null) slot.Goals++;
        }
        if (assister != null)
        {
            var slot = squad.PitchPlayers.FirstOrDefault(p => p.Player.Id == assister.Id);
            if (slot != null) slot.Assists++;
        }
    }

    private void UpdateTopScorers(Player? scorer, Player? assister, Team team)
    {
        if (scorer != null)
        {
            var entry = _state.TopScorers.FirstOrDefault(e => e.Player.Id == scorer.Id);
            if (entry == null)
            {
                entry = new TopScorerEntry { Player = scorer, Team = team };
                _state.TopScorers.Add(entry);
            }
            entry.Goals++;
        }
        if (assister != null)
        {
            var entry = _state.TopScorers.FirstOrDefault(e => e.Player.Id == assister.Id);
            if (entry == null)
            {
                entry = new TopScorerEntry { Player = assister, Team = team };
                _state.TopScorers.Add(entry);
            }
            entry.Assists++;
        }
    }

    // -----------------------------------------------------------------------
    // Converters
    // -----------------------------------------------------------------------

    public static SquadGroup ToSquadGroup(SquadMatchState squad)
    {
        double boost = squad.Momentum * squad.MoraleMod;
        double teamFactor = MatchIncidents.GetTeamFactor(squad.PitchPlayers.Count(p => p.IsOnPitch));

        var group = new SquadGroup { Roles = squad.Roles, Drill = squad.Drill };
        foreach (var slot in squad.PitchPlayers.Where(p => p.IsOnPitch))
        {
            var s = new SquadSlot(slot.Player, slot.AssignedPosition)
            {
                RatingScale = boost,
                PerformanceFactor = slot.FitnessFactor * slot.DayForm * teamFactor
            };

            if (slot.Zone == TacticalZone.Goalkeeper)
                group.Keeper = s;
            else if (IsDefender(slot.Zone))
                group.Defenders.Add(s);
            else if (IsMidfielder(slot.Zone))
                group.Midfielders.Add(s);
            else
                group.Attackers.Add(s);
        }
        return group;
    }
    
    /// <summary>
    /// A SquadSlot whose effective match rating is scaled by a momentum/morale multiplier.
    /// MatchSimCore calls Player.CalculateMatchRating() via the slot — this subclass
    /// intercepts that to apply the boost without touching Player or MatchSimCore.
    /// </summary>
    public class BoostedSquadSlot : SquadSlot
    {
        private readonly double _boost;

        public BoostedSquadSlot(Player player, Position assignedPosition, double boost)
            : base(player, assignedPosition)
        {
            _boost = boost;
        }

        public new double CalculateRating() =>
            Player.CalculateMatchRating(AssignedPosition) * _boost;
    }

    private static MatchEvent ToMatchEvent(AttackResult r, MatchEventType type) =>
        new()
        {
            Minute          = r.Minute,
            Type            = type,
            IsHomeTeam      = r.IsHomeTeam,
            Description     = r.Description,
            IsHeader        = r.IsHeader,
            IsPenalty       = r.IsPenalty,
            IsFreekick      = r.IsFreekick,
            MainPlayer      = r.MainPlayer,
            SecondaryPlayer = r.AssistPlayer
        };

    private SquadMatchState BuildSquadMatchState(MatchSquad squad)
    {
        var state = new SquadMatchState
        {
            Team     = squad.Team,
            Tactics  = squad.Tactics?.Clone() ?? TacticSettings.CreateDefault(),
            Roles    = squad.Roles,
            Drill    = squad.Drill,
            MoraleMod = squad.Morale
        };

        foreach (var slot in squad.Formation.Slots)
        {
            if (slot.AssignedPlayer == null) continue;
            state.PitchPlayers.Add(new PlayerMatchSlot
            {
                Player           = slot.AssignedPlayer,
                AssignedPosition = TacticalZoneMapper.ToPosition(slot.Zone),
                Zone             = slot.Zone,
                PitchPosition    = slot.Position,
                DayForm          = _core.RollDayForm(),
                Fatigue          = GetStartFatigue(slot.AssignedPlayer),
                IsOnPitch        = true
            });
        }

        foreach (var p in squad.BenchPlayers)
        {
            // Empty bench slot
            if (p == null) continue;

            state.BenchPlayers.Add(new PlayerMatchSlot
            {
                Player           = p,
                AssignedPosition = p.Position,
                DayForm          = _core.RollDayForm(),
                Fatigue          = GetStartFatigue(p),
                Zone             = TacticalZone.Goalkeeper, // placeholder, not on pitch
                IsOnPitch        = false
            });
        }

        return state;
    }

    /// <summary>Players who are not rested get tired earlier.</summary>
    private static double GetStartFatigue(Player player) => (100 - player.Freshness) * 0.003;

    private static bool IsDefender(TacticalZone z) =>
        z is TacticalZone.Sweeper
         or TacticalZone.LeftFullback   or TacticalZone.RightFullback
         or TacticalZone.LeftCenterBack or TacticalZone.CenterBack or TacticalZone.RightCenterBack;

    private static bool IsMidfielder(TacticalZone z) =>
        z is TacticalZone.DefensiveMidfielder
         or TacticalZone.LeftMidfielder    or TacticalZone.RightMidfielder
         or TacticalZone.CentralMidfielder or TacticalZone.AttackingMidfielder;
}