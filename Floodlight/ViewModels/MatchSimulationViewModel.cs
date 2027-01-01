using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Scorer of the season with the goals of all running matches up to this minute.</summary>
public record LiveScorerRow(Player Player, string Name, string TeamName, int Goals, string RowColor, string TextColor);

/// <summary>Player with his live note in the squad lists of the match.</summary>
public partial class MatchNoteRow : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public int PlayerId { get; init; }
    [ObservableProperty] private string _noteText = "-";
    // One ball for every goal
    [ObservableProperty] private string _goalsText = "";
    [ObservableProperty] private bool _hasYellowCard;
}

/// <summary>Line of the ticker. Goals, cards and breaks stand out.</summary>
public record MatchLogLine(string Text, MatchLogKind Kind, TickerDetail Detail)
{
    public bool IsOwnGoal => Kind == MatchLogKind.OwnGoal;
    public bool IsGoalAgainst => Kind == MatchLogKind.GoalAgainst;
    public bool IsYellow => Kind == MatchLogKind.Yellow;
    public bool IsRed => Kind == MatchLogKind.Red;
    public bool IsBreak => Kind == MatchLogKind.Break;
    public bool IsSoft => Kind == MatchLogKind.Atmosphere;
}

public enum MatchLogKind { Normal, OwnGoal, GoalAgainst, Yellow, Red, Break, Atmosphere }

/// <summary>Big announcement of a goal in the colours of the club.</summary>
public record GoalBanner(Team Team, string Scorer, string Score, string Color, string TextColor);

/// <summary>Value of both teams with the part of the home team for the bar.</summary>
public record LiveStatRow(string Home, string Name, string Away, double Share);

/// <summary>Row of the table during the match, with the present scores.</summary>
public record LiveTableRow(int Place, Team Team, int Played, int GoalDifference, int Points, string RowColor, string TextColor, Avalonia.Thickness Separator);

public partial class MatchSimulationViewModel : ViewModelBase
{
    [ObservableProperty] private MatchSquad _homeSquad;

    [ObservableProperty] private MatchSquad _awaySquad;

    //private readonly IMatchEngineSimple _matchEngineSimple;
    //private MatchResultSimple? _matchResult;
    //private MatchSimulationService _simulationService = new();
    private DispatcherTimer _timer;
    private readonly MatchDayOrchestrator _orchestrator = new();

    [ObservableProperty] private string _homeTeamName;

    [ObservableProperty] private string _awayTeamName;

    [ObservableProperty] private int _homeScore;

    [ObservableProperty] private int _awayScore;

    [ObservableProperty] private double _homeTeamStrength;

    [ObservableProperty] private double _awayTeamStrength;

    [ObservableProperty] private int _currentMinute;

    [ObservableProperty] private bool _isSimulating;
    // Also true after full time
    public bool IsStarted { get; private set; }
    // Reaction of the team to the talk before the match
    public string KickoffText { get; set; } = "";
    public string KickoffQuote { get; set; } = "";

    /// <summary>For windows that open above the match.</summary>
    public void PauseMatch()
    {
        ContinueAfterGoal();
        if (IsSimulating && !IsPaused && Shootout == null) Pause();
    }

    [ObservableProperty] private bool _isPaused;

    // Milliseconds for a minute of the match
    [ObservableProperty] private int _simulationSpeed = 50;
    private static readonly int[] SpeedSteps = [2500, 1800, 1300, 900, 650, 450, 300, 180, 90, 30];
    public int MaxSpeed => SpeedSteps.Length;

    // Step of the slider, 1 = slow. Stays for the next matches
    [ObservableProperty] private int _speedLevel;

    partial void OnSpeedLevelChanged(int value)
    {
        SimulationSpeed = SpeedSteps[Math.Clamp(value, 1, MaxSpeed) - 1];
        if (_settings.Settings.MatchSpeed != value) _settings.Change(s => s.MatchSpeed = value);
    }

