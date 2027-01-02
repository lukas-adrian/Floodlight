using Floodlight.Core.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Avalonia.Media.Imaging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Threading.Tasks;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class MainGameViewModel : ViewModelBase, IRecipient<LanguageChangedMessage>, IRecipient<ClosePlayerDetailMessage>, IRecipient<ShowPlayerDetailMessage>,
    IRecipient<PlanAppointmentMessage>, IRecipient<WatchPlayerMessage>, IRecipient<IsWatchedRequest>, IRecipient<ShowClubMessage>,
    IRecipient<PlayerActionsRequest>
{
    private readonly Team _team;
    private GameWorld _gameWorld;
    private FixtureService _fixtureService;
    // Matchdays in the calendar, more are added when the league is divided
    private int _shownMatchdays;
    private readonly SaveGameService _saveService = new SaveGameService();
    
    [ObservableProperty]
    private ViewModelBase _currentView;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayerDetail))]
    [NotifyPropertyChangedFor(nameof(IsPlayerDetailVisible))]
    [NotifyPropertyChangedFor(nameof(ClubDetail))]
    [NotifyPropertyChangedFor(nameof(IsClubDetailVisible))]
    [NotifyPropertyChangedFor(nameof(Appointment))]
    [NotifyPropertyChangedFor(nameof(IsAppointmentVisible))]
    [NotifyPropertyChangedFor(nameof(HumorNews))]
    [NotifyPropertyChangedFor(nameof(Decision))]
    [NotifyPropertyChangedFor(nameof(IsDecisionVisible))]
    [NotifyPropertyChangedFor(nameof(IsHumorNewsVisible))]
    [NotifyPropertyChangedFor(nameof(TacticWindow))]
    [NotifyPropertyChangedFor(nameof(IsTacticWindowVisible))]
    [NotifyPropertyChangedFor(nameof(TeamRoles))]
    [NotifyPropertyChangedFor(nameof(IsTeamRolesVisible))]
    [NotifyPropertyChangedFor(nameof(LineupGap))]
    [NotifyPropertyChangedFor(nameof(IsLineupGapVisible))]
    [NotifyPropertyChangedFor(nameof(SubstitutionTalk))]
    [NotifyPropertyChangedFor(nameof(IsSubstitutionTalkVisible))]
    [NotifyPropertyChangedFor(nameof(Farewell))]
    [NotifyPropertyChangedFor(nameof(IsFarewellVisible))]
    [NotifyPropertyChangedFor(nameof(Newspaper))]
    [NotifyPropertyChangedFor(nameof(IsNewspaperVisible))]
    [NotifyPropertyChangedFor(nameof(ContractTalk))]
    [NotifyPropertyChangedFor(nameof(IsContractTalkVisible))]
    [NotifyPropertyChangedFor(nameof(ShirtNumbersWindow))]
    [NotifyPropertyChangedFor(nameof(IsShirtNumbersVisible))]
    private ViewModelBase? _overlayContent;
    // Windows below the open one, they come back when it is closed
    private readonly Stack<ViewModelBase> _overlays = new();

    public PlayerDetailViewModel? PlayerDetail => OverlayContent as PlayerDetailViewModel;
    public bool IsPlayerDetailVisible => PlayerDetail != null;
    public ClubDetailViewModel? ClubDetail => OverlayContent as ClubDetailViewModel;
    public bool IsClubDetailVisible => ClubDetail != null;
    public AppointmentViewModel? Appointment => OverlayContent as AppointmentViewModel;
    public bool IsAppointmentVisible => Appointment != null;
    public HumorNewsViewModel? HumorNews => OverlayContent as HumorNewsViewModel;
    public bool IsHumorNewsVisible => HumorNews != null;
    public DecisionViewModel? Decision => OverlayContent as DecisionViewModel;
    public bool IsDecisionVisible => Decision != null;
    // Stays after closing, otherwise the bindings of the view lose their source
    private TacticWindowViewModel? _lastTacticWindow;
    public TacticWindowViewModel? TacticWindow => OverlayContent is TacticWindowViewModel window ? _lastTacticWindow = window : _lastTacticWindow;
    public bool IsTacticWindowVisible => OverlayContent is TacticWindowViewModel;
    public TeamRolesViewModel? TeamRoles => OverlayContent as TeamRolesViewModel;
    public bool IsTeamRolesVisible => TeamRoles != null;
    public ShirtNumbersViewModel? ShirtNumbersWindow => OverlayContent as ShirtNumbersViewModel;
    public bool IsShirtNumbersVisible => ShirtNumbersWindow != null;
    public LineupGapViewModel? LineupGap => OverlayContent as LineupGapViewModel;
    public bool IsLineupGapVisible => LineupGap != null;
    public SubstitutionTalkViewModel? SubstitutionTalk => OverlayContent as SubstitutionTalkViewModel;
    public bool IsSubstitutionTalkVisible => SubstitutionTalk != null;
    public FarewellViewModel? Farewell => OverlayContent as FarewellViewModel;
    public bool IsFarewellVisible => Farewell != null;
    public NewspaperViewModel? Newspaper => OverlayContent as NewspaperViewModel;
    public bool IsNewspaperVisible => Newspaper != null;
    public ContractTalkViewModel? ContractTalk => OverlayContent as ContractTalkViewModel;
    public bool IsContractTalkVisible => ContractTalk != null;
    
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public BottomMenuViewModel BottomMenu { get; }

    private readonly FormationViewModel _formationViewModel;
    private readonly FitnessNews _fitnessNews;
    private readonly TacticViewModel _tacticViewModel;
    private readonly TrainingViewModel _trainingDetailViewModel;
    private readonly SaveLoadViewModel _saveLoadViewModel;
    private readonly GameSettingsViewModel _gameSettingsViewModel;
    private readonly CalendarViewModel _calendarViewModel;
    private readonly SimulateWeekViewModel _simulateWeekViewModel;
    private readonly StatisticsViewModel _statisticsViewModel;
    private readonly FinanceViewModel _financeViewModel;
    private readonly TransferViewModel _transferViewModel;
    private readonly SquadViewModel _squadViewModel;
    private readonly SeasonResults _seasonResults;
    private readonly SeasonArchive _archive;
    private readonly TransferMarket _market;
    private readonly CupBonuses _cupBonuses;
    private readonly HumorService _humor;
    private readonly DecisionService _decisions;
    private readonly PressService _press;
    private readonly YouthService _youth;
    private readonly RefereeService _referees;
    private readonly YouthViewModel _youthViewModel;
    public YouthViewModel Youth => _youthViewModel;
    // Shown as soon as the week stops
    private readonly List<HumorNews> _humorNews = new();
    private readonly BoardRoom _boards;
    private readonly CareerService _career;
    private readonly CareerViewModel _careerViewModel;
    private readonly LicenceService _licence;
    public CareerViewModel CareerPage => _careerViewModel;
    public bool IsCareerActive => ReferenceEquals(CurrentView, _careerViewModel);
    private readonly StadiumManager _stadiumManager;
    private readonly StadiumViewModel _stadiumViewModel;
    private NegotiationViewModel? _negotiationViewModel;
    // News after this day are new for the player
    private DateTime _lastTransferVisit;
    private CupDrawViewModel? _cupDrawViewModel;
    private CupMatchViewModel? _cupMatchViewModel;
    // Rounds whose draw the player has already seen
    private readonly HashSet<CupRound> _knownDraws = new();
    // All leagues, also the one of the player
    private readonly WorldSeason _world;
    private SeasonReviewViewModel? _seasonReviewViewModel;
    // No other screen may be opened while the season runs in the background
    private bool _isSeasonSimulationRunning;
    private PostMatchViewModel? _postMatchViewModel;
    private PreMatchViewModel? _preMatchViewModel;
    // True from full time until the rest of the match week has been simulated
    private bool _isPostMatchPending;
    // Game date of the last save, autosave counts the weeks from here
    private DateTime _lastSaveDate;
    private readonly SaveFolderService _saveFolderService = new SaveFolderService();
    private readonly CalendarEventService _calendarEventService;
    
    public FormationViewModel Formation => _formationViewModel;
    public TacticViewModel Tactics => _tacticViewModel;
    public TrainingViewModel Training => _trainingDetailViewModel;
    public SaveLoadViewModel SaveLoad => _saveLoadViewModel;
    public GameSettingsViewModel Settings => _gameSettingsViewModel;
    public CalendarViewModel Calendar => _calendarViewModel;
    public SimulateWeekViewModel SimulateWeek => _simulateWeekViewModel;
    public StatisticsViewModel Statistics => _statisticsViewModel;
    public FinanceViewModel Finance => _financeViewModel;
    public TransferViewModel Transfers => _transferViewModel;
    public SquadViewModel SquadPage => _squadViewModel;
    public StadiumViewModel Stadium => _stadiumViewModel;
    // Part of the stadium in the menu
    private readonly GroundsViewModel _groundsViewModel;
    public GroundsViewModel Grounds => _groundsViewModel;
    public bool IsGroundsActive => ReferenceEquals(CurrentView, _groundsViewModel);
    public NegotiationViewModel? Negotiation => _negotiationViewModel;
    public CupDrawViewModel? CupDraw => _cupDrawViewModel;
    public CupMatchViewModel? CupMatch => _cupMatchViewModel;
    public SeasonReviewViewModel? SeasonReview => _seasonReviewViewModel;
    public PostMatchViewModel PostMatch => _postMatchViewModel;
    public PreMatchViewModel? PreMatch => _preMatchViewModel;

    public bool IsFormationActive => ReferenceEquals(CurrentView, _formationViewModel);
    public bool IsTacticsActive => ReferenceEquals(CurrentView, _tacticViewModel);
    public bool IsTrainingActive => ReferenceEquals(CurrentView, _trainingDetailViewModel);
    public bool IsSaveLoadActive => ReferenceEquals(CurrentView, _saveLoadViewModel);
    public bool IsSettingsActive => ReferenceEquals(CurrentView, _gameSettingsViewModel);
    public bool IsCalendarActive => ReferenceEquals(CurrentView, _calendarViewModel);
    public bool IsSimulateWeekActive => ReferenceEquals(CurrentView, _simulateWeekViewModel);
    public bool IsStatisticsActive => ReferenceEquals(CurrentView, _statisticsViewModel);
    public bool IsFinanceActive => ReferenceEquals(CurrentView, _financeViewModel);
    public bool IsStadiumActive => ReferenceEquals(CurrentView, _stadiumViewModel);
    public bool IsYouthActive => ReferenceEquals(CurrentView, _youthViewModel);
    public bool IsTransfersActive => ReferenceEquals(CurrentView, _transferViewModel);
    public bool IsSquadActive => ReferenceEquals(CurrentView, _squadViewModel);
    public bool IsNegotiationActive => _negotiationViewModel != null && ReferenceEquals(CurrentView, _negotiationViewModel);
    public bool IsCupDrawActive => _cupDrawViewModel != null && ReferenceEquals(CurrentView, _cupDrawViewModel);
    public bool IsCupMatchActive => _cupMatchViewModel != null && ReferenceEquals(CurrentView, _cupMatchViewModel);
    public bool IsSeasonReviewActive => _seasonReviewViewModel != null && ReferenceEquals(CurrentView, _seasonReviewViewModel);
    public bool IsPreMatchActive => _preMatchViewModel != null && ReferenceEquals(CurrentView, _preMatchViewModel);
    public bool IsPostMatchActive => _postMatchViewModel != null && ReferenceEquals(CurrentView, _postMatchViewModel);
    public bool IsMatchSimulationActive => ReferenceEquals(CurrentView, _preMatchViewModel?.MatchSimulation);
    
    // Hidden while the week is running and on a match day, there everything goes step by step
    public bool IsBottomMenuVisible => !IsPreMatchActive && !IsMatchSimulationActive && !IsPostMatchActive && !IsSeasonReviewActive && !IsCupDrawActive && !IsCupMatchActive && !IsNegotiationActive && !_isSeasonSimulationRunning && !_financeViewModel.IsSeasonStart && !SimulateWeek.IsSimulationVisible && !SimulateWeek.IsMatchReady;
    private Bitmap _backgroundImage;
    public Bitmap BackgroundImage
    {
        get => _backgroundImage;
        set => SetProperty(ref _backgroundImage, value);
    }

    /// <summary>progress = season progress of a loaded save, null starts a new season.</summary>
    public MainGameViewModel(Team team, GameWorld gameWorld, FixtureService fixtureService, SaveFolderService saveFolderService,
        GameProgress? progress = null, WorldSeason? newSeason = null)
    {
        _lastSaveDate = gameWorld.CurrentDate;
        _team = team;
        _gameWorld = gameWorld;
        _fixtureService = fixtureService;
        if (progress != null)
        {
            _world = progress.World;
        }
        else
        {
            _world = newSeason ?? WorldSeason.Start(gameWorld, gameWorld.PreSeasonStartDate.Year);
            // The fixtures of the player are already drawn
            _world.Add(team.League, fixtureService.GetAllFixtures());
        }
        _seasonResults = _world.Get(team.League).Results;
        _shownMatchdays = _world.Get(team.League).Fixtures.Count;
        _saveFolderService = saveFolderService;
        _market = new TransferMarket(gameWorld, _world, Random.Shared);
        _stadiumManager = StadiumManager.Attach(gameWorld, _team, _world, Random.Shared);
        _lastTransferVisit = gameWorld.CurrentDate;
        string? saveFolder = Path.GetFileName(_saveFolderService.GetCurrentSaveFolder());
        string? managerName = saveFolder != null ? _saveFolderService.GetSaveInfo(saveFolder)?.ManagerName : null;
        var humorCatalog = HumorCatalog.Load(PathService.HumorEventsFilePath);
        if (humorCatalog.Error != "") _humorNews.Add(new HumorNews(gameWorld.CurrentDate, humorCatalog.Error, ""));
        _humor = new HumorService(humorCatalog, gameWorld, _team, _world,
            string.IsNullOrWhiteSpace(managerName) ? Tr.T("the manager") : managerName, Random.Shared);
        _youth = new YouthService(gameWorld, _team, _world,
            new PlayerGenerator(NameList.Load(PathService.WorldNamesPath), Random.Shared), Random.Shared);
        if (gameWorld.ReserveRules.Error != "") _humorNews.Add(new HumorNews(gameWorld.CurrentDate, gameWorld.ReserveRules.Error, ""));
        _cupBonuses = new CupBonuses(gameWorld.TransferState, _team, _world);
        _archive = new SeasonArchive(gameWorld, _saveFolderService);
        _boards = new BoardRoom(gameWorld, NameList.Load(PathService.WorldNamesPath), Random.Shared);
        // Also for saves from before the boards
        if (progress == null || _boards.Get(_team).GoalPlace == 0) _boards.StartSeason();
        _career = new CareerService(gameWorld, _boards, Random.Shared);
        _referees = new RefereeService(gameWorld, _world, Random.Shared);
        if (_referees.Rules.Error != "") _humorNews.Add(new HumorNews(gameWorld.CurrentDate, _referees.Rules.Error, ""));
        _career.Start(_team, gameWorld.CurrentDate);
        _careerViewModel = new CareerViewModel(_team, gameWorld, _boards, _career, SignOffer, () => LeaveClub(DepartureReason.Resigned))
        {
            GetObstacle = () => _simulateWeekViewModel!.IsPaused || _simulateWeekViewModel.IsMatchReady ? Tr.T("First finish the week.") : "",
            Private = { AddSon = _youth.AddSon, ManagerName = managerName ?? "" }
        };
        // A new season starts with the first draw, a loaded game does not repeat old ones
        if (progress != null)
            foreach (var round in _world.Cups.SelectMany(c => c.Rounds).Where(r => r.IsDrawn)) _knownDraws.Add(round);
        
        try
        {
            StyleService.CurrentTier = _team.League?.Tier ?? 1;
            LoadBackgroundImage();
        
            // Listen for style changes (including timer rotations)
            WeakReferenceMessenger.Default.Register<BackgroundChangedMessage>(this, (r, m) => ((MainGameViewModel)r).LoadBackgroundImage());
            WeakReferenceMessenger.Default.Register<StyleChangedMessage>(this, (r, m) =>
            {
                var game = (MainGameViewModel)r;
                game.LoadBackgroundImage();
                game.BottomMenu?.LoadIcons();
            });
        }
        catch (Exception)
        {
        }

        // Only a new season starts with the values after the summer break
        if (progress == null)
            SetPreSeasonValues();
        
        _calendarEventService = new CalendarEventService(gameWorld, _team, _world);
        _calendarEventService.LoadAll();
        _calendarEventService.FindTalent = date => _youth.FindTalent(date)?.ShortName;
        _calendarEventService.PlayFriendly = PlayFriendly;
        
        // Create the sub-viewmodels
        _formationViewModel = new FormationViewModel(_team, _saveFolderService);
        _fitnessNews = new FitnessNews(_team, gameWorld.TransferState);
        _tacticViewModel = new TacticViewModel(_team, _saveFolderService);
        _tacticViewModel.GetLineup = () => new MatchSquad { Team = _team, Tactics = _tacticViewModel.GetCurrentTactics(), Formation = _formationViewModel.GetCurrentFormationWithPlayers(), Drill = _gameWorld.TransferState.Training.Drill };
        UpdateAchievements();
        _calendarViewModel = new CalendarViewModel(team, gameWorld, _fixtureService, _calendarEventService, _seasonResults, _world);
        _formationViewModel.Dates = CreateDates();
        _statisticsViewModel = new StatisticsViewModel(_team, _world, _archive, SimulateToSeasonEnd,
            (cup, round) => ShowDraw(cup, round, () => Navigate("STATISTICS")), GetVisitors);
        _licence = new LicenceService(gameWorld);
        _financeViewModel = new FinanceViewModel(_team, gameWorld, _world, _stadiumManager, _licence, () => _boards.Get(_team));
        _transferViewModel = new TransferViewModel(_team, gameWorld, _market, OnTransfersChanged, _stadiumManager);
        // Older saves did not keep the numbers of new players
        ShirtNumbers.Distribute(_team, []);
        _squadViewModel = new SquadViewModel(_team, gameWorld, _world, _market, OnTransfersChanged);
        _youthViewModel = new YouthViewModel(_team, gameWorld, _world, _youth, OnTransfersChanged);
        _stadiumViewModel = new StadiumViewModel(_team, gameWorld, _stadiumManager, OnStadiumEventsChanged, () => Navigate("GROUNDS"), ShowFinance)
            { Fans = new FansViewModel(gameWorld, _stadiumManager, _calendarViewModel) };
        _groundsViewModel = new GroundsViewModel(_team, gameWorld, _stadiumManager, () => Navigate("STADIUM"));
        _trainingDetailViewModel = new TrainingViewModel(_team, gameWorld, _calendarViewModel)
            {
                Staff = new StaffViewModel(gameWorld, _stadiumManager.Staff),
                House = new HouseRulesViewModel(gameWorld, _stadiumManager.House, () => { _formationViewModel?.OnActivated(); UpdateTrainingBadge(); })
            };
        var decisions = DecisionCatalog.Load(PathService.DecisionsPath);
        if (decisions.Error != "") _humorNews.Add(new HumorNews(gameWorld.CurrentDate, decisions.Error, ""));
        _decisions = new DecisionService(decisions, _humor, _stadiumManager, _boards, gameWorld, _world, _team, Random.Shared);
        _press = new PressService(gameWorld, _world, _team, _stadiumManager.Staff, _boards, PathService.PressPath,
            () => _archive.GetClubPlayers(_team).Select(p => (p.Year, p.PlayerId, p.Matches, p.Goals)).ToList(), Random.Shared);
        if (_stadiumManager.House.Rules.Error != "") _humorNews.Add(new HumorNews(gameWorld.CurrentDate, _stadiumManager.House.Rules.Error, ""));
        if (progress?.TrainingPlan != null)
            _trainingDetailViewModel.SetPlan(progress.TrainingPlan);
        _saveLoadViewModel = new SaveLoadViewModel(
            _saveFolderService.GetAllSaves(),
            // MainViewModel replaces this view with the loaded game
            (folderId) => WeakReferenceMessenger.Default.Send(new LoadGameRequestMessage(folderId)),
            SaveGame,
            SaveLoadViewModel.SaveLoadMode.SaveAndLoad
        );
        if (Path.GetFileName(_saveFolderService.GetCurrentSaveFolder()) is { } activeFolder)
            _saveLoadViewModel.SetActiveSave(activeFolder);
        
        _gameSettingsViewModel = new GameSettingsViewModel();
        
        _simulateWeekViewModel = new SimulateWeekViewModel(
            team,
            gameWorld,
            _trainingDetailViewModel,
            _calendarEventService,       // <-- ADD
            _calendarViewModel
        );
        
        _simulateWeekViewModel.WeekFinished = OnWeekFinished;
        _simulateWeekViewModel.DayStarted = HoldAppointments;
        // The simulation starts after the view has changed, so the menu needs its own notification
        _simulateWeekViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SimulateWeekViewModel.IsMatchReady)) _formationViewModel.IsMatchDay = _simulateWeekViewModel.IsMatchReady;
            // The page of the settings can be open meanwhile
            if (e.PropertyName == nameof(SimulateWeekViewModel.Speed)) _gameSettingsViewModel?.OnActivated();
            if (e.PropertyName == nameof(SimulateWeekViewModel.IsPaused)) BottomMenu.IsWeekPaused = _simulateWeekViewModel.IsPaused;
            if (e.PropertyName is nameof(SimulateWeekViewModel.IsSimulationVisible) or nameof(SimulateWeekViewModel.IsMatchReady))
                OnPropertyChanged(nameof(IsBottomMenuVisible));
        };

        // Hook up navigation events
        _simulateWeekViewModel.RequestNavigateToFormation = () =>
        {
            // The review replaces the lineup screen until the player goes on
            if (_seasonReviewViewModel != null) ShowSeasonReview(_seasonReviewViewModel);
            else Navigate("LINEUP");
            ShowHumorNews();
        };
        _simulateWeekViewModel.RequestNavigateToPreMatch = teams =>
        {
            PrepareMatch(teams.Home, teams.Away);
            ShowHumorNews();
        };
        _simulateWeekViewModel.DayFinished = OnDayFinished;
        _simulateWeekViewModel.Paused = () =>
        {
            UpdateOverview();
            ShowHumorNews();
        };
        _simulateWeekViewModel.EventFinished = news => ShowEventResult(news, Tr.T("Your event"));
        _trainingDetailViewModel.OnNews = text => _humorNews.Add(new HumorNews(_gameWorld.CurrentDate.Date, text, ""));
        _formationViewModel.OnBackToMatch = () =>
        {
            // The lineup may have been changed, and after the talk this would still show the talk
            _preMatchViewModel!.SetUnavailable(_formationViewModel.GetUnavailable());
            _preMatchViewModel.IsTalk = false;
            CurrentView = _preMatchViewModel;
        };
        _formationViewModel.OnContinueToMatch = ShowTalk;
        _formationViewModel.OnLineupChanged = UpdateRoles;
        _formationViewModel.OnShowTactics = ShowTacticWindow;
        _formationViewModel.OnShowRoles = () => OpenOverlay(new TeamRolesViewModel(_formationViewModel.Roles));
        _formationViewModel.GetAppearances = GetAppearances;
        _playerCare = new PlayerCare(_team, gameWorld.TransferState, _world, Random.Shared);
        _squadViewModel.GetVisits = GetVisitEntries;
        _squadViewModel.Humor = _humor;
        _squadViewModel.ShowNumbers = () => ShowShirtNumbers(null);
        _squadViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SquadViewModel.SquadList) && IsSquadActive) ShowMascot("SQUAD");
        };
        UpdateRoles();

        BottomMenu = new BottomMenuViewModel
        {
            Week = _simulateWeekViewModel,
            Dates = CreateDates(),
            HelpCommand = OpenHelpCommand,
            NavigateCommand = new RelayCommand<string>(OpenMenu)
        };
        // A loaded game can have open requests
        UpdateStadiumBadge();
        UpdateTrainingBadge();
        UpdateCareerBadge();

        CurrentView = _formationViewModel;
        
        WeakReferenceMessenger.Default.Register<LanguageChangedMessage>(this);
        WeakReferenceMessenger.Default.Register<ClosePlayerDetailMessage>(this);
        WeakReferenceMessenger.Default.Register<ShowPlayerDetailMessage>(this);
        WeakReferenceMessenger.Default.Register<PlanAppointmentMessage>(this);
        WeakReferenceMessenger.Default.Register<WatchPlayerMessage>(this);
        WeakReferenceMessenger.Default.Register<IsWatchedRequest>(this);
        WeakReferenceMessenger.Default.Register<ShowClubMessage>(this);
        WeakReferenceMessenger.Default.Register<PlayerActionsRequest>(this);
        _calendarViewModel.GetAppointmentObstacle = (appointment, date) => !_gameWorld.Players.TryGetValue(appointment.PlayerId, out var player) ? Tr.T("not allowed")
            : _market.GetObstacle(player, _team, appointment.Kind, date) is { Length: > 0 } obstacle ? obstacle
            : AppointmentViewModel.HasTime(player, date) ? "" : Tr.T("no time");
        _calendarViewModel.ShowAppointments();
        _formationViewModel.ShowPlayerDetailsAction = player => ShowPlayerDetails(player);
    }
    
    private readonly PlayerCare _playerCare;

    private int GetAppearances(Player player) => (_seasonResults.GetStats(player)?.Matches ?? 0)
        + _world.Cups.Sum(c => c.GetStats(player.Id)?.Matches ?? 0);

    // --- Captain and set pieces ---

    private static readonly TeamRole[] AllRoles = [TeamRole.Captain, TeamRole.Penalties, TeamRole.FreeKicks, TeamRole.Corners];

    private static string GetRoleName(TeamRole role) => role switch
    {
        TeamRole.Captain   => Tr.T("Captain"),
        TeamRole.Penalties => Tr.T("Penalties"),
        TeamRole.FreeKicks => Tr.T("Free kicks"),
        _                  => Tr.T("Corners")
    };

    /// <summary>The row below the pitch and the mark of the captain. Who was chosen but does not play is replaced by the best one.</summary>
    private void UpdateRoles()
    {
        var today = _gameWorld.CurrentDate.Date;
        var captain = _playerCare.GetCaptain(today);
        var pitch = _formationViewModel.GetPitchPlayers().OfType<Player>().ToList();
        _formationViewModel.Roles = AllRoles.Select(role =>
        {
            int? chosen = _gameWorld.TransferState.Roles.Get(role);
            bool isMissing = chosen != null && pitch.All(p => p.Id != chosen);
            var player = role == TeamRole.Captain ? captain : RolePicker.Pick(role, chosen, pitch);
            string tooltip = isMissing && _team.Players.FirstOrDefault(p => p.Id == chosen) is { } absent
                ? Tr.F($"{absent.ShortName} is not on the pitch, {RolePicker.Pick(role, null, pitch, today)?.ShortName} does it instead.")
                : role == TeamRole.Captain ? Tr.T("Click to choose another captain. The old one will not like it.")
                : chosen == null ? Tr.T("Chosen automatically: the best one on the pitch. Click to change.") : Tr.T("Click to change");
            if (player != null) tooltip += GetRoleRecord(role, player, "\n");
            return new RoleRow(GetRoleName(role), player?.ShortName ?? "-", tooltip, isMissing, () => GetRoleEntries(role));
        }).ToList();
        // The window can be below the answer of the old captain
        foreach (var window in _overlays.Append(OverlayContent).OfType<TeamRolesViewModel>()) window.Roles = _formationViewModel.Roles;
        foreach (var card in _formationViewModel.PitchSlots) card.IsCaptain = card.Player != null && card.Player == captain;
    }

    /// <summary>The best players for the job, first those on the pitch.</summary>
    private List<PlayerMenuEntry> GetRoleEntries(TeamRole role)
    {
        const int count = 12;
        var today = _gameWorld.CurrentDate.Date;
        var pitch = _formationViewModel.GetPitchPlayers().OfType<Player>().ToHashSet();
        int? chosen = _gameWorld.TransferState.Roles.Get(role);
        var entries = _team.Players.Where(p => role == TeamRole.Captain || p.Position != Position.GK)
            .OrderByDescending(pitch.Contains).ThenByDescending(p => RolePicker.GetSkill(role, p, today)).Take(count)
            .Select(p => new PlayerMenuEntry((p.Id == chosen ? "✓ " : "") + $"{p.ShortName} ({Tr.Short(p.Position)})" + GetRoleHint(role, p) + GetRoleRecord(role, p, "   "),
                () => ChooseRole(role, p), IsEnabled: p.Id != chosen)).ToList();
        if (role != TeamRole.Captain)
            entries.Insert(0, new PlayerMenuEntry((chosen == null ? "✓ " : "") + Tr.T("Automatic"), () => ChooseRole(role, null), IsEnabled: chosen != null));
        return entries;
    }

    /// <summary>Attempts and goals since the start of this game, nothing for the captain and beginners.</summary>
    private static string GetRoleRecord(TeamRole role, Player player, string separator) =>
        player.SetPieces.Get(role) is { Attempts: > 0 } record ? separator + Tr.F($"Attempts: {record.Attempts}, goals: {record.Goals}") : "";

    private string GetRoleHint(TeamRole role, Player player)
    {
        if (role == TeamRole.Captain)
            return RolePicker.GetLeadership(player, _gameWorld.CurrentDate) switch
            {
                >= 0.009 => " ★★", >= 0.004 => " ★", <= -0.004 => " ▼", _ => ""
            };
        var skill = role switch { TeamRole.Penalties => SkillType.Penalties, TeamRole.FreeKicks => SkillType.FreeKicks, _ => SkillType.Crossing };
        int level = player.Skills.FirstOrDefault(s => s.Type == skill)?.Level ?? 0;
        return level > 0 ? " ★" : level < 0 ? " ▼" : "";
    }

    private void ChooseRole(TeamRole role, Player? player)
    {
        if (role == TeamRole.Captain && player != null)
        {
            ShowCare(_playerCare.ChangeCaptain(player, _gameWorld.CurrentDate.Date), Tr.T("New captain"));
            return;
        }
        _gameWorld.TransferState.Roles.Set(role, player?.Id);
        UpdateRoles();
    }

    // --- Right click on an own player ---

    /// <summary>Shows the answer, then all values are up to date.</summary>
    private void ShowCare(CareResult? result, string title)
    {
        if (result == null) return;
        OpenOverlay(new HumorNewsViewModel([new HumorNews(_gameWorld.CurrentDate.Date, result.Text, result.Effect)]) { Title = title });
        _formationViewModel.OnActivated();
        UpdateTransferBadge();
    }

    private void ShowShirtNumbers(Player? player) => OpenOverlay(new ShirtNumbersViewModel(_team, player,
        () => _formationViewModel.PitchSlots.Where(s => s.Player != null).Select(s => (s.Player!, TacticalZoneMapper.ToPosition(s.Zone))),
        _squadViewModel.Refresh));

    private List<PlayerMenuEntry> GetVisitEntries(Player player) => PlayerMenuEntry.ForVisit(_humor, player, _gameWorld.CurrentDate.Date, result =>
    {
        ShowCare(result, Tr.F($"Visit to {player.ShortName}"));
        _squadViewModel.Refresh();
    });

    public void Receive(PlayerActionsRequest message)
    {
        if (message.HasReceivedResponse) return;
        var player = message.Player;
        // Before the kick-off too, but not during a match
        if (player.TeamId != _team.Id || !IsBottomMenuVisible && !IsFormationActive)
        {
            message.Reply([]);
            return;
        }

        var today = _gameWorld.CurrentDate.Date;
        var roles = _gameWorld.TransferState.Roles;
        bool canTalk = _playerCare.CanTalk(player, today), canFine = _playerCare.CanFine(player, today);
        PlayerMenuEntry Talk(string header, PlayerCareKind kind) =>
            new(header, () => ShowCare(_playerCare.Talk(player, kind, today), Tr.F($"Talk to {player.ShortName}")), IsEnabled: canTalk);
        string reason = PlayerCare.GetFineReason(player) is { } text ? Tr.F($"Fine ({text})") : Tr.T("Fine (no reason)");

        var staff = _stadiumManager.Staff;
        // Not in the menu of every young player
        List<PlayerMenuEntry> promise = player.GetAge(today) < staff.Rules.PromiseAge ? [] :
        [
            staff.GetPromiseProblem(player, today) is { Length: > 0 } problem
                ? new(Tr.F($"Promise a post after the career ({problem})"), IsEnabled: false)
                : new(Tr.T("Promise a post after the career"), () => ShowCare(staff.Promise(player, today), Tr.F($"Talk to {player.ShortName}")))
        ];
        int banned = _playerCare.GetLongestBan(player)?.Matches ?? 0;
        List<PlayerMenuEntry> appeal = banned == 0 ? [] :
            [new(!_playerCare.CanAppeal(player, today) ? Tr.T("Appeal against the ban (not possible)")
                    : Tr.F($"Appeal against the ban ({FinanceViewModel.FormatMoney(PlayerCare.GetAppealCost(player))})"),
                () => ShowCare(_playerCare.Appeal(player, today), Tr.F($"Appeal for {player.ShortName}")), IsEnabled: _playerCare.CanAppeal(player, today))];
        List<PlayerMenuEntry> visit = player.InjuryDaysRemaining > 0 ? [new(Tr.T("Visit in hospital"), Children: GetVisitEntries(player))] : [];
        message.Reply(
        [
            .. visit,
            .. appeal,
            new(Tr.F($"Shirt number ({player.ClubJerseyNumber})"), () => ShowShirtNumbers(player)),
            new(Tr.T("Make him captain"), () => ChooseRole(TeamRole.Captain, player), IsEnabled: roles.CaptainId != player.Id),
            new(Tr.T("Set pieces"), Children: AllRoles.Where(r => r != TeamRole.Captain).Select(r => new PlayerMenuEntry(
                (roles.Get(r) == player.Id ? "✓ " : "") + GetRoleName(r) + GetRoleHint(r, player),
                () => ChooseRole(r, roles.Get(r) == player.Id ? null : player))).ToList()),
            new(canTalk ? Tr.T("Talk to him") : Tr.F($"Talk to him (every {PlayerCare.DaysBetweenTalks} days)"), IsEnabled: canTalk, Children:
            [
                Talk(Tr.T("Praise"), PlayerCareKind.Praise), Talk(Tr.T("Encourage"), PlayerCareKind.Encourage),
                Talk(Tr.T("Listen to his worries"), PlayerCareKind.Listen), Talk(Tr.T("Criticise"), PlayerCareKind.Criticise)
            ]),
            new(Tr.T("Bonus"), Children: PlayerCare.GetBonuses(player).Select((amount, level) => new PlayerMenuEntry(FinanceViewModel.FormatMoney(amount),
                () => ShowCare(_playerCare.GiveBonus(player, level, today), Tr.F($"Bonus for {player.ShortName}")))).ToList()),
            new(canFine ? reason : Tr.F($"Fine (every {PlayerCare.DaysBetweenFines} days)"), IsEnabled: canFine, Children:
                PlayerCare.GetFines(player).Select((amount, level) => new PlayerMenuEntry(FinanceViewModel.FormatMoney(amount),
                    () => ShowCare(_playerCare.Fine(player, level, today), Tr.F($"Fine for {player.ShortName}")))).ToList()),
            .. promise
        ]);
    }

    // Choices for the match of today
    private MatchPlan? _matchPlan;
    private CupFixture? _todaysCupFixture;
    private MatchSquad? _opponentSquad;

    /// <summary>First step of the match day: who plays against whom. Then the lineup and the talk follow.</summary>
    private void PrepareMatch(Team home, Team away)
    {
        if (ShowNextDraw(() => PrepareMatch(home, away))) return;

        var today = _gameWorld.CurrentDate.Date;
        // All other leagues and cups first, so everybody has the freshness of this day
        _world.Advance(today.AddDays(-1), _team.League);
        var cupFixture = _todaysCupFixture = _world.GetCupFixtures(_team).FirstOrDefault(f => f.Date.Date == today);
        bool isHome = home.Id == _team.Id, isNeutral = cupFixture?.Round.IsNeutral == true;
        var opponent = isHome ? away : home;
        // All opponents of the matchday have recovered since their last match
        foreach (var other in cupFixture != null ? [opponent] : _team.League.Teams.Where(t => t.Id != _team.Id)) _world.Rest(other, today);

        if (cupFixture != null) _cupBonuses.Motivate(cupFixture.Cup, cupFixture.Round, today);

        var competition = Competition.For(cupFixture?.Cup);
        _formationViewModel.NextCompetition = competition;

        if (_matchPlan?.Date != today) _matchPlan = new MatchPlan { Date = today, Tactics = _tacticViewModel.GetCurrentTactics().Clone() };
        _opponentSquad = new MatchSquad
        {
            Team = opponent,
            Competition = competition,
            Tactics = ComputerTactics.Choose(opponent, _team, !isHome, isNeutral),
            Formation = ChooseFormation(opponent, today)
        };

        var simulation = CreateMatch(isHome);
        _preMatchViewModel = new PreMatchViewModel(_matchPlan)
        {
            MatchSimulation = simulation,
            Facts = GetMatchFacts(home, away, cupFixture),
            Rows = [.. TeamComparison.Build(home, away, _world, today), .. TeamComparison.BuildFitness(home, away, competition)],
            Opponent = new OpponentPreview(opponent, _team, isNeutral ? null : !isHome, competition, _world, _archive),
            HomeForm = TeamComparison.GetForm(home, _world),
            AwayForm = TeamComparison.GetForm(away, _world),
            ProbableLines = PreMatchViewModel.GuessLineup(_opponentSquad, today, _stadiumManager.Staff.GetQuality(StaffPost.Scout)),
            ProbableTitle = Tr.F($"Probable lineup of {opponent.Name}: {_opponentSquad.Formation.Name}"),
            Bonuses = [new WinBonusOption(null, Tr.T("None")), .. KickoffTalks.GetBonuses(_gameWorld.TransferState, _team, today)
                .Select(b => new WinBonusOption(b, FinanceViewModel.FormatMoney(b.Amount)))],
            OnChangeLineup = ShowMatchLineup,
            OnRejectReferee = () => RejectReferee(home, away),
            OnShowTactics = ShowTacticWindow,
            OnSimulateMatch = () =>
            {
                var match = _preMatchViewModel!.MatchSimulation!;
                StartMatch();
                match.SkipToEndCommand.Execute(null);
            },
            OnStartMatch = StartMatch
        };
        _preMatchViewModel.Referee = GetRefereeInfo(home, away);
        _preMatchViewModel.SetUnavailable(_formationViewModel.GetUnavailable());
        _preMatchViewModel.ShowBonus();
        ShowKickoffQuotes(_preMatchViewModel, opponent, isHome, today);
        OnPropertyChanged(nameof(PreMatch));
        CurrentView = _preMatchViewModel;
    }

    private RefereeInfo GetRefereeInfo(Team home, Team away)
    {
        var today = _gameWorld.CurrentDate.Date;
        var referee = _referees.GetReferee(home, away, _todaysCupFixture, today);
        bool isNeutral = _todaysCupFixture?.Round.IsNeutral == true;
        int left = _referees.GetRejectionsLeft();
        return new RefereeInfo(Tr.F($"{referee.Name}, {referee.GetAge(today)} years"), new string('★', referee.Quality) + new string('☆', 5 - referee.Quality),
        [
            new(Tr.T("Cards"), referee.Strictness switch
            {
                <= 1 => Tr.T("lets almost everything go"), 2 => Tr.T("lets the game run"), 3 => Tr.T("usual"), 4 => Tr.T("strict"),
                _    => Tr.T("very strict, the cards sit loose")
            }),
            new(Tr.T("Home team"), isNeutral ? Tr.T("nobody plays at home") : referee.HomeLean switch
            {
                < 3 => Tr.T("cannot be impressed"), < 8 => Tr.T("hears the home fans"), < 15 => Tr.T("likes the home team"),
                _   => Tr.T("whistles for the home team")
            }),
            new(Tr.T("Video referee"), _referees.HasVideo(home, _todaysCupFixture) ? Tr.T("yes") : Tr.T("no"))
        ],
        _referees.IsAngry(referee) ? Tr.T("You rejected this referee last season. That is not forgotten.") : "",
        left > 0, Tr.F($"Reject (still {left}x this season)"));
    }

    private void RejectReferee(Team home, Team away)
    {
        if (_preMatchViewModel == null || !_referees.Reject(_referees.GetReferee(home, away, _todaysCupFixture, _gameWorld.CurrentDate.Date))) return;
        _preMatchViewModel.Referee = GetRefereeInfo(home, away);
    }

    /// <summary>A coach mostly uses his favourite formation, but not always.</summary>
    private static Formation ChooseFormation(Team team, DateTime date)
    {
        var formations = FormationLibrary.GetDefaultFormations().Where(f => f.Slots.Count > 0).ToList();
        var random = new Random(date.DayOfYear * 131 + team.Id);
        // A good trainer only uses formations that suit his players
        if (Difficulty.GoodFormations > 0) formations = formations.OrderByDescending(f => GetLineupValue(team, f)).Take(Difficulty.GoodFormations).ToList();
        return formations[(random.NextDouble() < 0.75 ? new Random(team.Id * 17).Next(1000) : random.Next(1000)) % formations.Count];
    }

    private static double GetLineupValue(Team team, Formation formation)
    {
        TeamFormationService.AutoFillFormation(new MatchSquad { Team = team, Competition = Competition.League, Formation = formation });
        return formation.Slots.Sum(s => s.AssignedPlayer?.CalculateMatchRating(TacticalZoneMapper.ToPosition(s.Zone)) ?? 0);
    }

    /// <summary>On a match day only for this match, otherwise the usual tactics.</summary>
    private void ShowTacticWindow()
    {
        var tactics = _tacticViewModel;
        if (_simulateWeekViewModel.IsMatchReady && _matchPlan?.Date == _gameWorld.CurrentDate.Date)
        {
            var settings = _matchPlan.Tactics;
            tactics = new TacticViewModel(_team, _saveFolderService, settings)
            {
                GetLineup = () => new MatchSquad { Team = _team, Tactics = settings, Formation = _formationViewModel.GetCurrentFormationWithPlayers(), Drill = _gameWorld.TransferState.Training.Drill }
            };
        }
        tactics.ShowStrengths();
        OpenOverlay(new TacticWindowViewModel(tactics, () => _preMatchViewModel?.ShowTactics()));
    }

    /// <summary>Second step, the lineup without the menu.</summary>
    private void ShowMatchLineup()
    {
        CurrentView = _formationViewModel;
        _formationViewModel.OnActivated();
    }

    /// <summary>Third step with the lineup that was chosen. With an empty place the manager is asked first.</summary>
    private void ShowTalk()
    {
        if (_formationViewModel.GetGaps() is { Count: > 0 } gaps)
        {
            OpenOverlay(new LineupGapViewModel(gaps, () =>
            {
                _formationViewModel.AutoFillCommand.Execute(null);
                ShowTalkNow();
            }));
            return;
        }
        ShowTalkNow();
    }

    private void ShowTalkNow()
    {
        _preMatchViewModel!.MatchSimulation = CreateMatch(_opponentSquad!.Team.Id != _preMatchViewModel.HomeTeam!.Id);
        _preMatchViewModel.IsTalk = true;
        CurrentView = _preMatchViewModel;
    }

    private MatchSimulationViewModel CreateMatch(bool isHome)
    {
        // The other teams may have played while the own one had no match
        _world.PlayFreeMatchdays(_team, _gameWorld.CurrentDate.Date.AddDays(-1));
        var mySquad = new MatchSquad
        {
            Team = _team,
            Competition = _opponentSquad!.Competition,
            Tactics = _matchPlan!.Tactics,
            Formation = _formationViewModel.GetCurrentFormationWithPlayers(),
            PitchPlayers = _formationViewModel.GetPitchPlayers(),
            BenchPlayers = _formationViewModel.GetBenchPlayers(),
            Roles = _gameWorld.TransferState.Roles,
            Drill = _gameWorld.TransferState.Training.Drill
        };
        var cupFixture = _todaysCupFixture;
        var home = isHome ? mySquad : _opponentSquad;
        if (isHome && cupFixture?.Round.IsNeutral != true) home.InjuryFactor = _stadiumManager.GetInjuryFactor();
        var homeTeam = home.Team;
        var awayTeam = isHome ? _opponentSquad.Team : _team;
        var referee = _referees.Create(_referees.GetReferee(homeTeam, awayTeam, cupFixture, _gameWorld.CurrentDate.Date), homeTeam, cupFixture, isHome);
        referee.IsNeutral = cupFixture?.Round.IsNeutral == true;
        home.Referee = referee;
        // The lineup of the opponent is filled automatically
        var simulation = new MatchSimulationViewModel(home, isHome ? _opponentSquad : mySquad,
            _gameWorld, _calendarViewModel, _fixtureService, isHome, _seasonResults, cupFixture, _world)
        {
            Assistant = _stadiumManager.Stadium.Staff.Get(StaffPost.Assistant) is { } assistant
                ? new AssistantCoach(assistant.Name, _stadiumManager.Staff.GetQuality(StaffPost.Assistant), Random.Shared) : null
        };
        simulation.OnMatchFinished = () =>
        {
            OnMatchFinished(simulation, cupFixture);
            return Task.CompletedTask;
        };
        return simulation;
    }

    private KickoffSituation GetKickoffSituation(Team opponent, bool isHome)
    {
        bool isNeutral = _todaysCupFixture?.Round.IsNeutral == true;
        double difference = PlayerMarket.GetStrength(_team) - PlayerMarket.GetStrength(opponent) + (isNeutral ? 0 : isHome ? 0.4 : -0.4);
        var form = TeamComparison.GetForm(_team, _world).TakeLast(3).ToList();
        bool isDecisive = _todaysCupFixture is { } cup && !cup.Round.IsLeaguePhase && cup.Leg == cup.Round.Dates.Count - 1;
        return new KickoffSituation(difference, form.Count(f => f.IsWon) - form.Count(f => f.IsLost), isDecisive,
            _gameWorld.Ties.Get(_team, opponent)?.Kind is TieKind.Derby or TieKind.Rival, isHome && !isNeutral,
            GetCaptain() is { } captain ? RolePicker.GetLeadership(captain, _gameWorld.CurrentDate.Date) / RolePicker.MaxLeadership : 0,
            TeamComparison.HasLostLast(_team, opponent, _world));
    }

    private Player? GetCaptain() =>
        RolePicker.Pick(TeamRole.Captain, _gameWorld.TransferState.Roles.CaptainId, _formationViewModel.GetPitchPlayers().OfType<Player>(), _gameWorld.CurrentDate.Date);

    /// <summary>The sentences for the talk before this match.</summary>
    private void ShowKickoffQuotes(PreMatchViewModel preMatch, Team opponent, bool isHome, DateTime today)
    {
        _kickoffQuotes ??= KickoffQuotes.Load(PathService.KickoffTalksPath);
        var situation = GetKickoffSituation(opponent, isHome);
        var tags = KickoffQuotes.GetTags(situation, situation.IsDerby, _todaysCupFixture?.Round.IsNeutral == true ? null : isHome);
        string captain = GetCaptain()?.ShortName ?? Tr.T("captain");
        preMatch.SetQuotes(type => KickoffQuotes.Pick(_kickoffQuotes, type, tags, _todaysCupFixture == null, today, _gameWorld.TransferState.ShownQuotes, Random.Shared, QuotesPerTalk)
            .Select(q => q.Replace("{opponent}", opponent.Name).Replace("{club}", _team.Name).Replace("{captain}", captain)).ToList(), situation.LostLast);
    }

    private const int QuotesPerTalk = 6;
    private List<KickoffQuote>? _kickoffQuotes;

    /// <summary>Talk and bonus take effect, then the match starts at once.</summary>
    private void StartMatch()
    {
        var match = _preMatchViewModel!.MatchSimulation!;
        var state = _gameWorld.TransferState;
        var today = _gameWorld.CurrentDate.Date;
        bool isHome = match.HomeSquad.Team.Id == _team.Id;
        var squad = isHome ? match.HomeSquad : match.AwaySquad;
        squad.Morale = 1.0;
        if (_matchPlan!.Talk is { } talk)
        {
            var situation = GetKickoffSituation(isHome ? match.AwaySquad.Team : match.HomeSquad.Team, isHome);
            (squad.Morale, match.KickoffText) = KickoffTalks.Give(state, talk, situation, today, Random.Shared);
            match.KickoffQuote = _matchPlan.Quote;
        }
        if (_preMatchViewModel.SelectedBonus is { } bonus)
        {
            squad.Morale += bonus.Morale;
            KickoffTalks.Promise(state, today);
        }

        // A substitute with the armband does not have the same authority
        var pitch = squad.PitchPlayers.OfType<Player>().ToList();
        if (RolePicker.Pick(TeamRole.Captain, state.Roles.CaptainId, pitch, today) is { } captain)
            squad.Morale *= 1 + RolePicker.GetLeadership(captain, today) * (captain.Id == state.Roles.CaptainId ? 1 : 0.5);

        // From now on the week does not come back to this match
        _simulateWeekViewModel.ClearPendingMatch();
        CurrentView = match;
        match.StartSimulationCommand.Execute(null);
    }

    private void OnMatchFinished(MatchSimulationViewModel match, CupFixture? cupFixture)
    {
        try
        {
            var state = match.GetFinalState();
            long bonus = PayWinBonus(state);
            bool isHome = state.Home.Team.Id == _team.Id;
            _career.AddMatch(isHome ? state.HomeGoals : state.AwayGoals, isHome ? state.AwayGoals : state.HomeGoals);
            _stadiumManager.JudgeMatch(isHome ? state.Away.Team : state.Home.Team, isHome ? state.HomeGoals : state.AwayGoals, isHome ? state.AwayGoals : state.HomeGoals);
            foreach (var (player, position) in IndividualTraining.RememberMinutes(_gameWorld.TransferState.Training, isHome ? state.Home : state.Away, _gameWorld.CurrentDate))
                _gameWorld.TransferState.TeamNews.Insert(0, new PlayerNews(_gameWorld.CurrentDate.Date, player.Id,
                    Tr.F($"{player.ShortName} has learned a new position: {Tr.Short(position)}."), true));
            _postMatchViewModel = cupFixture != null
                ? new PostMatchViewModel(state, cupFixture, _world, _team.Id)
                : new PostMatchViewModel(state, _team.League, _team.Id);
            _postMatchViewModel.ShowManager(_career.Career.Picture);
            _postMatchViewModel.SetMoney(GetMatchMoney(state, cupFixture, bonus));
            // The next round may have been drawn
            _calendarViewModel.ShowCupMatches();
            _world.Get(_team.League).DrawSplit(Random.Shared);
            ShowSplit();
            _postMatchViewModel.SetNextMatchday(_world.Get(_team.League), _team.Id);
            _postMatchViewModel.OnContinue = async () =>
            {
                // The week goes on at once, otherwise the menu would appear for a moment
                _simulateWeekViewModel.IsSimulationVisible = true;
                CurrentView = _simulateWeekViewModel;
                await _simulateWeekViewModel.ResumeAfterMatch();
                _isPostMatchPending = false;
                UpdateOverview();
            };
            _isPostMatchPending = true;
            CurrentView = _postMatchViewModel;
            OnPropertyChanged(nameof(PostMatch));
            if (!match.IsAssistantInCharge && Core.Services.World.SubstitutionTalk.Find(state, _team.Id, _gameWorld.TransferState, _gameWorld.CurrentDate, Random.Shared) is { } talk)
                OpenOverlay(new SubstitutionTalkViewModel(talk));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"PostMatch error: {ex.Message}");
        }
    }

    /// <summary>Calendar and message as soon as the league has been divided.</summary>
    private void ShowSplit()
    {
        var season = _world.Get(_team.League);
        if (!_team.League.Table.IsSplit || season.Fixtures.Count == _shownMatchdays) return;
        _shownMatchdays = season.Fixtures.Count;
        _calendarViewModel.ShowNewLeagueMatches();
        bool isLower = _team.League.Table.Entries.First(e => e.Team.Id == _team.Id).IsInLowerGroup;
        string text = isLower ? Tr.F($"The league has been divided. {_team.Name} plays in the relegation round.")
            : Tr.F($"The league has been divided. {_team.Name} plays in the championship round.");
        _humorNews.Add(new HumorNews(_gameWorld.CurrentDate, text, _team.League.Split!.HalvePoints ? Tr.T("All points have been halved.") : ""));
    }

    /// <summary>The bonus is only paid for a win, after penalties too.</summary>
    private long PayWinBonus(LiveMatchState state)
    {
        if (_preMatchViewModel?.SelectedBonus is not { } bonus) return 0;
        int difference = state.HomeGoals - state.AwayGoals;
        if (difference == 0) difference = (state.HomePenalties ?? 0) - (state.AwayPenalties ?? 0);
        if (state.Home.Team.Id != _team.Id) difference = -difference;
        if (difference <= 0) return 0;
        _world.Finances.Book(_team, FinanceCategory.Bonuses, -bonus.Amount);
        _gameWorld.TransferState.AddNews(_gameWorld.CurrentDate.Date, Tr.F($"The team gets the bonus of {bonus.Amount:N0} euros for the win."));
        return bonus.Amount;
    }

    /// <summary>Visitors and money of the match that has just ended. The rest of the income comes with the day.</summary>
    private MatchMoneyReport GetMatchMoney(LiveMatchState state, CupFixture? cupFixture, long bonus)
    {
        var date = _gameWorld.CurrentDate.Date;
        bool isHome = state.Home.Team.Id == _team.Id, isNeutral = cupFixture?.Round.IsNeutral == true;
        var facts = new List<DetailRow>();
        var items = new List<(string Name, double Amount)>();
        MatchVisitors? crowd = null;
        if (isHome)
        {
            var money = _stadiumManager.CloseMatch(date, state.Away.Team, cupFixture == null, isNeutral);
            if (money.Visitors is { } visitors)
            {
                crowd = visitors;
                StoreVisitors(state, cupFixture, visitors.Visitors, visitors.Capacity, false);
                facts.Add(new DetailRow(Tr.T("Visitors"), Tr.F($"{visitors.Visitors:N0} of {visitors.Capacity:N0}")));
                facts.Add(new DetailRow(Tr.T("Weather"), visitors.Weather));
                if (visitors.Spaces > 0) facts.Add(new DetailRow(Tr.T("Cars"), Tr.F($"{visitors.Cars:N0} on {visitors.Spaces:N0} spaces")));
            }
            items.Add((Tr.T("Tickets"), money.Tickets));
            items.Add((Tr.T("Shop and catering"), money.Sales));
            items.Add((Tr.T("Stands and parking"), money.Around));
        }
        else if (!isNeutral)
        {
            var (guess, places) = StadiumManager.Guess(state.Home.Team, date);
            StoreVisitors(state, cupFixture, guess, places, true);
            facts.Add(new DetailRow(Tr.T("Visitors"), Tr.F($"about {guess:N0} of {places:N0}")));
        }
        if (isNeutral) facts.Add(new DetailRow(Tr.T("Visitors"), Tr.T("sold out")));

        bool isWon = isHome ? state.HomeGoals > state.AwayGoals : state.AwayGoals > state.HomeGoals;
        items.Add((Tr.T("Bonuses of the sponsors"), _stadiumManager.GetSponsorBonus(isWon, cupFixture, crowd)));
        if (cupFixture != null) items.Add((Tr.T("Prize money"), ClubFinances.GetPrize(cupFixture.Cup, cupFixture.Round, _world)));
        items.Add((Tr.T("Bonus for the team"), -bonus));
        return new MatchMoneyReport(facts, items.Where(i => Math.Abs(i.Amount) >= 1).ToList());
    }

    /// <summary>For the match report in the statistics, also in later seasons.</summary>
    private void StoreVisitors(LiveMatchState state, CupFixture? cupFixture, int visitors, int capacity, bool isGuess)
    {
        int matchday = _world.Get(_team.League).Dates.FindIndex(d => d.Date == _gameWorld.CurrentDate.Date) + 1;
        var result = cupFixture == null ? _seasonResults.GetResult(state.Home.Team, state.Away.Team, matchday) : null;
        if (MatchReport.Read(cupFixture?.Match.Report ?? result?.Report) is not { } report) return;
        (report.Visitors, report.Capacity, report.IsGuess) = (visitors, capacity, isGuess);
        if (cupFixture != null) cupFixture.Match.Report = report.Write();
        else result!.Report = report.Write();
    }

    /// <summary>Matches that did not store it: the own stadium remembers the last ones, the others are guessed like after the match.</summary>
    private (int Visitors, int Capacity, bool IsGuess) GetVisitors(Team home, DateTime date)
    {
        if (home.Id == _team.Id) return _stadiumManager.Stadium.History.FirstOrDefault(m => m.Date.Date == date.Date) is { } match ? (match.Visitors, match.Capacity, false) : default;
        var (visitors, capacity) = StadiumManager.Guess(home, date);
        return (visitors, capacity, true);
    }

    // What the manager knew at the beginning of the day
    private HashSet<int> _knownInjured = new();
    private HashSet<TransferOffer> _knownOffers = new();
    private HashSet<StadiumEvent> _knownRequests = new();

    private void RememberDay()
    {
        _knownInjured = _team.Players.Where(p => p.InjuryDaysRemaining > 0).Select(p => p.Id).ToHashSet();
        _knownOffers = _gameWorld.TransferState.Offers.ToHashSet();
        _knownRequests = _stadiumManager.Stadium.EventRequests.ToHashSet();
    }

    /// <summary>Other leagues, stadium and transfer market of this day. The answer says why the week has to stop, empty text = it goes on.</summary>
    private string OnDayFinished(DateTime date)
    {
        _world.Advance(date, _team.League);
        // In the middle of the week, so there is time to answer
        if (date.DayOfWeek == DayOfWeek.Wednesday) _market.RunWeek(_team, date);
        OnTransfersChanged();

        var settings = new SettingsService().Settings;
        var reasons = new List<string>();
        var targets = new List<PauseTarget>();
        // Only once, also if there are several reasons of the same kind
        void AddReasons(IEnumerable<string> texts, string target, Action open)
        {
            int before = reasons.Count;
            reasons.AddRange(texts);
            if (reasons.Count > before) targets.Add(new PauseTarget(target, new RelayCommand(open)));
        }
        // Injuries of a match are already known from the pitch
        if (settings.StopOnInjury && _calendarViewModel.GetMatchDay(date) == null)
            AddReasons(_team.Players.Where(p => p.InjuryDaysRemaining > 0 && !_knownInjured.Contains(p.Id))
                .Select(p => Tr.F($"{p.ShortName} injured, {p.InjuryDaysRemaining} days")), Tr.T("To the lineup"), () => Navigate("LINEUP"));
        if (settings.StopOnOffer)
            AddReasons(_gameWorld.TransferState.Offers.Where(o => !_knownOffers.Contains(o))
                .Select(o => Tr.F($"{_gameWorld.Teams[o.TeamId].Name} makes an offer for {_gameWorld.Players[o.PlayerId].ShortName}: {FinanceViewModel.FormatMoney(o.Fee)}")
                    + $" {OfferRow.GetListedText(o, _gameWorld.Players[o.PlayerId])}".TrimEnd()), Tr.T("To the offer"), () =>
                {
                    Navigate("TRANSFERS");
                    _transferViewModel.Tab = TransferViewModel.OffersTab;
                });
        if (settings.StopOnStadiumRequest)
            AddReasons(_stadiumManager.Stadium.EventRequests.Where(r => !_knownRequests.Contains(r))
                .Select(r => Tr.F($"{r.Name} would like to rent the stadium on {r.Date:dd.MM.yyyy}.")), Tr.T("To the request"), () =>
                {
                    Navigate("STADIUM");
                    _stadiumViewModel.ShowTabCommand.Execute("Events");
                });
        _simulateWeekViewModel.PauseTargets = targets;
        if (reasons.Count == 0 && settings.StopEveryDay) reasons.Add(Tr.T("The day is over."));
        return string.Join("\n", reasons);
    }

    /// <summary>Visitors, weather, pitch and tickets for the match preview.</summary>
    private List<DetailRow> GetMatchFacts(Team home, Team away, CupFixture? cupFixture)
    {
        var date = _gameWorld.CurrentDate.Date;
        bool isLeague = cupFixture == null;
        if (cupFixture?.Round.IsNeutral == true) return [new(Tr.T("Ground"), Tr.T("Neutral ground")), new(Tr.T("Visitors"), Tr.T("sold out"))];
        if (home.Id != _team.Id)
        {
            var (guess, places) = StadiumManager.Guess(home, date);
            return [new(Tr.T("Ground"), Tr.F($"Stadium of {home.Name}")), new(Tr.T("Expected visitors"), Tr.F($"about {guess:N0} of {places:N0}"))];
        }

        var visitors = _stadiumManager.GetVisitors(date, away, isLeague);
        var prices = _stadiumManager.GetPrices(date, away, isLeague);
        var facts = new List<DetailRow>
        {
            new(Tr.T("Ground"), _stadiumManager.Stadium.Name),
            new(Tr.T("Expected visitors"), Tr.F($"about {visitors.Visitors:N0} of {visitors.Capacity:N0}")),
            new(Tr.T("Income"), FinanceViewModel.FormatMoney(visitors.Income)),
            new(Tr.T("Weather"), visitors.Weather),
            new(Tr.T("Pitch"), $"{_stadiumManager.Stadium.Pitch:0} %"),
            new(Tr.T("Tickets"), Tr.F($"standing {prices.Standing}, seat {prices.Seat}, VIP {prices.Vip} euros"))
        };
        if (visitors.IsTopMatch && _stadiumManager.GetTie(away) == null) facts.Insert(0, new DetailRow(Tr.T("Top match"), Tr.T("yes")));
        return facts;
    }

    private void SetPreSeasonValues()
    {
        var rng = new Random();

        foreach (var player in _team.Players)
        {
            bool isLazy    = player.Property1 == PlayerProperty.Lazy    || player.Property2 == PlayerProperty.Lazy;
            bool isFighter = player.Property1 == PlayerProperty.Fighter || player.Property2 == PlayerProperty.Fighter;

            // Condition: lazy players slacked over summer, fighters kept training
            player.Condition = isLazy    ? rng.Next(15, 25)
                : isFighter ? rng.Next(30, 45)
                : rng.Next(20, 35);

            // Form: nobody has been playing competitive football
            player.Form = rng.Next(5, 15);

            // Freshness: fully rested after summer
            player.Freshness = rng.Next(90, 101);

            // Motivation: new season excitement, slight variation
            player.Motivation = rng.Next(60, 80);
        }
    }

    /// <summary>
    /// Saves the running game. targetFolderId = null creates a new save.
    /// Returns the folder id of the save, or null on failure.
    /// </summary>
    public Task<string?> SaveGame(string saveName, string? targetFolderId = null) => SaveGame(saveName, targetFolderId, isAutosave: false);

    private Task<string?> SaveGame(string saveName, string? targetFolderId, bool isAutosave) =>
        SaveGameService.RunAlone(() => WriteSave(saveName, targetFolderId, isAutosave));

    private async Task<string?> WriteSave(string saveName, string? targetFolderId, bool isAutosave)
    {
        string folderId = isAutosave ? _saveFolderService.GetAutosaveFolder() : targetFolderId ?? Guid.NewGuid().ToString();
        try
        {
            string? currentFolder = _saveFolderService.GetCurrentSaveFolder();
            string sourceDb = currentFolder != null
                ? Path.Combine(currentFolder, "floodlight.db")
                : PathService.DataBasePath;

            var progress = new GameProgress
            {
                League = _team.League,
                TeamId = _team.Id,
                World = _world,
                TrainingPlan = _trainingDetailViewModel.GetPlan()
            };
            // The next week can already be running when the save is written
            var gameDate = _gameWorld.CurrentDate;
            void WriteFiles()
            {
                _saveFolderService.CopyGameFilesTo(folderId);
                _saveFolderService.WriteSaveConfig(folderId, saveName, _team.Id, _team.Name, gameDate, isAutosave);
            }
            if (await _saveService.SaveGameAsync(folderId, _gameWorld, sourceDb, progress, WriteFiles))
            {
                // The player has loaded another save in the meantime, its files must not get mixed with these
                if (_saveFolderService.GetCurrentSaveFolder() != currentFolder) return folderId;
                // The lineup can have changed while the database was written
                _saveFolderService.CopyGameFilesTo(folderId);
                // From now on this is the running save: the next one is copied from it, the lineup is written to it
                _saveFolderService.LoadSave(folderId);
                _lastSaveDate = gameDate;
                StatusMessage = Tr.F($"Game saved as '{saveName}'");
                return folderId;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving game: {ex.Message}");
        }

        StatusMessage = Tr.T("Save failed!");
        return null;
    }

    /// <summary>Other leagues, winter break and end of the season. Called on Sunday.</summary>
    private async Task OnWeekFinished()
    {
        var today = _gameWorld.CurrentDate.Date;
        _world.Advance(today, _team.League);
        _world.PlayFreeMatchdays(_team, today);
        ShowSplit();
        _cupBonuses.Settle(today);
        _youth.RunUntil(today);
        if (IndividualTraining.FinishWeek(_gameWorld.TransferState.Training, _team, today) is { Count: > 0 } played)
            _humorNews.Add(new HumorNews(today, Tr.F($"In the match of the youth: {string.Join(", ", played.Select(p => p.ShortName))}."), ""));
        _calendarViewModel.ShowCupMatches();
        // The end of the season is judged separately
        if (!_world.IsFinishedFor(_team) && JudgeManagers(today))
        {
            LeaveClub(DepartureReason.Dismissed);
            return;
        }
        if (_licence.RunWeek(_team, _world.Year, today, _financeViewModel.GetExpectedBalance()) is { Length: > 0 } visit)
            _humorNews.Add(new HumorNews(today, visit, ""));
        _humorNews.AddRange(_stadiumManager.Company.RunWeek(_boards.Get(_team), today, Random.Shared).Select(text => new HumorNews(today, text, "")));
        _humorNews.AddRange(_stadiumManager.Staff.RunWeek(today, Random.Shared).Select(text => new HumorNews(today, text, "")));
        // The training screen goes on with the next week
        _trainingDetailViewModel.SelectWeek(today.DayOfWeek == DayOfWeek.Sunday ? today.AddDays(1) : today);

        // A cup final can be after the last matchday
        UpdateAchievements();
        if (_world.IsFinishedFor(_team))
        {
            if ((today - GetLastMatchDate()).TotalDays >= 7)
            {
                FinishSeason();
                return;
            }
            // One more week, otherwise there would be no time to celebrate
            var won = _gameWorld.CurrentSeasonAchievements;
            string title = won.WonLeague || won.WonCup ? Tr.T("We have won a title! The celebration is waiting in the calendar.")
                : won.WonPromotion ? Tr.T("We are promoted! The celebration is waiting in the calendar.")
                : Tr.T("The last match is played. There is one week left for a party, you find it in the calendar.");
            _humorNews.Add(new HumorNews(today, title, Tr.T("A good party is still remembered in the next season.")));
        }

        var newYear = new DateTime(_world.Year + 1, 1, 1);
        if (today >= newYear && today.AddDays(-7) < newYear)
        {
            var changes = ReviewPlayersInWinter(newYear);
            _seasonReviewViewModel = SeasonReviewViewModel.ForWinter(_team, changes, () =>
            {
                _seasonReviewViewModel = null;
                Navigate("LINEUP");
            });
        }
        OnTransfersChanged();
        // Not two at once. The new one is written while the player already looks at the lineup
        await SaveGameService.Running;
        _ = AutosaveIfDue();
    }

    private DateTime GetLastMatchDate() => _world.Get(_team.League).Dates.Concat(_world.GetCupFixtures(_team).Select(f => f.Date)).Max().Date;

    /// <summary>What can be celebrated by now. It follows from the results, so it is not saved.</summary>
    private void UpdateAchievements()
    {
        var season = _world.Get(_team.League);
        bool isOver = season.IsFinished;
        // A playoff for the promotion is played later, this is only for those who are through directly
        var promotion = new PromotionService(_gameWorld, new Random(0));
        var move = isOver ? promotion.GetMoves().Find(m => m.Team.Id == _team.Id) : null;
        bool isPlayoff = promotion.Playoffs.Any(p => p.Winner.Id == _team.Id || p.Loser.Id == _team.Id);
        _gameWorld.CurrentSeasonAchievements = new SeasonAchievements
        {
            WonLeague = isOver && _team.League.Table.GetSortedEntries().FirstOrDefault()?.Team.Id == _team.Id,
            WonCup = _world.Cups.Any(c => c.WinnerId == _team.Id && !c.IsSupercup),
            WonPromotion = move is { IsPromotion: true } && !isPlayoff,
            IsRelegated = move is { IsPromotion: false } && !isPlayoff,
            IsSeasonOver = _world.IsFinishedFor(_team)
        };
    }

    /// <summary>Lineup, calendar and menu after a transfer or an appointment.</summary>
    private void OnTransfersChanged()
    {
        _formationViewModel.OnSquadChanged();
        _calendarViewModel.ShowAppointments();
        UpdateTransferBadge();
        UpdateStadiumBadge();
        UpdateNews();
    }

    /// <summary>First what needs an answer, then the last events of the club.</summary>
    private void UpdateNews()
    {
        const string open = "#B45309", good = "#1E8449", bad = "#C0392B", plain = "#6B7280";
        var today = _gameWorld.CurrentDate.Date;
        _fitnessNews.Update(today);
        _market.RemoveOldOffers(_team, today);
        var state = _gameWorld.TransferState;
        var rows = new List<NewsRow>();

        // On a match day the lineup has no menu, then a click does nothing
        RelayCommand Page(string page) => new(() => { if (IsBottomMenuVisible) Navigate(page); });
        void Add(string text, string color, ICommand command, DateTime? date = null) =>
            rows.Add(new NewsRow(text, color, command, date?.ToString("dd.MM.") ?? "",
                date is { } day ? new RelayCommand(() => HideNews([new TransferNews(day.Date, text)])) : null));

        foreach (var offer in state.Offers)
            if (_gameWorld.Teams.TryGetValue(offer.TeamId, out var club) && _gameWorld.Players.TryGetValue(offer.PlayerId, out var player))
                Add(Tr.F($"{club.Name} makes an offer for {player.ShortName}: {FinanceViewModel.FormatMoney(offer.Fee)}")
                    + $" {OfferRow.GetListedText(offer, player)}".TrimEnd(), open, Page("TRANSFERS"));
        foreach (var request in _stadiumManager.Stadium.EventRequests)
            Add(Tr.F($"{request.Name} would like to rent the stadium on {request.Date:dd.MM.yyyy}."), open, Page("STADIUM"));
        if (_stadiumManager.House.Data.Reports.Count(r => r.Reaction == null) is > 0 and var reports)
            Add(Tr.F($"House rules: {reports} reports without an answer"), open, Page("TRAINING"));
        if (_career.Career.Offers.Count is > 0 and var jobs) Add(Tr.F($"{jobs} offers from other clubs for you"), open, Page("CAREER"));

        // From January on, before that there is time
        var ending = today.Month > 6 ? [] : _team.Players.Where(p => p.ContractValidUntil <= today.Year && !p.Terms.IsOnLoan).ToList();
        if (ending.Count == 1) Add(Tr.F($"The contract of {ending[0].ShortName} ends in summer"), bad, Page("SQUAD"));
        else if (ending.Count > 1) Add(Tr.F($"{ending.Count} contracts end in summer"), bad, Page("SQUAD"));

        // Open: always, near its end in red. Closed: only when it opens soon
        const int windowDays = 14;
        var change = TransferMarket.GetNextChange(today);
        int daysLeft = (change - today).Days;
        if (TransferMarket.IsOpen(today))
            Add(Tr.F($"The transfer window is open until {change:dd.MM.}"), daysLeft < windowDays ? bad : plain, Page("TRANSFERS"));
        else if (daysLeft <= windowDays)
            Add(Tr.F($"The transfer window opens on {change:dd.MM.}"), plain, Page("TRANSFERS"));

        const int maxDays = 21, maxRows = 15;
        var events = state.TeamNews.Select(n => (n.Date, n.Text, Color: n.IsGood ? good : bad,
                Command: (ICommand)new RelayCommand(() => { if (_gameWorld.Players.TryGetValue(n.PlayerId, out var player)) ShowPlayerDetails(player); })))
            .Concat(state.News.Select(n => (n.Date, n.Text, Color: plain, Command: (ICommand)Page("TRANSFERS"))))
            .Concat(_youth.State.News.Select(n => (n.Date, n.Text, Color: plain, Command: (ICommand)Page("YOUTH"))))
            .Concat(_stadiumManager.Stadium.News.Select(n => (n.Date, n.Text, Color: plain, Command: (ICommand)Page("STADIUM"))));
        // An open request is already above
        var shown = rows.Select(r => r.Text).ToHashSet();
        state.HiddenNews.RemoveWhere(n => n.Date <= today.AddDays(-maxDays));
        var recent = events.Where(n => n.Date.Date > today.AddDays(-maxDays) && !shown.Contains(n.Text)
            && !state.HiddenNews.Contains(new TransferNews(n.Date.Date, n.Text))).OrderByDescending(n => n.Date.Date).ToList();
        // Also the older ones that have no room, otherwise they would move up
        _formationViewModel.OnClearNews = () => HideNews(recent.Select(n => new TransferNews(n.Date.Date, n.Text)));
        foreach (var item in recent.Take(maxRows))
            Add(item.Text, item.Color, item.Command, item.Date);
        _formationViewModel.News = rows;
    }

    private void HideNews(IEnumerable<TransferNews> news)
    {
        _gameWorld.TransferState.HiddenNews.UnionWith(news);
        UpdateNews();
    }

    /// <summary>Calendar and menu after a request for the stadium was answered.</summary>
    private void OnStadiumEventsChanged()
    {
        _calendarViewModel.ShowAppointments();
        UpdateStadiumBadge();
        UpdateNews();
    }

    private void UpdateStadiumBadge()
    {
        int count = _stadiumManager.Stadium.EventRequests.Count;
        BottomMenu.StadiumBadge = count > 0 ? count.ToString() : "";
    }

    /// <summary>Reports about the house rules without an answer.</summary>
    private void UpdateTrainingBadge()
    {
        int count = _stadiumManager.House.Data.Reports.Count(r => r.Reaction == null);
        BottomMenu.TrainingBadge = count > 0 ? count.ToString() : "";
    }

    private void UpdateTransferBadge()
    {
        _market.RemoveOldOffers(_team, _gameWorld.CurrentDate.Date);
        var state = _gameWorld.TransferState;
        int count = state.Offers.Count + state.News.Count(n => n.Date > _lastTransferVisit);
        BottomMenu.TransferBadge = count > 0 ? count.ToString() : "";
    }

    private void ShowHumorNews()
    {
        if (_humorNews.Count == 0) return;
        OverlayContent = new HumorNewsViewModel(_humorNews.ToList());
        _humorNews.Clear();
    }

    /// <summary>Result of an event the manager has planned. The week waits until the window is closed.</summary>
    private async Task ShowEventResult(HumorNews news, string title)
    {
        var closed = new TaskCompletionSource();
        OverlayContent = new HumorNewsViewModel([news]) { Title = title, Closed = () => closed.TrySetResult() };
        await closed.Task;
    }

    /// <summary>The week waits until the manager has answered and closed the window.</summary>
    private async Task AskManager(DateTime date, string title, string text, List<DecisionOption> options)
    {
        var closed = new TaskCompletionSource();
        OverlayContent = new DecisionViewModel(date, title, text, options, () => closed.TrySetResult());
        await closed.Task;
    }

    /// <summary>Fast food or a long night. Without an answer the report stays under Training, House rules.</summary>
    private Task AskAboutBreach(HouseManager house, BreachReport report)
    {
        if (house.Find(report) is not { } player) return Task.CompletedTask;
        DecisionOption Option(string text, BreachReaction reaction) => new(text, () =>
        {
            house.React(report, reaction);
            return (report.Result, "");
        });
        return AskManager(report.Date, report.IsFromPress ? Tr.T("From the newspaper") : Tr.T("The detective reports"), house.GetText(report),
        [
            Option(Tr.T("Talk to him"), BreachReaction.Talk), Option(Tr.T("Extra laps"), BreachReaction.ExtraLaps),
            Option(Tr.F($"Fine of {house.GetFine(player):N0} euros"), BreachReaction.Fine), Option(Tr.T("Let it pass"), BreachReaction.Ignore),
            new(Tr.T("Decide later (Training, House rules)"), null)
        ]);
    }

    /// <summary>A player who has played on another position for a long time.</summary>
    private async Task AskAboutPositions(DateTime date)
    {
        foreach (var player in _team.Players.ToList())
        {
            if (PositionChange.GetReady(player, date) is not { } position) continue;
            string name = player.ShortName, before = Tr.Name(player.Position, "_Long"), after = Tr.Name(position, "_Long");
            await AskManager(date, Tr.T("New main position"),
                Tr.F($"{name} has played in a new role for a long time and feels at home there. Main position so far: {before}. New: {after}. Shall he change? He can still play his old position."),
            [
                new(Tr.T("Yes, that is his position now"), () =>
                {
                    PositionChange.Change(player, position);
                    _formationViewModel.OnActivated();
                    string text = Tr.F($"{name} has a new main position: {after}.");
                    _gameWorld.TransferState.TeamNews.Insert(0, new PlayerNews(date, player.Id, text, true));
                    return (text, Tr.F($"Full strength as {Tr.Short(position)}, his old position is now one of his other positions."));
                }),
                new(Tr.T("No, not yet"), () =>
                {
                    PositionChange.Refuse(player, position, date);
                    return (Tr.F($"{name} keeps his main position."), Tr.T("If he goes on playing in the new role, he will ask again after some matches."));
                })
            ]);
        }
    }

    /// <summary>Farewells, anniversaries and gossip. The week only waits for a whole page.</summary>
    private async Task ReadNewspaper(DateTime date, bool isMatchDay)
    {
        string result = _calendarViewModel.GetMatchDay(date.AddDays(-1)) == null || TeamComparison.GetForm(_team, _world).LastOrDefault() is not { } last ? ""
            : last.IsWon ? "won" : last.IsLost ? "lost" : "draw";
        var stories = _press.RunDay(date, result, isMatchDay);
        foreach (var story in stories.Where(s => !s.IsBig)) AddStory(story);
        if (stories.Where(s => s.IsBig).ToList() is not { Count: > 0 } pages) return;
        foreach (var page in pages) AddStory(page);
        UpdateNews();
        var closed = new TaskCompletionSource();
        OverlayContent = new NewspaperViewModel(pages, _team, () => closed.TrySetResult());
        await closed.Task;
    }

    /// <summary>Beside the lineup. Of a whole page only the headline.</summary>
    private void AddStory(PressStory story)
    {
        var state = _gameWorld.TransferState;
        string text = story.IsBig ? Tr.F($"Newspaper: {story.Headline} ({story.Player?.ShortName})") : story.Text;
        if (story.PlayerId == 0) _humorNews.Add(new HumorNews(story.Date, text, ""));
        else if (story.IsDeparture) state.AddNews(story.Date, text);
        else state.TeamNews.Insert(0, new PlayerNews(story.Date, story.PlayerId, text, true));
    }

    /// <summary>Farewells of the summer. Also after loading, if they have not been read yet.</summary>
    public void ShowNewspaper()
    {
        var waiting = _gameWorld.TransferState.Press.Waiting;
        foreach (var story in waiting) story.Player ??= _gameWorld.Players.GetValueOrDefault(story.PlayerId);
        if (waiting.Count > 0) OpenOverlay(new NewspaperViewModel(waiting, _team));
    }

    /// <summary>Negotiations of this day, the week goes on when they are over.</summary>
    private async Task HoldAppointments(DateTime date)
    {
        RememberDay();
        var house = _stadiumManager.House;
        house.Authority = _career.Career.Skills.GetEffect(ManagerSkill.Authority);
        foreach (var report in house.RunDay(date, Random.Shared)) await AskAboutBreach(house, report);
        await AskAboutPositions(date);
        _trainingDetailViewModel.House?.Refresh();
        UpdateTrainingBadge();
        bool isMatchDay = _simulateWeekViewModel.Week.Any(d => d.Date.Date == date.Date && d.IsMatchDay);
        if (_decisions.RunDay(date, isMatchDay) is { } decision)
            await AskManager(date, decision.Title, decision.Text,
                decision.Choices.Select((text, i) => new DecisionOption(text, () => _decisions.Decide(decision, i, date))).ToList());
        foreach (var news in _humor.RunDay(date, isMatchDay))
        {
            if (news.Reveal == "")
            {
                _humorNews.Add(news);
                continue;
            }
            // First everybody has to believe it
            await ShowEventResult(news, news.Title == "" ? Tr.T("Important news") : news.Title);
            await ShowEventResult(new HumorNews(date, news.Reveal, ""), Tr.T("April fool!"));
        }

        if (_career.Career.IsBirthday(date))
            await ShowEventResult(new HumorNews(date, _careerViewModel.Private.GetBirthdayText(date), ""), Tr.T("Happy birthday!"));

        await ReadNewspaper(date, isMatchDay);

        var appointments = _gameWorld.TransferState.Appointments;
        foreach (var appointment in appointments.Where(a => a.Date.Date == date.Date).ToList())
        {
            appointments.Remove(appointment);
            // Retired in the meantime
            if (!_gameWorld.Players.TryGetValue(appointment.PlayerId, out var player) || player.TeamId == null) continue;

            string obstacle = _market.GetObstacle(player, _team, appointment.Kind, date);
            if (obstacle != "")
            {
                _gameWorld.TransferState.AddNews(date, Tr.F($"The appointment about {player.ShortName} was cancelled. {obstacle}"));
                continue;
            }

            var finished = new TaskCompletionSource();
            var negotiation = new Negotiation(_market, _gameWorld, _team, appointment, Random.Shared);
            _negotiationViewModel = new NegotiationViewModel(negotiation, date, _financeViewModel.GetBalanceAfterPurchase, () => finished.TrySetResult());
            OnPropertyChanged(nameof(Negotiation));
            CurrentView = _negotiationViewModel;
            await finished.Task;
            CurrentView = _simulateWeekViewModel;
            OnTransfersChanged();
        }
    }

    /// <summary>New strength of all players, then the computer clubs use the transfer window.</summary>
    private List<SkillChange> ReviewPlayersInWinter(DateTime newYear)
    {
        var development = new PlayerDevelopment(Random.Shared, _team, _gameWorld.TransferState.Career.Skills);
        var changes = development.Review(_world, newYear, PlayerDevelopment.WinterShare);
        foreach (string text in development.GetLosses(_team)) _gameWorld.TransferState.AddNews(newYear, text);
        _market.RunComputerClubs(_team, newYear, purchases: 1);
        return changes;
    }

    /// <summary>Plays the rest of the season without the player, all matches with the best lineup.</summary>
    private async Task SimulateToSeasonEnd()
    {
        _isSeasonSimulationRunning = true;
        OnPropertyChanged(nameof(IsBottomMenuVisible));
        await Task.Run(() =>
        {
            var newYear = new DateTime(_world.Year + 1, 1, 1);
            // Otherwise done on the Sunday of the week with January 1st
            var reviewDay = newYear.AddDays((7 - (int)newYear.DayOfWeek) % 7);
            if (_gameWorld.CurrentDate < reviewDay)
            {
                _world.Advance(newYear);
                ReviewPlayersInWinter(newYear);
            }
        });
        await Task.Run(_world.Finish);
        // The family does not stand still meanwhile
        for (var day = _gameWorld.CurrentDate.Date.AddDays(7); day < new DateTime(_world.Year + 1, 7, 1); day = day.AddDays(7))
        {
            _career.Career.Notes.AddRange(_careerViewModel.Private.RunWeek(day));
            _careerViewModel.Money.RunWeek();
        }
        FinishSeason();
        _isSeasonSimulationRunning = false;
        ShowSeasonReview(_seasonReviewViewModel!);
    }

    /// <summary>Ends the season in all leagues and prepares the review screen.</summary>
    private void FinishSeason()
    {
        _world.Finish();
        _boards.RunWeek(_gameWorld.CurrentDate.Date);
        _cupBonuses.Settle(_gameWorld.CurrentDate);
        // Before the tables start again from zero
        var table = _team.League.Table.GetSortedEntries();
        var league = _team.League;
        double spirit = _calendarEventService.GetSpirit(GetLastMatchDate());

        var generator = new PlayerGenerator(NameList.Load(PathService.WorldNamesPath), Random.Shared);
        var counts = _press.Count();
        var report = new SeasonEndService(_gameWorld, generator, Random.Shared) { Boards = _boards }.Run(_world, _team);
        foreach (var player in _team.Players) player.Motivation = Math.Min(100, player.Motivation + spirit);
        bool isLeaving = EndManagerSeason(league, table, report);
        if (!isLeaving)
        {
            var board = _boards.Get(_team);
            var today = _gameWorld.CurrentDate.Date;
            int place = table.FindIndex(e => e.Team.Id == _team.Id) + 1;
            var (news, trust) = _stadiumManager.Company.EndSeason(board, place, table.Count, today, Random.Shared);
            _career.Career.Notes.AddRange(news);
            _boards.Judge(_team, board, trust, today);
            // After the dividends, they belong to the old season
            _career.Career.Notes.AddRange(_licence.EndSeason(_team, _world));
            if (_stadiumManager.ChangeLeague(league, _team.League) is { } sponsorNews) _career.Career.Notes.Add(sponsorNews);
            _gameWorld.TransferState.LastSeason = GetSeasonResult(league, table);
            foreach (var story in _press.EndSeason(report.ContractsEnded, counts, today))
            {
                AddStory(story);
                if (story.IsBig) _gameWorld.TransferState.Press.Waiting.Add(story);
            }
            var retired = report.Retired.Where(r => r.Team == _team).Select(r => r.Player).ToList();
            report.FormerPlayers.AddRange(_stadiumManager.Staff.SayGoodbye(retired, today, Random.Shared));
            foreach (var farewell in _stadiumManager.Staff.Data.Farewells)
            {
                if (retired.Find(p => p.FullName == farewell.Name && p.DateOfBirth == farewell.Born) is not { } player) continue;
                var seasons = _archive.GetCareer(player).Where(c => c.TeamName == _team.Name && c.Year >= farewell.Since).ToList();
                (farewell.Seasons, farewell.Matches, farewell.Goals) = (seasons.Select(c => c.Year).Distinct().Count(), seasons.Sum(c => c.Matches), seasons.Sum(c => c.Goals));
            }
        }
        // MainViewModel replaces this view with the new season
        _seasonReviewViewModel = SeasonReviewViewModel.ForSeasonEnd(_team, league, table, report,
            () =>
            {
                if (isLeaving) WeakReferenceMessenger.Default.Send(new ClubChangedMessage(null, _world));
                else WeakReferenceMessenger.Default.Send(new NewSeasonMessage(_team));
            });
    }

    /// <summary>What was booked in the season, in the same form as the budget.</summary>
    private FinancePlan GetSeasonResult(League league, List<LeagueTableEntry> table)
    {
        long Get(FinanceCategory category) => _world.Finances.Get(_team, category);
        return new FinancePlan
        {
            Year = _world.Year, LeagueId = league.Id, Place = table.FindIndex(e => e.Team.Id == _team.Id) + 1,
            CupRound = FinanceViewModel.GetNationalCup(_world, _team)?.Rounds.FindLastIndex(r => r.Legs.Any(l => l.Any(m => m.Involves(_team.Id)))) ?? -1,
            Purchases = Math.Max(0, -Get(FinanceCategory.TransferCosts)), Sales = Math.Max(0, Get(FinanceCategory.TransferIncome)),
            Construction = Math.Max(0, -Get(FinanceCategory.Construction)), Amounts = Enum.GetValues<FinanceCategory>().ToDictionary(c => c, Get)
        };
    }

    // --- Board and career ---

    /// <summary>Conditions, contract or a change of the club: shown over the first screen. Every change of the screen closes it.</summary>
    public void ShowNotes()
    {
        if (_career.Career.Notes.Count == 0) return;
        foreach (string note in _career.Career.Notes) _humorNews.Add(new HumorNews(_gameWorld.CurrentDate.Date, note, ""));
        _career.Career.Notes.Clear();
        ShowHumorNews();
    }

    /// <summary>A new game starts with the own contract.</summary>
    public void ShowFirstContract() => OpenOverlay(new ContractTalkViewModel(_career.StartFirstTalk(_team, _gameWorld.CurrentDate.Date), _gameWorld.CurrentDate.Date, talk =>
    {
        _career.FinishTalk(talk, null, _gameWorld.CurrentDate.Date);
        _careerViewModel.Refresh();
        WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
    }));

    /// <summary>Players whose career has ended, above everything else. Also after loading, if they have not been seen yet.</summary>
    public void ShowFarewells()
    {
        if (_stadiumManager.Staff.Data.Farewells.Count > 0) OpenOverlay(new FarewellViewModel(_stadiumManager.Staff, _gameWorld.CurrentDate.Date));
    }

    /// <summary>All boards judge the week. Returns true if the player has to go.</summary>
    private bool JudgeManagers(DateTime today)
    {
        _boards.FillPosts(today);
        bool isDismissed = false;
        foreach (var dismissal in _boards.RunWeek(today))
        {
            if (dismissal.Team == _team)
            {
                isDismissed = true;
                continue;
            }
            _boards.Dismiss(dismissal.Team, today);
            if (dismissal.Team.League.Id == _team.League.Id)
                _humorNews.Add(new HumorNews(today, Tr.F($"{dismissal.Team.Name} has dismissed the manager."), ""));
        }
        if (isDismissed) return true;
        _humorNews.AddRange(_career.RunWeek(_team, today).Select(text => new HumorNews(today, text, "")));
        _humorNews.AddRange(_careerViewModel.Private.RunWeek(today).Select(text => new HumorNews(today, text, "")));
        _careerViewModel.Money.RunWeek();
        UpdateCareerBadge();
        _careerViewModel.Refresh();
        return false;
    }

    /// <summary>Returns true if the manager leaves: dismissed, or the contract has ended.</summary>
    private bool EndManagerSeason(League league, List<LeagueTableEntry> table, SeasonEndReport report)
    {
        var today = _gameWorld.CurrentDate.Date;
        _career.EndSeason(_team, league, table, report);
        foreach (var dismissal in report.Dismissals.Where(d => d.Team != _team)) _boards.Dismiss(dismissal.Team, today);
        var board = _boards.Get(_team);
        if (report.Dismissals.Any(d => d.Team == _team))
        {
            Leave(DepartureReason.Dismissed);
            return true;
        }
        if (!_career.IsContractOver(today)) return false;
        if (board.Trust >= UnaskedExtensionTrust)
        {
            _career.Career.Contract!.Until = CareerService.GetContractEnd(today, 1);
            _career.Career.Notes.Add(Tr.T("Your contract has been extended by one year on the same terms."));
            return false;
        }
        Leave(DepartureReason.ContractEnded);
        return true;
    }

    // From here on the board extends an ended contract on its own
    private const double UnaskedExtensionTrust = 65;

    private void Leave(DepartureReason reason)
    {
        string president = _boards.Get(_team).President;
        _career.Leave(_team, reason, _gameWorld.CurrentDate.Date);
        _gameWorld.ScheduledEvents.Clear();
        _saveFolderService.SwitchClubFiles(_team.Id, null);
        _career.Career.Notes.Add(reason switch
        {
            DepartureReason.Dismissed => Tr.F($"{president}: We have to part ways. You are no longer the manager of {_team.Name}."),
            DepartureReason.Resigned  => Tr.F($"You have resigned at {_team.Name}."),
            DepartureReason.OtherClub => Tr.F($"You have left {_team.Name}."),
            _                         => Tr.F($"Your contract with {_team.Name} has ended and was not extended.")
        });
    }

    private void LeaveClub(DepartureReason reason)
    {
        Leave(reason);
        WeakReferenceMessenger.Default.Send(new ClubChangedMessage(null, _world));
    }

    private void SignOffer(JobOffer offer)
    {
        Leave(DepartureReason.OtherClub);
        _career.Accept(offer, _gameWorld.CurrentDate.Date);
        WeakReferenceMessenger.Default.Send(new ClubChangedMessage(_gameWorld.Teams[offer.TeamId], _world));
    }

    private void UpdateCareerBadge() => BottomMenu.CareerBadge = _career.Career.Offers.Count is > 0 and var count ? count.ToString() : "";

    /// <summary>Shows a draw the player has not seen yet. Returns false if there is none.</summary>
    private bool ShowNextDraw(Action onContinue)
    {
        // The supercups are played first
        foreach (var cup in _world.Cups.OrderBy(c => !c.IsSupercup))
        {
            foreach (var round in cup.Rounds.Where(r => r.IsDrawn && !_knownDraws.Contains(r)))
            {
                _knownDraws.Add(round);
                // It is only known after the qualification, and the losers go on in another cup
                if (round.IsLeaguePhase && round == cup.Rounds.First(r => r.IsLeaguePhase))
                    AddLeaguePhaseNews(cup);
                // The matches of a league phase are planned, not drawn. And only cups with the own team
                if (round.IsLeaguePhase || !round.Legs[0].Any(m => m.Involves(_team.Id)) && !round.ByeIds.Contains(_team.Id)) continue;
                if (cup.HasDraw(round)) ShowDraw(cup, round, onContinue);
                else ShowCupMatch(cup, round, onContinue);
                return true;
            }
        }
        return false;
    }

    private void AddLeaguePhaseNews(Cup cup)
    {
        var own = cup.Fixtures.Where(f => f.Round.IsLeaguePhase && f.Match.Involves(_team.Id)).ToList();
        if (own.Count == 0) return;
        string opponents = string.Join(", ", own.Select(f => f.Match.HomeId == _team.Id
            ? Tr.F($"{_world.GetTeam(f.Match.AwayId).Name} (home)") : Tr.F($"{_world.GetTeam(f.Match.HomeId).Name} (away)")));
        _humorNews.Add(new HumorNews(_gameWorld.CurrentDate.Date, Tr.F($"{cup.Name}: Your opponents in the league phase are {opponents}."), ""));
    }

    private void ShowDraw(Cup cup, CupRound round, Action onContinue)
    {
        _cupDrawViewModel = new CupDrawViewModel(_world, cup, round, _team.Id, () => ShowCupMatch(cup, round, onContinue));
        OnPropertyChanged(nameof(CupDraw));
        CurrentView = _cupDrawViewModel;
    }

    /// <summary>Opponent, bonus and tickets after the draw. Goes on at once without a match that is still to come.</summary>
    private void ShowCupMatch(Cup cup, CupRound round, Action onContinue)
    {
        if (round.Legs[0].FirstOrDefault(m => m.Involves(_team.Id)) is not { IsPlayed: false })
        {
            onContinue();
            return;
        }
        _cupMatchViewModel = new CupMatchViewModel(_team, cup, round, _world, _cupBonuses, _gameWorld.CurrentDate, _financeViewModel.GetTickets, onContinue);
        OnPropertyChanged(nameof(CupMatch));
        CurrentView = _cupMatchViewModel;
    }

    private void ShowSeasonReview(SeasonReviewViewModel review)
    {
        OnPropertyChanged(nameof(SeasonReview));
        CurrentView = review;
        review.Start();
    }

    /// <summary>Writes an autosave if enough weeks have passed since the last save.</summary>
    private async Task AutosaveIfDue()
    {
        static DateTime Monday(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

        if (!_saveLoadViewModel.AutosaveEnabled) return;
        int weeks = (Monday(_gameWorld.CurrentDate) - Monday(_lastSaveDate)).Days / 7;
        if (weeks < _saveLoadViewModel.AutosaveFrequency) return;
        await Autosave();
    }

    /// <summary>Writes an autosave beside the other saves if autosave is on. The oldest of the last ones is replaced.</summary>
    public async Task Autosave()
    {
        if (!_saveLoadViewModel.AutosaveEnabled) return;

        // The formation tester has no save folder
        string? folderId = Path.GetFileName(_saveFolderService.GetCurrentSaveFolder());
        var info = folderId != null ? _saveFolderService.GetSaveInfo(folderId) : null;
        if (info == null) return;

        string? autosave = await SaveGame(info.ManagerName, null, isAutosave: true);
        bool success = autosave != null;
        if (success) _saveLoadViewModel.OnSaved(autosave!);
        BottomMenu.AutosaveText = success ? Tr.T("Autosaved") : Tr.T("Autosave failed!");
    }

    private async Task<bool> LoadGame(string saveName)
    {

        var loadedGame = await _saveService.LoadGameAsync(saveName);
        if (loadedGame == null) return false;
    
        _gameWorld = loadedGame;
    
        foreach (var league in _gameWorld.Leagues.Values)
        {
            league.InitializeTable();
        }
    
        var myTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == 103);
        if (myTeam != null)
        {
            _fixtureService = new FixtureService(myTeam.League);
            CurrentView = new MainGameViewModel(myTeam, _gameWorld, _fixtureService, _saveFolderService);
        }
    
        StatusMessage = Tr.F($"Game '{saveName}' loaded");
        return true;
    }
    
    private void LoadBackgroundImage()
    {
        try
        {
            if (StyleService.Background is { } picture) BackgroundImage = picture;
        }
        catch (Exception)
        {
            // Handle error
        }
    }

    /// <summary>Everything that is planned, folds out from the date. The big calendar is only there with the menu.</summary>
    private CalendarPopupViewModel CreateDates() => new(_calendarViewModel, () => _gameWorld.CurrentDate, () => Navigate("CALENDAR"), () => IsBottomMenuVisible);

    /// <summary>Shows the game date in the menu and the next opponent on the lineup screen.</summary>
    private void UpdateOverview()
    {
        var culture = Floodlight.Core.Resources.Strings.Culture ?? CultureInfo.CurrentUICulture;
        var today = _gameWorld.CurrentDate.Date;
        BottomMenu.DateText = BottomMenu.Dates!.Text = today.ToString("ddd, dd.MM.yyyy", culture);
        SoundPlayer.SetDate(today);
        ManagerPictures.IsDecember = today.Month == 12;
        MascotViewModel.IsWinter = today.Month is 12 or 1 or 2;
        _formationViewModel.Dates!.Text = today.ToString("dddd, dd.MM.yyyy", culture);

        _formationViewModel.Today = today;
        UpdateNews();

        // Today's match is over as soon as it has a result
        var league = _fixtureService.GetAllMatchesWithDates()
            .Where(m => (m.Home.Id == _team.Id || m.Away.Id == _team.Id) && m.Date.Date >= today
                && _seasonResults.GetResult(m.Home, m.Away, _fixtureService.GetMatchday(m.Date)) == null)
            .Select(m => (m.Home, m.Away, m.Date, Title: Tr.F($"matchday {_fixtureService.GetMatchday(m.Date)}"), IsNeutral: false, Cup: (Cup?)null));
        var cups = _world.GetCupFixtures(_team).Where(f => !f.Match.IsPlayed && f.Date.Date >= today)
            .Select(f => (Home: _world.GetTeam(f.Match.HomeId), Away: _world.GetTeam(f.Match.AwayId), f.Date, f.Title, f.Round.IsNeutral, Cup: (Cup?)f.Cup));
        var myMatches = league.Concat(cups).OrderBy(m => m.Date).ToList();
        if (myMatches.Count == 0)
        {
            _formationViewModel.NextOpponentText = "-";
            _formationViewModel.NextOpponent = null;
            _formationViewModel.NextDateText = "-";
            _formationViewModel.NextVenueText = "-";
            _formationViewModel.NextOpponentPlaceText = "-";
            return;
        }

        var match = myMatches[0];
        _formationViewModel.NextCompetition = Competition.For(match.Cup);
        _formationViewModel.UpdateUnavailable();
        bool isHome = match.Home.Id == _team.Id;
        var opponent = isHome ? match.Away : match.Home;

        _formationViewModel.NextOpponentText = opponent.Name;
        _formationViewModel.NextOpponent = opponent;
        _formationViewModel.NextVenueText = match.IsNeutral ? Tr.T("Neutral") : isHome ? Tr.T("Home") : Tr.T("Away");
        _formationViewModel.NextDateText = match.Date.Date == today
            ? Tr.F($"Today ({match.Title})")
            : $"{match.Date.ToString("ddd, dd.MM.yyyy", culture)} ({match.Title})";

        var table = _team.League.Table.GetSortedEntries();
        int place = table.FindIndex(e => e.Team.Id == opponent.Id);
        // Without any match played the order says nothing
        _formationViewModel.NextOpponentPlaceText = place >= 0 && table.Any(e => e.Played > 0)
            ? $"{place + 1}."
            : "-";
    }

    // Chapter of the help for the page on the screen
    internal string HelpChapter =>
        IsCareerActive && _careerViewModel.Private.IsOpen ? "events"
        : IsFormationActive ? "lineup"
        : IsTacticsActive || IsTacticWindowVisible ? "tactics"
        : IsTrainingActive ? "training"
        : IsSaveLoadActive ? "saving"
        : IsSettingsActive ? "settings"
        : IsCalendarActive ? "calendar"
        : IsSimulateWeekActive ? "basics"
        : IsStatisticsActive ? "statistics"
        : IsFinanceActive || IsSeasonReviewActive ? "finance"
        : IsStadiumActive ? "stadium"
        : IsGroundsActive ? "grounds"
        : IsYouthActive ? "youth"
        : IsTransfersActive || IsNegotiationActive ? "transfers"
        : IsSquadActive ? "squad"
        : IsCareerActive ? "board"
        : IsCupDrawActive || IsCupMatchActive ? "cups"
        : IsPreMatchActive || IsPostMatchActive || IsMatchSimulationActive ? "matchday"
        : "start";

    [RelayCommand]
    private void OpenHelp()
    {
        // Nobody can read and watch at the same time
        if (IsMatchSimulationActive) _preMatchViewModel?.MatchSimulation?.StopForHelp();
        HelpPages.Open(HelpChapter);
    }

    partial void OnCurrentViewChanged(ViewModelBase value)
    {
        if (!IsMatchSimulationActive && !IsPostMatchActive) SoundPlayer.LeaveMatch();
        UpdateOverview();
        OnPropertyChanged(nameof(IsFormationActive));
        OnPropertyChanged(nameof(IsTacticsActive));
        OnPropertyChanged(nameof(IsTrainingActive));
        OnPropertyChanged(nameof(IsSettingsActive));
        OnPropertyChanged(nameof(IsSaveLoadActive));
        OnPropertyChanged(nameof(IsCalendarActive));
        OnPropertyChanged(nameof(IsSimulateWeekActive));
        OnPropertyChanged(nameof(IsStatisticsActive));
        OnPropertyChanged(nameof(IsFinanceActive));
        OnPropertyChanged(nameof(IsTransfersActive));
        OnPropertyChanged(nameof(IsSquadActive));
        OnPropertyChanged(nameof(IsYouthActive));
        OnPropertyChanged(nameof(IsStadiumActive));
        OnPropertyChanged(nameof(IsCareerActive));
        OnPropertyChanged(nameof(IsGroundsActive));
        OnPropertyChanged(nameof(IsCupDrawActive));
        OnPropertyChanged(nameof(IsCupMatchActive));
        OnPropertyChanged(nameof(IsNegotiationActive));
        OnPropertyChanged(nameof(IsSeasonReviewActive));
        OnPropertyChanged(nameof(IsPreMatchActive));
        OnPropertyChanged(nameof(IsPostMatchActive));
        OnPropertyChanged(nameof(IsMatchSimulationActive));
        OnPropertyChanged(nameof(IsBottomMenuVisible));
    }

    public void Receive(LanguageChangedMessage message)
    {
        BottomMenu.UpdateStrings();
        UpdateOverview();
    }

    public void Receive(ClosePlayerDetailMessage message)
    {
        OverlayContent = _overlays.TryPop(out var below) ? below : null;
        // Appointments and the watchlist can have changed
        ClubDetail?.Refresh();
    }

    /// <summary>Opens a window above the present one. Of every kind there is only one.</summary>
    private void OpenOverlay(ViewModelBase content)
    {
        if (_overlays.Any(o => o.GetType() == content.GetType()))
            while (_overlays.Pop().GetType() != content.GetType()) { }
        else if (OverlayContent is { } current && current.GetType() != content.GetType())
            _overlays.Push(current);
        OverlayContent = content;
    }

    private void Navigate(string? destination)
    {
        if (destination != null) CrashReport.Page = destination;
        // Something on the club grounds is placed but not built: asked first
        if (CurrentView == _groundsViewModel && destination is not (null or "GROUNDS") && _groundsViewModel.HoldBack(() => Navigate(destination)))
        {
            _overlays.Clear();
            OverlayContent = null;
            return;
        }
        _overlays.Clear();
        OverlayContent = null;

        switch (destination)
        {
            case "LINEUP":
                if (ShowNextDraw(() => Navigate("LINEUP"))) break;
                CurrentView = _formationViewModel;
                _formationViewModel.OnActivated();
                break;
            case "TACTICS":
                _tacticViewModel.ShowStrengths();
                CurrentView = _tacticViewModel;
                break;
            case "TRAINING":
                _trainingDetailViewModel.Individual?.Refresh();
                _trainingDetailViewModel.GetLineup = _tacticViewModel.GetLineup;
                _trainingDetailViewModel.ShowValues();
                CurrentView = _trainingDetailViewModel;
                break;
            case "SAVELOAD":
                CurrentView = _saveLoadViewModel;
                break;
            case "SETTINGS":
                _gameSettingsViewModel.OnActivated();
                CurrentView = _gameSettingsViewModel;
                break;
            case "CALENDAR":
                _calendarViewModel.OnActivated();
                CurrentView = _calendarViewModel;
                break;
            case "STATISTICS":
                _statisticsViewModel.OnActivated();
                CurrentView = _statisticsViewModel;
                break;
            case "FINANCE":
                _financeViewModel.OnActivated();
                CurrentView = _financeViewModel;
                break;
            case "STADIUM":
                _stadiumViewModel.OnActivated();
                CurrentView = _stadiumViewModel;
                break;
            case "GROUNDS":
                _groundsViewModel.OnActivated();
                CurrentView = _groundsViewModel;
                break;
            case "CAREER":
                _careerViewModel.OnActivated();
                CurrentView = _careerViewModel;
                break;
            case "YOUTH":
                _youthViewModel.OnActivated();
                CurrentView = _youthViewModel;
                break;
            case "SQUAD":
                _squadViewModel.OnActivated();
                CurrentView = _squadViewModel;
                break;
            case "TRANSFERS":
                _transferViewModel.OnActivated();
                _lastTransferVisit = _gameWorld.CurrentDate;
                UpdateTransferBadge();
                CurrentView = _transferViewModel;
                break;
            case "SIMULATEWEEK":
                // The match week is not finished yet: back to the result instead of replaying the week
                if (_isPostMatchPending)
                {
                    CurrentView = _postMatchViewModel;
                }
                // If a match is pending, go straight to PreMatch
                else if (_simulateWeekViewModel.IsMatchReady)
                {
                    _simulateWeekViewModel.OnActivated(); // will call RequestNavigateToPreMatch
                }
                else
                {
                    CurrentView = _simulateWeekViewModel;
                    _simulateWeekViewModel.OnActivated();
                }
                break;
            case "MATCH":
                //if (_matchSimulationViewModel != null)
                //{
                //    PreMatchViewModel.MathcSimulation = _matchSimulationViewModel;
                CurrentView = _preMatchViewModel;

                //}
                break;
            case "POSTMATCH":
                CurrentView = _postMatchViewModel;
                break;
            default:
            {
                break;
            }
        }
        
        if (destination != null)
        {
            BottomMenu.ActiveViewName = destination == "GROUNDS" ? "STADIUM" : destination;
            ShowMascot(destination);
        }
    }

    private void ShowMascot(string destination) =>
        BottomMenu.Mascot.Show(destination == "SQUAD" && _squadViewModel.IsInjuredList ? "INJURED" : destination);

    /// <summary>The menu always opens the first page of an area, not the one that was used last.</summary>
    private void OpenMenu(string? destination)
    {
        switch (destination)
        {
            case "TRAINING": _trainingDetailViewModel.ShowPageCommand.Execute(TrainingViewModel.PlanPage); break;
            case "STADIUM": _stadiumViewModel.ShowTabCommand.Execute(StadiumViewModel.StandsTab); break;
            case "FINANCE": _financeViewModel.Tab = FinanceViewModel.OverviewTab; break;
            case "SQUAD": _squadViewModel.ShowSquadListCommand.Execute(SquadViewModel.PlayersList); break;
            case "TRANSFERS": _transferViewModel.ShowTabCommand.Execute(TransferViewModel.MarketTab); break;
        }
        Navigate(destination);
    }

    /// <summary>A season starts with the budget as an own window. Afterwards the draws and the lineup follow.</summary>
    public void ShowSeasonBudget()
    {
        _financeViewModel.ContinueSeason = () =>
        {
            _financeViewModel.IsSeasonStart = false;
            OnPropertyChanged(nameof(IsBottomMenuVisible));
            Navigate("LINEUP");
        };
        ShowFinance(FinanceViewModel.BudgetTab);
        _financeViewModel.IsSeasonStart = true;
        OnPropertyChanged(nameof(IsBottomMenuVisible));
    }

    /// <summary>Result of a friendly from the view of the own team.</summary>
    private string PlayFriendly(Team opponent, bool isAway)
    {
        var own = MatchDayOrchestrator.BuildMinimalSquad(_team, Competition.League);
        var pitch = _formationViewModel.GetPitchPlayers();
        // The chosen lineup if everybody can play
        if (pitch.All(p => p is { InjuryDaysRemaining: 0 }))
            own = new MatchSquad
            {
                Team = _team, Competition = Competition.League, Tactics = _tacticViewModel.GetCurrentTactics().Clone(),
                Formation = _formationViewModel.GetCurrentFormationWithPlayers(), PitchPlayers = pitch, BenchPlayers = _formationViewModel.GetBenchPlayers(),
                Drill = _gameWorld.TransferState.Training.Drill
            };
        var other = MatchDayOrchestrator.BuildMinimalSquad(opponent, Competition.League);
        var (home, away) = isAway ? (other, own) : (own, other);
        var result = new BatchSimEngine { HasIncidents = false }.SimulateMatch(home, away, GameConfigResolver.Resolve(_team.League.Country?.Code, _team.League.Tier));
        return $"{home.Team.Name} - {away.Team.Name} {result.HomeGoals}:{result.AwayGoals}";
    }

    /// <summary>Opens a tab of the finances.</summary>
    public void ShowFinance(string tab)
    {
        _financeViewModel.Tab = tab;
        Navigate("FINANCE");
    }

    private void ShowPlayerDetails(Player player, IReadOnlyList<Player>? list = null)
    {
        // Without a list the arrows go through his team
        if (list == null || !list.Contains(player))
            list = player.TeamId is { } teamId && _gameWorld.Teams.TryGetValue(teamId, out var club)
                ? club.Players.OrderBy(p => Array.IndexOf(PlayerGenerator.AllPositions, p.Position)).ThenByDescending(p => p.MainSkill).ToList()
                : [player];
        OpenOverlay(new PlayerDetailViewModel(player, _gameWorld, _world, _archive, _humor, list, IsWatched(player)));
    }

    public void Receive(ShowPlayerDetailMessage message) => ShowPlayerDetails(message.Player, message.List);

    /// <summary>Null for players of the own teams.</summary>
    private bool? IsWatched(Player player) =>
        player.TeamId is { } id && _gameWorld.Teams.TryGetValue(id, out var club) && club.Id != _team.Id && club.FirstTeamId != _team.Id
            ? _gameWorld.TransferState.IsWatched(player) : null;

    public void Receive(IsWatchedRequest message)
    {
        if (!message.HasReceivedResponse) message.Reply(IsWatched(message.Player));
    }

    public void Receive(WatchPlayerMessage message)
    {
        if (IsWatched(message.Player) == null) return;
        _gameWorld.TransferState.ToggleWatched(message.Player);
        ClubDetail?.Refresh();
        if (IsTransfersActive) _transferViewModel.Refresh();
    }

    public void Receive(ShowClubMessage message)
    {
        if (IsMatchSimulationActive) _preMatchViewModel!.MatchSimulation!.PauseMatch();
        if (_gameWorld.Teams.TryGetValue(message.TeamId, out var club) && club.League != null)
            OpenOverlay(new ClubDetailViewModel(club, _team, _gameWorld, _world, _archive, _market));
    }

    public void Receive(PlanAppointmentMessage message)
    {
        // Between the weeks and after a match, not during one or a negotiation
        string obstacle = message.Player.TeamId == null ? Tr.T("This player has no club.")
            : !IsBottomMenuVisible && !IsPostMatchActive ? Tr.T("Not possible now. Try it again when the menu is back.") : "";
        if (obstacle != "")
        {
            if (IsMatchSimulationActive) _preMatchViewModel!.MatchSimulation!.PauseMatch();
            OpenOverlay(new HumorNewsViewModel([new HumorNews(_gameWorld.CurrentDate.Date, obstacle, "")]) { Title = Tr.T("Make an appointment") });
            return;
        }
        OpenOverlay(new AppointmentViewModel(message.Player, _team, _gameWorld, _market, _calendarViewModel.GetBusyReason, () =>
        {
            OnTransfersChanged();
            _transferViewModel.Refresh();
            _squadViewModel.Refresh();
        }));
    }
}
