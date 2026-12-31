using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Main sponsor, boards or another place: who pays and for how long.</summary>
public partial class SponsorSlotRow : ObservableObject
{
    public required SponsorSlot Slot { get; init; }
    public required string Title { get; init; }
    public required string Partner { get; init; }
    public required string AmountText { get; init; }
    public required string UntilText { get; init; }
    public required string Color { get; init; }
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Contract or offer for the chosen place.</summary>
public record SponsorRow(SponsorContract Contract, string Name, string TermsText, string WorthText, string UntilText, string PatienceText, string DemandedText, bool CanSign);

/// <summary>All sponsors of the club in one place, a tab of the finances. The talks are in a popup.</summary>
public partial class SponsorsViewModel : ViewModelBase
{
    private readonly StadiumManager _manager;
    private readonly int _year;
    // The forecast changes with every contract
    private readonly Action _changed;
    private readonly DealViewModel _deal;
    private SponsorSlot _slot = SponsorSlot.Shirt;

    public ObservableCollection<SponsorSlotRow> Slots { get; } = new();
    public ObservableCollection<SponsorRow> Contracts { get; } = new();
    public ObservableCollection<SponsorRow> Offers { get; } = new();

    [ObservableProperty] private string _totalText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _hint = string.Empty;
    [ObservableProperty] private string _stateText = string.Empty;

    public SponsorsViewModel(StadiumManager manager, int year, DealViewModel deal, Action changed)
    {
        _deal = deal;
        _manager = manager;
        _year = year;
        _changed = changed;
    }

    public static string GetName(SponsorSlot slot) => slot switch
    {
        SponsorSlot.Shirt    => Tr.T("Main sponsor (shirt)"),
        SponsorSlot.Supplier => Tr.T("Kit supplier"),
        SponsorSlot.Boards   => Tr.T("Boards"),
        SponsorSlot.Stands   => Tr.T("Names of the stands"),
        _                    => Tr.T("Stadium name")
    };

    private static string GetHint(SponsorSlot slot) => slot switch
    {
        SponsorSlot.Shirt       => Tr.T("The most important contract."),
        SponsorSlot.Supplier    => Tr.T("Pays for playing in its shirts and boots."),
        SponsorSlot.Boards      => Tr.T("Worth more with a bigger stadium and a video wall."),
        SponsorSlot.Stands      => Tr.T("Worth more with a bigger stadium."),
        _                       => Tr.T("The stadium gets the name of the sponsor. Some fans do not like it, about 4 % fewer visitors come.")
    };

    /// <summary>Places without a contract that somebody wants to have.</summary>
    public List<string> GetOpen() => _manager.Stadium.SponsorOffers.Select(o => o.Slot).Distinct()
        .Where(s => s != SponsorSlot.StadiumName).Select(GetName).ToList();

    public static string GetBoardsText(int boards) => boards == 1 ? Tr.T("1 board") : Tr.F($"{boards} boards");

    /// <summary>Only an estimate, so without the last digits.</summary>
    public static string FormatWorth(double worth) => FinanceViewModel.FormatFull((long)Math.Round(worth / 1000) * 1000);

    /// <summary>All parts of the contract that bring money.</summary>
    private static string GetTermsText(SponsorTerms terms, int crowdGoal) => string.Join(" · ", SponsorPartner.GetParts(crowdGoal)
        .Where(p => p.Get(terms) > 0).Select(p => $"{FinanceViewModel.FormatFull(p.Get(terms))} {p.Name}"));

