using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Services;
using Strings = Floodlight.Core.Resources.Strings;

namespace Floodlight.ViewModels;

public partial class TacticViewModel : ViewModelBase
{
    private bool _isLoading;
    private readonly Team _team;
    private readonly SaveFolderService _saveFolderService;

    [ObservableProperty]
    private TacticSettings _settings = TacticSettings.CreateDefault();

    public ObservableCollection<TacticOptionViewModel> PlayStyleOptions { get; } = new();
    public ObservableCollection<TacticOptionViewModel> HardnessOptions { get; } = new();
    public ObservableCollection<TacticOptionViewModel> CommitmentOptions { get; } = new();
    public ObservableCollection<TacticOptionViewModel> SpecialTacticOptions { get; } = new();
    public ObservableCollection<TacticOptionViewModel> AttackSideOptions { get; } = new();

    public ICommand SelectPlayStyleCommand { get; }
    public ICommand SelectHardnessCommand { get; }
    public ICommand SelectCommitmentCommand { get; }
    public ICommand SelectSpecialTacticCommand { get; }
    public ICommand ToggleAttackSideCommand { get; }
    public ICommand CyclePlayStyleCommand { get; }
    public ICommand CycleHardnessCommand { get; }
    public ICommand CycleCommitmentCommand { get; }

    // Not null = only for one match, nothing is saved
    private readonly TacticSettings? _matchTactics;
    public bool IsUsual => _matchTactics == null;
    public string TitleText => _matchTactics != null ? Tr.T("Tactics for this match only") : Strings.ResourceManager.GetString("Menu_Tactics", Strings.Culture) ?? "Tactics";


    public string PlayStyleHeaderText => Strings.ResourceManager.GetString("Tactics_Header_PlayStyle", Strings.Culture) ?? "Play Style";
    public string HardnessHeaderText => Strings.ResourceManager.GetString("Tactics_Header_Hardness", Strings.Culture) ?? "Hardness";
    public string CommitmentHeaderText => Strings.ResourceManager.GetString("Tactics_Header_Commitment", Strings.Culture) ?? "Commitment";
    public string SpecialTacticHeaderText => Strings.ResourceManager.GetString("Tactics_Header_SpecialTactic", Strings.Culture) ?? "Special Tactic";
    public string AttackSideHeaderText => Strings.ResourceManager.GetString("Tactics_Header_AttackSide", Strings.Culture) ?? "Attack Side";
    public string PassingHeaderText => Strings.ResourceManager.GetString("Tactics_Header_Passing", Strings.Culture) ?? "Passing / Position";
    public string SwitchesHeaderText => Strings.ResourceManager.GetString("Tactics_Header_Switches", Strings.Culture) ?? "Switches";

    public string PassingLengthLabelText => Strings.ResourceManager.GetString("Tactics_Label_PassingLength", Strings.Culture) ?? "Passing Length";
    public string PassingRiskLabelText => Strings.ResourceManager.GetString("Tactics_Label_PassingRisk", Strings.Culture) ?? "Passing Risk";
    public string PositionalDisciplineLabelText => Strings.ResourceManager.GetString("Tactics_Label_PositionalDiscipline", Strings.Culture) ?? "Positional Discipline";

    public string DirtyTricksLabelText => Strings.ResourceManager.GetString("Tactics_Label_DirtyTricks", Strings.Culture) ?? "Dirty Tricks";
    public string OffsideTrapLabelText => Strings.ResourceManager.GetString("Tactics_Label_OffsideTrap", Strings.Culture) ?? "Offside Trap";
    public string PressingLabelText => Strings.ResourceManager.GetString("Tactics_Label_Pressing", Strings.Culture) ?? "Pressing";
    public string SweeperKeeperLabelText => Strings.ResourceManager.GetString("Tactics_Label_SweeperKeeper", Strings.Culture) ?? "Sweeper Keeper";
    public string TimeWastingLabelText => Strings.ResourceManager.GetString("Tactics_Label_TimeWasting", Strings.Culture) ?? "Time Wasting";

    public ObservableCollection<TimeWastingOption> TimeWastingOptions { get; } = new();

    public TacticOptionViewModel? SelectedPlayStyleOption => PlayStyleOptions.FirstOrDefault(o => o.IsSelected) ?? PlayStyleOptions.FirstOrDefault();
    public TacticOptionViewModel? SelectedHardnessOption => HardnessOptions.FirstOrDefault(o => o.IsSelected) ?? HardnessOptions.FirstOrDefault();
    public TacticOptionViewModel? SelectedCommitmentOption => CommitmentOptions.FirstOrDefault(o => o.IsSelected) ?? CommitmentOptions.FirstOrDefault();
    
