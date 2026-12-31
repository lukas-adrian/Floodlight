using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

public record IncomeRow(string Season, string Club, string Salary, string Bonus, string Severance, string Total, double Width);

/// <summary>What the manager has earned in every season.</summary>
public partial class IncomeViewModel(ManagerCareer career) : ViewModelBase
{
    private const int ShownSeasons = 20;
    private const double BarWidth = 420;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private List<IncomeRow> _rows = [];
    [ObservableProperty] private List<DetailRow> _facts = [];
    [ObservableProperty] private bool _isEmpty;

    [RelayCommand]
    private void Open()
    {
        IsOpen = true;
        Refresh();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    public void Refresh()
    {
        if (!IsOpen) return;
        var years = career.Income.OrderByDescending(y => y.Season).ToList();
        long most = years.Select(y => y.Total).DefaultIfEmpty(0).Max();
        Rows = years.Take(ShownSeasons).Select(y => new IncomeRow($"{y.Season}/{(y.Season + 1) % 100:00}", string.Join(", ", y.Clubs),
            FinanceViewModel.FormatMoney(y.Salary), FinanceViewModel.FormatMoney(y.Bonus), y.Severance > 0 ? FinanceViewModel.FormatMoney(y.Severance) : "-",
            FinanceViewModel.FormatMoney(y.Total), most > 0 ? BarWidth * y.Total / most : 0)).ToList();
        IsEmpty = years.Count == 0;
        // The running season would pull the average down
        var finished = years.Skip(career.HasClub ? 1 : 0).ToList();
        var best = years.MaxBy(y => y.Total);
        Facts =
        [
            new(Tr.T("Earned in total"), FinanceViewModel.FormatFull(years.Sum(y => y.Total))),
            new(Tr.T("Average of the finished seasons"), finished.Count > 0 ? FinanceViewModel.FormatFull((long)finished.Average(y => y.Total)) : "-"),
            new(Tr.T("Best season"), best != null ? $"{best.Season}/{(best.Season + 1) % 100:00}, {FinanceViewModel.FormatMoney(best.Total)}" : "-"),
            new(Tr.T("Own money today"), FinanceViewModel.FormatFull(career.Money))
        ];
    }
}
