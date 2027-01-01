using System;
using Floodlight.Services;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Views; // For Core resources

namespace Floodlight.ViewModels;

// Message to broadcast language change
public class LanguageChangedMessage { }

public partial class GameSettingsViewModel : ViewModelBase
{
    public List<string> AvailableLanguages { get; } = new() { "English", "German" };

    [ObservableProperty]
    private string _selectedLanguage;

    public GameSettingsViewModel()
    {
        // Initialize with current culture (checking the Core Strings as the primary source)
        if (Floodlight.Core.Resources.Strings.Culture?.TwoLetterISOLanguageName == "de")
        {
            _selectedLanguage = "German";
        }
        else
        {
            _selectedLanguage = "English";
        }
        // F11 changes it, too
        WeakReferenceMessenger.Default.Register<FullScreenChangedMessage>(this, (recipient, _) => ((GameSettingsViewModel)recipient).ShowScreen());
    }

    private void ShowScreen()
    {
        _settings.Load();
        OnPropertyChanged(nameof(IsFullScreen));
        OnPropertyChanged(nameof(IsWindowed));
    }
    
    private readonly SettingsService _settings = new();

    // Folder and shown name
    private readonly List<(string Folder, string Name)> _styles = StyleService.AvailableStyles.Select(s => (s, Tr.T(StyleService.GetDisplayName(s)))).ToList();
    public List<string> Styles => _styles.Select(s => s.Name).ToList();
    public bool HasSeveralStyles => _styles.Count > 1;
    public string? SelectedStyle
    {
        get => _styles.FirstOrDefault(s => s.Folder == StyleService.CurrentStyleName).Name;
        set
        {
            // Null comes from the box while its list is filled
            if (_styles.FirstOrDefault(s => s.Name == value).Folder is not { } folder || folder == StyleService.CurrentStyleName) return;
            StyleService.CurrentStyleName = folder;
            _settings.Change(s => s.Style = folder);
            OnPropertyChanged();
        }
    }

    public bool IsFullScreen
    {
        get => _settings.Settings.IsFullScreen;
        set
        {
            if (value == IsFullScreen) return;
            WindowService.ChooseFullScreen(value);
        }
    }
    public bool IsWindowed
    {
        get => !IsFullScreen;
        set => IsFullScreen = !value;
    }

    // First click asks, the progress since the last save would be lost
    [ObservableProperty] private bool _isAskingQuit;

    [RelayCommand]
    private void OpenHelp() => Floodlight.Core.Services.HelpPages.Open("start");

    [RelayCommand]
    private void AskQuit() => IsAskingQuit = !IsAskingQuit;

    [RelayCommand]
    private void Quit() => WindowService.Quit();

    // In percent, 0 = off
    public int SoundVolume
    {
        get => _settings.Settings.SoundVolume;
        set
        {
            if (value == SoundVolume) return;
            _settings.SetSoundVolume(value);
            ChangeVolume();
        }
    }
    public int MusicVolume
    {
        get => _settings.Settings.MusicVolume;
        set
        {
            if (value == MusicVolume) return;
            _settings.SetMusicVolume(value);
            ChangeVolume();
        }
    }
    public bool IsSoundOn
    {
        get => _settings.Settings.IsSoundOn;
        set
        {
            if (value == IsSoundOn) return;
            _settings.Change(s => s.IsSoundOn = value);
            ChangeVolume();
        }
    }
    public bool IsMusicOn
    {
        get => _settings.Settings.IsMusicOn;
        set
        {
            if (value == IsMusicOn) return;
            _settings.Change(s => s.IsMusicOn = value);
            ChangeVolume();
        }
    }
    public string SoundText => !IsSoundOn || SoundVolume == 0 ? Tr.T("off") : $"{SoundVolume} %";
    public string MusicText => !IsMusicOn || MusicVolume == 0 ? Tr.T("off") : $"{MusicVolume} %";

    private void ChangeVolume()
    {
        SoundPlayer.SetVolume(_settings.Settings);
        OnPropertyChanged(nameof(IsSoundOn));
        OnPropertyChanged(nameof(IsMusicOn));
        OnPropertyChanged(nameof(SoundVolume));
        OnPropertyChanged(nameof(MusicVolume));
        OnPropertyChanged(nameof(SoundText));
        OnPropertyChanged(nameof(MusicText));
    }

    public bool HasPrivateLife
    {
        get => _settings.Settings.HasPrivateLife;
        set
        {
            _settings.Change(s => s.HasPrivateLife = value);
            OnPropertyChanged();
        }
    }

    public bool HasSchoolGrades
    {
        get => _settings.Settings.HasSchoolGrades;
        set
        {
            _settings.Change(s => s.HasSchoolGrades = value);
            MatchNoteText.IsSchoolGrade = value;
        }
    }

    // In the order of DifficultyLevel
    public List<string> Difficulties { get; } = [Tr.T("Easy"), Tr.T("Normal"), Tr.T("Difficult")];
    public int SelectedDifficulty
    {
        get => (int)_settings.Settings.Difficulty;
        set
        {
            if (value < 0 || value == SelectedDifficulty) return;
            _settings.Change(s => s.Difficulty = (DifficultyLevel)value);
            Difficulty.Level = (DifficultyLevel)value;
            OnPropertyChanged();
        }
    }

    public bool ShowMascot
    {
        get => _settings.Settings.ShowMascot;
        set
        {
            _settings.Change(s => s.ShowMascot = value);
            WeakReferenceMessenger.Default.Send(new MascotChangedMessage());
        }
    }

    /// <summary>The slider of the running week changes it, too.</summary>
    public void OnActivated()
    {
        _settings.Load();
        OnPropertyChanged(nameof(WeekSpeed));
        OnPropertyChanged(nameof(WeekSpeedText));
    }

    public int MaxWeekSpeed => SimulateWeekViewModel.SpeedCount;
    public int WeekSpeed
    {
        get => _settings.Settings.WeekSpeed;
        set
        {
            if (value == WeekSpeed) return;
            _settings.Change(s => s.WeekSpeed = value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(WeekSpeedText));
        }
    }
    public string WeekSpeedText => SimulateWeekViewModel.GetSpeedText(WeekSpeed);

    public bool StopOnInjury
    {
        get => _settings.Settings.StopOnInjury;
        set => _settings.Change(s => s.StopOnInjury = value);
    }
    public bool StopOnOffer
    {
        get => _settings.Settings.StopOnOffer;
        set => _settings.Change(s => s.StopOnOffer = value);
    }
    public bool StopOnStadiumRequest
    {
        get => _settings.Settings.StopOnStadiumRequest;
        set => _settings.Change(s => s.StopOnStadiumRequest = value);
    }
    public bool StopEveryDay
    {
        get => _settings.Settings.StopEveryDay;
        set => _settings.Change(s => s.StopEveryDay = value);
    }

    private async Task<string> ShowInputDialog(string title, string message)
    {
        // Simple implementation for testing
        return await Task.FromResult($"Save_{DateTime.Now:yyyyMMdd_HHmmss}");
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        string language = value == "German" ? "de" : "en";
        LanguageService.Set(language);
        _settings.SetLanguage(language);
        
        // Broadcast a message that the language has changed
        WeakReferenceMessenger.Default.Send(new LanguageChangedMessage());
    }
}
