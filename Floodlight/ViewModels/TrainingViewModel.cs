using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class SeasonWeek : ObservableObject
{
    public int WeekNumber { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string DateRange => $"{StartDate:dd.MM} - {EndDate:dd.MM}";
    
    [ObservableProperty] private TrainingPreset? _assignedPreset;
    [ObservableProperty] private bool _isCurrentWeek;
    // The preset is a suggestion, the player has not chosen anything
    public bool IsAutomatic { get; set; } = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpponentName), nameof(MatchTypeColor))]
    private bool _hasMatch;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpponentName))]
    private string _matchInfo = "";
    
    // For backward compatibility with XAML bindings
    public string OpponentName => HasMatch ? MatchInfo : Tr.T("No Match");
    public string MatchTypeColor => HasMatch ? "#e74c3c" : "Transparent";
    [ObservableProperty] private bool _isHomeMatch;
}

public partial class TrainingSlotViewModel : ViewModelBase
{
    [ObservableProperty] private string? _type;
    [ObservableProperty] private string? _iconPath;
    
    // Add properties for custom match day display
    [ObservableProperty] private string? _customDisplayText;
    [ObservableProperty] private string? _customColor;
    // Only for a match, a click shows the opponent
    public TrainingDayViewModel? MatchDay { get; init; }
    
    public string? DisplayText => !string.IsNullOrEmpty(CustomDisplayText) 
        ? CustomDisplayText 
        : (!string.IsNullOrEmpty(Type)
            ? Strings.ResourceManager.GetString($"Training_{Type}", Strings.Culture) ?? Type
            : Strings.ResourceManager.GetString("Training_Free", Strings.Culture) ?? "Free");
    
    public string Color => !string.IsNullOrEmpty(CustomColor) 
        ? CustomColor 
        : (!string.IsNullOrEmpty(Type) ? GetColorForType(Type) : "#E0E0E0");
    
    partial void OnTypeChanged(string? value)
    {
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(Color));
        
        if (value == "MatchDay")
        {
            // Match day uses special icon
            IconPath = Path.Combine(PathService.TrainigTypesFolderPath, "MatchDay.png");
        }
        else if (!string.IsNullOrEmpty(value))
        {
            string iconPath = Path.Combine(PathService.TrainigTypesFolderPath, $"{value}.png");
            if (File.Exists(iconPath))
                IconPath = iconPath;
        }
    }
    
    // Add property change handlers for custom properties
    partial void OnCustomDisplayTextChanged(string? value)
    {
        OnPropertyChanged(nameof(DisplayText));
    }
    
    partial void OnCustomColorChanged(string? value)
    {
        OnPropertyChanged(nameof(Color));
    }
    
    // Add Refresh() method
    public void Refresh()
    {
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(Color));
    }
    
    // Add MatchDay to the color switch
    public static string GetColorForType(string type)
    {
        return type switch
        {
            "MatchDay" => "#e74c3c", // Red color for match days
            
            "LightFitness" or "HardFitness" or "BrutalFitness" or
                "Strength" or "Cycling" or "RelayRace" or
                "PunishmentTraining" or "ForestRun" or "CircuitTraining" => "#FFCDD2",
            
            "SoloRun" or "Technique" or "Penalties" or
                "Crossing" or "SoccerTennis" or "Heading" or
                "Passing" or "Shooting" or "GoalkeeperTraining" => "#BBDEFB",
            
            "OffsideTrap" or "CounterOffside" or "Corners" or
                "ThrowIns" or "FreeKicks" or "Pressing" or
                "SecondaryPositions" or "Sprints" or "Tackling" or
                "PracticeMatch" or "Overload" or "OneVSOne" => "#C8E6C9",
            
            "Free" or "FiveVSTwo" or "Gymnastics" or
                "Swimming" or "Walking" or "Relaxation" or
                "Massage" => "#FFF9C4",
            
            "Appealing" or "DiscussionCircle" => "#E1BEE7",
            
            "IntentionalHandball" or "Diving" or "HiddenFouls" => "#CFD8DC",
            
            "TeamOuting" => "#FFCC80",
            
            _ => "#FFFFFF"
        };
    }
}



// public partial class TrainingSlotViewModel : ViewModelBase
// {
//     [ObservableProperty] private string? _type;
//
//     [ObservableProperty] private string? _iconPath;
//
//     public string? DisplayText => !string.IsNullOrEmpty(Type)
//         ? Strings.ResourceManager.GetString($"Training_{Type}", Strings.Culture) ?? Type
//         : Strings.ResourceManager.GetString("Training_Free", Strings.Culture) ?? "Free";
//
//     public string Color => !string.IsNullOrEmpty(Type) ? GetColorForType(Type) : "#E0E0E0";
//
//     partial void OnTypeChanged(string? value)
//     {
//         OnPropertyChanged(nameof(DisplayText));
//         OnPropertyChanged(nameof(Color));
//         
//         if (value == "MatchDay")
//         {
//             // Match day uses special icon
//             IconPath = Path.Combine(PathService.TrainigTypesFolderPath, "MatchDay.png");
//         }
//         else if (!string.IsNullOrEmpty(value))
//         {
//             string iconPath = Path.Combine(PathService.TrainigTypesFolderPath, $"{value}.png");
//             if (File.Exists(iconPath))
//                 IconPath = iconPath;
//         }
//     }
//
//     public void Refresh()
//     {
//         OnPropertyChanged(nameof(DisplayText));
//     }
//
//     public static string GetColorForType(string type)
//     {
//         // For now, we can still use some hardcoded mapping or logic based on the type name
//         // Ideally, this should come from the Category in the JSON.
//
//         return type switch
//         {
//             "LightFitness" or "HardFitness" or "BrutalFitness" or
//                 "Strength" or "Cycling" or "RelayRace" or
//                 "PunishmentTraining" or "ForestRun" or "CircuitTraining" => "#FFCDD2",
//
//             "SoloRun" or "Technique" or "Penalties" or
//                 "Crossing" or "SoccerTennis" or "Heading" or
//                 "Passing" or "Shooting" or "GoalkeeperTraining" => "#BBDEFB",
//
//             "OffsideTrap" or "CounterOffside" or "Corners" or
//                 "ThrowIns" or "FreeKicks" or "Pressing" or
//                 "SecondaryPositions" or "Sprints" or "Tackling" or
//                 "PracticeMatch" or "Overload" or "OneVSOne" => "#C8E6C9",
//
//             "Free" or "FiveVSTwo" or "Gymnastics" or
//                 "Swimming" or "Walking" or "Relaxation" or
//                 "Massage" => "#FFF9C4",
//
//             "Appealing" or "DiscussionCircle" => "#E1BEE7",
//
//             "IntentionalHandball" or "Diving" or "HiddenFouls" => "#CFD8DC",
//
//             "TeamOuting" => "#FFCC80",
//
//             _ => "#FFFFFF"
//         };
//     }
// }

public partial class TrainingDayViewModel : ViewModelBase
{
    public string DayResourceKey { get; }

    [ObservableProperty] private string _dayName;

