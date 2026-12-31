using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Floodlight.Core.Services;
using Floodlight.Services;
using Floodlight.StyleEditor.ViewModels;
using Floodlight.StyleEditor.Views;

namespace Floodlight.StyleEditor;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Before anything is read
        UserData.MoveOldFolders();
        // Like the game
        LanguageService.Set("de");
        // The editor itself always looks the same, only the preview shows the style
        StyleTheme.Apply(new StyleFile());
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new StyleEditorWindow { DataContext = new StyleEditorViewModel() };
        base.OnFrameworkInitializationCompleted();
    }
}