    // Everything stands still, but the match stays visible
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StopText))] private bool _isStopped;
    public string StopText => IsStopped ? Tr.T("GO ON") : Tr.T("PAUSE");

    [RelayCommand]
    private void ToggleStop()
    {
        if (!IsSimulating || IsPaused || Shootout != null) return;
        IsStopped = !IsStopped;
        if (IsStopped) _timer.Stop();
        else _timer.Start();
    }

    /// <summary>The help opens in the browser, so nobody is watching.</summary>
    public void StopForHelp()
    {
        if (!IsStopped) ToggleStop();
    }

    // Then the manager has nothing to explain
    public bool IsAssistantInCharge => _orchestrator.IsAssistantInCharge;

    // No breaks, no announcements and no sounds while the rest is played at once
    private bool _isSkipping;

    /// <summary>Plays the rest of the match at once. The assistant coach substitutes meanwhile.</summary>
    [RelayCommand]
    private void SkipToEnd()
    {
        if (!IsSimulating || IsPaused || _isSkipping || Shootout != null) return;
        _timer.Stop();
        _isSkipping = true;
        _orchestrator.IsAssistantInCharge = true;
        ContinueAfterGoal();
        while (IsSimulating) PlayMinute();
        IsStopped = false;
        _isSkipping = false;
    }
    
    [ObservableProperty] private string _currentInfoTitle = Tr.T("League Table");
    [ObservableProperty] private bool _isLeagueTableView = true;
    [ObservableProperty] private bool _isResultsView;
    // For example a final
    [ObservableProperty] private bool _hasNoOtherResults;
    [ObservableProperty] private bool _isTopScorerView;

    // Stats
    [ObservableProperty] private double _homePossession;
    [ObservableProperty] private double _awayPossession;
    [ObservableProperty] private int _homeShots;
    [ObservableProperty] private int _awayShots;
    [ObservableProperty] private int _homeShotsOnTarget;
    [ObservableProperty] private int _awayShotsOnTarget;
    [ObservableProperty] private ObservableCollection<MatchResultDisplay> _otherResults = new();
    [ObservableProperty] private ObservableCollection<LiveTableRow> _leagueTable = new();
    [ObservableProperty] private bool _isLoadingOtherMatches;
    [ObservableProperty] private ObservableCollection<LiveScorerRow> _topScorers = new();

    public ObservableCollection<MatchLogLine> MatchLog { get; } = new();

    // Everything that was said, the last one first. Only a part is shown with less detail
    private readonly List<MatchLogLine> _allLines = new();
    private readonly MatchAtmosphere _atmosphere;
    private readonly MatchSounds _sounds;
    private readonly SettingsService _settings = new();
    public List<EnumChoice<TickerDetail>> TickerDetails { get; } = Enum.GetValues<TickerDetail>().Select(d => new EnumChoice<TickerDetail>(d)).ToList();
    [ObservableProperty] private EnumChoice<TickerDetail>? _selectedDetail;
    // Mistake in fan_chants.json or match_texts.json
    public string TextError { get; }
    // Both would look the same
    public bool IsAwayShirt => ClubLooks.NeedsAwayShirt(_homeSquad.Team, _awaySquad.Team);
    // For the crests
    public Team HomeTeam => _homeSquad.Team;
    public Team AwayTeam => _awaySquad.Team;

    partial void OnSelectedDetailChanged(EnumChoice<TickerDetail>? value)
    {
        if (value == null) return;
        MatchLog.Clear();
        foreach (var line in _allLines.Where(l => l.Detail <= value.Value)) MatchLog.Add(line);
        if (_settings.Settings.TickerDetail != value.Value) _settings.SetTickerDetail(value.Value);
    }

    private void AddLine(string text, TickerDetail detail = TickerDetail.Short, MatchLogKind kind = MatchLogKind.Normal)
    {
        var line = new MatchLogLine(text, kind, detail);
        _allLines.Insert(0, line);
        if (SelectedDetail == null || detail <= SelectedDetail.Value) MatchLog.Insert(0, line);
    }

    private MatchLogKind GetKind(MatchEvent ev) => ev.Type switch
    {
        MatchEventType.Goal or MatchEventType.OwnGoal => ev.IsHomeTeam == _isManagedTeamHome ? MatchLogKind.OwnGoal : MatchLogKind.GoalAgainst,
        MatchEventType.YellowCard => MatchLogKind.Yellow,
        MatchEventType.RedCard or MatchEventType.YellowRedCard => MatchLogKind.Red,
        _ => MatchLogKind.Normal
    };

    // --- Goals ---

    // Null while nothing has happened
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsGoalVisible))] private GoalBanner? _goal;
    public bool IsGoalVisible => Goal != null;
    [ObservableProperty] private string _homeScorers = "";
    [ObservableProperty] private string _awayScorers = "";
    [ObservableProperty] private List<LiveStatRow> _statistics = [];
    // Events of the minute with a goal, the rest of this minute follows after the announcement
    private List<MatchEvent>? _heldEvents;

    /// <summary>The match stands still for a moment, a fast one shorter.</summary>
    private void ShowGoal(MatchEvent goal, List<MatchEvent> events)
    {
        var team = goal.IsHomeTeam ? HomeTeam : AwayTeam;
        var look = ClubLooks.Get(team);
        bool isDark = Avalonia.Media.Color.TryParse(look.Primary, out var color) && StyleTheme.IsDark(color);
        Goal = new GoalBanner(team, PostMatchViewModel.GetScorers([goal]), $"{HomeScore} : {AwayScore}", look.Primary, isDark ? "#FFFFFF" : "#1C1C1E");
        _heldEvents = events;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(SimulationSpeed * 30, 500, 3000));
    }

    /// <summary>Goes on after a goal, also by a click on it.</summary>
    [RelayCommand]
    private void ContinueAfterGoal()
    {
        if (_heldEvents is not { } events) return;
        _heldEvents = null;
        Goal = null;
        _timer.Interval = TimeSpan.FromMilliseconds(SimulationSpeed);
        FinishMinute(_orchestrator.GetLiveState(), events);
    }

    private void UpdateStatistics(LiveMatchState state)
    {
        static LiveStatRow Row(string name, int home, int away) => new(home.ToString(), name, away.ToString(), home + away == 0 ? 0.5 : (double)home / (home + away));
        static int Cards(SquadMatchState squad) => squad.PitchPlayers.Sum(p => p.YellowCards + (p.RedCard ? 1 : 0));
        Statistics =
        [
            new($"{state.HomePossession * 100:0} %", Tr.T("Possession"), $"{state.AwayPossession * 100:0} %", state.HomePossession),
            Row(Tr.T("Chances"), state.HomeShots, state.AwayShots),
            Row(Tr.T("Shots on target"), state.HomeShotsOnTarget, state.AwayShotsOnTarget),
            Row(Tr.T("Cards"), Cards(state.Home), Cards(state.Away))
        ];
        var goals = state.Events.Where(e => e.Type is MatchEventType.Goal or MatchEventType.OwnGoal).OrderBy(e => e.Minute).ToList();
        HomeScorers = PostMatchViewModel.GetScorers(goals.Where(g => g.IsHomeTeam));
        AwayScorers = PostMatchViewModel.GetScorers(goals.Where(g => !g.IsHomeTeam));
    }

    private static TickerDetail GetDetail(MatchEvent ev) =>
        ev.Type is MatchEventType.Miss or MatchEventType.Commentary && !ev.IsManagerAction ? TickerDetail.Normal : TickerDetail.Short;

    /// <summary>Chants of the fans and sentences of the reporter.</summary>
    private void AddAtmosphere(LiveMatchState state, List<MatchEvent> events)
    {
        var lines = _atmosphere.GetLines(state, events, _homeSquad.Team, _awaySquad.Team);
        foreach (var line in lines)
            AddLine(line.IsChant ? $"♪ {(line.IsHomeTeam ? _homeSquad : _awaySquad).Team.Name}: „{line.Text}“" : $"{state.CurrentMinute}': {line.Text}", line.Detail, MatchLogKind.Atmosphere);
        var cues = _sounds.GetCues(state, events, lines);
        // Melodies and songs from before the final whistle do not go on into the report
        if (state.IsFinished) SoundPlayer.LeaveMatch();
        if (!_isSkipping) SoundPlayer.Play(cues);
    }

    public TacticSettings? HomeTactics { get; private set; }
    public TacticSettings? AwayTactics { get; private set; }

    public Formation? HomeFormation { get; private set; }
    public Formation? AwayFormation { get; private set; }

    public List<Player?> HomePitchPlayers { get; private set; } = new();
    public List<Player?> AwayPitchPlayers { get; private set; } = new();

    public ObservableCollection<MatchNoteRow> HomeNotes { get; } = new();
    public ObservableCollection<MatchNoteRow> AwayNotes { get; } = new();

    
    private readonly GameWorld _gameWorld;
    private readonly CalendarViewModel _calendarViewModel;
    private readonly FixtureService _fixtureService;
    
    public LiveMatchState GetFinalState() => _orchestrator.GetLiveState();
    
    public ICommand StartSimulationCommand { get; }
    public ICommand PreviousInfoCommand { get; }
    public ICommand NextInfoCommand { get; }
    public ICommand PauseResumeCommand { get; }
    
    public Func<Task>? OnMatchFinished { get; set; }

    // Null without an assistant coach
    public AssistantCoach? Assistant { get; init; }

    // Lineup, tactics and team talk, shown while the match is paused
    public MatchFormationViewModel TeamPanel { get; }
    private readonly bool _isManagedTeamHome;
    private readonly SeasonResults? _seasonResults;
    // Null for a league match
    private readonly CupFixture? _cupFixture;
    private readonly WorldSeason? _world;
    public string CompetitionText { get; }

    public MatchSimulationViewModel(
        MatchSquad homeSquad,
        MatchSquad awaySquad,
        GameWorld gameWorld,
        CalendarViewModel calendarViewModel,
        FixtureService fixtureService,
        bool isManagedTeamHome = true,
        SeasonResults? seasonResults = null,
        CupFixture? cupFixture = null,
        WorldSeason? world = null)
    {
        _seasonResults = seasonResults;
        _cupFixture = cupFixture;
        _world = world;
        _isManagedTeamHome = isManagedTeamHome;
        _homeSquad = homeSquad;
        _awaySquad = awaySquad;
        _gameWorld = gameWorld;
        _calendarViewModel = calendarViewModel;
        _fixtureService = fixtureService;
        CompetitionText = GetCompetitionText();
        if (ClubTieText.GetMatch(_gameWorld.Ties.Get(HomeTeam, AwayTeam)) is { } tie) CompetitionText += $" - {tie}";
        var chants = MatchTextCatalog.Load(PathService.FanChantsPath);
        var comments = MatchTextCatalog.Load(PathService.MatchTextsPath);
        TextError = chants.Error != "" ? chants.Error : comments.Error;
        _atmosphere = new MatchAtmosphere(chants, comments, new Random());
        _sounds = new MatchSounds(homeSquad.Team, awaySquad.Team, new Random());
        SelectedDetail = TickerDetails.First(d => d.Value == _settings.Settings.TickerDetail);
        //_matchEngineSimple = new SimpleMatchEngineSimple();
        
        PreviousInfoCommand = new RelayCommand(() => CycleInfo(false));
        NextInfoCommand = new RelayCommand(() => CycleInfo(true));
        PauseResumeCommand = new RelayCommand(TogglePause);
        TeamPanel = new MatchFormationViewModel(_orchestrator,
            isManagedTeamHome ? homeSquad.Team : awaySquad.Team,
            isManagedTeamHome, OnTeamChanged, PauseResumeCommand) { Today = gameWorld.CurrentDate };
        
        HomeTeamName = _homeSquad.Team.Name;
        AwayTeamName = _awaySquad.Team.Name;

        LoadTeamData(_homeSquad, true);
        LoadTeamData(_awaySquad, false);
        UpdateNotes();

        StartSimulationCommand = new RelayCommand(StartSimulation);

        _timer = new DispatcherTimer();
        _timer.Tick += OnTimerTick;
        SpeedLevel = Math.Clamp(_settings.Settings.MatchSpeed, 1, MaxSpeed);
        
        _tableBefore = CopyTable(OwnTable);
        _scorersBefore = GetScorers();
        ShowLiveTable();
        ShowLiveScorers();
        // The league table is not interesting in a cup, the other matches of the round are
        if (_cupFixture == null) return;
        (IsLeagueTableView, IsResultsView) = (false, true);
        CurrentInfoTitle = Tr.T("Results");
    }
    
    
    private string GetCompetitionText()
    {
        if (_cupFixture == null) return Tr.F($"Matchday {_fixtureService.GetMatchday(_gameWorld.CurrentDate)}");
        if (_cupFixture.Leg == 0) return _cupFixture.Title;

        var (home, away) = _cupFixture.Round.GetFirstLeg(_cupFixture.Leg, _cupFixture.Match);
        return Tr.F($"{_cupFixture.Title} (first leg {home} : {away})");
    }

    private void TogglePause()
    {
        if (!IsSimulating || Shootout != null) return;

        if (!IsPaused)
        {
            // Can already lead to a break or the end
            ContinueAfterGoal();
            PauseMatch();
            return;
        }

        // Planned substitutions and positions take effect now
        if (!TeamPanel.Apply()) return;

        // The speed slider may have been moved during the pause
        _timer.Interval = TimeSpan.FromMilliseconds(SimulationSpeed);
        _timer.Start();
        IsStopped = false;
        IsPaused = false;
    }

    private void Pause()
    {
        if (_isSkipping) return;
        _timer.Stop();
        TeamPanel.Refresh();
        IsPaused = true;
    }

    /// <summary>Shows the current notes of all players on the pitch.</summary>
    private void UpdateNotes()
    {
        var state = _orchestrator.GetLiveState();
        UpdateNotes(HomeNotes, state, state.Home, HomePitchPlayers);
        UpdateNotes(AwayNotes, state, state.Away, AwayPitchPlayers);
    }

    private static void UpdateNotes(
        ObservableCollection<MatchNoteRow> rows, LiveMatchState state, SquadMatchState squad, List<Player?> players)
    {
        var onPitch = players.OfType<Player>().ToList();
        if (!rows.Select(r => r.PlayerId).SequenceEqual(onPitch.Select(p => p.Id)))
        {
            rows.Clear();
            foreach (var player in onPitch)
                rows.Add(new MatchNoteRow { PlayerId = player.Id, Name = player.ShortName });
        }

        foreach (var row in rows)
        {
            // No slots before kick-off
            var slot = squad.PitchPlayers.FirstOrDefault(p => p.Player.Id == row.PlayerId);
            row.NoteText = slot != null && MatchNoteCalculator.HasNote(slot)
                ? MatchNoteText.Get(MatchNoteCalculator.Calculate(state, squad, slot))
                : "-";
            row.GoalsText = slot is { Goals: > 0 } ? string.Concat(Enumerable.Repeat("⚽", slot.Goals)) : "";
            row.HasYellowCard = slot is { YellowCards: > 0 };
        }
    }

    /// <summary>Reads who is on the pitch after a substitution.</summary>
    private void RefreshPitchPlayers(LiveMatchState state)
    {
        static List<Player?> OnPitch(SquadMatchState squad) => squad.PitchPlayers
            .Where(p => p.IsOnPitch)
            .Select(p => (Player?)p.Player)
            .ToList();

        HomePitchPlayers = OnPitch(state.Home);
        AwayPitchPlayers = OnPitch(state.Away);
        OnPropertyChanged(nameof(HomePitchPlayers));
        OnPropertyChanged(nameof(AwayPitchPlayers));
    }

    /// <summary>Called by the team panel after every intervention.</summary>
    private void OnTeamChanged()
    {
        var state = _orchestrator.GetLiveState();
        RefreshPitchPlayers(state);
        UpdateNotes();

        // The intervention handler has just added its event
        var ev = state.Events.Last();
        AddLine($"{ev.Minute}': {ev.Description}");
    }
    
    private void CycleInfo(bool next)
    {
        if (next)
        {
            if (IsLeagueTableView) 
            { 
                IsLeagueTableView = false; 
                IsResultsView = true; 
                CurrentInfoTitle = Tr.T("Results"); 
            }
            else if (IsResultsView) 
            { 
                IsResultsView = false; 
                IsTopScorerView = true; 
                CurrentInfoTitle = Tr.T("Top Scorer"); 
            }
            else if (IsTopScorerView) 
            { 
                IsTopScorerView = false; 
                IsLeagueTableView = true; 
                CurrentInfoTitle = Tr.T("League Table"); 
            }
        }
        else
        {
            if (IsLeagueTableView) 
            { 
                IsLeagueTableView = false; 
                IsTopScorerView = true; 
                CurrentInfoTitle = Tr.T("Top Scorer"); 
            }
            else if (IsTopScorerView) 
            { 
                IsTopScorerView = false; 
                IsResultsView = true; 
                CurrentInfoTitle = Tr.T("Results"); 
            }
            else if (IsResultsView) 
            { 
                IsResultsView = false; 
                IsLeagueTableView = true; 
                CurrentInfoTitle = Tr.T("League Table"); 
            }
        }
    }
    
    private void StartSimulation()
    {
        if (IsSimulating) return;

        OtherResults.Clear();
        _scorersBefore = GetScorers();
        // The other results are booked at the kick-off, the table must not give them away
        _tableBefore = CopyTable(OwnTable);

        _homeSquad.Formation = HomeFormation;
        if (_homeSquad.Formation != null)
            for (int i = 0; i < _homeSquad.Formation.Slots.Count && i < HomePitchPlayers.Count; i++)
                _homeSquad.Formation.Slots[i].AssignedPlayer = HomePitchPlayers[i];

        _awaySquad.Formation = AwayFormation;
        if (_awaySquad.Formation != null)
            for (int i = 0; i < _awaySquad.Formation.Slots.Count && i < AwayPitchPlayers.Count; i++)
                _awaySquad.Formation.Slots[i].AssignedPlayer = AwayPitchPlayers[i];

        List<SideMatchState> sideMatches;
        if (_cupFixture != null && _world != null)
        {
            sideMatches = _world.PlayCupLeg(_cupFixture.Cup, _cupFixture.Round, _cupFixture.Leg, _cupFixture.Match);
            _orchestrator.PrepareCupMatch(_cupFixture, _homeSquad, _awaySquad, sideMatches, _isManagedTeamHome);
        }
        else
        {
            sideMatches = PrepareLeagueMatch();
        }

        // Grab initial stats from live state
        var state = _orchestrator.GetLiveState();
        HomePossession = state.HomePossession;
        AwayPossession = state.AwayPossession;
        UpdateStatistics(state);

        // Populate side match results panel
        foreach (var side in sideMatches)
        {
            OtherResults.Add(new MatchResultDisplay
            {
                HomeTeamId = side.HomeTeam.Id,
                AwayTeamId = side.AwayTeam.Id,
                HomeTeam = side.HomeTeam,
                AwayTeam = side.AwayTeam,
                HomeTeamName = side.HomeTeam.Name,
                AwayTeamName = side.AwayTeam.Name,
                HomeGoals    = 0, // starts at 0, revealed tick by tick
                AwayGoals    = 0
            });
        }

        HasNoOtherResults = OtherResults.Count == 0;
        // The quick tactics are shown from the start
        TeamPanel.MatchPanel!.Refresh();
        CurrentMinute = 0;
        HomeScore = 0;
        AwayScore = 0;
        _allLines.Clear();
        MatchLog.Clear();
        if (KickoffQuote != "") AddLine($"„{KickoffQuote}“");
        if (KickoffText != "") AddLine(KickoffText);
        IsPaused = false;
        IsStopped = false;
        IsSimulating = true;
        IsStarted = true;
        SoundPlayer.StartMatch(_homeSquad.Team);
        ShowLiveTable();
        ShowLiveScorers();

        _timer.Interval = TimeSpan.FromMilliseconds(SimulationSpeed);
        _timer.Start();
    }

    private List<SideMatchState> PrepareLeagueMatch()
    {
        // Build fixtures for this matchday
        var matchDate = _gameWorld.CurrentDate;
        var allTuples = _fixtureService.GetMatchesForDate(matchDate);

// Build minimal MatchRecords from tuples
        int idCounter = 1;
        var allFixtures = allTuples.Select(t => new MatchRecord
        {
            Id         = idCounter++,
            HomeTeam   = t.Home,
            AwayTeam   = t.Away,
            HomeTeamId = t.Home.Id,
            AwayTeamId = t.Away.Id
        }).ToList();

        var playerFixture = allFixtures.First(f =>
            f.HomeTeamId == _homeSquad.Team.Id ||
            f.AwayTeamId == _homeSquad.Team.Id);

        var league = _homeSquad.Team.League;
        var topScorers = new List<Floodlight.Core.Models.TopScorerEntry>(); // empty, built live

        var context = _orchestrator.PrepareMatchDay(
            allFixtures,
            playerFixture,
            _homeSquad,
            _awaySquad,
            league,
            topScorers,
            _isManagedTeamHome);
        return context.SideMatches;
    }

    private MatchSquad CreateSimpleSquad(Team team)
    {
        var squad = new MatchSquad
        {
            Team = team,
            Formation = team.Formation ?? FormationLibrary.GetDefaultFormations().First(),
            PitchPlayers = team.Players.Take(11).ToList(),
            BenchPlayers = new List<Player>(),
            Tactics = TacticSettings.CreateDefault()
        };
        
        TeamFormationService.AutoFillFormation(squad);

        return squad;
    }
    
    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (Shootout is { } shootout)
        {
            int wait = shootout.Step();
            if (wait == 0) _timer.Stop();
            else _timer.Interval = TimeSpan.FromMilliseconds(wait);
            return;
        }
        if (_heldEvents != null)
        {
            ContinueAfterGoal();
            return;
        }
        PlayMinute();
    }

    private void PlayMinute()
    {
        var events = _orchestrator.Tick();
        var state   = _orchestrator.GetLiveState();

        CurrentMinute        = state.CurrentMinute;
        HomeScore            = state.HomeGoals;
        AwayScore            = state.AwayGoals;
        HomeShots            = state.HomeShots;
        AwayShots            = state.AwayShots;
        HomeShotsOnTarget    = state.HomeShotsOnTarget;
        AwayShotsOnTarget    = state.AwayShotsOnTarget;
        UpdateStatistics(state);
        if (events.Any(ev => ev.Type is MatchEventType.Substitution or MatchEventType.RedCard
                or MatchEventType.YellowRedCard or MatchEventType.Injury))
            RefreshPitchPlayers(state);
        UpdateNotes();
        
        // Log events for this minute
        foreach (var ev in events)
            AddLine($"{ev.Minute}': {ev.Description}", GetDetail(ev), GetKind(ev));
        // After a shootout the fans only know then who has won
        if (!IsShootoutNext(state)) AddAtmosphere(state, events.ToList());
        if (Assistant?.GetTip(state, _isManagedTeamHome ? state.Home : state.Away) is { } tip) AddLine($"{state.CurrentMinute}': {tip}");

        // Show side match scores, the engine has already counted this minute's goals
        foreach (var side in state.SideMatches)
        {
            var display = OtherResults.FirstOrDefault(r =>
                r.HomeTeamName == side.HomeTeam.Name &&
                r.AwayTeamName == side.AwayTeam.Name);

            if (display != null)
            {
                display.HomeGoals = side.HomeGoals;
                display.AwayGoals = side.AwayGoals;
                if (side.AllEvents.LastOrDefault(ev => ev.Type == MatchEventType.Goal && ev.Minute == state.CurrentMinute) is { } goal)
                    display.LastGoalText = $"{goal.Minute}' {goal.MainPlayer?.ShortName}";
                display.IsNew = side.AllEvents.Any(ev => ev.Type == MatchEventType.Goal && ev.Minute <= state.CurrentMinute && ev.Minute > state.CurrentMinute - 3);
            }
        }

        ShowLiveScorers();
        ShowLiveTable();

        if (events.LastOrDefault(ev => ev.Type is MatchEventType.Goal or MatchEventType.OwnGoal) is { } newGoal && !_isSkipping) ShowGoal(newGoal, events.ToList());
        else FinishMinute(state, events.ToList());
    }

    /// <summary>Breaks, injuries and the end of the match.</summary>
    private void FinishMinute(LiveMatchState state, List<MatchEvent> events)
    {
        if (state.IsHalfTime)
        {
            AddLine(Tr.T("Half Time"), kind: MatchLogKind.Break);
            Pause();
        }

        // The manager has to react to a sending-off or an injury in his team
        var trouble = events.FirstOrDefault(ev => ev.IsHomeTeam == _isManagedTeamHome
            && ev.Type is MatchEventType.RedCard or MatchEventType.YellowRedCard or MatchEventType.Injury);
        if (trouble != null && !_orchestrator.IsFinished && !_isSkipping)
        {
            Pause();
            TeamPanel.MatchPanel!.Message = trouble.Description;
        }

        if (state.IsExtraTimeBreak)
        {
            AddLine(Tr.T("Extra Time"), kind: MatchLogKind.Break);
            Pause();
        }

        if (!_orchestrator.IsFinished) return;
        if (IsShootoutNext(state)) StartShootout(state);
        else FinishMatch(state);
    }

    // --- Penalty shootout ---

    // Null without one
    [ObservableProperty] private PenaltyShootoutViewModel? _shootout;

    /// <summary>Who plays the rest at once only sees the result.</summary>
    private bool IsShootoutNext(LiveMatchState state) => state.IsFinished && state.PenaltyShots.Count > 0 && !_isSkipping;

    private void StartShootout(LiveMatchState state)
    {
        AddLine(Tr.T("Penalty shootout"), kind: MatchLogKind.Break);
        Shootout = new PenaltyShootoutViewModel(HomeTeam, AwayTeam, state.PenaltyShots, _isManagedTeamHome, shot => SoundPlayer.Play(_sounds.GetCues(shot)), () =>
        {
            _timer.Stop();
            Shootout = null;
            AddAtmosphere(state, []);
            FinishMatch(state);
        });
        _timer.Interval = TimeSpan.FromMilliseconds(2000);
        _timer.Start();
    }

    private void FinishMatch(LiveMatchState state)
    {
        _timer.Stop();
        IsSimulating = false;
        SoundPlayer.EndMatch();
        AddLine(Tr.T("Full Time"), kind: MatchLogKind.Break);
        if (state.HomePenalties.HasValue)
            AddLine(Tr.F($"Penalties {state.HomePenalties} : {state.AwayPenalties}"));

        if (_cupFixture != null && _world != null)
        {
            _world.RecordCupMatch(_cupFixture, state);
            PlayerFitness.ApplyLiveMatch(state);
            PlayerAvailability.ApplyLiveMatch(state, Competition.For(_cupFixture.Cup));
        }
        else
        {
            _seasonResults?.RecordMatchDay(state, _fixtureService.GetMatchday(_gameWorld.CurrentDate));
            PlayerFitness.ApplyMatchDay(state);
            PlayerAvailability.ApplyMatchDay(state);
        }
        
        if (OnMatchFinished != null)
            _ = OnMatchFinished();
    }

    // private void OnTimerTickOBSOLETE(object? sender, EventArgs e)
    // {
    //     CurrentMinute++;
    //
    //     if (_matchResult != null)
    //     {
    //         var events = _matchResult.Events.Where(ev => ev.Minute == CurrentMinute).ToList();
    //         foreach (var ev in events)
    //         {
    //             MatchLog.Insert(0, $"{CurrentMinute}': {ev.Description}");
    //
    //             if (ev.Type == MatchEventTypeSimple.Goal)
    //             {
    //                 if (ev.IsHomeTeam) HomeScore++;
    //                 else AwayScore++;
    //             }
    //         }
    //     }
    //
    //     if (CurrentMinute >= 90)
    //     {
    //         _timer.Stop();
    //         IsSimulating = false;
    //         MatchLog.Insert(0, "Full Time");
    //
    //         Console.WriteLine($"HomePossession = {_matchResult.HomePossession}");
    //         Console.WriteLine($"AwayPossession = {_matchResult.AwayPossession}");
    //         Console.WriteLine($"HomeShots = {_matchResult.HomeShots}");
    //         Console.WriteLine($"AwayShots = {_matchResult.AwayShots}");
    //         Console.WriteLine($"HomeShotsOnTarget = {_matchResult.HomeShotsOnTarget}");
    //         Console.WriteLine($"AwayShotsOnTarget = {_matchResult.AwayShotsOnTarget}");
    //         Console.WriteLine($"Result = {_matchResult.HomeGoals} : {_matchResult.AwayGoals}");
    //     }
    // }

    partial void OnSimulationSpeedChanged(int value)
    {
        if (_timer.IsEnabled && _heldEvents == null && Shootout == null)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(value);
        }
    }


    private void LoadTeamData(MatchSquad squad, bool isHome)
    {
        //var tacticsPath = PathService.GetTeamTacticsSettingsPath(team.Id);
        TacticSettings tactics = squad.Tactics ?? TacticSettings.CreateDefault();


        if (isHome) HomeTactics = tactics;
        else AwayTactics = tactics;

        Formation formation;
        List<Player?> pitchPlayers = new List<Player?>(new Player?[11]);

        if (squad.PitchPlayers != null && squad.PitchPlayers.Count > 0)
        {
            formation = squad.Formation;
            for (int i = 0; i < Math.Min(pitchPlayers.Count, squad.PitchPlayers.Count); i++)
            {
                pitchPlayers[i] = squad.PitchPlayers[i];
            }
        }
        else
        {
            // Use intelligent auto-fill as fallback
            TeamFormationService.AutoFillFormation(squad);
            formation = squad.Formation ?? FormationLibrary.GetDefaultFormations().First();
            pitchPlayers = squad.PitchPlayers ?? new List<Player?>(new Player?[11]);
        }

        double strength = 0;
        int count = Math.Min(pitchPlayers.Count, formation.Slots.Count);
        for (int i = 0; i < count; i++)
        {
            var p = pitchPlayers[i];
            var slot = formation.Slots[i];
            if (p != null)
            {
                var pos = MapZoneToPosition(slot.Zone);
                strength += p.CalculateMatchRating(pos);
            }
        }

        if (isHome)
        {
            HomeFormation = formation;
            HomePitchPlayers = pitchPlayers;
            HomeTeamStrength = strength;
        }
        else
        {
            AwayFormation = formation;
            AwayPitchPlayers = pitchPlayers;
            AwayTeamStrength = strength;
        }
    }
    
    // Goals of the season before the kick-off, in the league or in this cup
    private Dictionary<int, int> _scorersBefore = new();
    private const int ShownScorers = 20;

    private Dictionary<int, int> GetScorers() => _cupFixture != null
        ? _cupFixture.Cup.PlayerStats.Where(s => s.Goals > 0).ToDictionary(s => s.PlayerId, s => s.Goals)
        : _seasonResults?.TopScorers.Where(s => s.Goals > 0).ToDictionary(s => s.Player.Id, s => s.Goals) ?? new();

    private void ShowLiveScorers()
    {
        var goals = new Dictionary<int, int>(_scorersBefore);
        if (IsStarted)
        {
            var state = _orchestrator.GetLiveState();
            foreach (var goal in state.Events.Concat(state.SideMatches.SelectMany(s => s.AllEvents.Where(e => e.Minute <= state.CurrentMinute)))
                         .Where(e => e.Type == MatchEventType.Goal && e.MainPlayer != null))
                goals[goal.MainPlayer!.Id] = goals.GetValueOrDefault(goal.MainPlayer.Id) + 1;
        }

        var rows = goals.Where(g => _gameWorld.Players.ContainsKey(g.Key)).OrderByDescending(g => g.Value).ThenBy(g => _scorersBefore.GetValueOrDefault(g.Key))
            .Take(ShownScorers).Select(g =>
            {
                var player = _gameWorld.Players[g.Key];
                bool isHome = player.TeamId == _homeSquad.Team.Id, isAway = player.TeamId == _awaySquad.Team.Id;
                bool isOwn = _isManagedTeamHome ? isHome : isAway;
                return new LiveScorerRow(player, player.ShortName, player.TeamId is { } id && _gameWorld.Teams.TryGetValue(id, out var team) ? team.Name : "", g.Value,
                    isOwn ? OwnColor : isHome || isAway ? OpponentColor : "Transparent", isHome || isAway ? "#FFFFFF" : StyleTheme.Text);
            }).ToList();
        if (rows.SequenceEqual(TopScorers)) return;
        TopScorers.Clear();
        foreach (var row in rows) TopScorers.Add(row);
    }

    private const string OwnColor = "#1D4ED8";
    private const string OpponentColor = "#C2410C";

    // Table before the kick-off
    private LeagueTable _tableBefore;

    // The opponent of a cup match can come from a league without a table
    private LeagueTable OwnTable => (_isManagedTeamHome ? _homeSquad : _awaySquad).Team.League.Table;

    private static LeagueTable CopyTable(LeagueTable table)
    {
        var copy = new LeagueTable(table.Entries.Select(e => e.Team).ToList());
        foreach (var (from, to) in table.Entries.Zip(copy.Entries))
        {
            (to.Played, to.Won, to.Drawn, to.Lost, to.GoalsFor, to.GoalsAgainst) = (from.Played, from.Won, from.Drawn, from.Lost, from.GoalsFor, from.GoalsAgainst);
            (to.SplitDeduction, to.IsInLowerGroup) = (from.SplitDeduction, from.IsInLowerGroup);
        }
        return copy;
    }

    /// <summary>Table with the scores of this minute, only for the screen. The real one is booked by the orchestrator.</summary>
    private void ShowLiveTable()
    {
        var (own, opponent) = _isManagedTeamHome ? (_homeSquad.Team, _awaySquad.Team) : (_awaySquad.Team, _homeSquad.Team);
        LiveTableRow GetRow(int place, Team team, int played, int difference, int points, Avalonia.Thickness separator) => new(place, team, played, difference, points,
            team.Id == own.Id ? OwnColor : team.Id == opponent.Id ? OpponentColor : "Transparent",
            team.Id == own.Id || team.Id == opponent.Id ? "#FFFFFF" : StyleTheme.Text, separator);

        List<LiveTableRow> rows;
        if (_cupFixture is { Round.IsLeaguePhase: true } fixture)
        {
            var scores = new Dictionary<(int, int), (int, int)>();
            if (IsStarted)
            {
                var state = _orchestrator.GetLiveState();
                foreach (var side in state.SideMatches) scores[(side.HomeTeam.Id, side.AwayTeam.Id)] = (side.HomeGoals, side.AwayGoals);
                scores[(_homeSquad.Team.Id, _awaySquad.Team.Id)] = (state.HomeGoals, state.AwayGoals);
            }
            rows = fixture.Cup.GetTable(fixture.Round, scores)
                .Select((e, i) => GetRow(i + 1, _world?.GetTeam(e.TeamId) ?? _gameWorld.Teams[e.TeamId], e.Played, e.GoalDifference, e.Points, default)).ToList();
        }
        else
        {
            var table = CopyTable(_tableBefore);
            if (_cupFixture == null && IsStarted)
            {
                var state = _orchestrator.GetLiveState();
                table.ProcessMatch(_homeSquad.Team, _awaySquad.Team, state.HomeGoals, state.AwayGoals);
                foreach (var side in state.SideMatches) table.ProcessMatch(side.HomeTeam, side.AwayTeam, side.HomeGoals, side.AwayGoals);
            }
            var entries = table.GetSortedEntries();
            rows = entries.Select((e, i) => GetRow(i + 1, e.Team, e.Played, e.GoalDifference, e.Points, LeagueTableEntryRow.GetSeparator(entries, i))).ToList();
        }
        if (rows.SequenceEqual(LeagueTable)) return;
        LeagueTable.Clear();
        foreach (var row in rows) LeagueTable.Add(row);
    }

    private Position MapZoneToPosition(TacticalZone zone)
    {
        return zone switch
        {
            TacticalZone.Goalkeeper => Position.GK,
            TacticalZone.Sweeper => Position.SW,
            TacticalZone.LeftFullback => Position.LB,
            TacticalZone.LeftCenterBack => Position.CB,
            TacticalZone.CenterBack => Position.CB,
            TacticalZone.RightCenterBack => Position.CB,
            TacticalZone.RightFullback => Position.RB,
            TacticalZone.DefensiveMidfielder => Position.DM,
            TacticalZone.LeftMidfielder => Position.LM,
            TacticalZone.CentralMidfielder => Position.CM,
            TacticalZone.RightMidfielder => Position.RM,
            TacticalZone.AttackingMidfielder => Position.AM,
            TacticalZone.LeftWinger => Position.LW,
            TacticalZone.RightWinger => Position.RW,
            TacticalZone.Striker => Position.ST,
            _ => Position.CM
        };
    }
}