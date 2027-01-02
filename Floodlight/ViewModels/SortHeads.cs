using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Floodlight.ViewModels;

/// <summary>Head of a column. A click sorts the list, another one turns it around.</summary>
public partial class SortHead(string head) : ObservableObject
{
    public string Head { get; } = head;
    [ObservableProperty] private string _arrow = "";
}

/// <summary>Heads of a list and its order. Names and positions start at the top, numbers with the highest.</summary>
public class SortHeads<T>
{
    private readonly List<(SortHead Head, Func<T, IComparable> GetSort, bool IsUpFirst)> _columns;
    private readonly Func<T, IComparable> _getSecond;
    private int _index;
    private bool _isUp;

    public List<SortHead> Heads { get; }
    public IRelayCommand<SortHead> SortCommand { get; }

    /// <summary>start = column that sorts first. getSecond = order of equal rows, the highest first.</summary>
    public SortHeads(Action changed, Func<T, IComparable> getSecond, int start, bool isUp, params (string Head, Func<T, IComparable> GetSort, bool IsUpFirst)[] columns)
    {
        _getSecond = getSecond;
        _columns = columns.Select(c => (new SortHead(c.Head), c.GetSort, c.IsUpFirst)).ToList();
        Heads = _columns.Select(c => c.Head).ToList();
        (_index, _isUp) = (start, isUp);
        ShowArrow();
        SortCommand = new RelayCommand<SortHead>(head =>
        {
            int index = head == null ? -1 : Heads.IndexOf(head);
            if (index < 0) return;
            _isUp = index == _index ? !_isUp : _columns[index].IsUpFirst;
            _index = index;
            ShowArrow();
            changed();
        });
    }

    public IEnumerable<T> Sort(IEnumerable<T> rows)
    {
        var getSort = _columns[_index].GetSort;
        return (_isUp ? rows.OrderBy(getSort) : rows.OrderByDescending(getSort)).ThenByDescending(_getSecond);
    }

    private void ShowArrow()
    {
        for (int i = 0; i < Heads.Count; i++) Heads[i].Arrow = i != _index ? "" : _isUp ? "\u25B2" : "\u25BC";
    }
}
