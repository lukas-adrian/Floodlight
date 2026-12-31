using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.Messaging;

namespace Floodlight.Services;

/// <summary>Sent after a change by F11, the main menu or the settings.</summary>
public record FullScreenChangedMessage(bool IsFullScreen);

/// <summary>Full screen or window, and the end of the program.</summary>
public static class WindowService
{
    private static IClassicDesktopStyleApplicationLifetime? Desktop => Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    /// <summary>Changes the window and keeps the choice for the next start.</summary>
    public static void ChooseFullScreen(bool isFullScreen)
    {
        new SettingsService().Change(s => s.IsFullScreen = isFullScreen);
        SetFullScreen(Desktop?.MainWindow, isFullScreen);
        WeakReferenceMessenger.Default.Send(new FullScreenChangedMessage(isFullScreen));
    }

    public static void ToggleFullScreen() => ChooseFullScreen(!new SettingsService().Settings.IsFullScreen);

    public static void SetFullScreen(Window? window, bool isFullScreen)
    {
        if (window == null || isFullScreen == (window.WindowState == WindowState.FullScreen)) return;
        window.WindowState = isFullScreen ? WindowState.FullScreen : WindowState.Normal;
    }

    public static void Quit() => Desktop?.Shutdown();
}
