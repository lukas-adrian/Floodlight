using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class CalendarDayViewModel : ObservableObject
{
    public enum EventDay
    {
        None = 0,
        IsMatch = 1,
    }
    
    public DateTime Date { get; set; }
    public string DayName => Date.ToString("ddd");
    public string DayNumber => Date.Day.ToString();
    // Match or winter break. Cup matches are added when they are drawn
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEvent))]
    private string _eventText = "";
    [ObservableProperty] private string _eventColor = "Transparent";
    [ObservableProperty] private bool _isToday;

    // Final score of the own match, empty until it has been played
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string _resultText = "";
    [ObservableProperty] private string _resultColor = "Transparent";
    public bool HasResult => ResultText.Length > 0;

    // Negotiation on this day
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAppointment))]
    private string _appointmentText = "";
    public bool HasAppointment => AppointmentText.Length > 0;
    
    // Opponent of a match day, set together with the match
    [ObservableProperty] private Team? _opponent;

    // Something is dragged over this day
    [ObservableProperty] private bool _canDrop;
    [ObservableProperty] private bool _cannotDrop;

    public EventDay EventArt { get; set; } = EventDay.None;
    public bool IsWeekend => Date.DayOfWeek == DayOfWeek.Saturday || Date.DayOfWeek == DayOfWeek.Sunday;
    public bool HasEvent => !string.IsNullOrWhiteSpace(EventText);
    
    public bool IsPlaceholder { get; set; } = false;
    
    public (Team Home, Team Away)? NextMatch { get; set; }
    // Null for a league match
    public CupFixture? CupFixture { get; set; }
    
    // Must report changes: with a plain list the view missed new events and kept old days on screen
    public ObservableCollection<CalendarEventViewModel> ScheduledEvents { get; } = new();
    public bool HasCalendarEvent => ScheduledEvents.Count > 0;
}

public class CalendarMonthViewModel
{
    public string Name { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public ObservableCollection<CalendarDayViewModel> Days { get; } = new();
    
    public string DisplayName => $"{Name} {Year}";
    
    public string ShortName => Name.Length >= 3 ? Name.Substring(0, 3).ToUpper() : Name;
}

public partial class CalendarViewModel : ViewModelBase
{
    private readonly GameWorld _gameWorld;
    private readonly Team _myTeam;
    private readonly FixtureService _fixtureService;
    public ObservableCollection<CalendarMonthViewModel> Months { get; } = new();
    private readonly CalendarEventService _calendarEventService;
    private readonly SeasonResults? _seasonResults;
    // Null without cups
    private readonly WorldSeason? _world;
    
    [ObservableProperty] private bool _isPickerOpen;
    [ObservableProperty] private EventPickerViewModel? _eventPicker;

    public ObservableCollection<EventCategoryGroup> AvailableEventGroups { get; } = new();

    
    [ObservableProperty]
    private CalendarMonthViewModel? _selectedMonth;

    public CalendarViewModel(Team myTeam, GameWorld gameWorld, FixtureService fixtureService, CalendarEventService calendarEventService, SeasonResults? seasonResults = null,
        WorldSeason? world = null)
    {
        _world = world;
        _seasonResults = seasonResults;
        _myTeam = myTeam;
        _gameWorld = gameWorld;
        _fixtureService = fixtureService;
        _calendarEventService = calendarEventService;
        LoadAvailableEventGroups();
        InitializeCalendar();
        ShowCupMatches();
        foreach (var instance in _gameWorld.ScheduledEvents)
            ShowEvent(instance);
    }

    /// <summary>True if the match of this day already has a result.</summary>
    public bool IsPlayed(CalendarDayViewModel? day) =>
        day?.CupFixture?.Match.IsPlayed ?? (day?.NextMatch is { } match && GetResult(match, day.Date) != null);

