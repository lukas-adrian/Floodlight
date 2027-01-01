using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Resources;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class BottomMenuViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _activeViewName = "LINEUP";

    public ICommand? NavigateCommand { get; set; }
    // Opens the chapter of the present page
    public ICommand? HelpCommand { get; init; }

    public MascotViewModel Mascot { get; } = new();

    // Folds out from the date, set by MainGameViewModel
    public CalendarPopupViewModel? Dates { get; init; }

    // Its speed can be set above the button that starts it
    public SimulateWeekViewModel? Week { get; init; }

    // Current game date, filled by MainGameViewModel
    [ObservableProperty]
    private string _dateText = string.Empty;

    [ObservableProperty]
    private string? _lineupText;
    [ObservableProperty]
    private string? _squadText;
    [ObservableProperty]
    private string? _tacticsText;
    [ObservableProperty]
    private string? _trainingText;
    [ObservableProperty]
    private string? _stadiumText;
    [ObservableProperty]
    private string? _financeText;
    [ObservableProperty]
    private string? _saveloadText;
    [ObservableProperty]
    private string? _settingsText;
    [ObservableProperty]
    private string? _calendarText;
    [ObservableProperty]
    private string? _statisticsText;
    [ObservableProperty]
    private string? _transfersText;
    [ObservableProperty]
    private string? _youthText;
    // Number of offers and news, empty if there are none
    [ObservableProperty]
    private string _transferBadge = string.Empty;
    [ObservableProperty]
    private string? _careerText;
    // Number of offers of other clubs, empty if there are none
    [ObservableProperty]
    private string _careerBadge = string.Empty;
    // Number of reports about the house rules, empty if there are none
    [ObservableProperty]
    private string _trainingBadge = string.Empty;
    // Number of requests for events, empty if there are none
    [ObservableProperty]
    private string _stadiumBadge = string.Empty;
    // Result of the last autosave, empty before the first one
    [ObservableProperty]
    private string _autosaveText = "";
    [ObservableProperty]
    private string? _startWeekText;
    // The week was stopped between two days
    [ObservableProperty]
    private bool _isWeekPaused;

    partial void OnIsWeekPausedChanged(bool value) => UpdateStrings();

    public Bitmap? FormationIcon => StyleService.GetBitmap(StyleService.FormationIconPath);
    public Bitmap? TacticsIcon => StyleService.GetBitmap(StyleService.TacticsIconPath);
    public Bitmap? TrainingIcon => StyleService.GetBitmap(StyleService.TrainingIconPath);
    public Bitmap? StadiumIcon => StyleService.GetBitmap(StyleService.StadiumIconPath);
    public Bitmap? FinanceIcon => StyleService.GetBitmap(StyleService.FinanceIconPath);
    public Bitmap? SettingsIcon => StyleService.GetBitmap(StyleService.SettingsIconPath);

    /// <summary>Another style can have other pictures.</summary>
    public void LoadIcons()
    {
        OnPropertyChanged(nameof(FormationIcon));
        OnPropertyChanged(nameof(TacticsIcon));
        OnPropertyChanged(nameof(TrainingIcon));
        OnPropertyChanged(nameof(StadiumIcon));
        OnPropertyChanged(nameof(FinanceIcon));
        OnPropertyChanged(nameof(SettingsIcon));
        Mascot.Refresh();
    }
    
    public BottomMenuViewModel()
    {
        UpdateStrings();
    }

    public void UpdateStrings()
    {
        LineupText = Strings.Menu_Lineup;
        SquadText = Tr.T("Squad");
        TacticsText = Strings.Menu_Tactics;
        TrainingText = Tr.T("Training");
        StadiumText = Strings.Menu_Stadium;
        FinanceText = Strings.Menu_Finance;
        SettingsText = Strings.Menu_Settings;
        SaveloadText = Tr.T("Save");
        CalendarText = Strings.Menu_Calendar;
        StatisticsText = Strings.Menu_Statistics;
        TransfersText = Strings.Menu_Transfers;
        YouthText = Tr.T("Youth");
        CareerText = Tr.T("Board");
        StartWeekText = IsWeekPaused ? Tr.T("Continue week") : Tr.T("Start week");
    }
}
