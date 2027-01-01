using System;
using Avalonia.Controls;
using Avalonia.Input;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Editor.ViewModels;

namespace Floodlight.Editor.Views;

public partial class EditorWindow : Window
{
    private bool _isAsked;

    public EditorWindow()
    {
        InitializeComponent();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.F1) e.Handled = HelpPages.Open("database-editor");
    }

    /// <summary>The first try only warns when something is not saved.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (DataContext is EditorViewModel { HasChanges: true, CurrentView: WorldEditViewModel world } && !_isAsked)
        {
            _isAsked = true;
            e.Cancel = true;
            world.Message = Tr.T("Not everything is saved. Close the window again to leave without saving.");
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        (DataContext as EditorViewModel)?.CloseWorld();
        base.OnClosed(e);
    }
}
