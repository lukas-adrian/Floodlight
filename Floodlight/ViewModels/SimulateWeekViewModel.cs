using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class RealDay : ViewModelBase
{
    public DateTime Date { get; set; }
    public TrainingDayViewModel Training { get; set; }
    public CalendarDayViewModel? Calendar { get; set; }
    
    public bool IsMatchDay => Calendar?.EventArt == CalendarDayViewModel.EventDay.IsMatch;
    public string MatchEventText => Calendar?.EventText ?? string.Empty;
    //public bool IsRestDay => Training.Slots.All(s => s.Type == "Free");
    public string DayName => $"{Training.DayName} {Date:dd.MM}";
    
    public string TrainingSummary 
    { 
        get => Training?.TrainingSummary ?? string.Empty;
        set 
        {
            if (Training != null)
            {
                Training.TrainingSummary = value;
                OnPropertyChanged();
            }
        }
    }
    
    // Everybody who got injured in the training of this day
    [ObservableProperty] private string _injuryText = string.Empty;
    [ObservableProperty] private string _event1 = string.Empty;
    [ObservableProperty] private bool _isHighlighted;
    [ObservableProperty] private bool _isProcessed;
}

/// <summary>Button to the page where the manager can answer what has stopped the week.</summary>
public record PauseTarget(string Text, ICommand Command);

public partial class SimulateWeekViewModel : ViewModelBase
{
    private readonly Team _myTeam;
    private readonly GameWorld _gameWorld;
    private readonly CalendarViewModel? _calendarViewModel;
    private readonly TrainingViewModel _trainingViewModel;
    private (Team Home, Team Away)? _pendingMatchTeams;
    private readonly CalendarEventService _calendarEventService;

    // Called at the end of a day. A text means that the week stops, it says why
    public Func<DateTime, string>? DayFinished { get; set; }
    // The week was stopped
    public Action? Paused { get; set; }
    public Func<HumorNews, Task>? EventFinished { get; set; }
    public Action? RequestNavigateToFormation { get; set; }
    // Called when a week is completely over, before the lineup screen is shown
    public Func<Task>? WeekFinished { get; set; }
    // Called at the beginning of a day, the week waits until it is done
    public Func<DateTime, Task>? DayStarted { get; set; }
    public Action<(Team Home, Team Away)>? RequestNavigateToPreMatch { get; set; } // FIX: Changed signature
    public Action<MatchSimulationViewModel>? RequestNavigateToMatch { get; set; }

    [ObservableProperty] private string _opponentName = "Unknown";
    [ObservableProperty] private string _competitionName = "League";
    [ObservableProperty] private string _dateText = "Next Saturday";

