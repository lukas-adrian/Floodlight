using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class TrainingView : UserControl
{
    public TrainingView()
    {
        InitializeComponent();
    }
    
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
    
        if (DataContext is TrainingViewModel vm)
        {
            // Wait for layout to complete, then scroll to selected item
            Dispatcher.UIThread.Post(() =>
            {
                var listBox = this.FindControl<ListBox>("SeasonWeeksListBox");
                if (listBox?.SelectedItem != null)
                {
                    listBox.ScrollIntoView(listBox.SelectedItem);
                }
            }, DispatcherPriority.Loaded);
        }
    }

}