using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Floodlight.Core.Services;
using Floodlight.Services;
using Floodlight.ViewModels;
using Floodlight.Views;
using System.Collections.Generic;
using System.IO;
using System;
using System.Globalization;
using System.Linq;
using Floodlight.Core.Resources; // For Core resources

namespace Floodlight;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Before anything is read
        UserData.MoveOldFolders();
        LanguageService.Set(new SettingsService().Settings.LanguageCode);
        MatchNoteText.IsSchoolGrade = new SettingsService().Settings.HasSchoolGrades;
        Difficulty.Level = new SettingsService().Settings.Difficulty;

        string rulesPath = PathService.PositionCompatibilityPath;
        
        PositionCompatibilityManager.LoadRules(rulesPath);
        
        // Load dynamic styles
        LoadDynamicStyles();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = new SettingsService().Settings;
            SoundPlayer.SetVolume(settings);
            SoundPlayer.StartMusic();
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel()
            };
            // An autosave can still be written in the background
            desktop.Exit += (_, _) => SaveGameService.WaitForRunning();
            WindowService.SetFullScreen(desktop.MainWindow, new SettingsService().Settings.IsFullScreen);
        }

        base.OnFrameworkInitializationCompleted();
    }
    
    /// <summary>
    /// Loads styles dynamically based on user selection and merges custom styles with defaults
    /// </summary>
    private void LoadDynamicStyles()
    {
        StyleService.CurrentStyleName = new SettingsService().Settings.Style;
        // Also without a change of the name, the colors must be there before the first view
        StyleService.Refresh();
        
        // Keep FluentTheme
        var fluentTheme = Styles.OfType<FluentTheme>().FirstOrDefault();
    
        Styles.Clear();
    
        if (fluentTheme != null)
            Styles.Add(fluentTheme);
    
        // Load styles from StyleService (default + custom)
        var styles = StyleService.GetStyles();
        foreach (var style in styles)
        {
            Styles.Add(style);
        }
    }
}
