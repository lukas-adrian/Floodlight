using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Floodlight.Editor.ViewModels;
using Floodlight.Editor.Views;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.Editor;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Before anything is read
        UserData.MoveOldFolders();
        // Like the game
        LanguageService.Set("de");
        // The colors of the panels, the editor does not follow the style of the game
        StyleTheme.Apply(new StyleFile());
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new EditorWindow { DataContext = new EditorViewModel() };
        base.OnFrameworkInitializationCompleted();
    }
}
