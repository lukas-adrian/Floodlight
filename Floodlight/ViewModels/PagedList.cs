using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

/// <summary>Row of a list with players, so the details can turn over to the next one.</summary>
public interface IPlayerRow
{
    Player Player { get; }
}

/// <summary>Row that can be marked with a click.</summary>
public interface ISelectableRow : IPlayerRow
{
    bool IsSelected { get; set; }
}

/// <summary>What the bar for turning over needs, see PagerView.</summary>
public interface IPager
{
    string RangeText { get; }
    bool HasPages { get; }
    IRelayCommand PreviousCommand { get; }
    IRelayCommand NextCommand { get; }
}

/// <summary>Long list that is turned over page by page instead of scrolling.</summary>
public partial class PagedList<T>(int pageSize) : ObservableObject, IPager
{
    private List<T> _all = new();
    private int _index;

    public ObservableCollection<T> Page { get; } = new();
    public IReadOnlyList<T> All => _all;
    [ObservableProperty] private string _pageText = string.Empty;
    // Which rows are shown and how many there are
    [ObservableProperty] private string _rangeText = string.Empty;
    [ObservableProperty] private bool _hasPages;

    /// <summary>The players of all pages. Always reads the present list, so it can be bound once.</summary>
    public IEnumerable<Player> Players
    {
        get
        {
            foreach (var row in _all.OfType<IPlayerRow>()) yield return row.Player;
        }
    }

    private int Count => Math.Max(1, (_all.Count + pageSize - 1) / pageSize);

    /// <summary>The page stays the same if there still is one.</summary>
    public void Set(IEnumerable<T> items, bool isNewSearch = false)
    {
        if (isNewSearch) _index = 0;
        _all = items.ToList();
        Show();
    }

    private void Show()
    {
        _index = Math.Clamp(_index, 0, Count - 1);
        Page.Clear();
        foreach (var item in _all.Skip(_index * pageSize).Take(pageSize)) Page.Add(item);
        HasPages = Count > 1;
        PageText = $"{_index + 1} / {Count}";
        RangeText = Tr.F($"{_index * pageSize + 1} to {_index * pageSize + Page.Count} of {_all.Count}");
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private bool CanPrevious() => _index > 0;
    private bool CanNext() => _index < Count - 1;

    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private void Previous()
    {
        _index--;
        Show();
    }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void Next()
    {
        _index++;
        Show();
    }
}
