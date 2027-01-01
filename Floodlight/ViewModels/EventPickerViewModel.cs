using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>A place for the training camp in the list.</summary>
public partial class TrainingLocationOption(TrainingLocation location, string effectsText, string priceText) : ObservableObject
{
    public TrainingLocation Location { get; } = location;
    public string EffectsText { get; } = effectsText;
    public string PriceText { get; } = priceText;
    [ObservableProperty] private bool _isSelected;
    public string Name => $"{Location.GetName()} ({Location.GetCountry()})";
    public string Description => Location.GetDescription();
    public string Color => Location.Color;
}

/// <summary>Key and the text for it in a choice.</summary>
public record EnumText(string Key, string Text);

/// <summary>A club that offers a friendly.</summary>
public partial class OpponentRow(Team team, bool isAway, bool isFriend, bool showsPlace) : ObservableObject
{
    public Team Team { get; } = team;
    public bool IsAway { get; } = isAway;
    public string Name { get; } = team.Name + (isFriend ? " \u2665" : "");
    public string Origin { get; } = $"{team.League?.Country?.Code} - {team.League?.Name}";
    public string Strength { get; } = Core.Services.World.PlayerMarket.GetStrength(team).ToString("0.0");
    // Tournaments have one place for everybody
    public string Place { get; } = !showsPlace ? "" : isAway ? Tr.T("Away") : Tr.T("Home");
    [ObservableProperty] private bool _isSelected;
}

