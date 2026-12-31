using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Opens the window for an appointment about this player.</summary>
public record PlanAppointmentMessage(Player Player);

public record AppointmentKindChoice(AppointmentKind Kind, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Day of the small calendar. Reason = why there is no time, empty for a free day.</summary>
public partial class DateChoice(DateTime date, string reason, bool isHidden = false) : ObservableObject
{
    public DateTime Date { get; } = date;
    public string Reason { get; } = reason;
    // Days before today, only to begin with a Monday
    public bool IsHidden { get; } = isHidden;
    public bool IsFree => Reason == "" && !IsHidden;
    public bool IsShown => !IsHidden;
    public string DayText => Date.ToString("dd.MM.");
    [ObservableProperty] private bool _isSelected;

    public override string ToString() => Date.ToString("dddd, dd.MM.yyyy", Strings.Culture ?? CultureInfo.CurrentUICulture);
}

/// <summary>Chooses what to talk about and on which day.</summary>
public partial class AppointmentViewModel : ViewModelBase
{
    private const int Days = 30;

    private readonly Player _player;
    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly TransferMarket _market;
    private readonly Func<DateTime, string> _getBusyReason;
    private readonly Action _onPlanned;

    public string Title { get; }
    public string Subtitle { get; }
    public List<AppointmentKindChoice> Kinds { get; }
    /// <summary>All days of the next weeks, also those without time.</summary>
    public ObservableCollection<DateChoice> Dates { get; } = new();
    public List<string> WeekDays { get; }

    [ObservableProperty] private AppointmentKindChoice _selectedKind;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    [NotifyPropertyChangedFor(nameof(SelectedText))]
    private DateChoice? _selectedDate;
    public string SelectedText => SelectedDate?.ToString() ?? "";
    [ObservableProperty] private string _message = string.Empty;

    /// <summary>getBusyReason = match, event or other appointment on this day, empty if there is time.</summary>
    public AppointmentViewModel(Player player, Team team, GameWorld gameWorld, TransferMarket market, Func<DateTime, string> getBusyReason, Action onPlanned)
    {
        _player = player;
        _team = team;
        _gameWorld = gameWorld;
        _market = market;
        _getBusyReason = getBusyReason;
        _onPlanned = onPlanned;

        var club = gameWorld.Teams[player.TeamId!.Value];
        var culture = Strings.Culture ?? CultureInfo.CurrentUICulture;
        WeekDays = Enumerable.Range(1, 7).Select(i => culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(i % 7))).ToList();
        Title = player.FullName;
        Subtitle = Tr.F($"{Tr.Short(player.Position)}, {player.MainSkill:0.0}, {club.Name}, contract until 30.06.{player.ContractValidUntil}");
        Kinds = club.Id == team.Id
            ? [new(AppointmentKind.Extend, Tr.T("New contract"))]
            : [new(AppointmentKind.Buy, Tr.T("Buy")), new(AppointmentKind.Loan, Tr.T("Loan until the end of the season")), new(AppointmentKind.Free, Tr.T("Free transfer in the summer"))];
        _selectedKind = Kinds.FirstOrDefault(k => _market.GetObstacle(player, team, k.Kind, gameWorld.CurrentDate) == "") ?? Kinds[0];
        ShowDates();
    }

    partial void OnSelectedKindChanged(AppointmentKindChoice value) => ShowDates();

    private void ShowDates()
    {
        Dates.Clear();
        Message = string.Empty;
        var today = _gameWorld.CurrentDate.Date;
        for (var day = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); day < today; day = day.AddDays(1))
            Dates.Add(new DateChoice(day, "", isHidden: true));
        foreach (var day in Enumerable.Range(0, Days).Select(i => today.AddDays(i)).Where(d => d <= _gameWorld.SeasonEndDate))
            Dates.Add(new DateChoice(day, GetReason(day)));

        if (_gameWorld.TransferState.Appointments.FirstOrDefault(a => a.PlayerId == _player.Id) is { } planned)
        {
            Dates.Clear();
            SelectedDate = null;
            Message = Tr.F($"There is already an appointment on {planned.Date:dd.MM.yyyy}.");
        }
        else if (!Dates.Any(d => d.IsFree))
        {
            string obstacle = _market.GetObstacle(_player, _team, SelectedKind.Kind, _gameWorld.CurrentDate);
            Message = obstacle != "" ? obstacle : Tr.T("There is no free day in the next 30 days.");
        }
        SelectedDate = Dates.FirstOrDefault(d => d.IsFree);
    }

    /// <summary>Short enough for the small calendar.</summary>
    private string GetReason(DateTime day)
    {
        if (_getBusyReason(day) is { Length: > 0 } busy) return busy;
        if (_market.GetObstacle(_player, _team, SelectedKind.Kind, day) != "") return Tr.T("not allowed");
        return HasTime(_player, day) ? "" : Tr.T("no time");
    }

    partial void OnSelectedDateChanged(DateChoice? value)
    {
        foreach (var date in Dates) date.IsSelected = date == value;
    }

    [RelayCommand]
    private void ShowPlayer() => WeakReferenceMessenger.Default.Send(new ShowPlayerDetailMessage(_player, null));

    [RelayCommand]
    private void Select(DateChoice? date)
    {
        if (date is { IsFree: true }) SelectedDate = date;
    }

    /// <summary>The other side is not free every day. The same answer whenever the window is opened.</summary>
    public static bool HasTime(Player player, DateTime day) => (player.Id * 7 + day.DayOfYear * 13) % 5 > 1;

    private bool CanConfirm() => SelectedDate != null;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm()
    {
        _gameWorld.TransferState.Appointments.Add(new Appointment
        {
            PlayerId = _player.Id, Kind = SelectedKind.Kind, Date = SelectedDate!.Date,
            RivalTeamId = _market.FindRival(_player, _team, SelectedKind.Kind)?.Id
        });
        _onPlanned();
        Close();
    }

    [RelayCommand]
    private void Close() => WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
}
