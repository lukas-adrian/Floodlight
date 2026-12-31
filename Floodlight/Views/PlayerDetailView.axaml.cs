using Avalonia.Controls;
using Avalonia.Interactivity;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class PlayerDetailView : UserControl
{
    public PlayerDetailView()
    {
        InitializeComponent();
    }

    private void OnVisitClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && DataContext is PlayerDetailViewModel details) PlayerMenu.Show(button, details.GetVisitEntries());
    }
}
