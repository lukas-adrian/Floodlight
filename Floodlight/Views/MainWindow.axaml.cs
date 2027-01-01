using Avalonia.Controls;
using Avalonia.Input;
using Floodlight.Core.Services;
using Floodlight.Services;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key is not (Key.F1 or Key.F11)) return;
        if (e.Key == Key.F11) WindowService.ToggleFullScreen();
        // The chapter that belongs to the page
        else if ((DataContext as MainViewModel)?.CurrentView is MainGameViewModel game) game.OpenHelpCommand.Execute(null);
        else HelpPages.Open();
        e.Handled = true;
    }
}