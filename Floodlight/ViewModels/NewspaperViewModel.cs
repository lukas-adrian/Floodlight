using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

/// <summary>Page of the newspaper for a big farewell or anniversary, one article after the other.</summary>
public partial class NewspaperViewModel : ViewModelBase
{
    private readonly List<PressStory> _stories;
    private readonly int _count;
    private readonly Action? _closed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DateText))]
    [NotifyPropertyChangedFor(nameof(PageText))]
    [NotifyPropertyChangedFor(nameof(HasPlayer))]
    [NotifyPropertyChangedFor(nameof(Age))]
    private PressStory _story;

    public Team Team { get; }

    /// <summary>The list gets shorter with every page that was read, so a saved list only keeps the others.</summary>
    public NewspaperViewModel(List<PressStory> stories, Team team, Action? closed = null)
    {
        (_stories, _count, _closed, Team) = (stories, stories.Count, closed, team);
        _story = stories[0];
    }

    public string DateText => Story.Date.ToString("dddd, dd.MM.yyyy", Strings.Culture);
    public string PageText => _count > 1 ? Tr.F($"{_count - _stories.Count + 1} of {_count}") : Tr.T("Price: one sausage");
    public bool HasPlayer => Story.Player != null;
    public int Age => Story.Player?.GetAge(Story.Date) ?? 25;

    [RelayCommand]
    private void Continue()
    {
        _stories.Remove(Story);
        if (_stories.FirstOrDefault() is { } next)
        {
            Story = next;
            return;
        }
        WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
        _closed?.Invoke();
    }
}