    private string TacticsSavePath => Path.Combine(_saveFolderService.GetCurrentSaveFolder(), "club_tactics.json");
    

    public TimeWastingOption? SelectedTimeWastingOption
    {
        get => TimeWastingOptions.FirstOrDefault(o => o.Value == Settings.TimeWasting);
        set
        {
            if (value == null) return;
            if (Settings.TimeWasting != value.Value)
            {
                Settings.TimeWasting = value.Value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public int PassingLength
    {
        get => Settings.PassingLength;
        set
        {
            if (Settings.PassingLength != value)
            {
                Settings.PassingLength = value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public int PassingRisk
    {
        get => Settings.PassingRisk;
        set
        {
            if (Settings.PassingRisk != value)
            {
                Settings.PassingRisk = value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public int PositionalDiscipline
    {
        get => Settings.PositionalDiscipline;
        set
        {
            if (Settings.PositionalDiscipline != value)
            {
                Settings.PositionalDiscipline = value;
                ShowStrengths();
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public bool DirtyTricks
    {
        get => Settings.DirtyTricks;
        set
        {
            if (Settings.DirtyTricks != value)
            {
                Settings.DirtyTricks = value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public bool OffsideTrap
    {
        get => Settings.OffsideTrap;
        set
        {
            if (Settings.OffsideTrap != value)
            {
                Settings.OffsideTrap = value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public bool Pressing
    {
        get => Settings.Pressing;
        set
        {
            if (Settings.Pressing != value)
            {
                Settings.Pressing = value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    public bool SweeperKeeper
    {
        get => Settings.SweeperKeeper;
        set
        {
            if (Settings.SweeperKeeper != value)
            {
                Settings.SweeperKeeper = value;
                OnPropertyChanged();
                PersistIfReady();
            }
        }
    }

    // The present lineup, the strengths depend on it
    public Func<MatchSquad>? GetLineup { get; set; }
    [ObservableProperty] private string _offsideStrengthText = string.Empty;
    [ObservableProperty] private string _pressingStrengthText = string.Empty;

    /// <summary>How well the present lineup can play the offside trap and how well it presses.</summary>
    public void ShowStrengths()
    {
        if (GetLineup?.Invoke() is not { } lineup) return;
        double strength = Core.Services.OffsideTrap.GetStrength(SquadGroup.FromMatchSquad(lineup), Settings);
        string grade = strength switch { < 45 => Tr.T("untrained, brings nothing"), < 60 => Tr.T("usable"), < 80 => Tr.T("good"), _ => Tr.T("very good") };
        OffsideStrengthText = Tr.F($"Offside trap: {strength:0} % ({grade}). Rehearsed: {lineup.Drill?.OffsideTrap ?? 0:0} %. The training “Offside trap” brings that up within weeks, the back four of your centre-backs takes months.");
        double pressing = PressingStrength.GetStrength(SquadGroup.FromMatchSquad(lineup));
        string pressingGrade = pressing switch { < 40 => Tr.T("weak"), < 60 => Tr.T("usable"), < 80 => Tr.T("good"), _ => Tr.T("very good") };
        PressingStrengthText = Tr.F($"Pressing: {pressing:0} % ({pressingGrade}). Rehearsed: {lineup.Drill?.Pressing ?? 0:0} %. The training “Pressing” brings that up within weeks, stamina and tackling take months. Costs 12 % more strength.");
    }

    public TimeWasting TimeWasting => Settings.TimeWasting;

    public TacticViewModel(Team team, SaveFolderService saveFolderService, TacticSettings? matchTactics = null)
    {
        _matchTactics = matchTactics;
        _team = team;
        _saveFolderService = saveFolderService;
        
        SelectPlayStyleCommand = new RelayCommand<TacticOptionViewModel>(SelectPlayStyle);
        SelectHardnessCommand = new RelayCommand<TacticOptionViewModel>(SelectHardness);
        SelectCommitmentCommand = new RelayCommand<TacticOptionViewModel>(SelectCommitment);
        SelectSpecialTacticCommand = new RelayCommand<TacticOptionViewModel>(SelectSpecialTactic);
        ToggleAttackSideCommand = new RelayCommand<TacticOptionViewModel>(ToggleAttackSide);
        CyclePlayStyleCommand = new RelayCommand<string>(CyclePlayStyle);
        CycleHardnessCommand = new RelayCommand<string>(CycleHardness);
        CycleCommitmentCommand = new RelayCommand<string>(CycleCommitment);

        BuildOptions();
        LoadSettings();
    }

    public TacticSettings GetCurrentTactics()
    {
        return Settings;
    }

    public static string GetSideTip(AttackSide side) => side switch
    {
        AttackSide.Wings  => Tr.T("Over both sides with many crosses into the middle. Good with fast wingers and strikers who are strong in the air."),
        AttackSide.Middle => Tr.T("Many balls to the strikers and the central midfield. Alone it is easy to see through for the opponent."),
        _                 => Tr.T("The players of this side get the ball more often and run at the defender there. Good if he is weak or tired. Only one side is easy to see through. Both sides together: like the wings, but without the many crosses.")
    };

    private void BuildOptions()
    {
        TimeWastingOptions.Clear();
        foreach (var value in Enum.GetValues<TimeWasting>())
        {
            var key = value.ToString();
            TimeWastingOptions.Add(new TimeWastingOption(
                value,
                Strings.ResourceManager.GetString($"Tactics_TimeWasting_{key}", Strings.Culture) ?? key));
        }

        PlayStyleOptions.Clear();
        AddEnumOptions(PlayStyleOptions, typeof(PlayStyle), "Tactics_PlayStyle_");

        HardnessOptions.Clear();
        AddEnumOptions(HardnessOptions, typeof(Hardness), "Tactics_Hardness_");

        CommitmentOptions.Clear();
        AddEnumOptions(CommitmentOptions, typeof(Commitment), "Tactics_Commitment_");

        SpecialTacticOptions.Clear();
        AddEnumOptions(SpecialTacticOptions, typeof(SpecialTactic), "Tactics_SpecialTactic_");

        AttackSideOptions.Clear();
        foreach (var option in new[]
                 {
                     new TacticOptionViewModel(AttackSide.Right.ToString()) { Tip = GetSideTip(AttackSide.Right) },
                     new TacticOptionViewModel(AttackSide.Left.ToString()) { Tip = GetSideTip(AttackSide.Left) },
                     new TacticOptionViewModel(AttackSide.Middle.ToString()) { Tip = GetSideTip(AttackSide.Middle) },
                     new TacticOptionViewModel(AttackSide.Wings.ToString()) { Tip = GetSideTip(AttackSide.Wings) },
                 })
        {
            option.Text = Strings.ResourceManager.GetString($"Tactics_AttackSide_{option.Key}", Strings.Culture) ?? option.Key;
            option.IconPath = Path.Combine(PathService.TacticsImagesFolderPath, $"AttackSide_{option.Key}.png");
            AttackSideOptions.Add(option);
        }
    }

    private static void AddEnumOptions(ObservableCollection<TacticOptionViewModel> target, Type enumType, string resPrefix)
    {
        foreach (var name in Enum.GetNames(enumType))
        {
            var option = new TacticOptionViewModel(name)
            {
                Text = Strings.ResourceManager.GetString(resPrefix + name, Strings.Culture) ?? name,
                IconPath = Path.Combine(PathService.TacticsImagesFolderPath, $"{enumType.Name}_{name}.png")
            };
            target.Add(option);
        }
    }

    private void LoadSettings()
    {
        _isLoading = true;
        try
        {
            var path = TacticsSavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            if (_matchTactics != null)
            {
                Settings = _matchTactics;
            }
            else if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var options = new JsonSerializerOptions
                {
                    Converters = { new JsonStringEnumConverter() },
                    PropertyNameCaseInsensitive = true
                };

                var loaded = JsonSerializer.Deserialize<TacticSettings>(json, options);
                Settings = loaded ?? TacticSettings.CreateDefault();
            }
            else
            {
                Settings = TacticSettings.CreateDefault();
            }

            RefreshSelectionsFromSettings();
            OnPropertyChanged(nameof(PassingLength));
            OnPropertyChanged(nameof(PassingRisk));
            OnPropertyChanged(nameof(PositionalDiscipline));
            OnPropertyChanged(nameof(DirtyTricks));
            OnPropertyChanged(nameof(OffsideTrap));
            OnPropertyChanged(nameof(Pressing));
            OnPropertyChanged(nameof(SweeperKeeper));
            OnPropertyChanged(nameof(SelectedTimeWastingOption));
            OnPropertyChanged(nameof(SelectedPlayStyleOption));
            OnPropertyChanged(nameof(SelectedHardnessOption));
            OnPropertyChanged(nameof(SelectedCommitmentOption));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error loading tactics: {ex.Message}");
            Settings = TacticSettings.CreateDefault();
            RefreshSelectionsFromSettings();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void SaveSettings()
    {
        try
        {
            var path = TacticsSavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Converters = { new JsonStringEnumConverter() }
            };
            var json = JsonSerializer.Serialize(Settings, options);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error saving tactics: {ex.Message}");
        }
    }

    private void PersistIfReady()
    {
        if (_isLoading || _matchTactics != null) return;
        SaveSettings();
    }

    private void RefreshSelectionsFromSettings()
    {
        MarkSelected(PlayStyleOptions, Settings.PlayStyle.ToString());
        MarkSelected(HardnessOptions, Settings.Hardness.ToString());
        MarkSelected(CommitmentOptions, Settings.Commitment.ToString());
        MarkSelected(SpecialTacticOptions, Settings.SpecialTactic.ToString());

        foreach (var opt in AttackSideOptions)
        {
            if (Enum.TryParse<AttackSide>(opt.Key, out var flag))
            {
                opt.IsSelected = (Settings.AttackSide & flag) == flag;
            }
            else
            {
                opt.IsSelected = false;
            }
        }

        OnPropertyChanged(nameof(SelectedTimeWastingOption));
        OnPropertyChanged(nameof(SelectedPlayStyleOption));
        OnPropertyChanged(nameof(SelectedHardnessOption));
        OnPropertyChanged(nameof(SelectedCommitmentOption));
    }

    public sealed record TimeWastingOption(TimeWasting Value, string Text);

    private static void MarkSelected(IEnumerable<TacticOptionViewModel> options, string key)
    {
        foreach (var o in options)
        {
            o.IsSelected = string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SelectPlayStyle(TacticOptionViewModel? option)
    {
        if (option == null) return;
        if (Enum.TryParse<PlayStyle>(option.Key, out var value))
        {
            Settings.PlayStyle = value;
            MarkSelected(PlayStyleOptions, option.Key);
            OnPropertyChanged(nameof(SelectedPlayStyleOption));
            PersistIfReady();
        }
    }

    private void SelectHardness(TacticOptionViewModel? option)
    {
        if (option == null) return;
        if (Enum.TryParse<Hardness>(option.Key, out var value))
        {
            Settings.Hardness = value;
            MarkSelected(HardnessOptions, option.Key);
            OnPropertyChanged(nameof(SelectedHardnessOption));
            PersistIfReady();
        }
    }

    private void SelectCommitment(TacticOptionViewModel? option)
    {
        if (option == null) return;
        if (Enum.TryParse<Commitment>(option.Key, out var value))
        {
            Settings.Commitment = value;
            MarkSelected(CommitmentOptions, option.Key);
            OnPropertyChanged(nameof(SelectedCommitmentOption));
            PersistIfReady();
        }
    }

    private static void CycleSingleSelectOption(ObservableCollection<TacticOptionViewModel> options, Action<TacticOptionViewModel> select, int step)
    {
        if (options.Count == 0) return;

        var currentIndex = -1;
        for (var i = 0; i < options.Count; i++)
        {
            if (options[i].IsSelected)
            {
                currentIndex = i;
                break;
            }
        }

        var nextIndex = currentIndex < 0 ? 0 : (currentIndex + step + options.Count) % options.Count;
        select(options[nextIndex]);
    }

    // Without a parameter one step forward, the right mouse button passes -1
    private void CyclePlayStyle(string? step) => CycleSingleSelectOption(PlayStyleOptions, o => SelectPlayStyle(o), GetStep(step));
    private void CycleHardness(string? step) => CycleSingleSelectOption(HardnessOptions, o => SelectHardness(o), GetStep(step));
    private void CycleCommitment(string? step) => CycleSingleSelectOption(CommitmentOptions, o => SelectCommitment(o), GetStep(step));
    private static int GetStep(string? step) => step == "-1" ? -1 : 1;

    private void SelectSpecialTactic(TacticOptionViewModel? option)
    {
        if (option == null) return;
        if (Enum.TryParse<SpecialTactic>(option.Key, out var value))
        {
            Settings.SpecialTactic = value;
            MarkSelected(SpecialTacticOptions, option.Key);
            PersistIfReady();
        }
    }

    private void ToggleAttackSide(TacticOptionViewModel? option)
    {
        if (option == null) return;
        if (!Enum.TryParse<AttackSide>(option.Key, out var flag)) return;

        Settings.AttackSide = TacticEffects.ToggleSide(Settings.AttackSide, flag, (Settings.AttackSide & flag) != flag);

        RefreshSelectionsFromSettings();
        PersistIfReady();
    }
}
