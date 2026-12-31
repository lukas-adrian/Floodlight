using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public record InvestmentRow(InvestmentType Type, string Name, string Info, string Price, string Year, string YearColor, AvaloniaList<Point> Curve,
    string Value, string Gain, string GainColor, bool CanSell);

public record DonationRow(DonationType Donation, string Name, string Price, string Obstacle)
{
    public bool IsPossible => Obstacle == "";
}

/// <summary>Funds, shares and donations with the own money of the manager.</summary>
public partial class PrivateMoneyViewModel : ViewModelBase
{
    private const double CurveWidth = 200, CurveHeight = 40;

    private readonly PrivateMoney _money;
    private readonly ManagerCareer _career;
    private readonly GameWorld _gameWorld;
    private DateTime Today => _gameWorld.CurrentDate.Date;

    public bool IsEnabled => _money.IsUsable;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _moneyText = "";
    [ObservableProperty] private decimal? _amount = 10_000;
    [ObservableProperty] private List<InvestmentRow> _rows = [];
    [ObservableProperty] private List<DonationRow> _donations = [];
    [ObservableProperty] private List<DetailRow> _facts = [];
    [ObservableProperty] private string _donatedText = "";

    public PrivateMoneyViewModel(ManagerCareer career, GameWorld gameWorld)
    {
        _career = career;
        _gameWorld = gameWorld;
        _money = new PrivateMoney(career, PrivateLifeFile.Load(PathService.PrivateLifePath), Random.Shared);
    }

    public void RunWeek() => _money.RunWeek();

    [RelayCommand]
    private void Open()
    {
        (Message, IsOpen) = ("", true);
        Refresh();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    public void Refresh()
    {
        if (!IsOpen) return;
        MoneyText = Tr.F($"Own money: {FinanceViewModel.FormatFull(_career.Money)}");
        Rows = _money.Investments.Select(CreateRow).ToList();
        double value = _money.Investments.Sum(i => _money.Get(i).Value), paid = _money.Investments.Sum(i => _money.Get(i).Paid);
        Facts =
        [
            new(Tr.T("Invested today"), FinanceViewModel.FormatFull((long)value)),
            new(Tr.T("Paid for it"), FinanceViewModel.FormatFull((long)paid)),
            new(Tr.T("Profit or loss"), FinanceViewModel.FormatFull((long)(value - paid)))
        ];
        Donations = _money.Donations.Select(d => new DonationRow(d, d.Get(), FinanceViewModel.FormatFull(d.Price), _money.GetDonationObstacle(d, Today))).ToList();
        DonatedText = Tr.F($"Donated so far: {FinanceViewModel.FormatFull(_career.Donated)}");
    }

    private InvestmentRow CreateRow(InvestmentType type)
    {
        var holding = _money.Get(type);
        double low = holding.History.Min(), high = Math.Max(low + 0.01, holding.History.Max());
        double year = (holding.Price / holding.History[0] - 1) * 100, gain = holding.Value - holding.Paid;
        bool isOwned = holding.Units > 0;
        return new InvestmentRow(type, type.Get(), type.GetInfo(), $"{holding.Price:N2} €", $"{year:+0.0;-0.0;0.0} %", year >= 0 ? StyleTheme.Good : StyleTheme.Bad,
            new AvaloniaList<Point>(holding.History.Select((p, i) => new Point(CurveWidth * i / Math.Max(1, holding.History.Count - 1), CurveHeight * (1 - (p - low) / (high - low))))),
            isOwned ? FinanceViewModel.FormatFull((long)holding.Value) : "-", isOwned ? $"{(gain >= 0 ? "+" : "")}{FinanceViewModel.FormatFull((long)gain)}" : "",
            gain >= 0 ? StyleTheme.Good : StyleTheme.Bad, isOwned);
    }

    private void Show(string message)
    {
        Message = message;
        Refresh();
    }

    [RelayCommand] private void Buy(InvestmentRow row) => Show(_money.Buy(row.Type, (long)(Amount ?? 0)));
    [RelayCommand] private void Sell(InvestmentRow row) => Show(_money.Sell(row.Type, (long)(Amount ?? 0)));
    [RelayCommand] private void SellAll(InvestmentRow row) => Show(_money.Sell(row.Type, long.MaxValue));
    [RelayCommand] private void Donate(DonationRow row) => Show(_money.Donate(row.Donation, Today));
}
