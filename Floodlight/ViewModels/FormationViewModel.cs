using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Numerics;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using System.Diagnostics;
using Avalonia;
using Floodlight.Services;
using Floodlight.Views;

namespace Floodlight.ViewModels;

using Floodlight.Core.Services;

/// <summary>Injured or banned player who is still in the lineup or on the bench.</summary>
public record UnavailablePlayer(Player Player, bool IsOnPitch, string Reason);

/// <summary>One line of the news beside the pitch. A click leads to the page or the player.</summary>
/// <summary>RemoveCommand = null for what still needs an answer.</summary>
public record NewsRow(string Text, string Color, ICommand OpenCommand, string DateText = "", ICommand? RemoveCommand = null)
{
    public bool CanRemove => RemoveCommand != null;
}

public partial class FormationViewModel : ViewModelBase, IRecipient<LanguageChangedMessage>
{
    private readonly Team _team;
    private readonly SaveFolderService _saveFolderService;
    private bool _isAutoDetectingFormation;
    private bool _isLoading;

    public ObservableCollection<PlayerCardViewModel> PitchSlots { get; } = new();
    public ObservableCollection<ViewModelBase> BenchSlots { get; } = new();
    public ObservableCollection<PlayerCardViewModel> ReservePlayers { get; } = new();

