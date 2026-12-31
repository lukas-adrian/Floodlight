using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Floodlight.ViewModels;

/// <summary>Question before the match: places on the pitch are empty or belong to players who cannot play.</summary>
public partial class LineupGapViewModel(List<string> gaps, Action onFill) : ViewModelBase
{
    public List<string> Gaps { get; } = gaps;

    [RelayCommand]
    private void Close() => WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());

    [RelayCommand]
    private void Fill()
    {
        Close();
        onFill();
    }
}
