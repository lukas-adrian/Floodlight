using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

/// <summary>Day of the small calendar.</summary>
public record PopupDay(CalendarDayViewModel Day, bool IsPast, bool IsEnabled, string? Tooltip, bool IsSelected)
{
    public bool IsShown => !Day.IsPlaceholder;
    public string Number => Day.IsPlaceholder ? "" : Day.DayNumber;
    public bool IsToday => Day.IsToday;
    public bool HasMatch => Day.EventArt == CalendarDayViewModel.EventDay.IsMatch;
    public bool HasPlan => Day.HasCalendarEvent;
    public bool HasAppointment => Day.HasAppointment;
}

/// <summary>
/// Month that folds out below a button. Without pick it shows what is planned, with pick a day is chosen:
/// getObstacle then says why a day is not possible, empty = it is.
/// </summary>
public partial class CalendarPopupViewModel(CalendarViewModel calendar, Func<DateTime> getToday, Action? openCalendar = null, Func<bool>? canOpenCalendar = null,
    Func<DateTime, string>? getObstacle = null, Action<DateTime>? pick = null) : ObservableObject
{
    private const int NextDates = 6;

    private int _month;
    private DateTime? _selected;

    // Text of the button
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private string _monthName = "";
    [ObservableProperty] private List<PopupDay> _days = [];
    [ObservableProperty] private string _detailsTitle = "";
    [ObservableProperty] private List<DetailRow> _details = [];
    [ObservableProperty] private bool _hasNoDetails;

    public bool IsOverview => pick == null;
    public List<string> WeekDays { get; } = Enumerable.Range(1, 7)
        .Select(i => (Strings.Culture ?? CultureInfo.CurrentUICulture).DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(i % 7))).ToList();

    // Not on a match day, there is no way back from the big calendar then
    [ObservableProperty] private bool _hasCalendar;

    /// <summary>Set by the view, closes the window.</summary>
    public Action? Close { get; set; }

    /// <summary>Call this whenever the calendar folds out.</summary>
    public void Open()
    {
        calendar.RefreshDays();
        HasCalendar = openCalendar != null && canOpenCalendar?.Invoke() != false;
        var today = getToday();
        _month = Math.Max(0, calendar.Months.ToList().FindIndex(m => m.Year == today.Year && m.Month == today.Month));
        _selected = null;
        Show();
    }

    private void Show()
    {
        if (calendar.Months.Count == 0) return;
        var today = getToday().Date;
        var month = calendar.Months[_month];
        MonthName = month.DisplayName;
        Days = month.Days.Select(day =>
        {
            if (day.IsPlaceholder) return new PopupDay(day, false, false, null, false);
            string obstacle = getObstacle?.Invoke(day.Date.Date) ?? "";
            string text = obstacle != "" ? obstacle : string.Join("\n", GetTexts(day));
            return new PopupDay(day, day.Date.Date < today, obstacle == "", text == "" ? null : text, day.Date.Date == _selected);
        }).ToList();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        if (IsOverview) ShowDetails(today);
    }

    private void ShowDetails(DateTime today)
    {
        var days = calendar.Months.SelectMany(m => m.Days).Where(d => !d.IsPlaceholder);
        if (_selected is { } selected)
        {
            DetailsTitle = Format(selected);
            Details = days.Where(d => d.Date.Date == selected).SelectMany(GetTexts).Select(t => new DetailRow(t, "")).ToList();
        }
        else
        {
            DetailsTitle = Tr.T("Next dates");
            // Something that lasts for days only counts on the first one
            Details = days.Where(d => d.Date.Date >= today).SelectMany(d => GetTexts(d, d.Date.Date > today).Select(t => new DetailRow(t, d.Date.ToString("ddd, dd.MM.", Strings.Culture ?? CultureInfo.CurrentUICulture))))
                .Take(NextDates).ToList();
        }
        HasNoDetails = Details.Count == 0;
    }

    private static string Format(DateTime date) => date.ToString("dddd, dd.MM.yyyy", Strings.Culture ?? CultureInfo.CurrentUICulture);

    private static IEnumerable<string> GetTexts(CalendarDayViewModel day) => GetTexts(day, false);

    private static IEnumerable<string> GetTexts(CalendarDayViewModel day, bool onlyFirstDay)
    {
        if (day.EventArt == CalendarDayViewModel.EventDay.IsMatch) yield return day.HasResult ? $"{day.EventText}  {day.ResultText}" : day.EventText;
        foreach (var planned in day.ScheduledEvents.Where(e => !onlyFirstDay || e.StartDate.Date == day.Date.Date)) yield return planned.Title;
        foreach (string line in day.AppointmentText.Split('\n', StringSplitOptions.RemoveEmptyEntries)) yield return line;
    }

    private bool HasPrevious() => _month > 0;
    private bool HasNext() => _month < calendar.Months.Count - 1;

    [RelayCommand(CanExecute = nameof(HasPrevious))]
    private void Previous()
    {
        _month--;
        Show();
    }

    [RelayCommand(CanExecute = nameof(HasNext))]
    private void Next()
    {
        _month++;
        Show();
    }

    [RelayCommand]
    private void Select(PopupDay? day)
    {
        if (day is not { IsEnabled: true, IsShown: true }) return;
        if (pick != null)
        {
            Close?.Invoke();
            pick(day.Day.Date.Date);
            return;
        }
        // A second click shows the next dates again
        _selected = _selected == day.Day.Date.Date ? null : day.Day.Date.Date;
        Show();
    }

    [RelayCommand]
    private void OpenCalendar()
    {
        Close?.Invoke();
        openCalendar?.Invoke();
    }
}
