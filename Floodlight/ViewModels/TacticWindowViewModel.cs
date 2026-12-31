using System;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Floodlight.ViewModels;

/// <summary>The tactics as a window above the lineup.</summary>
public partial class TacticWindowViewModel(TacticViewModel tactics, Action? onClosed = null) : ViewModelBase
{
    public TacticViewModel Tactics { get; } = tactics;

    [RelayCommand]
    private void Close()
    {
        WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
        onClosed?.Invoke();
    }
}
