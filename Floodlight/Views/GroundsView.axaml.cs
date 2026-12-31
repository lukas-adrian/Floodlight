using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Floodlight.Views;

public partial class GroundsView : UserControl
{
    public GroundsView()
    {
        InitializeComponent();
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Map.ZoomBy(1.4);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Map.ZoomBy(1 / 1.4);
    private void OnShowAll(object? sender, RoutedEventArgs e) => Map.ShowAll();
    private void OnShowStadium(object? sender, RoutedEventArgs e) => Map.ShowStadium();
}