    [ObservableProperty]
    private TacticalZone? _hoverZone;
    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormationText))]
    private Formation? _selectedFormation;

    [ObservableProperty]
    private PlayerCardViewModel? _draggedItem;
    
    [ObservableProperty]
    private ViewModelBase? _dropTarget;
    
    [ObservableProperty]
    private DropZone _currentDropZone;
    
    [ObservableProperty]
    private float _pitchStartX;
    
    [ObservableProperty]
    private float _pitchStartY;

    [ObservableProperty]
    private float _pitchEndX;

    [ObservableProperty]
    private float _pitchWidth;
    
    [ObservableProperty]
    private float _pitchHeight;

    [ObservableProperty]
    private float _screenHeight;
    
    public Rect BenchBounds { get; set; }
    public Rect PlayerListBounds { get; set; }
    public Rect PitchBounds { get; set; }

    [ObservableProperty]
    private bool _showFormationSlots;
    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormationText))]
    private string _currentFormationName = "";

    /// <summary>For the button below the pitch, the picker shows the whole name.</summary>
    public string FormationText => SelectedFormation is { Slots.Count: > 0 } ? SelectedFormation.Name : Tr.F($"Free ({CurrentFormationName})");

    [ObservableProperty]
    private double _teamStrength;

    [ObservableProperty]
    private int _benchCutoffIndex = 7;

    [ObservableProperty]
    private Thickness _pitchInternalOffset = new Thickness(0);
    
    [ObservableProperty] private double _averageCondition;
    [ObservableProperty] private double _averageFreshness; 
    [ObservableProperty] private double _averageForm;
    [ObservableProperty] private int _totalPlayersOnPitch;

    // Date and next match, filled by MainGameViewModel
    // Folds out from the date, set by MainGameViewModel
    [ObservableProperty] private CalendarPopupViewModel? _dates;
    [ObservableProperty] private string _nextOpponentText = "-";
    [ObservableProperty] private Team? _nextOpponent;
    [ObservableProperty] private string _nextVenueText = "-";

    // Second step of the match day, the buttons below the pitch lead to the steps before and after
    [ObservableProperty] private bool _isMatchDay;
    public Action? OnBackToMatch { get; set; }
    public Action? OnContinueToMatch { get; set; }

    public Action? OnShowTactics { get; set; }
    [RelayCommand] private void ShowTactics() => OnShowTactics?.Invoke();
    [RelayCommand] private void BackToMatch() => OnBackToMatch?.Invoke();
    [RelayCommand] private void ContinueToMatch() => OnContinueToMatch?.Invoke();

    [RelayCommand]
    private void ShowOpponent()
    {
        if (NextOpponent != null) WeakReferenceMessenger.Default.Send(new ShowClubMessage(NextOpponent.Id));
    }
    [ObservableProperty] private string _nextDateText = "-";
    [ObservableProperty] private string _nextOpponentPlaceText = "-";

    // Game date, for the age of the players
    [ObservableProperty] private DateTime _today;

    // Injured and banned players who are still in the lineup or on the bench
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnavailable))]
    private string _unavailableText = "";
    public bool HasUnavailable => UnavailableText != "";

    // The assistant coach about a lineup that is out of balance
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLineupWarning))]
    private string _lineupWarning = "";
    public bool HasLineupWarning => LineupWarning != "";

    private void UpdateLineupWarning()
    {
        var formation = new Formation();
        foreach (var slot in PitchSlots.Where(s => s.Player != null))
            formation.Slots.Add(new FormationSlot { Zone = slot.Zone, AssignedPlayer = slot.Player });
        // While the lineup is still being filled there is nothing to say
        LineupWarning = formation.Slots.Count < 11 ? ""
            : string.Join("\n", TeamBalance.GetWarnings(SquadGroup.FromMatchSquad(new MatchSquad { Formation = formation })));
    }

    // The last events of the club, filled by MainGameViewModel
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClearNews))]
    private List<NewsRow> _news = [];
    public bool CanClearNews => News.Any(n => n.CanRemove);
    public Action? OnClearNews { get; set; }

    [RelayCommand]
    private void ClearNews() => OnClearNews?.Invoke();

    // Decides who is banned in the next match
    private Competition _nextCompetition = Competition.League;
    public Competition NextCompetition
    {
        get => _nextCompetition;
        set
        {
            _nextCompetition = value;
            foreach (var card in PitchSlots.Concat(BenchSlots.OfType<PlayerCardViewModel>()).Concat(ReservePlayers))
            {
                card.Competition = value;
                card.RefreshStatus();
            }
        }
    }

    // Tactics and team talk, only set in the match pause
    public MatchTeamViewModel? MatchPanel { get; protected init; }
    public bool IsMatchMode => MatchPanel != null;
    public virtual string ReserveTitle => Tr.T("Not in the squad");
    
    private string FormationSavePath => Path.Combine(_saveFolderService.GetCurrentSaveFolder(), "club_formation.json");
    
    public List<Formation> AvailableFormations { get; }
    // Saved by the player
    public List<Formation> SavedFormations { get; private set; } = [];
    public FormationPickerViewModel Picker { get; }
    public ICommand DropCommand { get; }
    public ICommand RemovePlayerCommand { get; }
    public ICommand ShowDetailsCommand { get; }
    public ICommand AutoFillCommand { get; }
    public ICommand BestElevenCommand { get; }

    // Captain and takers of set pieces, filled by MainGameViewModel
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissingRole))]
    private List<RoleRow> _roles = [];
    public bool HasMissingRole => Roles.Any(r => r.IsMissing);
    public Action? OnLineupChanged { get; set; }
    public Action? OnShowRoles { get; set; }

    [RelayCommand] private void ShowRoles() => OnShowRoles?.Invoke();
    // Matches of a player in all competitions of the season
    public Func<Player, int>? GetAppearances { get; set; }

    // The lineup the manager has kept as his regular one
    private FormationSaveData? _regular;

    // Points of strength the manager gives up at most for a rested, young or rarely used player
    private const double FreshBonus = 6;
    private const double YoungBonus = 6;
    private const double RareBonus = 6;

    /// <summary>Ways to pick another lineup, for the menu of the button.</summary>
    public List<PlayerMenuEntry> GetLineupChoices()
    {
        int most = Math.Max(1, _team.Players.Max(p => GetAppearances?.Invoke(p) ?? 0));
        return
        [
            new(Tr.T("Best eleven"), () => PickBestEleven()),
            new(Tr.T("Regular eleven"), RestoreRegular, IsEnabled: _regular != null),
            new(Tr.T("Freshest players"), () => PickBestEleven(p => (Math.Min(p.Freshness, p.Condition + 30) - 100) / 40 * FreshBonus)),
            new(Tr.T("Young players"), () => PickBestEleven(p => Math.Clamp((23 - p.GetAge(Today)) / 5.0, -1, 1) * YoungBonus)),
            new(Tr.T("Rarely used players"), () => PickBestEleven(p => -(double)(GetAppearances?.Invoke(p) ?? 0) / most * RareBonus)),
            new(Tr.T("Keep this lineup as regular eleven"), KeepRegular, IsEnabled: PitchSlots.All(s => s.Player != null)),
            new((ShowFormationSlots ? "✓ " : "") + Tr.T("Show Formation Slots"), () => ShowFormationSlots = !ShowFormationSlots)
        ];
    }

    private void KeepRegular()
    {
        _regular = CreateSave() with { Regular = null };
        PersistIfReady();
    }

    /// <summary>Formation and players of the regular eleven. The place of a player who has left stays empty.</summary>
    private void RestoreRegular()
    {
        if (_regular is not { } regular) return;
        _isLoading = true;
        try
        {
            if (FindFormation(regular.FormationName) is { Slots.Count: > 0 } formation) SetFormation(formation);
            else PitchSlots.Clear();
            ApplySavedAssignments(regular);
        }
        finally
        {
            _isLoading = false;
        }
        UpdateUnavailable();
        PersistIfReady();
    }

    private Formation? FindFormation(string? name) =>
        SavedFormations.FirstOrDefault(f => f.Name == name) ?? AvailableFormations.FirstOrDefault(f => f.Name == name);

    /// <summary>Also for the present formation: the players go back to its places.</summary>
    public void ChooseFormation(Formation formation)
    {
        if (SelectedFormation != formation)
        {
            SelectedFormation = formation;
            return;
        }
        SetFormation(formation);
        ArrangePlayers();
        PersistIfReady();
    }

    /// <summary>Reads the saved formations again, the lineup stays as it is.</summary>
    public void ReloadSavedFormations(string? selected = null)
    {
        SavedFormations = OwnFormations.GetAll();
        SelectWithoutChange(FindFormation(selected ?? SelectedFormation?.Name) ?? AvailableFormations.First(f => f.Name == "Custom"));
        DetectFormation();
        PersistIfReady();
    }

    private void SelectWithoutChange(Formation formation)
    {
        _isAutoDetectingFormation = true;
        SelectedFormation = formation;
        _isAutoDetectingFormation = false;
    }

    public Action<Player>? ShowPlayerDetailsAction { get; set; }

    /// <summary>Common part, the match pause uses it without loading the saved formation.</summary>
    protected FormationViewModel(Team team)
    {
        _team = team;
        _saveFolderService = null!;

        AvailableFormations = FormationLibrary.GetDefaultFormations();
        DropCommand = new RelayCommand<Vector2?>(Drop);
        RemovePlayerCommand = new RelayCommand<PlayerCardViewModel>(RemovePlayer);
        ShowDetailsCommand = new RelayCommand<PlayerCardViewModel>(ShowDetails);
        Picker = new FormationPickerViewModel(this);
        AutoFillCommand = new RelayCommand(FillGaps);
        BestElevenCommand = new RelayCommand(() => PickBestEleven());
    }

    public FormationViewModel(Team team, SaveFolderService saveFolderService) : this(team)
    {
        _saveFolderService = saveFolderService;
        SavedFormations = OwnFormations.GetAll();

        if (_team.League != null)
        {
            BenchCutoffIndex = _team.League.MaxBenchPlayers;
        }
        
        WeakReferenceMessenger.Default.Register(this);
        
        // FIX: Load saved formation first, then set default if no save exists
        bool loaded = LoadSavedFormation(); // LoadSavedFormation now returns bool
        
        if (!loaded || PitchSlots.Count == 0)
        {
            var initialFormation = AvailableFormations.FirstOrDefault(f => f.Name == team.Formation?.Name && f.Slots.Count > 0)
                                   ?? AvailableFormations.First(f => f.Slots.Count > 0);
            // Selecting the formation would save it before the players are assigned
            _isLoading = true;
            SetFormation(initialFormation, true);
            _isLoading = false;
            SaveFormation();
        }
        else if (PitchSlots.All(s => s.Player == null))
        {
            AutoFill();
        }
    }
    
    public void OnActivated()
    {
        foreach (var slot in PitchSlots)
            slot.SyncAssignedPosition();
        foreach (var slot in PitchSlots.Concat(BenchSlots.OfType<PlayerCardViewModel>()).Concat(ReservePlayers))
            slot.RefreshStatus();

        UpdateUnavailable();
        CalculateTeamStrength();
    }
    
    public Formation? GetCurrentFormationWithPlayers()
    {
        if (SelectedFormation == null) return null;
        
        // Create a copy of the formation with player assignments
        var formation = new Formation { Name = SelectedFormation.Name };
    
        // Handle custom formation
        if (formation.Name == "Custom")
        {
            // Create slots from PitchSlots
            foreach (var pitchSlot in PitchSlots)
            {
                formation.Slots.Add(new FormationSlot
                {
                    Position = pitchSlot.Position,
                    Zone = pitchSlot.Zone,
                    AssignedPlayer = pitchSlot.Player
                });
            }
        }
        else
        {
            for (int i = 0; i < SelectedFormation.Slots.Count && i < PitchSlots.Count; i++)
            {
                var slot = SelectedFormation.Slots[i];
                var pitchSlot = PitchSlots[i];
            
                formation.Slots.Add(new FormationSlot
                {
                    Position = pitchSlot.Position,
                    Zone = pitchSlot.Zone,
                    AssignedPlayer = pitchSlot.Player
                });
            }
        }
        
        return formation;
    }
    
    public void Receive(LanguageChangedMessage message)
    {
        if (SelectedFormation != null)
        {
            SetFormation(SelectedFormation, false);
        }
    }

    private bool CanPlay(Player player) => PlayerAvailability.IsAvailable(player, NextCompetition);

    private string GetReason(Player player) => PlayerAvailability.GetText(player, NextCompetition);

    private IEnumerable<PlayerCardViewModel> MatchSlots => PitchSlots.Concat(BenchSlots.OfType<PlayerCardViewModel>().Take(BenchCutoffIndex));

    /// <summary>Takes injured and banned players out of the lineup and fills all empty places. Only when the manager asks for it.</summary>
    private void FillGaps()
    {
        foreach (var slot in MatchSlots.Where(s => s.Player != null && !CanPlay(s.Player))) slot.Player = null;
        RebuildReservePlayers();
        AutoFill();
        AnalyzeFormation();
    }

    /// <summary>Everybody in the lineup and on the bench who cannot play in the next match.</summary>
    public List<UnavailablePlayer> GetUnavailable() =>
        MatchSlots.Where(s => s.Player != null && !CanPlay(s.Player)).Select(s => new UnavailablePlayer(s.Player!, s.IsOnPitch, GetReason(s.Player!))).ToList();

    /// <summary>Places on the pitch without a player who can play, as text for the question before the match.</summary>
    public List<string> GetGaps() => PitchSlots.Where(s => s.Player == null || !CanPlay(s.Player))
        .Select(s => $"{Tr.Name(TacticalZoneMapper.ToPosition(s.Zone), "_Long")}: {(s.Player == null ? Tr.T("empty") : $"{s.Player.ShortName}, {GetReason(s.Player)}")}").ToList();

    /// <summary>Warns before the match, so there is time to choose the substitute.</summary>
    public void UpdateUnavailable()
    {
        var missing = MatchSlots.Where(s => s.Player != null && !CanPlay(s.Player));
        UnavailableText = string.Join("\n", missing.Select(s =>
            $"{s.Player!.ShortName} ({(s.IsOnPitch ? Tr.Short(TacticalZoneMapper.ToPosition(s.Zone)) : Tr.T("Bench"))}): {GetReason(s.Player)}"));
    }

    /// <summary>Clears pitch and bench and puts the strongest available players on them. The bonus prefers some of them.</summary>
    private void PickBestEleven(Func<Player, double>? getBonus = null)
    {
        var available = _team.Players.Where(p => PlayerAvailability.IsAvailable(p, NextCompetition)).ToList();
        var eleven = LineupPicker.GetBest(PitchSlots.Select(s => s.Zone).ToList(), available, getBonus);
        for (int i = 0; i < eleven.Length; i++) PitchSlots[i].Player = eleven[i];

        // One keeper has to be on the bench, he comes first
        var rest = available.Except(eleven.OfType<Player>()).OrderByDescending(p => p.MainSkill + (getBonus?.Invoke(p) ?? 0)).ToList();
        if (rest.FirstOrDefault(p => p.Position == Position.GK) is { } keeper)
        {
            rest.Remove(keeper);
            rest.Insert(0, keeper);
        }
        var bench = BenchSlots.OfType<PlayerCardViewModel>().ToList();
        for (int i = 0; i < bench.Count; i++) bench[i].Player = i < rest.Count ? rest[i] : null;

        RebuildReservePlayers();
        AnalyzeFormation();
        CalculateTeamStrength();
        UpdateUnavailable();
        PersistIfReady();
    }

    /// <summary>Call this after a player has come or gone. His place stays empty.</summary>
    public void OnSquadChanged()
    {
        bool isMissing = false;
        foreach (var slot in PitchSlots.Concat(BenchSlots.OfType<PlayerCardViewModel>()))
        {
            if (slot.Player == null || _team.Players.Contains(slot.Player)) continue;
            slot.Player = null;
            isMissing = true;
        }
        RebuildReservePlayers();
        AnalyzeFormation();
        if (!isMissing) return;
        CalculateTeamStrength();
        PersistIfReady();
    }

    private void AutoFill()
    {
        var availablePlayers = ReservePlayers.Select(p => p.Player)
            .Concat(BenchSlots.OfType<PlayerCardViewModel>().Select(p => p.Player))
            .Where(p => p != null && PlayerAvailability.IsAvailable(p, NextCompetition))
            .ToList();

        // 1. Fill Pitch
        foreach (var slot in PitchSlots)
        {
            if (slot.Player == null)
            {
                var targetPos = TacticalZoneMapper.ToPosition(slot.Zone);
                var bestFit = availablePlayers
                    .OrderByDescending(p => p.CalculateMatchRating(targetPos))
                    .FirstOrDefault();

                if (bestFit != null)
                {
                    // Otherwise the player would be on the pitch and on the bench
                    var benchSlot = BenchSlots.OfType<PlayerCardViewModel>().FirstOrDefault(s => s.Player == bestFit);
                    if (benchSlot != null) benchSlot.Player = null;

                    slot.Player = bestFit;
                    availablePlayers.Remove(bestFit);
                }
            }
        }
        
        // 2. Fill Bench
        // Sort remaining players by MainSkill to put best ones on bench
        var onBench = BenchSlots.OfType<PlayerCardViewModel>().Select(s => s.Player).ToHashSet();
        availablePlayers = availablePlayers.Where(p => !onBench.Contains(p)).OrderByDescending(p => p.MainSkill).ToList();
        
        foreach (var slot in BenchSlots.OfType<PlayerCardViewModel>())
        {
            if (slot.Player == null && availablePlayers.Count > 0)
            {
                var bestBench = availablePlayers.First();
                slot.Player = bestBench;
                availablePlayers.Remove(bestBench);
            }
        }
        
        RebuildReservePlayers();
        CalculateTeamStrength();
        PersistIfReady();
    }

    public List<Player?> GetPitchPlayers()
    {
        return PitchSlots.Select(slot => slot.Player).ToList();
    }

    /// <summary>The bench of the match, players below the RESERVE line and those who cannot play are not part of it.</summary>
    public List<Player?> GetBenchPlayers()
    {
        return BenchSlots
            .OfType<PlayerCardViewModel>()
            .Take(BenchCutoffIndex)
            .Select(slot => slot.Player is { } player && CanPlay(player) ? player : null)
            .ToList();
    }

    

    private void RemovePlayer(PlayerCardViewModel? card)
    {
        if (card != null)
        {
            var removedPlayer = card.Player;
            card.Player = null;
            RebuildReservePlayers();
            AnalyzeFormation();
            CalculateTeamStrength();
            PersistIfReady();
        }
    }

    protected virtual void RebuildReservePlayers()
    {
        var assignedPlayerIds = new HashSet<int>();

        foreach (var slot in PitchSlots)
        {
            if (slot.Player != null)
            {
                assignedPlayerIds.Add(slot.Player.Id);
            }
        }

        foreach (var slot in BenchSlots.OfType<PlayerCardViewModel>())
        {
            if (slot.Player != null)
            {
                assignedPlayerIds.Add(slot.Player.Id);
            }
        }

        var unassignedPlayers = _team.Players
            .Where(p => !assignedPlayerIds.Contains(p.Id))
            .OrderBy(p => p.Position)
            .ThenByDescending(p => p.MainSkill)
            .ToList();

        ReservePlayers.Clear();
        foreach (var player in unassignedPlayers)
        {
            ReservePlayers.Add(new PlayerCardViewModel(player) { Location = DropZone.PlayerList, Competition = NextCompetition });
        }
    }

    private void ShowDetails(PlayerCardViewModel? card)
    {
        if (card?.Player != null)
        {
            ShowPlayerDetailsAction?.Invoke(card.Player);
        }
    }

    private void SetFormation(Formation newFormation, bool isInitialSetup = false)
    {
        SelectedFormation = newFormation;

        List<Player?> pitchPlayersToAssign = new();
        List<Player?> benchPlayersToAssign = new();

        if (isInitialSetup)
        {
            var availablePlayers = _team.Players.OrderByDescending(p => p.MainSkill).ToList();
            pitchPlayersToAssign = new List<Player?>(new Player?[11]); 
            
            for (int i = 0; i < newFormation.Slots.Count; i++)
            {
                var slot = newFormation.Slots[i];
                var targetPos = TacticalZoneMapper.ToPosition(slot.Zone);
                
                var bestFit = availablePlayers.FirstOrDefault(p => p.Position == targetPos);
                if (bestFit != null)
                {
                    pitchPlayersToAssign[i] = bestFit;
                    availablePlayers.Remove(bestFit);
                }
            }
            
            for (int i = 0; i < newFormation.Slots.Count; i++)
            {
                if (pitchPlayersToAssign[i] == null)
                {
                    var slot = newFormation.Slots[i];
                    if (slot.Zone == TacticalZone.Goalkeeper)
                    {
                        var gk = availablePlayers.FirstOrDefault(p => p.Position == Position.GK);
                        if (gk != null)
                        {
                            pitchPlayersToAssign[i] = gk;
                            availablePlayers.Remove(gk);
                        }
                    }
                    else
                    {
                        // The best on this position, not the strongest on another one
                        var targetPos = TacticalZoneMapper.ToPosition(slot.Zone);
                        var outfield = availablePlayers.Where(p => p.Position != Position.GK)
                            .OrderByDescending(p => p.CalculateMatchRating(targetPos)).FirstOrDefault();
                        if (outfield != null)
                        {
                            pitchPlayersToAssign[i] = outfield;
                            availablePlayers.Remove(outfield);
                        }
                    }
                }
            }
            
            benchPlayersToAssign = availablePlayers.Take(12).Select(p => (Player?)p).ToList();
        }
        else
        {
            pitchPlayersToAssign = PitchSlots.Select(s => s.Player).ToList();
            benchPlayersToAssign = BenchSlots.OfType<PlayerCardViewModel>().Select(s => s.Player).ToList();
        }

        SyncSlots(PitchSlots, newFormation.Slots, pitchPlayersToAssign, DropZone.Pitch);
        
        BenchSlots.Clear();
        for (int i = 0; i < 12; i++)
        {
            var vm = new PlayerCardViewModel(null) { Location = DropZone.BenchArea, Competition = NextCompetition };
            if (i < benchPlayersToAssign.Count) vm.Player = benchPlayersToAssign[i];
            BenchSlots.Add(vm);
        }
        
        if (BenchSlots.Count > BenchCutoffIndex)
        {
            BenchSlots.Insert(BenchCutoffIndex, new SeparatorViewModel());
        }

        RebuildReservePlayers();
        
        OnPropertyChanged(nameof(SelectedFormation));
        AnalyzeFormation();
        CalculateTeamStrength();
}

    private void SyncSlots(ObservableCollection<PlayerCardViewModel> existingSlots, 
                          List<FormationSlot> newSlots, 
                          List<Player?> availablePlayers,
                          DropZone location)
    {
        for (int i = 0; i < Math.Min(existingSlots.Count, newSlots.Count); i++)
        {
            var existing = existingSlots[i];
            var newSlot = newSlots[i];
            
            existing.Position = newSlot.Position;
            existing.Zone = newSlot.Zone;
            
            if (i < availablePlayers.Count)
            {
                existing.Player = availablePlayers[i];
            }
            else
            {
                existing.Player = null;
            }
        }
        
        for (int i = existingSlots.Count; i < newSlots.Count; i++)
        {
            var slot = newSlots[i];
            var vm = new PlayerCardViewModel(null, slot) { Location = location, Competition = NextCompetition };
            
            if (i < availablePlayers.Count)
            {
                vm.Player = availablePlayers[i];
            }
            
            existingSlots.Add(vm);
        }
        
        while (existingSlots.Count > newSlots.Count)
        {
            existingSlots.RemoveAt(existingSlots.Count - 1);
        }
    }

    /// <summary>The same players on the places that suit them best, used when another formation is chosen.</summary>
    private void ArrangePlayers()
    {
        var players = PitchSlots.Select(s => s.Player).OfType<Player>().ToList();
        // With an outfield player in goal the order of the places is safer
        if (players.All(p => p.Position != Position.GK)) return;
        var arranged = LineupPicker.GetBest(PitchSlots.Select(s => s.Zone).ToList(), players);
        for (int i = 0; i < arranged.Length; i++) PitchSlots[i].Player = arranged[i];
        // Only after all cards have their player: a card still changes its old one
        foreach (var slot in PitchSlots) slot.SyncAssignedPosition();
        AnalyzeFormation();
        CalculateTeamStrength();
    }

    partial void OnSelectedFormationChanged(Formation? value)
    {
        if (value != null && !_isAutoDetectingFormation)
        {
            if (value.Name == "Custom") return;
            SetFormation(value);
            // A saved lineup keeps its places
            if (!_isLoading) ArrangePlayers();
            PersistIfReady();
        }
    }

    /// <summary>Lets the match pause refuse moves that are not allowed in a running match.</summary>
    protected virtual bool CanDrop(Vector2? dropPosition) => true;

    private void Drop(Vector2? dropPosition)
    {
        if (DraggedItem == null) return;

        if (!CanDrop(dropPosition))
        {
            DraggedItem = null;
            DropTarget = null;
            return;
        }

        if (DraggedItem.Location == DropZone.PlayerList)
        {
            if (DropTarget is PlayerCardViewModel targetCard && targetCard.Location != DropZone.PlayerList)
            {
                var existingSlot = PitchSlots.FirstOrDefault(s => s.Player == DraggedItem.Player)
                                   ?? BenchSlots.OfType<PlayerCardViewModel>().FirstOrDefault(s => s.Player == DraggedItem.Player);

                if (existingSlot != null)
                {
                    existingSlot.Player = null;
                }

                targetCard.Player = DraggedItem.Player;
            }
        }
        else
        {
            if (CurrentDropZone == DropZone.PlayerList)
            {
                // On a player there: the two change places. The list is made anew below
                DraggedItem.Player = (DropTarget as PlayerCardViewModel)?.Player;
            }
            else if (DropTarget is PlayerCardViewModel targetCard)
            {

                
                
                var tempPlayer = DraggedItem.Player;
                if (targetCard.Player != null)
                {
                    DraggedItem.Player = targetCard.Player;
                    targetCard.Player = tempPlayer;
                }
                else
                {
                    targetCard.Player = tempPlayer;
                    DraggedItem.Player = null;
                }

            }
            else if (dropPosition.HasValue && DraggedItem.Location == DropZone.Pitch)
            {
                var pitchCoords = dropPosition.Value;
                var newZone = DetermineZone(pitchCoords);
                
                if (newZone.HasValue)
                {
                    DraggedItem.Position = pitchCoords;
                    DraggedItem.Zone = newZone.Value;
                }
            }
        }

        DraggedItem = null;
        DropTarget = null;

        RebuildReservePlayers();
        AnalyzeFormation();
        CalculateTeamStrength();
        DetectFormation();

        PersistIfReady();
    }


    private void PersistIfReady()
    {
        if (_isLoading) return;
        SaveFormation();
    }

    private FormationSaveData CreateSave() => new(
        SelectedFormation?.Name,
        PitchSlots.Select(s => new PlayerSlotData(s.Player?.Id, s.Position.X, s.Position.Y)).ToList(),
        BenchSlots.OfType<PlayerCardViewModel>().Select(s => s.Player?.Id).ToList(),
        _regular);

    protected virtual void SaveFormation()
    {
        try
        {
            var path = FormationSavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            var save = CreateSave();
            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(path, JsonSerializer.Serialize(save, options));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error saving formation: {ex.Message}");
        }
    }

    private bool LoadSavedFormation()
    {
        _isLoading = true;
        try
        {
            var path = FormationSavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            if (!File.Exists(path)) return false;

            var json = File.ReadAllText(path);
            var save = JsonSerializer.Deserialize<FormationSaveData>(json);
            if (save == null) return false;
            _regular = save.Regular;

            var formation = !string.IsNullOrWhiteSpace(save.FormationName)
                ? FindFormation(save.FormationName)
                : null;
            
            if (formation != null)
            {
                SetFormation(formation, false);
            }

            ApplySavedAssignments(save);

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error loading formation: {ex.Message}");
            return false;
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// Position from 0 to 1. Older lineups can contain 100 x 200 coordinates, those cards would be off the screen.
    /// </summary>
    private static Vector2 GetSavedPosition(PlayerSlotData slot) => slot.X > 1 || slot.Y > 1
        ? new Vector2(slot.X / PitchConstants.LogicalWidth, slot.Y / PitchConstants.LogicalHeight)
        : new Vector2(slot.X, slot.Y);

    private void ApplySavedAssignments(FormationSaveData save)
    {
        var playersById = _team.Players.ToDictionary(p => p.Id, p => p);

        // FIX: Handle Custom Formation / Empty PitchSlots
        if (PitchSlots.Count == 0 && save.PitchSlots.Count > 0)
        {
            // Recreate slots from save data
            foreach (var slotData in save.PitchSlots)
            {
                var vm = new PlayerCardViewModel(null) { Location = DropZone.Pitch, Competition = NextCompetition };
                vm.Position = GetSavedPosition(slotData);
                
                var newZone = DetermineZone(vm.Position);
                if (newZone.HasValue) vm.Zone = newZone.Value;
                
                vm.Player = (slotData.PlayerId.HasValue && playersById.TryGetValue(slotData.PlayerId.Value, out var p)) ? p : null;
                PitchSlots.Add(vm);
            }
        }
        else
        {
            // Update existing slots
            for (var i = 0; i < PitchSlots.Count && i < save.PitchSlots.Count; i++)
            {
                var slotData = save.PitchSlots[i];
                var slotVM = PitchSlots[i];
                
                var position = GetSavedPosition(slotData);
                // Not moved by the player: keep the zone of the formation, some slots are on the border of two zones
                bool isMoved = Vector2.Distance(position, slotVM.Position) > 0.001f;
                slotVM.Position = position;
                
                var newZone = isMoved ? DetermineZone(slotVM.Position) : null;
                if (newZone.HasValue) slotVM.Zone = newZone.Value;
                
                slotVM.Player = (slotData.PlayerId.HasValue && playersById.TryGetValue(slotData.PlayerId.Value, out var p)) ? p : null;
            }
        }

        // Clear and rebuild bench to match save
        BenchSlots.Clear();
        for (var i = 0; i < 12; i++)
        {
            var vm = new PlayerCardViewModel(null) { Location = DropZone.BenchArea, Competition = NextCompetition };
            if (i < save.BenchPlayerIds.Count)
            {
                var id = save.BenchPlayerIds[i];
                vm.Player = (id.HasValue && playersById.TryGetValue(id.Value, out var p)) ? p : null;
            }
            BenchSlots.Add(vm);
        }
        
        if (BenchSlots.Count > BenchCutoffIndex)
        {
            BenchSlots.Insert(BenchCutoffIndex, new SeparatorViewModel());
        }

        RebuildReservePlayers();
        AnalyzeFormation();
        CalculateTeamStrength();
        DetectFormation();
    }

    private void DetectFormation()
    {
        var currentZones = PitchSlots.Select(s => s.Zone).OrderBy(z => z).ToList();

        // The chosen one first: a saved formation can have the same zones as a normal one
        foreach (var formation in AvailableFormations.Concat(SavedFormations).OrderByDescending(f => f == SelectedFormation))
        {
            if (formation.Name == "Custom") continue;
            
            var formationZones = formation.Slots.Select(s => s.Zone).OrderBy(z => z).ToList();
            
            if (currentZones.SequenceEqual(formationZones))
            {
                if (SelectedFormation != formation) SelectWithoutChange(formation);
                return;
            }
        }
        
        var customFormation = AvailableFormations.FirstOrDefault(f => f.Name == "Custom");
        if (customFormation != null && SelectedFormation != customFormation) SelectWithoutChange(customFormation);
    }
    
    public void AnalyzeFormation()
    {
        UpdateUnavailable();
        UpdateLineupWarning();
        var playersOnPitch = PitchSlots.Where(s => s.Player != null).ToList();

        int defenders = playersOnPitch.Count(s => PlayerCardViewModel.DefenderZones.Contains(s.Zone));
        int defensiveMids = playersOnPitch.Count(s => PlayerCardViewModel.DefensiveMidfielderZones.Contains(s.Zone));
        int centralMids = playersOnPitch.Count(s => PlayerCardViewModel.CentralMidfielderZones.Contains(s.Zone));
        int attackingMids = playersOnPitch.Count(s => PlayerCardViewModel.AttackingMidfielderZones.Contains(s.Zone));
        int attackers = playersOnPitch.Count(s => PlayerCardViewModel.AttackerZones.Contains(s.Zone));

        if (defensiveMids > 0 && attackingMids > 0)
        {
            CurrentFormationName = $"{defenders}-{defensiveMids}-{centralMids}-{attackingMids}-{attackers}";
        }
        else if (defensiveMids > 0)
        {
            int otherMids = centralMids + attackingMids;
            CurrentFormationName = $"{defenders}-{defensiveMids}-{otherMids}-{attackers}";
        }
        else if (attackingMids > 0)
        {
            int otherMids = defensiveMids + centralMids;
            CurrentFormationName = $"{defenders}-{otherMids}-{attackingMids}-{attackers}";
        }
        else
        {
            CurrentFormationName = $"{defenders}-{centralMids}-{attackers}";
        }
    }

    protected void CalculateTeamStrength()
    {
        TeamStrength = PitchSlots
            .Where(s => s.Player != null)
            .Sum(s => s.Player!.PitchMatchRating);
        
        int Count = PitchSlots
            .Where(s => s.Player != null)
            .Count();
        
        CalculateTeamStats();
        OnLineupChanged?.Invoke();
    }

    public DropZone DetermineDropZone(Vector2 screenPos)
    {
        var mousePoint = new Point(screenPos.X, screenPos.Y);

        // 1. Zuerst die "einfachen" Pixel-Bereiche prüfen
        if (BenchBounds.Contains(mousePoint)) return DropZone.BenchArea;
        if (PlayerListBounds.Contains(mousePoint)) return DropZone.PlayerList;

        // 2. Jetzt die Pitch-Koordinaten berechnen (ohne Clamp!)
        var coords = ConvertScreenToCoordinates(screenPos);

        // [DEBUG_LOG] DetermineDropZone: Coords=({coords.X:F3}, {coords.Y:F3})
        //System.Diagnostics.Debug.WriteLine($"[DEBUG_LOG] DetermineDropZone: Coords=({coords.X:F3}, {coords.Y:F3})");

        // 3. Wenn die Werte zwischen 0 und 1 liegen, ist es der Pitch
        // Wir sind SEHR STRENG. Alles außerhalb von 0.0-1.0 ist KEINE Zone.
        if (coords.X >= 0f && coords.X <= 1.0f && coords.Y >= 0f && coords.Y <= 1.0f)
        {
            return DropZone.Pitch;
        }

        // 4. Wenn wir hier landen: Maus ist weder auf Bench, List, noch Pitch
        return DropZone.Invalid;
    }
    
    public void UpdateHover(Vector2 screenPos)
    {
        //Debug.WriteLine($"UpdateHover - screenPos RECEIVED: {screenPos.X}, {screenPos.Y}");
        
        // 1. Umrechnen in 0.0 - 1.0 (Normalisierung relativ zur grünen Fläche)
        //var coords = ConvertScreenToCoordinates(screenPos);
        //float normX = coords.X;
        //float normY = coords.Y;

        float normX = screenPos.X;
        float normY = screenPos.Y;
        
        //Debug.WriteLine($"UpdateHover: screenPos=({screenPos.X}, {screenPos.Y})");
        //Debug.WriteLine($"Converted to norm=({normX}, {normY})");

        // Debug.WriteLine($"PitchStartX: {PitchStartX}, PitchStartY: {PitchStartY}");
        // Debug.WriteLine($"PitchWidth: {PitchWidth}, PitchHeight: {PitchHeight}");
        // Debug.WriteLine($"ScreenPos: {screenPos.X}, {screenPos.Y}");
        
        // 2. DER INVALID-CHECK (Die Grenze)
        // Wir sind SEHR STRENG. Alles außerhalb von 0.0-1.0 ist KEINE Zone.
        if (normX < 0f || normX > 1.0f || normY < 0f || normY > 1.0f)
        {
            //Debug.WriteLine($"OUT OF PITCH RANGE");
            this.HoverZone = null; 
            return;
        }

        // 3. Zonen-Berechnung
        this.HoverZone = DetermineZone(new Vector2(normX, normY));
        if (this.HoverZone == TacticalZone.RightWinger)
        {
            
        }
        //Debug.WriteLine($"HoverZone={this.HoverZone}");
    }

    public Vector2 ConvertScreenToCoordinatesOld(Vector2 screenPoint)
    {
        var pitchX = ((screenPoint.X - PitchStartX) / PitchWidth) * PitchConstants.LogicalWidth;
        var pitchY = ((screenPoint.Y - PitchStartY) / PitchHeight) * PitchConstants.LogicalHeight;
        return new Vector2(Math.Clamp(pitchX, 0f, PitchConstants.LogicalWidth), Math.Clamp(pitchY, 0f, PitchConstants.LogicalHeight));
    }
    public Vector2 ConvertScreenToCoordinates(Vector2 screenPoint)
    {
   
        float relX = screenPoint.X - PitchStartX; 
        float relY = screenPoint.Y - PitchStartY;
        float normX = relX / PitchWidth;
        float normY = relY / PitchHeight;
   
        return new Vector2(normX, normY);
    }

    public TacticalZone? DetermineZoneOld(Vector2 position)
    {
        var point = new Point(position.X, position.Y);
        foreach (var zoneEntry in TacticalZoneConstants.Zones)
        {
            if (zoneEntry.Value.Contains(point.X, point.Y))
            {
                return zoneEntry.Key;
            }
        }
        return null;
    }
    
    public TacticalZone? DetermineZone(Vector2 position)
    {
        // SCHRITT 1: Wenn wir nicht auf dem Rasen sind, gibt es KEINE Zone. Punkt.
        if (position.X < 0f || position.X > 1.0f || position.Y < 0f || position.Y > 1.0f)
        {
            return null; 
        }

        // SCHRITT 2: Umrechnen auf deine 100 / 200 Logik
        float logicX = position.X * PitchConstants.LogicalWidth;
        float logicY = position.Y * PitchConstants.LogicalHeight;
        
        //Debug.WriteLine($"Checking position: logicX={logicX:F2}, logicY={logicY:F2}");
        //Debug.WriteLine($"position.X: {position.X}, logicX: {logicX}");

        // SCHRITT 3: Zones durchlaufen
        foreach (var entry in TacticalZoneConstants.Zones)
        {
            var rect = entry.Value;
            // WICHTIG: Wir prüfen alle 4 Seiten des Rechtecks
            // Wir nutzen eine winzige Toleranz von 0.001 um Fließkomma-Edge-Cases bei 100.0/200.0 zu fangen
            if (logicX >= (rect.X - 0.001f) && logicX <= (rect.X + rect.Width + 0.001f) &&
                logicY >= (rect.Y - 0.001f) && logicY <= (rect.Y + rect.Height + 0.001f))
            {
                return entry.Key; // Treffer!
            }
        }

        return null;
    }
    
    public void UpdateScreenCoordinates(float pitchStartX, float pitchStartY, float pitchWidth, float pitchHeight, float screenHeight)
    {
        PitchStartX = pitchStartX;
        PitchStartY = pitchStartY;
        PitchWidth = pitchWidth;
        PitchHeight = pitchHeight;
        ScreenHeight = screenHeight;
    }

    private sealed record FormationSaveData(
        string? FormationName,
        List<PlayerSlotData> PitchSlots, // FIX: Use PlayerSlotData
        List<int?> BenchPlayerIds,
        FormationSaveData? Regular = null);
    
    private void CalculateTeamStats()
    {
        var pitchPlayers = PitchSlots.Where(s => s.Player != null).Select(s => s.Player!).ToList();
    
        TotalPlayersOnPitch = pitchPlayers.Count;
    
        if (pitchPlayers.Any())
        {
            AverageCondition = pitchPlayers.Average(p => p.Condition);
            AverageFreshness = pitchPlayers.Average(p => p.Freshness);
            AverageForm = pitchPlayers.Average(p => p.Form);
        }
        else
        {
            AverageCondition = 0;
            AverageFreshness = 0;
            AverageForm = 0;
        }
    }

}