    /// <summary>Enters all cup matches of the team that are drawn by now.</summary>
    public void ShowCupMatches()
    {
        if (_world == null) return;

        foreach (var fixture in _world.GetCupFixtures(_myTeam))
        {
            var day = Months.SelectMany(m => m.Days).FirstOrDefault(d => d.Date.Date == fixture.Date.Date);
            if (day == null || day.CupFixture != null) continue;

            bool isHome = fixture.Match.HomeId == _myTeam.Id;
            var opponent = _world.GetTeam(isHome ? fixture.Match.AwayId : fixture.Match.HomeId);
            string place = fixture.Round.IsNeutral ? "N" : isHome ? "H" : "A";
            day.CupFixture = fixture;
            day.NextMatch = isHome ? (_myTeam, opponent) : (opponent, _myTeam);
            day.Opponent = opponent;
            day.EventArt = CalendarDayViewModel.EventDay.IsMatch;
            day.EventText = Tr.F($"vs {opponent.Name} ({place}), {fixture.Cup.Name}");
            day.EventColor = CupColor;
        }
    }

    /// <summary>Enters all negotiations and events in the stadium, call this after every change.</summary>
    public void ShowAppointments()
    {
        var texts = _gameWorld.TransferState.Appointments.Where(a => _gameWorld.Players.ContainsKey(a.PlayerId))
            .ToDictionary(a => a.Date.Date, a => TransferViewModel.GetText(a, _gameWorld.Players[a.PlayerId]));
        foreach (var day in Months.SelectMany(m => m.Days)) 
            day.AppointmentText = string.Join("\n", (day.IsPlaceholder ? [] : GetNotes(day.Date)).Prepend(texts.GetValueOrDefault(day.Date.Date, "")).Where(t => t != ""));
    }

    /// <summary>Start and end of the transfer window and the events in the own stadium on this day.</summary>
    public IEnumerable<string> GetNotes(DateTime date)
    {
        if (!TransferMarket.IsOpen(date)) return GetStadiumEvents(date);
        string window = !TransferMarket.IsOpen(date.AddDays(-1)) ? Tr.T("Transfer window opens")
            : !TransferMarket.IsOpen(date.AddDays(1)) ? Tr.T("Transfer window: last day") : "";
        return window == "" ? GetStadiumEvents(date) : GetStadiumEvents(date).Prepend(window);
    }

    /// <summary>Names of the booked events in the own stadium on this day.</summary>
    public IEnumerable<string> GetStadiumEvents(DateTime date) =>
        _gameWorld.HomeGround?.Events.Where(e => e.Date.Date == date.Date).Select(e => Tr.F($"Stadium: {e.Name}")) ?? [];

    /// <summary>
    /// Why there is no time for a negotiation: match, event or another appointment. Empty text = there is time.
    /// In a training camp the manager can still use the telephone.
    /// </summary>
    public string GetBusyReason(DateTime date)
    {
        var day = Months.SelectMany(m => m.Days).FirstOrDefault(d => d.Date.Date == date.Date);
        if (day == null) return Tr.T("not allowed");
        if (day.EventArt == CalendarDayViewModel.EventDay.IsMatch) return Tr.T("Match");
        if (_gameWorld.TransferState.Appointments.Any(a => a.Date.Date == date.Date)) return Tr.T("Appointment");
        return day.ScheduledEvents.FirstOrDefault(e => e.Category != EventCategory.Training)?.Title ?? "";
    }

    /// <summary>Why an appointment is not possible on another day, set by MainGameViewModel. Empty text = it is.</summary>
    public Func<Appointment, DateTime, string>? GetAppointmentObstacle { get; set; }

    public CalendarDayViewModel? GetMatchDay(DateTime date) => Months.SelectMany(m => m.Days)
        .FirstOrDefault(d => d.Date.Date == date.Date && d.EventArt == CalendarDayViewModel.EventDay.IsMatch);

