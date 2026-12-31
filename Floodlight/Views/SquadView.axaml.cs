using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class SquadView : UserControl
{
    public SquadView()
    {
        InitializeComponent();
        // Tunnel: also a click on a button of the row marks it
        AddHandler(PointerPressedEvent, OnRowPressed, RoutingStrategies.Tunnel);
    }

    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        var row = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<StyledElement>().Select(v => v.DataContext).OfType<ISelectableRow>().FirstOrDefault();
        if (row != null && DataContext is SquadViewModel squad) squad.Select(row.Player);
    }

    private void OnVisitClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SquadInfoRow { GetVisits: { } getVisits } row } button) PlayerMenu.Show(button, getVisits(row.Player));
    }
}
