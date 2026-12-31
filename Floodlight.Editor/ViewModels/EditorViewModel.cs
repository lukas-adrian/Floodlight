using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Threading.Tasks;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

/// <summary>Window of the editor: first the list of databases, then one of them.</summary>
public partial class EditorViewModel : ViewModelBase
{
    [ObservableProperty] private ViewModelBase _currentView;

    public EditorViewModel()
    {
        _currentView = new DatabasesViewModel(Open);
    }

    /// <summary>Changes that would be lost when the window is closed.</summary>
    public bool HasChanges => CurrentView is WorldEditViewModel { HasChanges: true };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    private string _busyText = "";
    public bool IsBusy => BusyText != "";

    // The database of the game was copied when it was opened
    private StartWorld? _newCopy;

    /// <summary>Also when the window is closed.</summary>
    public void CloseWorld()
    {
        if (CurrentView is not WorldEditViewModel view) return;
        view.Dispose();
        // Only looked at it, so the next update may replace it
        if (_newCopy != null && !view.IsSaved) WorldLibrary.RemoveCopy(_newCopy);
        _newCopy = null;
    }

    /// <summary>Reads in the background, big databases take a while.</summary>
    private async Task Open(StartWorld world)
    {
        if (IsBusy) return;
        BusyText = Tr.T("Reading the database ...");
        try
        {
            var own = await Task.Run(() => WorldLibrary.MakeOwn(world));
            var editor = await Task.Run(() => new WorldEditor(own.Path));
            WorldPack.Use(world.Name);
            _newCopy = own.Path == world.Path ? null : own;
            CurrentView = new WorldEditViewModel(own, () =>
            {
                CloseWorld();
                CurrentView = new DatabasesViewModel(Open);
            }, editor);
        }
        finally
        {
            BusyText = "";
        }
    }
}
