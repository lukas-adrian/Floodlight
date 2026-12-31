using Avalonia.Controls;
using Avalonia.Input;
using Floodlight.Services;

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
        if (e.Handled || e.Key != Key.F11) return;
        WindowService.ToggleFullScreen();
        e.Handled = true;
    }
}