    /// <summary>Negotiation on this day, it can be moved.</summary>
    public Appointment? GetAppointment(CalendarDayViewModel day) => _gameWorld.TransferState.Appointments.FirstOrDefault(a => a.Date.Date == day.Date.Date);

    public bool CanDrag(object item) => item switch
    {
        EventDefinitionViewModel => true,
        CalendarEventViewModel planned => planned.StartDate.Date >= _gameWorld.CurrentDate.Date,
        Appointment appointment => appointment.Date.Date >= _gameWorld.CurrentDate.Date,
        _ => false
    };

    public static string GetDragText(object item) => item switch
    {
        EventDefinitionViewModel definition => definition.Title,
        CalendarEventViewModel planned => planned.Title,
        _ => Tr.T("Appointment")
    };

    /// <summary>Why something cannot be dropped on this day. Empty text = it can.</summary>
    public string GetDropObstacle(object item, CalendarDayViewModel day)
    {
        if (day.IsPlaceholder || day.Date.Date < _gameWorld.CurrentDate.Date) return Tr.T("This day is over.");
        if (item is Appointment appointment)
        {
            if (day.Date.Date == appointment.Date.Date) return "";
            return GetBusyReason(day.Date) is { Length: > 0 } busy ? busy : GetAppointmentObstacle?.Invoke(appointment, day.Date) ?? "";
        }

        var (days, except, cost) = item switch
        {
            EventDefinitionViewModel definition => (Math.Clamp(definition.Definition.DefaultDurationDays, definition.Definition.MinDays, definition.Definition.MaxDays),
                (CalendarEventInstance?)null, _calendarEventService.GetCost(definition.Definition, null, definition.Definition.MinDays)),
            CalendarEventViewModel planned => (planned.Instance.DurationDays, planned.Instance, 0L),
            _ => throw new ArgumentException(item.GetType().Name)
        };
        var end = day.Date.AddDays(days - 1);
        var kind = item is EventDefinitionViewModel chosen ? chosen.Definition : _calendarEventService.Definitions[((CalendarEventViewModel)item).Instance.DefinitionId];
        if (!CalendarEventService.IsInMonth(kind, day.Date))
            return Tr.F($"Only possible in: {string.Join(", ", kind.Months.Select(month => new DateTime(2000, month, 1).ToString("MMMM")))}");
        if (HasLeagueMatch(day.Date, end)) return Tr.T("There is a match at that time.");
        if (_calendarEventService.HasConflict(day.Date, end, except)) return Tr.T("There is already an event at that time.");
        if (item is CalendarEventViewModel friendly && _calendarEventService.GetOpponents(friendly.Instance).FirstOrDefault(t => !_calendarEventService.IsFree(t, day.Date, end)) is { } busyClub)
            return Tr.F($"{busyClub.Name} has no time on this day.");
        return _calendarEventService.CanPay(cost) ? "" : Tr.F($"The club cannot pay {FinanceViewModel.FormatMoney(cost)}.");
    }

    /// <summary>Puts a new event into the calendar or moves an event or an appointment.</summary>
    public void Drop(object item, CalendarDayViewModel day)
    {
        if (GetDropObstacle(item, day) != "") return;
        switch (item)
        {
            case Appointment appointment:
                appointment.Date = day.Date.Date;
                ShowAppointments();
                break;
            case CalendarEventViewModel planned:
                RemoveEvent(planned.Instance);
                _calendarEventService.Move(planned.Instance, day.Date);
                ShowEvent(planned.Instance);
                break;
            case EventDefinitionViewModel definition:
                // Length and place are chosen in the window, everything else is planned at once
                OpenEventPicker(day);
                EventPicker?.SelectDefinitionCommand.Execute(definition);
                break;
        }
    }

    // --- Planning from other pages ---

    public const string FanClubMeeting = "fanclubtreffen";

