using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Services;
using System;
using System.Linq;

namespace Floodlight.ViewModels;

public partial class MainMenuViewModel : ViewModelBase
{
    public Action<string>? Navigate { get; set; }

    // The newest save of all games, mostly an autosave. Null before the first game
    private readonly SaveInfo? _lastSave = new SaveFolderService().GetAllSaves().MaxBy(s => s.LastPlayed);
    public bool CanContinue => _lastSave != null;
    public string ContinueHint => _lastSave == null ? "" : _lastSave.DisplayName + "\n" + _lastSave.DateText;

    [RelayCommand]
    private void Continue()
    {
        if (_lastSave != null) WeakReferenceMessenger.Default.Send(new LoadGameRequestMessage(_lastSave.FolderId));
    }

    [RelayCommand]
    private void NewGame()
    {
        Navigate?.Invoke("NewGame");
    }

    [RelayCommand]
    private void LoadGame()
    {
        Navigate?.Invoke("LoadGame");
    }
    
    public MainMenuViewModel()
    {
        SoundPlayer.SetDate(DateTime.Today);
        WeakReferenceMessenger.Default.Register<FullScreenChangedMessage>(this,
            (recipient, _) => ((MainMenuViewModel)recipient).OnPropertyChanged(nameof(ScreenText)));
    }

    // start.png of the style, null = plain white
    public Avalonia.Media.Imaging.Bitmap? Picture { get; } = StyleService.StartPicture;

    public MascotViewModel Mascot { get; } = CreateMascot();

    private static MascotViewModel CreateMascot()
    {
        var mascot = new MascotViewModel();
        mascot.Show("MENU");
        return mascot;
    }

    // The button names what a click does
    public string ScreenText => new SettingsService().Settings.IsFullScreen ? Tr.T("Play in a window (F11)") : Tr.T("Play in full screen (F11)");

    [RelayCommand]
    private void ToggleFullScreen() => WindowService.ToggleFullScreen();

    /// <summary>German or English. The menu opens again, so everything is in the new language.</summary>
    [RelayCommand]
    private void ChangeLanguage()
    {
        var settings = new SettingsService();
        string language = settings.Settings.LanguageCode == "de" ? "en" : "de";
        LanguageService.Set(language);
        settings.SetLanguage(language);
        WeakReferenceMessenger.Default.Send(new LanguageChangedMessage());
        Navigate?.Invoke("BackToMainMenu");
    }

    public string Version => GameVersion.Text;

    public bool HasCrashReport { get; } = CrashReport.FindNew() != null;

    [RelayCommand]
    private void OpenReports() => EditorError = CrashReport.OpenFolder() ? string.Empty : CrashReport.Folder;

    // Only the ones that are there
    public bool HasDatabaseEditor { get; } = EditorPrograms.Find(EditorPrograms.Database) != null;
    public bool HasStyleEditor { get; } = EditorPrograms.Find(EditorPrograms.Style) != null;
    public bool HasEditors => HasDatabaseEditor || HasStyleEditor;

    [ObservableProperty] private string _editorError = string.Empty;

    [RelayCommand]
    private void OpenEditor(string name) => EditorError = EditorPrograms.Start(name) ? string.Empty : Tr.T("The editor could not be started.");

    [RelayCommand]
    private void OpenHelp() => EditorError = HelpPages.Open() ? string.Empty : Tr.T("The help could not be opened.");

    // Null = not shown
    [ObservableProperty] private CreditsViewModel? _credits;

    [RelayCommand]
    private void ToggleCredits() => Credits = Credits == null ? new CreditsViewModel() : null;

    // Nothing can be lost here
    [RelayCommand]
    private void Quit() => Floodlight.Services.WindowService.Quit();

    [RelayCommand]
    private void GoToFormationTester()
    {
        Navigate?.Invoke("FormationTester");
    }

    [RelayCommand]
    private void GoToSeasonSim()
    {
        Navigate?.Invoke("SeasonSim");
    }
    
    [RelayCommand]
    private void GoToMatch()
    {
        Navigate?.Invoke("MatchSimulation");
    }
}
