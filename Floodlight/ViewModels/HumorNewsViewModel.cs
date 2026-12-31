using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

/// <summary>Funny messages of the last days, shown when the week stops. Also the result of a planned event, shown at once.</summary>
public partial class HumorNewsViewModel : ViewModelBase
{
    public List<HumorNews> News { get; }
    public string Title { get; init; } = Tr.T("What else happened");

    public HumorNewsViewModel(List<HumorNews> news) => News = news;

    // The week waits for it when a planned event is shown
    public Action? Closed { get; init; }

    [RelayCommand]
    private void Close()
    {
        WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
        Closed?.Invoke();
    }
}