    // Simulation Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWeekVisible))]
    private bool _isSimulationVisible;
    // Stopped between two days, the next start goes on with the next day
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWeekVisible))]
    private bool _isPaused;
    [ObservableProperty] private string _pauseText = string.Empty;
    // Set together with the reason by DayFinished
    [ObservableProperty] private List<PauseTarget> _pauseTargets = new();
    // The manager wants to stop after this day
    [ObservableProperty] private bool _isStopRequested;
    public bool IsWeekVisible => IsSimulationVisible || IsPaused;
    [ObservableProperty] private string _currentSimulationDay = string.Empty;
    [ObservableProperty] private int _currentSimulationDayIndex = -1;
    [ObservableProperty] private string _currentSimulationActivity = string.Empty;
    [ObservableProperty] private string _currentSimulationEvent = string.Empty;
    [ObservableProperty] private string _trainingSummary = string.Empty;
    [ObservableProperty] private string _event1 = string.Empty;
    [ObservableProperty] private string _event2 = string.Empty;
    [ObservableProperty] private bool _isProcessed;
    [ObservableProperty] private bool _isMatchReady;
    [ObservableProperty] private MatchSimulationViewModel _pendingMatch;
        
    public ObservableCollection<RealDay> Week { get; } = new();
    
    [ObservableProperty] private bool _isSimulatingLeagueMatches;

    [ObservableProperty] private string _leagueSimulationStatus = string.Empty;

    public ICommand StartSimulationCommand { get; }

    [RelayCommand]
    private void Stop() => IsStopRequested = true;

    // --- Speed ---

    private readonly SettingsService _settings = new();
    // Seconds every day stays on the screen after its result
    private static readonly double[] DaySeconds = [4, 3, 2, 1, 0.5, 0];
    public static int SpeedCount => DaySeconds.Length;
    private static double GetSeconds(int speed) => DaySeconds[Math.Clamp(speed, 1, SpeedCount) - 1];

    /// <summary>Also for the settings.</summary>
    public static string GetSpeedText(int speed) => GetSeconds(speed) is > 0 and var seconds ? Tr.F($"{seconds:0.#} s per day") : Tr.T("no waiting");

    // Step of the slider, 1 = slow. Stays for the next weeks
    public int Speed
    {
        get => _settings.Settings.WeekSpeed;
        set
        {
            if (value == Speed) return;
            _settings.Change(s => s.WeekSpeed = value);
            ShowSpeed();
        }
    }
    public int MaxSpeed => SpeedCount;
    public string SpeedText => GetSpeedText(Speed);

    /// <summary>It may have been changed in the settings.</summary>
    public void LoadSpeed()
    {
        _settings.Load();
        ShowSpeed();
    }

    private void ShowSpeed()
    {
        OnPropertyChanged(nameof(Speed));
        OnPropertyChanged(nameof(SpeedText));
    }

    /// <summary>Time to read the day. A new speed counts at once, who wants to stop does not wait.</summary>
    private async Task WaitForReader()
    {
        // The view has to show the day in any case
        await Task.Delay(1);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!IsStopRequested && watch.Elapsed.TotalSeconds < GetSeconds(Speed)) await Task.Delay(30);
    }

    public void OnActivated()
    {
        // If a match is already pending, re-trigger navigation to PreMatch
        if (IsMatchReady && _pendingMatchTeams.HasValue)
        {
            RequestNavigateToPreMatch?.Invoke(_pendingMatchTeams.Value);
            return;
        }

        _ = StartSimulation();
    }

    public SimulateWeekViewModel(
        Team myTeam,
        GameWorld gameWorld,
        TrainingViewModel trainingViewModel,
        CalendarEventService calendarEventService,
        CalendarViewModel? calendarViewModel = null)
    {
        _myTeam = myTeam;
        _gameWorld = gameWorld;
        _calendarViewModel = calendarViewModel;
        _trainingViewModel = trainingViewModel;
        _calendarEventService = calendarEventService;
    
        StartSimulationCommand = new AsyncRelayCommand(StartSimulation);
        InitializeWeek();
    }

    private void InitializeWeek()
    {
        Week.Clear();

        var today = _gameWorld.CurrentDate;
        _trainingViewModel.SelectWeek(today);
        int daysFromMonday = ((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        var monday = today.AddDays(-daysFromMonday);
        
        for (int i = 0; i < 7; i++)
        {
            var date = monday.AddDays(i);
            var realDay = new RealDay
            {
                Date = date,
                //DayName = $"{.DayName} {date:dd.MM}",
                Training = _trainingViewModel.Week[i],
                Calendar = GetCalendarDay(date)
            };
            Week.Add(realDay);
        }
    }
    
    private CalendarDayViewModel? GetCalendarDay(DateTime date)
    {
        if (_calendarViewModel == null) return null;
    
        foreach (var month in _calendarViewModel.Months)
        {
            var found = month.Days.FirstOrDefault(d => d.Date.Date == date.Date);
            if (found != null) return found;
        }
        return null;
    }
    
    public void ClearPendingMatch()
    {
        IsMatchReady = false;
        _pendingMatchTeams = null;
    }
    
    public async Task ResumeAfterMatch()
    {
        ClearPendingMatch();
        IsSimulationVisible = true;
        // The day of the match
        PlayerAvailability.Heal(_myTeam, 1);

        string reason = DayFinished?.Invoke(_gameWorld.CurrentDate.Date) ?? "";
        int next = Week.IndexOf(Week.First(d => d.Date.Date == _gameWorld.CurrentDate.Date)) + 1;
        if (reason != "" && next < Week.Count)
        {
            Week[next - 1].IsProcessed = true;
            Week[next - 1].IsHighlighted = false;
            _gameWorld.CurrentDate = _gameWorld.CurrentDate.AddDays(1);
            Pause(reason);
            return;
        }

        // Go on with the day after the match
        await SimulateDays(next);
    }
    
    private async Task StartSimulation()
    {
        if (IsSimulationVisible) return;
        IsSimulationVisible = true;
        IsStopRequested = false;

        if (IsPaused)
        {
            IsPaused = false;
            // The training may have been changed meanwhile, the days before keep their texts
            var before = Week.Select(d => (d.TrainingSummary, d.InjuryText, d.Event1, d.IsProcessed)).ToList();
            InitializeWeek();
            for (int i = 0; i < Week.Count; i++)
                if (before[i].IsProcessed)
                    (Week[i].TrainingSummary, Week[i].InjuryText, Week[i].Event1, Week[i].IsProcessed) = before[i];
            await SimulateDays(Week.IndexOf(Week.First(d => d.Date.Date == _gameWorld.CurrentDate.Date)));
            return;
        }

        InitializeWeek();
        // A loaded game can start in the middle of the week, the days before are already over
        int firstDay = Week.IndexOf(Week.First(d => d.Date.Date == _gameWorld.CurrentDate.Date));
        // Saved after full time: go on with the next day instead of playing the match again
        if (_calendarViewModel?.IsPlayed(Week[firstDay].Calendar) == true) firstDay++;
        if (firstDay == Week.Count)
        {
            _gameWorld.CurrentDate = _gameWorld.CurrentDate.AddDays(1);
            InitializeWeek();
            firstDay = 0;
        }

        foreach (var d in Week)
        {
            d.IsProcessed = false;
            d.Training.TrainingSummary = "";
        }
        
        for (int dayIdx = 0; dayIdx < firstDay; dayIdx++)
            Week[dayIdx].IsProcessed = true;

        await SimulateDays(firstDay);
    }

    private void Pause(string reason)
    {
        PauseText = reason;
        IsPaused = true;
        IsStopRequested = false;
        IsSimulationVisible = false;
        Paused?.Invoke();
    }

    /// <summary>Simulates the week from this day on. Stops at a match, there can be more than one per week.</summary>
    private async Task SimulateDays(int firstDay)
    {
        LoadSpeed();
        for (int dayIdx = firstDay; dayIdx < Week.Count; dayIdx++)
        {
            var day = Week[dayIdx];
            _gameWorld.CurrentDate = day.Date;
            day.IsHighlighted = true;
            CurrentSimulationDayIndex = dayIdx;
            
            DateTime currentSimDate =  day.Date;
            var events = GetSimulationEvents(currentSimDate);
            day.Event1 = string.Join("\n", events.Distinct());

            if (DayStarted != null) await DayStarted(day.Date);

            var avgCondBefore = _myTeam.Players.Average(p => p.Condition);
            var avgFreshBefore = _myTeam.Players.Average(p => p.Freshness);
            var avgFormBefore = _myTeam.Players.Average(p => p.Form);
            var fitBefore = _myTeam.Players.Where(p => p.InjuryDaysRemaining == 0).ToList();

            if (day.IsMatchDay)
            {
                IsMatchReady = true;
                var matchData = day.Calendar.NextMatch.Value;
                _pendingMatchTeams = (matchData.Home, matchData.Away);
                IsSimulationVisible = false;
                RequestNavigateToPreMatch?.Invoke(_pendingMatchTeams.Value);
                return;
            }

            await _trainingViewModel.SimulateDay(day.Training);

            // --- EVENT SYSTEM HOOK ---
            var activeEvents = _calendarEventService.ApplyDailyEffects(day.Date);

            // Check if any event ending today needs result resolution
            foreach (var instance in activeEvents)
            {
                if (instance.EndDate.Date == day.Date.Date && !instance.IsResolved)
                {
                    if (_calendarEventService.Finish(instance, day.Date, Random.Shared) is { } news && EventFinished != null) await EventFinished(news);
                }
            }
            // --- END EVENT SYSTEM HOOK ---

            var injuries = fitBefore.Where(p => p.InjuryDaysRemaining > 0)
                .Select(p => Tr.F($"{p.ShortName} injured, {p.InjuryDaysRemaining} days")).ToList();

            await _trainingViewModel.ApplyDailyRecovery();

            // The whole day including the night. The form only changes by tenths, so whole numbers would always be 0
            double cond = _myTeam.Players.Average(p => p.Condition);
            double fresh = _myTeam.Players.Average(p => p.Freshness);
            double form = _myTeam.Players.Average(p => p.Form);
            day.TrainingSummary = Tr.F($"Condition {cond:0.0} ({cond - avgCondBefore:+0.0;-0.0;0.0})   Freshness {fresh:0.0} ({fresh - avgFreshBefore:+0.0;-0.0;0.0})   Form {form:0.0} ({form - avgFormBefore:+0.00;-0.00;0.00})");
            day.InjuryText = string.Join("\n", injuries);
            await WaitForReader();
            day.IsHighlighted = false;
            day.IsProcessed = true;

            // On Sunday the week is over anyway
            string reason = DayFinished?.Invoke(day.Date) ?? "";
            if (reason == "" && IsStopRequested) reason = Tr.T("You have stopped the week.");
            if (reason != "" && dayIdx < Week.Count - 1)
            {
                Pause(reason);
                return;
            }
        }

        if (WeekFinished != null) await WeekFinished();
        IsSimulationVisible = false;

        RequestNavigateToFormation?.Invoke();
    }

    private List<string> GetSimulationEvents(DateTime date)
    {
        var results = new List<string>();
        if (_calendarViewModel == null) return results;
        results.AddRange(_calendarViewModel.GetNotes(date));

        foreach (var month in _calendarViewModel.Months)
        {
            var dayWithEvent = month.Days.FirstOrDefault(d => d.Date.Date == date.Date && !string.IsNullOrEmpty(d.EventText));
            if (dayWithEvent != null)
                results.Add(dayWithEvent.EventText);
        }
        return results;
    }
}

public class MatchResultDisplay : INotifyPropertyChanged
{
    public int HomeTeamId { get; set; }
    public Team? HomeTeam { get; init; }
    public Team? AwayTeam { get; init; }
    public string HomeTeamName { get; set; } = string.Empty;
    public int AwayTeamId { get; set; }
    public string AwayTeamName { get; set; } = string.Empty;
    
    private int _homeGoals;
    private int _awayGoals;
    
    public int HomeGoals
    {
        get => _homeGoals;
        set { _homeGoals = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HomeGoals))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScoreText))); }
    }
    
    public int AwayGoals
    {
        get => _awayGoals;
        set { _awayGoals = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AwayGoals))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScoreText))); }
    }
    
    private string _lastGoalText = string.Empty;
    // Minute and scorer of the last goal
    public string LastGoalText
    {
        get => _lastGoalText;
        set { _lastGoalText = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LastGoalText))); }
    }

    private bool _isNew;
    // Goal in the last minutes
    public bool IsNew
    {
        get => _isNew;
        set { _isNew = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNew))); }
    }

    public string ScoreText => $"{HomeGoals} : {AwayGoals}";
    public bool IsMyTeam { get; set; }
    public string DisplayText => $"{HomeTeamName} {HomeGoals} : {AwayGoals} {AwayTeamName}";
    public string ResultColor => IsMyTeam ? "#4CAF50" : "#FFFFFF";
    
    public event PropertyChangedEventHandler? PropertyChanged;
}