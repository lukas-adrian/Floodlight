using System;
using Avalonia.Controls;
using Avalonia.Threading;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class BottomMenuView : UserControl
{
    // Nobody who only passes by or clicks at once needs the slider, and the way up to it takes a moment
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(250), CloseDelay = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _speedTimer = new();

    public BottomMenuView()
    {
        InitializeComponent();
        _speedTimer.Tick += (_, _) => ShowSpeed();
        StartWeek.PointerEntered += (_, _) => WaitForSpeed(OpenDelay);
        StartWeek.PointerExited += (_, _) => WaitForSpeed(CloseDelay);
        SpeedBox.PointerEntered += (_, _) => WaitForSpeed(OpenDelay);
        SpeedBox.PointerExited += (_, _) => WaitForSpeed(CloseDelay);
        StartWeek.Click += (_, _) => CloseSpeed();
        DetachedFromVisualTree += (_, _) => CloseSpeed();
    }

    private void WaitForSpeed(TimeSpan delay)
    {
        _speedTimer.Stop();
        _speedTimer.Interval = delay;
        _speedTimer.Start();
    }

    private void ShowSpeed()
    {
        _speedTimer.Stop();
        bool isWanted = StartWeek.IsEffectivelyVisible && (StartWeek.IsPointerOver || SpeedBox.IsPointerOver);
        if (isWanted && !SpeedPopup.IsOpen) (DataContext as BottomMenuViewModel)?.Week?.LoadSpeed();
        SpeedPopup.IsOpen = isWanted;
    }

    private void CloseSpeed()
    {
        _speedTimer.Stop();
        SpeedPopup.IsOpen = false;
    }
}