    [ObservableProperty] private string _trainingSummary = string.Empty;
    [ObservableProperty] private string _event1 = string.Empty;
    [ObservableProperty] private string _event2 = string.Empty;
    
    
    [ObservableProperty] private bool _isMatchDay;
    [ObservableProperty] private string _matchOpponent = "";
    [ObservableProperty] private bool _isHomeMatch;
    
    partial void OnIsMatchDayChanged(bool value) => OnPropertyChanged(nameof(DisplaySlots));
    partial void OnMatchOpponentChanged(string value) => OnPropertyChanged(nameof(DisplaySlots));
    partial void OnIsHomeMatchChanged(bool value) => OnPropertyChanged(nameof(DisplaySlots));

    
    // Opponent of a match day
    public Team? Opponent { get; set; }

    public ObservableCollection<TrainingSlotViewModel> Slots { get; } = new();
    
    public ObservableCollection<TrainingSlotViewModel> DisplaySlots 
    { 
        get
        {
            if (IsMatchDay)
            {
                // Create one special match slot with custom properties
                var matchSlot = new TrainingSlotViewModel
                {
                    Type = "MatchDay",
                    CustomDisplayText = Tr.F($"⚽ {(IsHomeMatch ? Tr.T("vs") : Tr.T("at"))} {MatchOpponent}"),
                    CustomColor = "#e74c3c",
                    MatchDay = this
                };
                return new ObservableCollection<TrainingSlotViewModel> { matchSlot };
            }
            return Slots;
        }
    }

    
    public TrainingDayViewModel(string dayResourceKey)
    {
        DayResourceKey = dayResourceKey;
        UpdateDayName();

        for (int i = 0; i < 4; i++)
        {
            Slots.Add(new TrainingSlotViewModel());
        }
    }

    public void UpdateDayName()
    {
        DayName = Strings.ResourceManager.GetString(DayResourceKey, Strings.Culture) ?? DayResourceKey;
    }

    public void Refresh()
    {
        UpdateDayName();
        foreach (var slot in Slots)
        {
            slot.Refresh();
        }
    }
}

public class TrainingCategoryViewModel
{
    public string? Name { get; set; }
    public List<TrainingTypeItem> Items { get; set; } = new();
}

public class TrainingTypeItem
{
    public string Type { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    // What it is good for
    public string Effect { get; set; } = string.Empty;
    public bool HasEffect => Effect != "";

    public string Name => !string.IsNullOrEmpty(DisplayName)
        ? DisplayName
        : (Strings.ResourceManager.GetString($"Training_{Type}", Strings.Culture) ?? Type);

    public string IconPath => File.Exists($"{PathService.TrainigTypesFolderPath}/{Type}.png")
        ? $"{PathService.TrainigTypesFolderPath}/{Type}.png"
        : $"{PathService.TrainigTypesFolderPath}/Free.png";

    public string ColorHex => TrainingSlotViewModel.GetColorForType(Type);
    public string Color => ColorHex;
}

public partial class TrainingViewModel : ViewModelBase, IRecipient<LanguageChangedMessage>
{
    public ObservableCollection<TrainingDayViewModel> Week { get; } = new();
    public ObservableCollection<TrainingPreset> Presets { get; } = new();
    public ObservableCollection<TrainingCategoryViewModel> AllTrainingTypes { get; } = new();

    public ObservableCollection<SeasonWeek> SeasonWeeks { get; } = new();

    // The present lineup, all values are about these players
    public Func<MatchSquad>? GetLineup { get; set; }
    [ObservableProperty] private List<TrainingValue> _teamValues = new();
    [ObservableProperty] private List<TrainingValue> _skillValues = new();
    [ObservableProperty] private string _advice = string.Empty;

    /// <summary>How good the lineup is and what to train.</summary>
    public void ShowValues()
    {
        if (GetLineup?.Invoke() is not { Formation: not null } lineup) return;
        TeamValues = TrainingOverview.GetTeamValues(lineup, _trainingDefinitions);
        SkillValues = TrainingOverview.GetSkillValues(lineup, _trainingDefinitions);
        Advice = TrainingOverview.GetAdvice(lineup, _trainingDefinitions);
    }

    [ObservableProperty] private TrainingPreset? _selectedPreset;

    [ObservableProperty] private SeasonWeek? _selectedSeasonWeek;

    [ObservableProperty] private bool _isSelectorVisible;

    [ObservableProperty] private TrainingSlotViewModel? _currentSelectedSlot;

    [ObservableProperty] private bool _isSimulationVisible;

    [ObservableProperty] private string _currentSimulationDay = string.Empty;

    [ObservableProperty] private int _currentSimulationDayIndex = -1;

    [ObservableProperty] private int _currentSimulationUnit = 0;

    [ObservableProperty] private string _currentSimulationActivity = string.Empty;
    
    [ObservableProperty] private bool _isMatchDay;
    [ObservableProperty] private string _matchOpponent = "";
    [ObservableProperty] private bool _isHomeMatch;
    
    public string MatchDisplayText => IsMatchDay 
        ? Tr.F($"⚽ MATCH: {(IsHomeMatch ? Tr.T("vs") : Tr.T("at"))} {MatchOpponent}")
        : "";

    public string SeasonText => _gameWorld != null
        ? Tr.F($"SEASON {_gameWorld.PreSeasonStartDate.Year}/{(_gameWorld.PreSeasonStartDate.Year + 1) % 100:00}")
        : "";
    public string TeamName => _team?.Name ?? "";

    private List<TrainingTypeDefinition> _trainingDefinitions = new();
    private readonly Team? _team;
    private readonly GameWorld? _gameWorld;
    private readonly CalendarViewModel _calendarViewModel;

    public ICommand OpenSelectorCommand { get; }
    public ICommand ApplyTrainingCommand { get; }
    public ICommand CloseSelectorCommand { get; }
    public ICommand StartSimulationCommand { get; }

