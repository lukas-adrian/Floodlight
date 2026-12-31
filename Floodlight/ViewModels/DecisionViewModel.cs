using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Floodlight.ViewModels;

/// <summary>Answer of the manager. Decide returns what comes of it, null = the window closes without a result.</summary>
public record DecisionOption(string Text, Func<(string Text, string Effect)>? Decide);

/// <summary>Window with a question. The week waits until it is answered and closed.</summary>
public partial class DecisionViewModel(DateTime date, string title, string text, List<DecisionOption> options, Action closed) : ViewModelBase
{
    public DateTime Date { get; } = date;
    public string Title { get; } = title;
    public string Text { get; } = text;
    public List<DecisionOption> Options { get; } = options;

    [ObservableProperty] private bool _isDecided;
    [ObservableProperty] private string _result = string.Empty;
    [ObservableProperty] private string _effect = string.Empty;

    [RelayCommand]
    private void Choose(DecisionOption option)
    {
        // A double click must not count twice
        if (IsDecided) return;
        IsDecided = true;
        if (option.Decide == null)
        {
            Close();
            return;
        }
        (Result, Effect) = option.Decide();
    }

    [RelayCommand]
    private void Close()
    {
        WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
        closed();
    }
}
