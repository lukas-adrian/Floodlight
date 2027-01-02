using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class GroundsView : UserControl
{
    public GroundsView()
    {
        InitializeComponent();
    }

    private TopLevel? _window;

    // The keys go to the window, nothing on the map has the focus
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        _window?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Bubble);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.R || e.KeyModifiers != KeyModifiers.None || e.Source is TextBox || !IsEffectivelyVisible) return;
        if (DataContext is not GroundsViewModel { CanTurn: true } grounds) return;
        grounds.TurnCommand.Execute(null);
        e.Handled = true;
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Map.ZoomBy(1.4);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Map.ZoomBy(1 / 1.4);
    private void OnShowAll(object? sender, RoutedEventArgs e) => Map.ShowAll();
    private void OnShowStadium(object? sender, RoutedEventArgs e) => Map.ShowStadium();
}