    // Own page for the players instead of the plan of the week
    public IndividualTrainingViewModel? Individual { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPlanVisible))] private bool _isIndividualVisible;
    // Trainers and helpers, also an own page
    public StaffViewModel? Staff { get; init; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPlanVisible))] private bool _isStaffVisible;

    [RelayCommand]
    private void ToggleStaff()
    {
        IsStaffVisible = !IsStaffVisible;
        Staff?.OnActivated();
    }

    // Food, curfew and detective
    public HouseRulesViewModel? House { get; init; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPlanVisible))] private bool _isHouseVisible;

    public const string PlanPage = "Plan";
    public const string IndividualPage = "Individual";
    public const string StaffPage = "Staff";
    public const string HousePage = "House";

    [RelayCommand]
    private void ShowPage(string? page)
    {
        IsIndividualVisible = page == IndividualPage;
        IsStaffVisible = page == StaffPage;
        IsHouseVisible = page == HousePage;
        if (IsIndividualVisible) Individual?.Open();
        if (IsStaffVisible) Staff?.OnActivated();
        if (IsHouseVisible) House?.Refresh();
    }

    // The other pages show the background, the plan must not shine through
    public bool IsPlanVisible => !IsIndividualVisible && !IsStaffVisible && !IsHouseVisible;

    [RelayCommand]
    private void ToggleHouse()
    {
        IsHouseVisible = !IsHouseVisible;
        House?.Refresh();
    }

    // Change in percent as a factor
    private double GetStaffFactor(StaffPost post) => 1 + (Staff?.Manager.GetEffect(post) ?? 0) / 100;

    // News about learned skills
    public Action<string>? OnNews { get; set; }

    [RelayCommand]
    private void ToggleIndividual()
    {
        IsIndividualVisible = !IsIndividualVisible;
        Individual?.Refresh();
    }

    // Opponent of the selected week, a click on a match shows another one
    [ObservableProperty] private string _opponentTitle = string.Empty;
    [ObservableProperty] private string _opponentText = string.Empty;
    [ObservableProperty] private Team? _shownOpponent;

    public TrainingViewModel()
    {
        
        InitializeWeek();
        InitializeTrainingTypes(); // Load from JSON first
        LoadPresets();
        InitializeSeasonWeeks();

        OpenSelectorCommand = new RelayCommand<TrainingSlotViewModel>(OpenSelector);
        ApplyTrainingCommand = new RelayCommand<string>(ApplyTraining);
        CloseSelectorCommand = new RelayCommand(() => IsSelectorVisible = false);
        StartSimulationCommand = new RelayCommand(StartSimulation);

        WeakReferenceMessenger.Default.Register(this);
    }

    public TrainingViewModel(Team team, GameWorld gameWorld, CalendarViewModel calendarViewModel) : this()
    {
        _team = team;
        _gameWorld = gameWorld;
        _calendarViewModel = calendarViewModel;
    
        Individual = new IndividualTrainingViewModel(team, gameWorld, () => IsIndividualVisible = false);

        // Re-initialize with real data
        InitializeSeasonWeeks();
    }

    private async void StartSimulation()
    {
        // IsSimulationVisible = true;
        //
        // // Snapshot stats
        // var snapshot = new Dictionary<int, (double Cond, double Fresh, double Form, double Moti)>();
        // if (_team != null)
        // {
        //     Console.WriteLine("\n=== SNAPSHOT AT START ===");
        //     foreach (var p in _team.Players)
        //     {
        //         snapshot[p.Id] = (p.Condition, p.Freshness, p.Form, p.Motivation);
        //         Console.WriteLine(
        //             $"{p.ShortName} | Fresh:{p.Freshness} | Form:{p.Form} | Cond:{p.Condition} | Moti:{p.Motivation}");
        //     }
        // }
        //
        // for (int dayIdx = 0; dayIdx < Week.Count; dayIdx++)
        // {
        //     var day = Week[dayIdx];
        //     CurrentSimulationDay = day.DayName;
        //     CurrentSimulationDayIndex = dayIdx;
        //     day.IsHighlighted = true;
        //
        //     bool isGameDay = day.Slots.Any(s => s.Type == "Game");
        //     bool isFullRestDay = !isGameDay && day.Slots.All(s => s.Type == "Free");
        //     if (isGameDay)
        //     {
        //         // Ignore all other slots, just apply the game
        //         ApplyTrainingEffects("Game");
        //
        //         // Then apply result — you'll need to pass in the actual result later
        //         // For now simulate a random result for testing
        //         var result = MatchResult.Win; // or Draw, Loss
        //         ApplyMatchResult(result);
        //     }
        //     else if (isFullRestDay)
        //     {
        //         foreach (var player in _team.Players)
        //         {
        //             player.Freshness = Math.Round(Math.Clamp(player.Freshness + 8.0, 0, 100), 2);
        //             player.Motivation = Math.Round(Math.Clamp(player.Motivation + 1.0, 0, 100), 2);
        //         }
        //     }
        //     else
        //     {
        //         for (int i = 0; i < day.Slots.Count; i++)
        //         {
        //             CurrentSimulationUnit = i + 1;
        //             var slot = day.Slots[i];
        //             CurrentSimulationActivity = slot.DisplayText;
        //
        //             // Highlight the slot or something?
        //             // For now just wait
        //             await System.Threading.Tasks.Task.Delay(50);
        //
        //             // Here we would apply the training effects
        //             ApplyTrainingEffects(slot.Type);
        //         }
        //     }
        //
        //
        //     ApplyDailyRecovery();
        //
        //     // Increment the game world day after each training day
        //     if (_gameWorld != null)
        //     {
        //         _gameWorld.CurrentDate = _gameWorld.CurrentDate.AddDays(1);
        //     }
        //
        //     day.IsHighlighted = false;
        // }
        //
        // // Print Comparison
        // if (_team != null)
        // {
        //     Console.WriteLine("\n=== TRAINING WEEK RESULTS ===");
        //     Console.WriteLine($"{"Name",-20} | {"Cond",-10} | {"Fresh",-10} | {"Form",-10} | {"Moti",-10}");
        //     Console.WriteLine(new string('-', 70));
        //
        //     foreach (var p in _team.Players.Take(10)) // Show top 10 for brevity
        //     {
        //         if (snapshot.TryGetValue(p.Id, out var old))
        //         {
        //             string condDiff = FormatDiff(p.Condition - old.Cond);
        //             string freshDiff = FormatDiff(p.Freshness - old.Fresh);
        //             string formDiff = FormatDiff(p.Form - old.Form);
        //             string motiDiff = FormatDiff(p.Motivation - old.Moti);
        //
        //             Console.WriteLine(
        //                 $"{p.ShortName,-20} | {p.Condition,3} ({condDiff}) | {p.Freshness,3} ({freshDiff}) | {p.Form,3} ({formDiff}) | {p.Motivation,3} ({motiDiff})");
        //         }
        //     }
        //
        //     Console.WriteLine("=============================\n");
        // }
        //
        // IsSimulationVisible = false;
        // CurrentSimulationDayIndex = -1;
    }
    
    private void UpdateWeekMatchInfo()
    {
        if (_gameWorld == null || _calendarViewModel == null || _team == null || SelectedSeasonWeek == null) return;
    
        DateTime weekStartDate = SelectedSeasonWeek.StartDate;
        for (int i = 0; i < Week.Count; i++)
        {
            var day = Week[i];
            DateTime dayDate = weekStartDate.AddDays(i);
            var matchInfo = GetMatchForDate(dayDate);
        
            day.Opponent = GetOpponent(dayDate);
            day.IsMatchDay = matchInfo.HasMatch;
            day.MatchOpponent = matchInfo.OpponentName;
            day.IsHomeMatch = matchInfo.IsHome;
        }
        ShowOpponent(Week.FirstOrDefault(d => d.Opponent != null));
    }

    
    public async Task SimulateDay(TrainingDayViewModel day)
    {
        bool isGameDay = day.Slots.Any(s => s.Type == "Game");
        bool isFullRestDay = !isGameDay && day.Slots.All(s => s.Type == "Free" || string.IsNullOrEmpty(s.Type));

        if (isGameDay)
        {
            ApplyTrainingEffects("Game");
        }
        else if (isFullRestDay)
        {
            foreach (var player in _team.Players)
            {
                player.Freshness = Math.Round(Math.Clamp(player.Freshness + 8.0, 0, 100), 2);
                player.Motivation = Math.Round(Math.Clamp(player.Motivation + 0.5, 0, 100), 2);
            }
        }
        else
        {
            for (int i = 0; i < day.Slots.Count; i++)
            {
                CurrentSimulationUnit = i + 1;
                CurrentSimulationActivity = day.Slots[i].DisplayText;
                ApplyTrainingEffects(day.Slots[i].Type);
            }
            // Only so long that the day can be seen
            await Task.Delay(50);
            foreach (var player in _team.Players.Where(p => p.InjuryDaysRemaining == 0 && _gameWorld!.TransferState.Training.Get(p) is
                         { HasExtraShift: true, Intensity: not TrainingIntensity.Rebuild }))
                IndividualTraining.WorkExtraShift(player, _gameWorld!.TransferState.Training.Get(player).IsShiftFair);
        }

        //await ApplyDailyRecovery();

        if (_gameWorld != null)
            _gameWorld.CurrentDate = _gameWorld.CurrentDate.AddDays(1);
    }

    public async Task ApplyDailyRecovery()
    {
        if (_team == null) return;

        _gameWorld?.TransferState.Training.Drill.Fade();
        // A good doctor sometimes saves a day, a bad one loses one
        double doctor = (Staff?.Manager.GetEffect(StaffPost.Doctor) ?? 0) / 100;
        foreach (var player in _team.Players.Where(p => p.InjuryDaysRemaining > 1 && Random.Shared.NextDouble() < Math.Abs(doctor)))
            player.InjuryDaysRemaining -= Math.Sign(doctor);
        PlayerAvailability.Heal(_team, 1);
        foreach (var player in _team.Players)
        {
            bool isLazy = player.Property1 == PlayerProperty.Lazy || player.Property2 == PlayerProperty.Lazy;
            bool isFighter = player.Property1 == PlayerProperty.Fighter || player.Property2 == PlayerProperty.Fighter;

            // Base nightly sleep recovery
            // The more tired a player is, the more a night brings. Otherwise one hard week could never be made up for
            double freshnessRecovery = 5.0 + (100 - player.Freshness) * 0.08 + (Staff?.Manager.GetEffect(StaffPost.Physio) ?? 0)
                + (House?.Manager.GetFreshness() ?? 0);

            // Lazy players rest better (they were slacking anyway)
            // Fighters push through tiredness and sleep restlessly
            if (isLazy) freshnessRecovery += 0.5;
            if (isFighter) freshnessRecovery -= 1.0;

            player.Freshness = Math.Round(Math.Clamp(player.Freshness + freshnessRecovery, 0, 100), 2);

            // Without training the condition gets lost slowly
            player.Condition = Math.Round(player.Condition * (1 - ConditionLoss * (House?.Manager.GetConditionLoss() ?? 1)), 2);

            // Good and bad days fade: form and motivation return to normal
            PlayerFitness.ApplyDrift(player);
        }
    }

    private string FormatDiff(double diff)
    {
        if ((int)diff > 0) return $"+{(int)diff}";
        if ((int)diff < 0) return $"{(int)diff}";
        return " 0";
    }

    // The values in TrainingTypes.json are made for units, a season has about 700 of them
    private const double FormScale = 0.1;
    private const double MotivationScale = 0.15;
    private const double SkillScale = 4.0;
    private const double ConditionLoss = 0.015;
    // Chance of an injury per unit and point of InjuryRisk
    private const double InjuryScale = 0.0003;

    /// <summary>0 if the player cannot learn the skill, 1 for an average player without special skills.</summary>
    private double GetLearningRate(Player player, SkillType skill)
    {
        // Only skills of the own position, so goalkeeper training does nothing for a striker
        if (!SkillCatalog.GetSkills(player.Position).Contains(skill)) return 0;
        // Computer teams have no higher levels either
        if (player.HasSkill(skill)) return 0;
        // Without a focus nobody forgets a skill for another one
        if (IndividualTraining.IsFull(player) && !player.HasWeakness(skill)) return 0;
        return GetLearningRate(player, player.HasWeakness(skill));
    }

    private double GetLearningRate(Player player, bool isWeakness)
    {
        int age = player.GetAge(_gameWorld?.CurrentDate ?? DateTime.Today);
        double rate = age <= 21 ? 1.5 : age <= 25 ? 1.2 : age <= 29 ? 0.8 : 0.4;
        rate *= 1 + 0.2 * (_gameWorld?.TransferState.Career.Skills.GetEffect(ManagerSkill.Training) ?? 0);
        // To get rid of a weakness is not harder for good players
        if (isWeakness) return rate;
        // One for another is easier than one more
        return rate / (IndividualTraining.IsFull(player) ? 2 : 1 + player.Skills.Count(s => s.Level > 0));
    }

    private void ApplyTrainingEffects(string trainingType)
    {
        if (_team == null || string.IsNullOrEmpty(trainingType)) return; // removed "Free" exception

        var definition = _trainingDefinitions.FirstOrDefault(d => d.Type == trainingType);
        if (definition == null) return;

        var plan = _gameWorld!.TransferState.Training;
        bool isTraining = trainingType is not ("Free" or "Game");
        plan.Drill.Train(trainingType);
        foreach (var player in _team.Players)
        {
            var intensity = isTraining ? IndividualTraining.GetIntensity(plan, player, _gameWorld.CurrentDate).Intensity : TrainingIntensity.Medium;
            if (intensity == TrainingIntensity.Rebuild)
            {
                IndividualTraining.Rebuild(player);
                continue;
            }
            // Injured players do not train
            if (player.InjuryDaysRemaining > 0) continue;
            double load = IndividualTraining.GetLoad(intensity);
            // Tired players get injured more often
            double injuryRisk = definition.BaseEffects.InjuryRisk * InjuryScale * load * (1 + Math.Max(0, 70 - player.Freshness) / 20)
                * (1 - (Staff?.Manager.GetInjuryEffect() ?? 0) / 100) * (1 - _team.GroundsSafety / 100);
            if (Random.Shared.NextDouble() < injuryRisk)
            {
                player.InjuryDaysRemaining = MatchIncidents.RollInjury().Days;
                continue;
            }

            bool isLazy = player.Property1 == PlayerProperty.Lazy || player.Property2 == PlayerProperty.Lazy;
            bool isFighter = player.Property1 == PlayerProperty.Fighter || player.Property2 == PlayerProperty.Fighter;

            double learning = GetStaffFactor(StaffPost.Assistant) * (player.Position == Position.GK ? GetStaffFactor(StaffPost.Keeper) : 1) * (1 + _team.GroundsTraining / 100);
            double efficiency = 1.0;
            if (isFighter) efficiency = 1.1;
            if (isLazy) efficiency = 0.8;

            // Check if any CharacterReaction applies and grab multipliers
            double freshnessMultiplier = 1.0;
            double skillMultiplier = 1.0;

            // Console.WriteLine($"{player.ShortName} | P1:{player.Property1} P2:{player.Property2} | Efficiency:{efficiency}");

            if (definition.CharacterReactions != null)
            {
                foreach (var reaction in definition.CharacterReactions)
                {
                    bool applies = (reaction.Property.HasValue &&
                                    (player.Property1 == reaction.Property || player.Property2 == reaction.Property)) ||
                                   (reaction.Character.HasValue &&
                                    (player.Character1 == reaction.Character ||
                                     player.Character2 == reaction.Character));

                    if (!applies) continue;

                    if (reaction.FreshnessMultiplier.HasValue)
                        freshnessMultiplier = reaction.FreshnessMultiplier.Value;

                    if (reaction.SkillMultiplier.HasValue)
                        skillMultiplier = reaction.SkillMultiplier.Value;
                }
            }

            // Stat change helper
            double CalculateStatChange(double currentVal, double baseChange)
            {
                double finalChange = baseChange;

                if (baseChange > 0)
                    finalChange *= efficiency;
                // Removed lazy freshness loss reduction here — recovery function handles that bonus already

                return Math.Round(Math.Clamp(currentVal + finalChange, 0, 100), 2);
            }

            // The fitter a player is, the less another unit brings
            double conditionShare = definition.BaseEffects.Condition > 0 ? Math.Min(1.0, (100 - player.Condition) / 50.0) : 1.0;
            // Nobody gets into form when tired, and training alone does not bring the best form
            double formShare = definition.BaseEffects.Form > 0
                ? player.Freshness / 100.0 * Math.Clamp((PlayerFitness.MaxForm - player.Form) / PlayerFitness.NeutralForm, 0, 1)
                : 1.0;

            player.Condition = CalculateStatChange(player.Condition, definition.BaseEffects.Condition * conditionShare
                * (definition.BaseEffects.Condition > 0 ? load * GetStaffFactor(StaffPost.Fitness) : 1));
            player.Form = Math.Min(PlayerFitness.MaxForm,
                CalculateStatChange(player.Form, definition.BaseEffects.Form * formShare * FormScale));
            player.Motivation = CalculateStatChange(player.Motivation, definition.BaseEffects.Motivation * MotivationScale);

            // Freshness uses its own multiplier from CharacterReactions
            double freshnessChange = definition.BaseEffects.Freshness * freshnessMultiplier * (definition.BaseEffects.Freshness < 0 ? load : 1);
            player.Freshness = Math.Round(Math.Clamp(player.Freshness + freshnessChange, 0, 100), 2);

            // Skill gains
            var focus = isTraining ? plan.Get(player).Focus : null;
            var gains = new Dictionary<SkillType, double>(definition.SkillGains ?? new());
            if (focus is { } wanted && !player.HasSkill(wanted))
                gains[wanted] = IndividualTraining.GetFocusGain(plan, _team, wanted, Math.Max(0, gains.GetValueOrDefault(wanted)));
            {
                foreach (var skillGain in gains)
                {
                    double gain = skillGain.Value * (skillGain.Value > 0 ? learning : 1) * efficiency * skillMultiplier * SkillScale * IndividualTraining.GetLearning(intensity)
                        * (skillGain.Key == focus && !player.HasSkill(skillGain.Key) ? GetLearningRate(player, player.HasWeakness(skillGain.Key)) : GetLearningRate(player, skillGain.Key));
                    if (gain == 0) continue;

                    var playerSkill = player.Skills.FirstOrDefault(s => s.Type == skillGain.Key);
                    if (playerSkill == null)
                    {
                        playerSkill = new PlayerSkill
                        {
                            Type = skillGain.Key,
                            Level = 0,
                            Progress = 0,
                            PlayerId = player.Id
                        };
                        player.Skills.Add(playerSkill);
                    }

                    playerSkill.Progress = Math.Max(0, playerSkill.Progress + gain);

                    while (playerSkill.Progress >= 100.0)
                    {
                        playerSkill.Level++;
                        playerSkill.Progress -= 100.0;
                        var forgotten = playerSkill.Level > 0 ? IndividualTraining.GetForgotten(plan, player, playerSkill.Type) : null;
                        if (forgotten != null)
                        {
                            (forgotten.Level, forgotten.Progress) = (0, 0);
                            plan.Get(player).Forget = null;
                        }
                        if (playerSkill.Type == focus)
                        {
                            plan.Get(player).Focus = null;
                            OnNews?.Invoke(forgotten != null ? Tr.F($"{player.ShortName} has learned something new: {Tr.Name(playerSkill.Type)}. {Tr.Name(forgotten.Type)} is no longer a strength.")
                                : playerSkill.Level > 0 ? Tr.F($"{player.ShortName} has learned something new: {Tr.Name(playerSkill.Type)}.")
                                : Tr.F($"{player.ShortName} has got rid of a weakness: {Tr.Name(playerSkill.Type)}."));
                        }
                    }
                }
            }

            // Another position
            if (isTraining && plan.Get(player) is { NewPosition: { } position } own)
            {
                double percent = IndividualTraining.GetPositionGain(plan, _team, player, position, trainingType) * GetLearningRate(player, true)
                    * learning * efficiency * skillMultiplier * IndividualTraining.GetLearning(intensity);
                if (IndividualTraining.LearnPosition(player, own, percent))
                    OnNews?.Invoke(Tr.F($"{player.ShortName} has learned a new position: {Tr.Short(position)}."));
            }

            // Motivation overrides from CharacterReactions (applied after base motivation change)
            if (definition.CharacterReactions != null)
            {
                foreach (var reaction in definition.CharacterReactions)
                {
                    bool applies = (reaction.Property.HasValue &&
                                    (player.Property1 == reaction.Property || player.Property2 == reaction.Property)) ||
                                   (reaction.Character.HasValue &&
                                    (player.Character1 == reaction.Character ||
                                     player.Character2 == reaction.Character));

                    if (applies && reaction.MotivationChange.HasValue)
                        player.Motivation =
                            Math.Round(Math.Clamp(player.Motivation + reaction.MotivationChange.Value * MotivationScale, 0, 100), 2);
                }
            }
        }
    }

    public void Receive(LanguageChangedMessage message)
    {
        foreach (var day in Week)
        {
            day.Refresh();
        }

        InitializeTrainingTypes();
    }

    private void InitializeWeek()
    {
        string[] dayKeys =
        {
            "Day_Monday", "Day_Tuesday", "Day_Wednesday", "Day_Thursday", "Day_Friday", "Day_Saturday", "Day_Sunday"
        };
        
        for (int i = 0; i < 7; i++)
        {
            var day = new TrainingDayViewModel(dayKeys[i]);
        
            // Check if this day has a match
            if (_calendarViewModel != null && _gameWorld != null && _team != null)
            {
                DateTime dayDate = _gameWorld.CurrentDate.AddDays(i);
                var matchInfo = GetMatchForDate(dayDate);
            
                if (matchInfo.HasMatch)
                {
                    day.IsMatchDay = true;
                    day.MatchOpponent = matchInfo.OpponentName;
                    day.IsHomeMatch = matchInfo.IsHome;
                }
            }
        
            Week.Add(day);
        }
    }

    private (bool HasMatch, string OpponentName, bool IsHome) GetMatchForDate(DateTime date)
    {
        if (_calendarViewModel == null || _team == null)
            return (false, "", false);
    
        foreach (var month in _calendarViewModel.Months)
        {
            var day = month.Days.FirstOrDefault(d => d.Date.Date == date.Date);
            if (day != null && day.NextMatch.HasValue)
            {
                var match = day.NextMatch.Value;
                if (match.Home?.Id == _team.Id || match.Away?.Id == _team.Id)
                {
                    var isHome = match.Home?.Id == _team.Id;
                    var opponent = isHome ? match.Away : match.Home;
                    return (true, opponent?.Name ?? "Unknown", isHome);
                }
            }
        }
        return (false, "", false);
    }
    
    private void InitializeSeasonWeeks()
    {
        SeasonWeeks.Clear();
    
        if (_gameWorld == null)
        {
            InitializeFallbackSeasonWeeks();
            return;
        }
    
        // Training starts from pre-season
        // The weeks run from Monday to Sunday like the training plan
        DateTime startDate = GetMonday(_gameWorld.PreSeasonStartDate);
        DateTime endDate = _gameWorld.SeasonEndDate;
        DateTime currentDate = _gameWorld.CurrentDate;
    
        // Calculate total weeks between pre-season start and season end
        TimeSpan seasonDuration = endDate - startDate;
        int totalWeeks = (int)Math.Ceiling(seasonDuration.TotalDays / 7.0);
    
        // Calculate Monday of current week
        int daysFromMonday = ((int)currentDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        DateTime currentWeekMonday = currentDate.AddDays(-daysFromMonday);
    
        for (int i = 0; i < totalWeeks; i++)
        {
            DateTime weekStart = startDate.AddDays(i * 7);
            DateTime weekEnd = weekStart.AddDays(6);
        
            // Check if this week contains the current date
            bool isCurrentWeek = weekStart <= currentDate && currentDate <= weekEnd;
        
            SeasonWeeks.Add(new SeasonWeek
            {
                WeekNumber = i + 1,
                StartDate = weekStart,
                EndDate = weekEnd,
                IsCurrentWeek = isCurrentWeek
            });
        
        }

        ShowMatches();
        for (int i = 0; i < SeasonWeeks.Count; i++) SeasonWeeks[i].AssignedPreset = GetSuggestedPreset(i);
        SelectedSeasonWeek = SeasonWeeks.FirstOrDefault(w => w.IsCurrentWeek);

        // If no current week found (e.g., before pre-season), select first week
        if (SelectedSeasonWeek == null && SeasonWeeks.Any())
        {
            SelectedSeasonWeek = SeasonWeeks.First();
        }
        
        void InitializeFallbackSeasonWeeks()
        {
            var defaultPreset = Presets.FirstOrDefault();
            DateTime startDate = DateTime.Today;
    
            // Calculate Monday of current week
            int daysFromMonday = ((int)startDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
            DateTime currentWeekMonday = startDate.AddDays(-daysFromMonday);
    
            for (int i = 0; i < 34; i++)
            {
                DateTime weekStart = currentWeekMonday.AddDays(i * 7);
                DateTime weekEnd = weekStart.AddDays(6);
        
                SeasonWeeks.Add(new SeasonWeek
                {
                    WeekNumber = i + 1,
                    StartDate = weekStart,
                    EndDate = weekEnd,
                    AssignedPreset = defaultPreset ?? new TrainingPreset { FallbackName = "Default" },
                    IsCurrentWeek = i == 0, // First week is current
                    HasMatch = (i + 1) % 3 == 0, // Example: every 3rd week has a match
                    MatchInfo = (i + 1) % 3 == 0 ? $"vs Opponent {i + 1}" : "",
                    IsHomeMatch = (i + 1) % 2 == 0
                });
            }
    
            SelectedSeasonWeek = SeasonWeeks.FirstOrDefault();
        }
    }
    
   
    private static DateTime GetMonday(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>Enters the matches of all weeks, cup matches are drawn during the season.</summary>
    private void ShowMatches()
    {
        foreach (var week in SeasonWeeks)
        {
            var matches = Enumerable.Range(0, 7).Select(i => GetMatchForDate(week.StartDate.AddDays(i)))
                .Where(m => m.HasMatch).ToList();
            week.HasMatch = matches.Count > 0;
            week.IsHomeMatch = matches.Count > 0 && matches[0].IsHome;
            week.MatchInfo = string.Join(", ", matches.Select(m => m.IsHome ? Tr.F($"vs {m.OpponentName} (H)") : Tr.F($"at {m.OpponentName} (A)")));
        }
    }

    private int CountMatches(SeasonWeek week) =>
        Enumerable.Range(0, 7).Count(i => GetMatchForDate(week.StartDate.AddDays(i)).HasMatch);

    // One after the other in weeks with one match. Together they bring enough condition, so none of the easy ones follows another
    private static readonly string[] MatchWeeks =
        ["Mixed Week", "Technique (General)", "Agility / Sharpness", "Set Pieces", "Counter-attacking"];
    private int _mix;

    /// <summary>All weeks after the present one get a suggestion, also those that were changed. Again = another order.</summary>
    [RelayCommand]
    private void FillSeason()
    {
        if (_gameWorld == null) return;
        _mix++;
        foreach (var week in SeasonWeeks.Where(w => w.StartDate.Date > _gameWorld.CurrentDate.Date)) week.IsAutomatic = true;
        SuggestComingWeeks();
        var selected = SelectedSeasonWeek;
        // Null first, so the change is noticed even though the week stays the same
        SelectedSeasonWeek = null;
        SelectedSeasonWeek = selected;
    }

    private void SuggestComingWeeks()
    {
        for (int i = 0; i < SeasonWeeks.Count; i++)
            if (SeasonWeeks[i].IsAutomatic && SeasonWeeks[i].StartDate.Date > _gameWorld?.CurrentDate.Date) SeasonWeeks[i].AssignedPreset = GetSuggestedPreset(i);
    }

    /// <summary>
    /// Suggestion for a week: build up condition before the season and in the winter break,
    /// something else every week with one match and easily with more.
    /// </summary>
    private TrainingPreset? GetSuggestedPreset(int index)
    {
        TrainingPreset? Find(string name) => Presets.FirstOrDefault(p => p.FallbackName == name) ?? Presets.FirstOrDefault();

        int matches = CountMatches(SeasonWeeks[index]);
        if (matches > 1) return Find("Light Fitness Training");
        if (matches == 1) return Find(MatchWeeks[(index + _mix) % MatchWeeks.Length]);

        int last = index;
        while (last >= 0 && CountMatches(SeasonWeeks[last]) == 0) last--;
        int next = index;
        while (next < SeasonWeeks.Count && CountMatches(SeasonWeeks[next]) == 0) next++;

        // The season is over
        if (next == SeasonWeeks.Count) return Find("Fun Week");
        // The last week before a match is for the form
        if (next - index == 1) return Find("Mixed Week");
        // First week of the winter break
        if (last >= 0 && index - last == 1) return Find("Recovery / Regeneration");
        return Find(next - index <= 3 ? "Agility / Sharpness" : "Hard Fitness Week");
    }

    /// <summary>Opens the week of this day. Called by the simulation, so the plan of every week is used.</summary>
    public void SelectWeek(DateTime date)
    {
        var week = SeasonWeeks.FirstOrDefault(w => w.StartDate.Date <= date.Date && date.Date <= w.EndDate.Date);
        if (week == null) return;

        foreach (var other in SeasonWeeks) other.IsCurrentWeek = other == week;
        ShowMatches();
        // Cup matches can be added during the season
        if (week.IsAutomatic) week.AssignedPreset = GetSuggestedPreset(SeasonWeeks.IndexOf(week));

        SelectedSeasonWeek = null;
        SelectedSeasonWeek = week;
    }

    private List<CalendarDayViewModel> ExtractTeamMatchDays(CalendarViewModel calendar)
    {
        var matchDays = new List<CalendarDayViewModel>();
        foreach (var month in calendar.Months)
        {
            foreach (var day in month.Days)
            {
                if (day.NextMatch.HasValue && 
                    (day.NextMatch.Value.Home?.Id == _team.Id || 
                     day.NextMatch.Value.Away?.Id == _team.Id))
                {
                    matchDays.Add(day);
                }
            }
        }
        return matchDays;
    }

    private bool IsDateInCurrentWeek(DateTime matchDate, DateTime currentDate)
    {
        int daysFromMonday = ((int)currentDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        var monday = currentDate.AddDays(-daysFromMonday);
        var sunday = monday.AddDays(6);
        return matchDate >= monday && matchDate <= sunday;
    }

    private void InitializeTrainingTypes()
    {
        AllTrainingTypes.Clear();

        if (!File.Exists(PathService.TrainingTypesPath))
            return;

        try
        {
            var json = File.ReadAllText(PathService.TrainingTypesPath);
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new JsonStringEnumConverter() }
            };
            var types = JsonSerializer.Deserialize<List<TrainingTypeDefinition>>(json, options);

            if (types == null) return;

            _trainingDefinitions = types;

            var groupedTypes = types.GroupBy(t => t.Category);

            foreach (var group in groupedTypes)
            {
                string categoryKey = $"TrainingCategory_{group.Key}";
                string categoryName = Strings.ResourceManager.GetString(categoryKey, Strings.Culture)
                                      ?? Strings.ResourceManager.GetString(group.Key, Strings.Culture)
                                      ?? group.Key;

                var cat = new TrainingCategoryViewModel { Name = categoryName };
                foreach (var t in group)
                {
                    string displayName = Strings.Culture.Name.StartsWith("de") ? t.NameDE : t.NameEN;
                    if (string.IsNullOrEmpty(displayName)) displayName = t.DisplayName;
                    if (string.IsNullOrEmpty(displayName)) displayName = t.Type;

                    TrainingTypeItem newType = new TrainingTypeItem
                    {
                        Type = t.Type,
                        DisplayName = displayName,
                        Effect = TrainingOverview.GetEffect(t)
                    };
                    cat.Items.Add(newType);
                }

                AllTrainingTypes.Add(cat);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading training types: {ex.Message}");
        }
    }

    // Entries of TrainingPlan.WeekPresets that are not an index into Presets
    public const int NoPreset = -1;
    public const int CustomPreset = -2;

    /// <summary>The training plan for the save.</summary>
    public TrainingPlan GetPlan() => new()
    {
        Version = 1,
        Mix = _mix,
        SelectedWeek = SelectedSeasonWeek != null ? SeasonWeeks.IndexOf(SelectedSeasonWeek) : 0,
        WeekPresets = SeasonWeeks.Select(w =>
            w.AssignedPreset == null ? NoPreset
            : IsCustom(w.AssignedPreset) ? CustomPreset
            : Presets.IndexOf(w.AssignedPreset)).ToList(),
        Days = Week.Select(d => d.Slots.Select(s => s.Type).ToList()).ToList(),
        AutomaticWeeks = Enumerable.Range(0, SeasonWeeks.Count).Where(i => SeasonWeeks[i].IsAutomatic).ToList(),
        CustomWeeks = Enumerable.Range(0, SeasonWeeks.Count)
            .Where(i => IsCustom(SeasonWeeks[i].AssignedPreset))
            .ToDictionary(i => i, i => WeekDays
                .Select(d => SeasonWeeks[i].AssignedPreset!.Schedule.GetValueOrDefault(d, new()).Select(t => (string?)t).ToList())
                .ToList())
    };

    /// <summary>Restores the training plan of a save.</summary>
    public void SetPlan(TrainingPlan plan)
    {
        // The suggestions are better than the plan of an old save
        if (plan.Version == 0) return;
        _mix = plan.Mix;

        for (int i = 0; i < Math.Min(plan.WeekPresets.Count, SeasonWeeks.Count); i++)
        {
            int preset = plan.WeekPresets[i];
            SeasonWeeks[i].IsAutomatic = plan.AutomaticWeeks.Contains(i);
            if (preset == CustomPreset && plan.CustomWeeks.TryGetValue(i, out var days))
                SeasonWeeks[i].AssignedPreset = FindOwnPreset(CreateCustomPreset(days));
            else if (preset >= 0 && preset < Presets.Count)
                SeasonWeeks[i].AssignedPreset = Presets[preset];
        }
        // The suggestions may be better than when the game was saved
        SuggestComingWeeks();

        // Null first, so the change is noticed even if the same week is selected
        SelectedSeasonWeek = null;
        SelectedSeasonWeek = SeasonWeeks.ElementAtOrDefault(plan.SelectedWeek) ?? SeasonWeeks.FirstOrDefault();
    }

    private const string CustomName = "Custom";
    // Order of the training plan
    private static readonly DayOfWeek[] WeekDays =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    };

    // Own presets can be deleted, so the save has their days and not their place in the list
    private static bool IsCustom(TrainingPreset? preset) => preset != null && (preset.IsOwn || preset.FallbackName == CustomName);

    /// <summary>The own preset with the same days, so the list shows its name again.</summary>
    private TrainingPreset FindOwnPreset(TrainingPreset custom) => Presets.FirstOrDefault(p => p.IsOwn && WeekDays.All(d =>
        p.Schedule.GetValueOrDefault(d, new()).SequenceEqual(custom.Schedule.GetValueOrDefault(d, new())))) ?? custom;

    // Name of the preset the player wants to save
    [ObservableProperty] private string _newPresetName = string.Empty;
    private const int MaxPresetName = 30;

    /// <summary>Keeps the shown week as a preset for all games. The same name again replaces it.</summary>
    [RelayCommand]
    private void SavePreset()
    {
        string name = NewPresetName.Trim();
        if (name == "" || name == CustomName) return;
        var preset = CreateCustomPreset(Week.Select(d => d.Slots.Select(s => s.Type).ToList()).ToList());
        preset.IsOwn = true;
        preset.FallbackName = name.Length > MaxPresetName ? name[..MaxPresetName] : name;

        if (Presets.FirstOrDefault(p => p.IsOwn && p.FallbackName == preset.FallbackName) is { } old) Presets.Remove(old);
        Presets.Add(preset);
        StoreOwnPresets();
        NewPresetName = string.Empty;
        SelectedPreset = preset;
    }

    /// <summary>Weeks that already use it keep their training.</summary>
    [RelayCommand]
    private void DeletePreset(TrainingPreset? preset)
    {
        if (preset is not { IsOwn: true }) return;
        Presets.Remove(preset);
        StoreOwnPresets();
    }

    private void StoreOwnPresets() => new SettingsService().Change(s => s.OwnTrainings = Presets.Where(p => p.IsOwn).ToList());

    private static TrainingPreset CreateCustomPreset(IReadOnlyList<List<string?>> days) => new()
    {
        NameKey = "",
        FallbackName = CustomName,
        Schedule = days.Take(WeekDays.Length).Select((types, i) => (Day: WeekDays[i], Types: types))
            .ToDictionary(d => d.Day, d => d.Types.Select(t => t ?? "Free").ToList())
    };

    private void LoadPresets()
    {
        try
        {
            string path = PathService.TrainingPresetsPath;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);

                var options = new JsonSerializerOptions
                {
                    Converters = { new JsonStringEnumConverter() },
                    PropertyNameCaseInsensitive = true
                };

                var container = JsonSerializer.Deserialize<TrainingPresetContainer>(json, options);
                if (container?.Presets != null)
                {
                    foreach (var preset in container.Presets)
                    {
                        Presets.Add(preset);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading training presets: {ex.Message}");
        }
        foreach (var preset in new SettingsService().Settings.OwnTrainings) Presets.Add(preset);
    }

    partial void OnSelectedPresetChanged(TrainingPreset? value)
    {
        if (value == null) return;

        ApplyPreset(value);
        // Only a choice of the player changes the plan, not opening a week
        if (SelectedSeasonWeek != null && !_isOpeningWeek)
        {
            SelectedSeasonWeek.AssignedPreset = value;
            SelectedSeasonWeek.IsAutomatic = false;
        }
    }

    private bool _isOpeningWeek;

    partial void OnSelectedSeasonWeekChanged(SeasonWeek? value)
    {
        if (value != null && value.AssignedPreset != null)
        {
            // Load the preset assigned to this week into the view
            // We temporarily disable the SelectedPreset logic to avoid overwriting the week's preset
            // But since ApplyPreset just updates the view, it's fine.
            // However, we need to make sure the "SelectedPreset" in the list matches.

            // If the week has a "Custom" preset that isn't in the list, SelectedPreset will be null.
            // That's actually correct behavior.

            // If it's a standard preset, we select it in the list.
            var matchingPreset = Presets.FirstOrDefault(p => p.NameKey == value.AssignedPreset.NameKey && p.FallbackName == value.AssignedPreset.FallbackName);
            _isOpeningWeek = true;
            if (matchingPreset != null)
            {
                SelectedPreset = matchingPreset; // This will trigger OnSelectedPresetChanged and call ApplyPreset
            }
            else
            {
                // It's a custom preset or not found. Just apply it directly.
                SelectedPreset = null; // Clear selection
                ApplyPreset(value.AssignedPreset);
            }
            _isOpeningWeek = false;
            
            // Update match day information
            UpdateWeekMatchInfo();
        }
    }

    private void ApplyPreset(TrainingPreset preset)
    {
        foreach (var day in Week)
        {
            foreach (var slot in day.Slots)
            {
                slot.Type = null;
            }
        }

        foreach (var kvp in preset.Schedule)
        {
            int dayIndex = kvp.Key == DayOfWeek.Sunday ? 6 : (int)kvp.Key - 1;

            if (dayIndex >= 0 && dayIndex < Week.Count)
            {
                var dayVM = Week[dayIndex];
                var trainingTypes = kvp.Value;

                for (int i = 0; i < Math.Min(trainingTypes.Count, 4); i++)
                {
                    dayVM.Slots[i].Type = trainingTypes[i];
                }
            }
        }
    }

    private Team? GetOpponent(DateTime date) =>
        _calendarViewModel?.Months.SelectMany(m => m.Days).FirstOrDefault(d => d.Date.Date == date.Date)?.NextMatch is { } match
            ? match.Home?.Id == _team?.Id ? match.Away : match.Home
            : null;

    private void ShowOpponent(TrainingDayViewModel? day)
    {
        ShownOpponent = day?.Opponent;
        if (day?.Opponent is not { } opponent || _team == null)
        {
            OpponentTitle = Tr.T("No match this week");
            OpponentText = string.Empty;
            return;
        }

        var table = opponent.League.Table.GetSortedEntries();
        var entry = table.FirstOrDefault(e => e.Team.Id == opponent.Id);
        string place = entry is { Played: > 0 }
            ? Tr.F($", {table.IndexOf(entry) + 1}. place, {entry.Points} points, goals {entry.GoalsFor}:{entry.GoalsAgainst}") : "";
        var best = opponent.Players.Where(p => p.InjuryDaysRemaining == 0).OrderByDescending(p => p.MainSkill).Take(3)
            .Select(p => $"{p.ShortName} ({Tr.Short(p.Position)} {p.MainSkill:0.0})");
        var injured = opponent.Players.Where(p => p.InjuryDaysRemaining > 0).OrderByDescending(p => p.MainSkill).Take(3)
            .Select(p => p.ShortName).ToList();

        OpponentTitle = opponent.Name;
        OpponentText = string.Join("\n", new[]
        {
            opponent.League.Name + place,
            $"{day.DayName}, {(day.IsHomeMatch ? Tr.T("at home") : Tr.T("away"))}",
            Tr.F($"Strength {PlayerMarket.GetStrength(opponent):0.0}, own team {PlayerMarket.GetStrength(_team):0.0}"),
            Tr.F($"Best players: {string.Join(", ", best)}"),
            injured.Count > 0 ? Tr.F($"Injured: {string.Join(", ", injured)}") : ""
        }.Where(l => l != ""));
    }

    /// <summary>Back to the suggestion for this week.</summary>
    [RelayCommand]
    private void ResetWeek()
    {
        if (SelectedSeasonWeek is not { } week) return;
        week.IsAutomatic = true;
        week.AssignedPreset = GetSuggestedPreset(SeasonWeeks.IndexOf(week));
        // Null first, so the change is noticed even though the week stays the same
        SelectedSeasonWeek = null;
        SelectedSeasonWeek = week;
    }

    private void OpenSelector(TrainingSlotViewModel? slot)
    {
        if (slot?.MatchDay != null)
        {
            ShowOpponent(slot.MatchDay);
            return;
        }
        if (slot != null)
        {
            CurrentSelectedSlot = slot;
            IsSelectorVisible = true;
        }
    }

    private void ApplyTraining(string type)
    {
        if (CurrentSelectedSlot != null)
        {
            CurrentSelectedSlot.Type = type;
            IsSelectorVisible = false;
            CurrentSelectedSlot = null;

            // The week now has a plan of its own, the shared preset stays as it is
            if (SelectedSeasonWeek != null)
            {
                SelectedSeasonWeek.AssignedPreset =
                    CreateCustomPreset(Week.Select(d => d.Slots.Select(s => s.Type).ToList()).ToList());
                SelectedSeasonWeek.IsAutomatic = false;
                SelectedPreset = null;
            }
        }
    }
}