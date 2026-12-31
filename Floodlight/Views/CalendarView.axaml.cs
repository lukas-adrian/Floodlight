using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class CalendarView : UserControl
{
    // Shorter movements are clicks
    private const double DragDistance = 6;

    // Event of the list, planned event or appointment under the pressed mouse button
    private object? _pressedItem;
    private Point _pressedAt;
    private bool _isDragging;
    private CalendarDayViewModel? _target;

    public CalendarView()
    {
        InitializeComponent();
        PointerCaptureLost += (_, _) => EndDrag();
    }

    private void OnDayTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Border border && border.DataContext is CalendarDayViewModel day)
        {
            if (DataContext is CalendarViewModel vm)
                vm.OpenEventPickerCommand.Execute(day);
        }
    }

    private void OnDefinitionTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Border border && border.DataContext is EventDefinitionViewModel def)
        {
            if (DataContext is CalendarViewModel vm && vm.EventPicker != null)
                vm.EventPicker.SelectDefinitionCommand.Execute(def);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        EndDrag();
        if (DataContext is not CalendarViewModel { IsPickerOpen: false } vm || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressedItem = FindItem(vm, e.Source as Visual) is { } item && vm.CanDrag(item) ? item : null;
        _pressedAt = e.GetPosition(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pressedItem == null || DataContext is not CalendarViewModel vm) return;
        var position = e.GetPosition(this);
        if (!_isDragging)
        {
            if (Point.Distance(position, _pressedAt) < DragDistance) return;
            _isDragging = true;
            e.Pointer.Capture(this);
            GhostTitle.Text = CalendarViewModel.GetDragText(_pressedItem);
        }

        var hit = this.InputHitTest(position) as Visual;
        // The list of months turns the page
        if (FindContext<CalendarMonthViewModel>(hit) is { } month) vm.SelectedMonth = month;
        SetTarget(FindContext<CalendarDayViewModel>(hit));
        string obstacle = _target == null ? "" : vm.GetDropObstacle(_pressedItem, _target);
        if (_target != null) (_target.CanDrop, _target.CannotDrop) = (obstacle == "", obstacle != "");

        GhostHint.Text = obstacle;
        GhostHint.IsVisible = obstacle != "";
        Ghost.IsVisible = true;
        Canvas.SetLeft(Ghost, Math.Min(position.X + 14, Math.Max(0, Bounds.Width - 290)));
        Canvas.SetTop(Ghost, Math.Min(position.Y + 14, Math.Max(0, Bounds.Height - 80)));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var (item, target, isDragging) = (_pressedItem, _target, _isDragging);
        EndDrag();
        if (!isDragging) return;
        e.Pointer.Capture(null);
        e.Handled = true;
        if (item != null && target != null && DataContext is CalendarViewModel vm) vm.Drop(item, target);
    }

    private void EndDrag()
    {
        SetTarget(null);
        _pressedItem = null;
        _isDragging = false;
        Ghost.IsVisible = false;
    }

    private void SetTarget(CalendarDayViewModel? day)
    {
        if (_target == day) return;
        if (_target != null) (_target.CanDrop, _target.CannotDrop) = (false, false);
        _target = day;
    }

    private static object? FindItem(CalendarViewModel vm, Visual? source)
    {
        foreach (var control in source?.GetSelfAndVisualAncestors().OfType<Control>() ?? [])
        {
            if (control.DataContext is EventDefinitionViewModel or CalendarEventViewModel) return control.DataContext;
            if (control.Classes.Contains("Appointment") && control.DataContext is CalendarDayViewModel day) return vm.GetAppointment(day);
        }
        return null;
    }

    private static T? FindContext<T>(Visual? source) where T : class =>
        source?.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<T>().FirstOrDefault();
}