    /// <summary>Why no event of one day can be planned on this day, empty = it can.</summary>
    public string GetEventObstacle(DateTime date) => date.Date <= _gameWorld.CurrentDate.Date ? Tr.T("This day is over.")
        : _calendarEventService.IsOnMatchDay(date, date) || HasLeagueMatch(date, date) ? Tr.T("There is a match at that time.")
        : _calendarEventService.HasConflict(date, date) ? Tr.T("There is already an event at that time.") : "";

    public long GetCost(string definitionId) =>
        _calendarEventService.Definitions.TryGetValue(definitionId, out var def) ? _calendarEventService.GetCost(def, null, def.MinDays) : 0;

    /// <summary>The next event of this kind that has not started yet.</summary>
    public CalendarEventInstance? GetPlanned(string definitionId) => _gameWorld.ScheduledEvents
        .Where(e => e.DefinitionId == definitionId && e.StartDate.Date > _gameWorld.CurrentDate.Date).MinBy(e => e.StartDate);

    /// <summary>Plans an event of one day. The text says why it is not possible, empty = done.</summary>
    public string Plan(string definitionId, DateTime date)
    {
        if (!_calendarEventService.Definitions.TryGetValue(definitionId, out var def)) return Tr.T("not allowed");
        long cost = _calendarEventService.GetCost(def, null, 1);
        if (!_calendarEventService.CanPay(cost)) return Tr.F($"The club cannot pay {FinanceViewModel.FormatMoney(cost)}.");
        if (GetEventObstacle(date) is { Length: > 0 } obstacle) return obstacle;
        ShowEvent(_calendarEventService.ScheduleEvent(def, date, date));
        return "";
    }

    public void CancelPlanned(CalendarEventInstance instance)
    {
        if (_calendarEventService.Cancel(instance.InstanceId)) RemoveEvent(instance);
    }

    private void RemoveEvent(CalendarEventInstance instance)
    {
        foreach (var day in Months.SelectMany(m => m.Days))
            foreach (var entry in day.ScheduledEvents.Where(e => e.Instance == instance).ToList())
                day.ScheduledEvents.Remove(entry);
    }

    private const string CupColor = "#8E44AD";

    private MatchRecord? GetResult((Team Home, Team Away) match, DateTime date) =>
        _seasonResults?.GetResult(match.Home, match.Away, _fixtureService.GetMatchday(date));

    /// <summary>Enters an event on all days it lasts.</summary>
    private void ShowEvent(CalendarEventInstance instance)
    {
        if (!_calendarEventService.Definitions.TryGetValue(instance.DefinitionId, out var def)) return;

        foreach (var day in Months.SelectMany(m => m.Days).Where(d => instance.IsActiveOn(d.Date)))
            day.ScheduledEvents.Add(new CalendarEventViewModel(instance, def) { Opponents = string.Join(", ", _calendarEventService.GetOpponents(instance).Select(t => t.Name)) + (instance.IsAway ? $" ({Tr.T("Away")})" : "") });
    }

    private bool HasLeagueMatch(DateTime start, DateTime end) => Months.SelectMany(m => m.Days)
        .Any(d => d.EventArt == CalendarDayViewModel.EventDay.IsMatch && d.Date.Date >= start.Date && d.Date.Date <= end.Date);
    
    /// <summary>Opens on the current month.</summary>
    public void OnActivated()
    {
        RefreshDays();
        SelectCurrentMonth();
    }

