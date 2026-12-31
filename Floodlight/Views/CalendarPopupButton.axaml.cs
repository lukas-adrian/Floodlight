using System;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Floodlight.ViewModels;

namespace Floodlight.Views;

/// <summary>Button with a calendar that folds out.</summary>
public partial class CalendarPopupButton : UserControl
{
    public CalendarPopupButton() => InitializeComponent();

    private void Flyout_Opened(object? sender, EventArgs e)
    {
        if (DataContext is not CalendarPopupViewModel calendar || sender is not FlyoutBase flyout) return;
        calendar.Close = flyout.Hide;
        calendar.Open();
    }
}