public partial class EventPickerViewModel : ViewModelBase
{
    // Clubs for a friendly or a tournament
    [ObservableProperty] private List<OpponentRow> _opponents = [];
    // The clubs need the space of the list of events
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsListVisible))] private bool _showOpponentPicker;
    public bool IsListVisible => !HasExistingEvent && !ShowOpponentPicker && !ShowLocationPicker;
    [ObservableProperty] private string _opponentText = string.Empty;
    private readonly List<Team> _chosenOpponents = [];

    private void ShowChosenOpponents()
    {
        int missing = (SelectedDefinition?.OpponentCount ?? 0) - _chosenOpponents.Count;
        string names = string.Join(", ", _chosenOpponents.Select(t => t.Name));
        OpponentText = Opponents.Count < (SelectedDefinition?.OpponentCount ?? 0) ? Tr.T("No club has time on this day.")
            : missing == 0 ? Tr.F($"Chosen: {names}")
            : names == "" ? Tr.F($"Still to choose: {missing}") : Tr.F($"Chosen: {names}. Still to choose: {missing}");
    }

    /// <summary>One click chooses a club, another one takes it away. With too many the first one is replaced.</summary>
    [RelayCommand]
    private void ToggleOpponent(OpponentRow row)
    {
        if (!_chosenOpponents.Remove(row.Team))
        {
            if (_chosenOpponents.Count >= (SelectedDefinition?.OpponentCount ?? 1)) _chosenOpponents.RemoveAt(0);
            _chosenOpponents.Add(row.Team);
        }
        foreach (var other in Opponents) other.IsSelected = _chosenOpponents.Contains(other.Team);
        ShowChosenOpponents();
        ValidateSelection();
    }

    public bool CanConfirm => !HasError && (!ShowOpponentPicker || _chosenOpponents.Count == SelectedDefinition?.OpponentCount);

    private readonly CalendarEventService _calendarEventService;
    private readonly GameWorld _gameWorld;
    private readonly DateTime _clickedDate;
    // League matches are not calendar events, so the service does not know them
    private readonly Func<DateTime, DateTime, bool>? _hasLeagueMatch;

    // Available events to pick from
    public ObservableCollection<CalendarEventDefinition> AvailableEvents { get; } = new();

    // Grouped by category for display
    public ObservableCollection<EventCategoryGroup> GroupedEvents { get; } = new();

    [ObservableProperty] private CalendarEventDefinition? _selectedDefinition;
    [ObservableProperty] private int _durationDays = 1;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _hasError;
    [ObservableProperty] private bool _showDurationPicker; // only for Training/Trainingslager
    [ObservableProperty] private DateTime _startDate;
    [ObservableProperty] private DateTime _endDate;
    [ObservableProperty] private TrainingLocation? _selectedLocation;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsListVisible))] private bool _showLocationPicker;
    [ObservableProperty] private long _totalCost;
    [ObservableProperty] private string _costText = string.Empty;
    [ObservableProperty] private TrainingLocationOption? _selectedLocationOption;

    public List<TrainingLocationOption> LocationOptions { get; }

    // --- Search for a place: what the camp is meant for, the best ones first ---

    private const string Cheapest = "";
    public List<EnumText> Aims { get; } =
    [
        new(Cheapest, Tr.T("Lowest price")), new("Condition", Tr.T("Condition")), new("Form", Tr.T("Form")),
        new("Freshness", Tr.T("Freshness")), new("Motivation", Tr.T("Motivation"))
    ];
    [ObservableProperty] private EnumText? _aim;
    public PagedList<TrainingLocationOption> LocationPage { get; } = new(6);

    partial void OnAimChanged(EnumText? value)
    {
        if (value == null) return;
        double Get(TrainingLocationOption option) => option.Location.DailyEffects.Where(e => e.Field == value.Key).Sum(e => e.Delta);
        LocationPage.Set(value.Key == Cheapest ? LocationOptions.OrderBy(o => o.Location.CostMultiplier)
            : LocationOptions.Where(o => Get(o) > 0).OrderByDescending(Get).ThenBy(o => o.Location.CostMultiplier), true);
    }

    [RelayCommand]
    private void ChooseLocation(TrainingLocationOption? option) => SelectedLocationOption = option ?? SelectedLocationOption;
    // One-day events are scheduled by the click itself
    public bool NeedsConfirmation => ShowDurationPicker || ShowLocationPicker || ShowOpponentPicker;
    
    // Callbacks
    public Action<CalendarEventInstance>? OnEventScheduled { get; set; }
    public Action? OnCancelled { get; set; }
    public Action<CalendarEventInstance>? OnEventDeleted { get; set; }

    // Event already planned on the clicked day. Only one fits, so it is shown instead of the list
    public CalendarEventViewModel? ExistingEvent { get; init; }
    public bool HasExistingEvent => ExistingEvent != null;
    public string ExistingTitle => ExistingEvent?.Title ?? "";
    public string ExistingDates => ExistingEvent?.DateRangeText ?? "";
    public string ExistingColor => ExistingEvent?.Color ?? "#6B7280";
    public bool CanDelete => ExistingEvent != null && ExistingEvent.StartDate.Date >= _gameWorld.CurrentDate.Date;
    public bool HasStarted => HasExistingEvent && !CanDelete;
    public string Title => HasExistingEvent ? Tr.T("Planned Event") : ShowOpponentPicker || ShowLocationPicker ? SelectedDefinition!.GetName() : Tr.T("Schedule Event");

    public EventPickerViewModel(
        CalendarEventService calendarEventService,
        GameWorld gameWorld,
        DateTime clickedDate,
        Func<DateTime, DateTime, bool>? hasLeagueMatch = null)
    {
        _hasLeagueMatch = hasLeagueMatch;
        _calendarEventService = calendarEventService;
        _gameWorld = gameWorld;
        _clickedDate = clickedDate;
        StartDate = clickedDate;
        EndDate = clickedDate;
        LocationOptions = calendarEventService.Locations.Select(l => new TrainingLocationOption(l, GetEffects(l), GetPrice(l))).ToList();
        Aim = Aims[0];

        LoadAvailableEvents();
    }
    
    [RelayCommand]
    private void IncreaseDuration()
    {
        if (SelectedDefinition == null) return;
        if (DurationDays < SelectedDefinition.MaxDays)
            DurationDays++;
    }

    [RelayCommand]
    private void DecreaseDuration()
    {
        if (SelectedDefinition == null) return;
        if (DurationDays > SelectedDefinition.MinDays)
            DurationDays--;
    }

    [RelayCommand]
    private void SelectDefinition(EventDefinitionViewModel defVm)
    {
        SelectedDefinition = defVm.Definition;
        if (!NeedsConfirmation && !HasError)
            ConfirmCommand.Execute(null);
    }

    private void LoadAvailableEvents()
    {
        AvailableEvents.Clear();
        GroupedEvents.Clear();

        var definitions = _calendarEventService.GetAvailableDefinitions(_gameWorld).Where(d => CalendarEventService.IsInMonth(d, _clickedDate));

        // Group by category
        var grouped = definitions
            .GroupBy(d => d.Category)
            .OrderBy(g => g.Key);

        foreach (var group in grouped)
        {
            var categoryGroup = new EventCategoryGroup { Category = group.Key };
            foreach (var def in group)
            {
                categoryGroup.Events.Add(new EventDefinitionViewModel(def) { CostText = GetCostText(def) });
                AvailableEvents.Add(def);
            }
            GroupedEvents.Add(categoryGroup);
        }
    }

    // partial void OnSelectedDefinitionChanged(CalendarEventDefinition? value)
    // {
    //     if (value == null) return;
    //
    //     // Only Training/Trainingslager events have variable duration
    //     ShowDurationPicker = value.Category is EventCategory.Training or EventCategory.Team;
    //     DurationDays = value.DefaultDurationDays > 0 ? value.DefaultDurationDays : 1;
    //     UpdateEndDate();
    //     ValidateSelection();
    // }
    
    partial void OnSelectedDefinitionChanged(CalendarEventDefinition? value)
    {
        if (value == null) return;

        ShowDurationPicker = value.MinDays != value.MaxDays; // only show if variable duration
        ShowLocationPicker = value.HasLocationPicker;
        DurationDays = Math.Clamp(value.DefaultDurationDays, value.MinDays, value.MaxDays);
    
        // Pre-select first location
        SelectedLocationOption = ShowLocationPicker ? LocationPage.All.FirstOrDefault() : null;
        ShowOpponentPicker = value.OpponentCount > 0;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(NeedsConfirmation));

        UpdateEndDate();
        _chosenOpponents.Clear();
        if (ShowOpponentPicker)
        {
            Opponents = _calendarEventService.GetOffers(StartDate, EndDate, value.OpponentCount)
                .Select(o => new OpponentRow(o.Team, o.IsAway, _calendarEventService.IsFriend(o.Team), value.OpponentCount == 1)).ToList();
            ShowChosenOpponents();
        }
        UpdateCost();
        ValidateSelection();
    }
    
    partial void OnDurationDaysChanged(int value)
    {
        UpdateEndDate();
        UpdateCost();
        ValidateSelection();
    }

    private static string GetEffects(TrainingLocation location) => string.Join(", ", location.DailyEffects
        .Select(e => $"{Tr.T(e.Field)} {e.Delta:+0.##;-0.##}")) is { Length: > 0 } effects ? Tr.F($"Per day: {effects}") : string.Empty;

    /// <summary>Price of an event with a fixed length, others depend on the choice.</summary>
    private string GetCostText(CalendarEventDefinition def)
    {
        long cost = _calendarEventService.GetCost(def, null, def.MinDays);
        return cost == 0 ? "" : def.MinDays == def.MaxDays && !def.HasLocationPicker ? FinanceViewModel.FormatMoney(cost)
            : Tr.F($"from {FinanceViewModel.FormatMoney(cost)}");
    }

    private string GetPrice(TrainingLocation location) => _calendarEventService.Definitions.Values.FirstOrDefault(d => d.HasLocationPicker) is { } camp
        ? Tr.F($"{FinanceViewModel.FormatMoney(_calendarEventService.GetCost(camp, location, 1))} per day") : "";

    partial void OnSelectedLocationOptionChanged(TrainingLocationOption? value)
    {
        foreach (var option in LocationOptions) option.IsSelected = option == value;
        SelectedLocation = value?.Location;
    }

    partial void OnSelectedLocationChanged(TrainingLocation? value)
    {
        UpdateCost();
        ValidateSelection();
    }

    private void UpdateCost()
    {
        TotalCost = SelectedDefinition == null ? 0 : _calendarEventService.GetCost(SelectedDefinition, SelectedLocation, DurationDays);
        CostText = Tr.F($"Costs: {FinanceViewModel.FormatMoney(TotalCost)}");
    }

    private void UpdateEndDate()
    {
        EndDate = StartDate.AddDays(DurationDays - 1);
    }

    private void ValidateSelection()
    {
        CheckSelection();
        OnPropertyChanged(nameof(CanConfirm));
    }

    private void CheckSelection()
    {
        if (SelectedDefinition == null)
        {
            HasError = false;
            ErrorMessage = string.Empty;
            return;
        }

        // Check for conflicts
        var conflict = _calendarEventService.HasConflict(StartDate, EndDate);
        if (conflict)
        {
            HasError = true;
            ErrorMessage = Tr.T("This period overlaps with an existing event.");
            return;
        }

        // Check for matchday
        var matchConflict = _calendarEventService.IsOnMatchDay(StartDate, EndDate)
                            || _hasLeagueMatch?.Invoke(StartDate, EndDate) == true;
        if (matchConflict)
        {
            HasError = true;
            ErrorMessage = Tr.T("Cannot schedule an event on a match day.");
            return;
        }

        if (!_calendarEventService.CanPay(TotalCost))
        {
            HasError = true;
            ErrorMessage = Tr.F($"The club cannot pay {FinanceViewModel.FormatMoney(TotalCost)}.");
            return;
        }

        HasError = false;
        ErrorMessage = string.Empty;
    }

    // [RelayCommand]
    // private void Confirm()
    // {
    //     if (SelectedDefinition == null || HasError) return;
    //
    //     var instance = _calendarEventService.ScheduleEvent(
    //         SelectedDefinition,
    //         StartDate,
    //         EndDate);
    //
    //     OnEventScheduled?.Invoke(instance);
    // }
    
    // Replace Confirm:
    [RelayCommand]
    private void Confirm()
    {
        if (SelectedDefinition == null || HasError) return;
        if (ShowLocationPicker && SelectedLocation == null) return;
        if (!CanConfirm) return;

        var instance = _calendarEventService.ScheduleEvent(
            SelectedDefinition, StartDate, EndDate, SelectedLocation, _chosenOpponents,
            SelectedDefinition.OpponentCount == 1 && Opponents.Any(o => o.IsSelected && o.IsAway));

        OnEventScheduled?.Invoke(instance);
    }

    [RelayCommand]
    private void Delete()
    {
        if (ExistingEvent == null || !CanDelete) return;
        _calendarEventService.Cancel(ExistingEvent.Instance.InstanceId);
        OnEventDeleted?.Invoke(ExistingEvent.Instance);
    }

    [RelayCommand]
    private void Cancel()
    {
        OnCancelled?.Invoke();
    }
}

public class EventCategoryGroup
{
    public EventCategory Category { get; set; }
    public string CategoryName => Tr.Name(Category);
    public ObservableCollection<EventDefinitionViewModel> Events { get; } = new();
}