    /// <summary>Marks today and shows the results so far.</summary>
    public void RefreshDays()
    {
        ShowCupMatches();
        ShowAppointments();
        LoadAvailableEventGroups();
        var today = _gameWorld.CurrentDate.Date;
        foreach (var day in Months.SelectMany(m => m.Days))
        {
            day.IsToday = day.Date.Date == today;
            if (day.HasResult || day.NextMatch is not { } match) continue;

            int difference;
            if (day.CupFixture is { } fixture)
            {
                if (!fixture.Match.IsPlayed) continue;
                // Penalties decide the colour of a draw
                difference = fixture.Match.HomeGoals!.Value - fixture.Match.AwayGoals!.Value;
                if (difference == 0) difference = (fixture.Match.HomePenalties ?? 0) - (fixture.Match.AwayPenalties ?? 0);
                day.ResultText = fixture.Match.ResultText;
            }
            else
            {
                var result = GetResult(match, day.Date);
                if (result == null) continue;
                difference = result.HomeGoals - result.AwayGoals;
                day.ResultText = $"{result.HomeGoals} : {result.AwayGoals}";
            }
            if (match.Home.Id != _myTeam.Id) difference = -difference;
            // Green = won, grey = drawn, red = lost
            day.ResultColor = difference > 0 ? "#1E8449" : difference < 0 ? "#C0392B" : "#5D6D7E";
        }
    }

    private void SelectCurrentMonth()
    {
        SelectedMonth = Months.FirstOrDefault(m => m.Month == _gameWorld.CurrentDate.Month && m.Year == _gameWorld.CurrentDate.Year)
                        ?? Months.FirstOrDefault();
    }

    [RelayCommand]
    private void OpenEventPicker(CalendarDayViewModel day)
    {
        if (day.IsPlaceholder) return;
        if (day.Opponent is { } opponent)
        {
            WeakReferenceMessenger.Default.Send(new ShowClubMessage(opponent.Id));
            return;
        }
        // Nothing can be planned for days that are already over
        if (day.Date.Date < _gameWorld.CurrentDate.Date) return;

        EventPicker = new EventPickerViewModel(_calendarEventService, _gameWorld, day.Date, HasLeagueMatch)
        {
            ExistingEvent = day.ScheduledEvents.FirstOrDefault()
        };
        EventPicker.OnEventScheduled = instance =>
        {
            ShowEvent(instance);
            LoadAvailableEventGroups();
            IsPickerOpen = false;
            EventPicker = null;
        };
        EventPicker.OnEventDeleted = instance =>
        {
            RemoveEvent(instance);
            LoadAvailableEventGroups();
            IsPickerOpen = false;
            EventPicker = null;
        };
        EventPicker.OnCancelled = () =>
        {
            IsPickerOpen = false;
            EventPicker = null;
        };

        IsPickerOpen = true;
    }
    
    /// <summary>Some events only appear in some months or after a title.</summary>
    private void LoadAvailableEventGroups()
    {
        AvailableEventGroups.Clear();
        // Also one month before, otherwise nobody finds them in time
        var today = _gameWorld.CurrentDate;
        var definitions = _calendarEventService.GetAvailableDefinitions(_gameWorld)
            .Where(d => CalendarEventService.IsInMonth(d, today) || CalendarEventService.IsInMonth(d, today.AddMonths(1)));
        foreach (var group in definitions.GroupBy(d => d.Category).OrderBy(g => g.Key))
        {
            var g = new EventCategoryGroup { Category = group.Key };
            foreach (var def in group) g.Events.Add(new EventDefinitionViewModel(def));
            AvailableEventGroups.Add(g);
        }
    }

    private void InitializeCalendar()
    {
        var rules = _myTeam.League.Rules;

        DateTime startDate;
        DateTime endDate;

        if (rules != null)
        {

            List<(Team Home, Team Away)[]> fixtures = _fixtureService.GetAllFixtures();
            
            // Not the current date: a game loaded after New Year is still in the same season
            int year = _gameWorld.PreSeasonStartDate.Year;
            
            (startDate, endDate) = SeasonCalendar.GetSeason(rules, year);
            var (winterStart, winterEnd) = SeasonCalendar.GetWinterBreak(rules, year);
            var matchDates = _world?.Get(_myTeam.League).Dates ?? SeasonCalendar.GetMatchDates(rules, year, fixtures.Count);
            
            // Cup finals are after the last matchday
            GenerateDays(startDate, _gameWorld.SeasonEndDate > endDate ? _gameWorld.SeasonEndDate : endDate, rules, winterStart, winterEnd);
            
            ShowLeagueMatches(fixtures, matchDates);
        }
        else
        {
            // Fallback
            startDate = _gameWorld.PreSeasonStartDate;
            endDate = _gameWorld.SeasonEndDate;
            GenerateDays(startDate, endDate, null, DateTime.MinValue, DateTime.MinValue);
        }

        // Select current month
        SelectCurrentMonth();
    }

