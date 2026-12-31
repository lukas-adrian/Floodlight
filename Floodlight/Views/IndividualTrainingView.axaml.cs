using Avalonia.Controls;
using Avalonia.Interactivity;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class IndividualTrainingView : UserControl
{
    public IndividualTrainingView()
    {
        InitializeComponent();
    }

    private void Focus_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: IndividualRow row } button) PlayerMenu.Show(button, row.GetFocusEntries());
    }

    private void Rule_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MinuteRule rule } button) PlayerMenu.Show(button, rule.GetEntries());
    }

    private void All_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && DataContext is IndividualTrainingViewModel training) PlayerMenu.Show(button, training.GetEntriesForAll());
    }
}