    public void Refresh()
    {
        var stadium = _manager.Stadium;
        Slots.Clear();
        foreach (var slot in new[] { SponsorSlot.Shirt, SponsorSlot.Supplier, SponsorSlot.Boards, SponsorSlot.Stands, SponsorSlot.StadiumName })
        {
            var contracts = stadium.Sponsors.Where(s => s.Slot == slot).ToList();
            bool isOpen = contracts.Count == 0 || slot == SponsorSlot.Boards && _manager.FreeBoards > 0;
            int offers = stadium.SponsorOffers.Count(o => o.Slot == slot);
            Slots.Add(new SponsorSlotRow
            {
                Slot = slot, Title = GetName(slot), IsSelected = slot == _slot,
                Partner = slot == SponsorSlot.Boards && contracts.Count > 0 ? Tr.F($"{_manager.BoardPlaces - _manager.FreeBoards} of {_manager.BoardPlaces} sold")
                    : contracts.FirstOrDefault()?.Name ?? (offers == 1 ? Tr.T("1 offer") : offers > 0 ? Tr.F($"{offers} offers") : Tr.T("free")),
                AmountText = contracts.Count == 0 ? "" : FinanceViewModel.FormatFull(contracts.Sum(c => c.PerSeason)),
                UntilText = contracts.Count == 0 ? "" : $"30.06.{contracts.Min(c => c.Until)}", Color = isOpen && offers > 0 ? StyleTheme.Warn : StyleTheme.Text
            });
        }
        TotalText = Tr.F($"Fixed income from sponsors per season: {FinanceViewModel.FormatFull(stadium.Sponsors.Sum(s => s.PerSeason))}");
        ShowSlot();
    }

    private SponsorRow GetRow(SponsorContract contract)
    {
        string worth = FormatWorth(_manager.GetWorth(contract));
        return new SponsorRow(contract, contract.Name + (contract.Boards == 0 ? "" : $" ({GetBoardsText(contract.Boards)})"), GetTermsText(contract, contract.CrowdGoal),
            contract.Boards < 2 ? Tr.F($"Probably {worth} per season")
                : Tr.F($"Probably {worth} per season, {FormatWorth(_manager.GetWorth(contract) / contract.Boards)} for each board"),
            Tr.F($"Contract until 30.06.{contract.Until}"), DealPartner.GetPatienceText(contract.Patience),
            contract.Demanded is { } demanded ? Tr.F($"Your last demand: {GetTermsText(demanded, contract.CrowdGoal)}, {DealViewModel.GetYearsText(contract.DemandedYears)}") : "",
            _manager.CanSign(contract));
    }

    private void ShowSlot()
    {
        var stadium = _manager.Stadium;
        Title = GetName(_slot);
        Hint = GetHint(_slot);
        Contracts.Clear();
        Offers.Clear();
        foreach (var contract in stadium.Sponsors.Where(s => s.Slot == _slot)) Contracts.Add(GetRow(contract));
        foreach (var offer in stadium.SponsorOffers.Where(o => o.Slot == _slot)) Offers.Add(GetRow(offer));
        int free = _manager.FreeBoards;
        StateText = Offers.Count == 0 ? Contracts.Count == 0 ? Tr.T("No contract and no offers. New offers come in the summer.") : ""
            : _slot == SponsorSlot.StadiumName ? Tr.T("You do not have to sell the name.")
            : _slot == SponsorSlot.Boards ? (free == 1 ? Tr.T("One board is still free.") : Tr.F($"{free} boards are still free.")) + " " + Tr.T("Without a decision the office signs on August 15th.")
            : Tr.T("Without a decision the office signs on August 15th.");
    }

    [RelayCommand]
    private void ShowPlace(SponsorSlotRow? row)
    {
        if (row == null) return;
        _slot = row.Slot;
        Message = string.Empty;
        Refresh();
    }

    /// <summary>Takes the offer as it is.</summary>
    [RelayCommand]
    private void Sign(SponsorRow? row)
    {
        if (row == null || !_manager.CanSign(row.Contract)) return;
        _manager.Sign(row.Contract);
        ShowSigned(row.Contract);
    }

    [RelayCommand]
    private void Negotiate(SponsorRow? row)
    {
        if (row == null) return;
        Message = string.Empty;
        _deal.Open(new SponsorPartner(_manager, row.Contract, _year), isSigned =>
        {
            if (isSigned) ShowSigned(row.Contract);
            else Refresh();
        });
    }

    private void ShowSigned(SponsorContract contract)
    {
        Message = Tr.F($"{contract.Name} is your new sponsor.");
        Refresh();
        _changed();
    }
}