    /// <summary>The championship round is drawn during the season.</summary>
    public void ShowNewLeagueMatches()
    {
        if (_world != null) ShowLeagueMatches(_fixtureService.GetAllFixtures(), _world.Get(_myTeam.League).Dates);
    }

    private void ShowLeagueMatches(List<(Team Home, Team Away)[]> fixtures, List<DateTime> matchDates)
    {
        _fixtureService.AssignDates(matchDates);

        for (int i = 0; i < fixtures.Count; i++)
        {
            var matchDate = matchDates[i];
            var round = fixtures[i];

            var myMatch = round.FirstOrDefault(m =>
                m.Home?.Id == _myTeam.Id || m.Away?.Id == _myTeam.Id);

            if (myMatch != default)
            {
                var opponent = myMatch.Home?.Id == _myTeam.Id ? myMatch.Away : myMatch.Home;
                bool isHome = myMatch.Home?.Id == _myTeam.Id;

                foreach (var month in Months)
                {
                    var day = month.Days.FirstOrDefault(d => d.Date.Date == matchDate.Date);
                    if (day != null)
                    {
                        day.EventText = isHome
                            ? Tr.F($"vs {opponent?.Name} (H)")
                            : Tr.F($"vs {opponent?.Name} (A)");
                        day.EventColor = isHome ? "#e74c3c" : "#2ecc71";
                        day.EventArt = CalendarDayViewModel.EventDay.IsMatch;
                        day.NextMatch = myMatch;
                        day.Opponent = opponent;
                    }
                }
            }
        }
    }

    private void GenerateDays(DateTime start, DateTime end, LeagueRules? rules, DateTime winterStart, DateTime winterEnd)
    {
        // Full months from pre-season on: the weekday columns need the first of the month
        var calendarStart = start.AddDays(-28);
        if (_gameWorld.PreSeasonStartDate < calendarStart) calendarStart = _gameWorld.PreSeasonStartDate;
        calendarStart = new DateTime(calendarStart.Year, calendarStart.Month, 1);
        var currentDate = calendarStart;

        CalendarMonthViewModel? currentMonthVM = null;

        while (currentDate <= end)
        {
            if (currentMonthVM == null || currentMonthVM.Month != currentDate.Month)
            {
                currentMonthVM = new CalendarMonthViewModel
                {
                    Name = currentDate.ToString("MMMM"),
                    Year = currentDate.Year,
                    Month = currentDate.Month
                };
                Months.Add(currentMonthVM);

                // Add empty placeholder days to align Monday = column 1
                var firstDay = new DateTime(currentDate.Year, currentDate.Month, 1);
                int dayOfWeek = (int)firstDay.DayOfWeek;
                int offset = dayOfWeek == 0 ? 6 : dayOfWeek - 1; // Monday = 0, Sunday = 6
                for (int p = 0; p < offset; p++)
                {
                    currentMonthVM.Days.Add(new CalendarDayViewModel
                    {
                        Date = DateTime.MinValue,
                        IsPlaceholder = true
                    });
                }
            }

            var dayVM = new CalendarDayViewModel
            {
                Date = currentDate,
                IsToday = currentDate.Date == _gameWorld.CurrentDate.Date
            };

            bool isWinterBreak = currentDate >= winterStart && currentDate <= winterEnd;
            if (isWinterBreak)
                dayVM.EventText = Tr.T("Winter Break");

            currentMonthVM.Days.Add(dayVM);
            currentDate = currentDate.AddDays(1);
        }
    }
}
