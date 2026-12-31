using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class MascotView : UserControl
{
    // Bigger under the mouse, only where there is room for it
    public static readonly StyledProperty<bool> GrowsProperty = AvaloniaProperty.Register<MascotView, bool>(nameof(Grows));
    public bool Grows
    {
        get => GetValue(GrowsProperty);
        set => SetValue(GrowsProperty, value);
    }

    public MascotView()
    {
        InitializeComponent();
    }

    private void OnClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MascotViewModel mascot) return;
        mascot.TalkCommand.Execute(null);
        if (mascot.Tip != "") FlyoutBase.ShowAttachedFlyout(Figure);
    }

    private void OnPointerEntered(object? sender, PointerEventArgs e) => SetHovered(true);
    private void OnPointerExited(object? sender, PointerEventArgs e) => SetHovered(false);

    private void SetHovered(bool isHovered)
    {
        if (DataContext is MascotViewModel mascot) mascot.IsHovered = isHovered;
    }
}
