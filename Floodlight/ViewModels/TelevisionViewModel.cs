using Floodlight.Core.Resources;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record TvOfferRow(TvContract Contract, string Name, string FixedText, string PlaceText, string ExpectedText, string UntilText, string PatienceText, string DemandedText);

/// <summary>Prize money of a cup round. State = received, coming or open.</summary>
public record PrizeRow(string Round, string AmountText, string State, bool IsTotal = false);

public record PrizeTable(string Cup, System.Collections.Generic.List<PrizeRow> Rows);

/// <summary>Television contract and prizes of the cups, a tab of the finances.</summary>
public partial class TelevisionViewModel : ViewModelBase
{
    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _world;
    private readonly TelevisionManager _manager;
    // 1 for the first place and 0 for the last, as in the budget
    private readonly Func<double> _getPlace;
    private readonly Action _changed;
    private readonly DealViewModel _deal;

    public ObservableCollection<TvOfferRow> Offers { get; } = new();
    public ObservableCollection<PrizeTable> Prizes { get; } = new();
    [ObservableProperty] private string _contractText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _hasNoPrizes;
    public bool HasOffers => _manager.Offers.Count > 0;

    public TelevisionViewModel(Team team, GameWorld gameWorld, WorldSeason world, Func<double> getPlace, DealViewModel deal, Action changed)
    {
        (_team, _gameWorld, _world, _getPlace, _deal, _changed) = (team, gameWorld, world, getPlace, deal, changed);
        _manager = new TelevisionManager(gameWorld.TransferState, team, world, gameWorld.CurrentDate, Random.Shared);
    }

    public void Refresh()
    {
        _manager.Update(_gameWorld.CurrentDate);
        Offers.Clear();
        foreach (var offer in _manager.Offers)
            Offers.Add(new TvOfferRow(offer, offer.Station, Tr.F($"{FinanceViewModel.FormatFull(offer.Fixed)} per season are safe"),
                offer.PlaceMoney == 0 ? Tr.T("The place does not matter") : Tr.F($"up to {FinanceViewModel.FormatFull(offer.PlaceMoney)} more for the first place, nothing for the last"),
                Tr.F($"With your planned place: {FinanceViewModel.FormatFull((long)offer.GetAmount(_getPlace()))}"), Tr.F($"Contract until 30.06.{offer.Until}"),
                DealPartner.GetPatienceText(offer.Patience), offer.DemandedFixed is not { } demanded ? ""
                    : Tr.F($"Your last demand: {FinanceViewModel.FormatFull(demanded)} safe, {FinanceViewModel.FormatFull(offer.DemandedPlace)} for the first place, {DealViewModel.GetYearsText(offer.DemandedYears)}")));
        ContractText = _manager.Contract is { } contract
            ? Tr.F($"{contract.Station}: {FinanceViewModel.FormatFull(contract.Fixed)} per season, up to {FinanceViewModel.FormatFull(contract.PlaceMoney)} more for the place, until 30.06.{contract.Until}. It ends early if the club leaves the league.")
            : HasOffers ? Tr.T("No contract yet. Until August 31st you can choose, otherwise the league pays the usual amount.")
            : Tr.T("No own contract, the league pays the usual amount this season. New offers come in the summer.");
        OnPropertyChanged(nameof(HasOffers));
        ShowPrizes();
    }

    private void ShowPrizes()
    {
        Prizes.Clear();
        var today = _world.Finances.BookedUntil.Date;
        foreach (var cup in _world.Cups.Where(c => c.Seeds.Contains(_team.Id) && c.CountryCode == null || c.Rounds.Any(r => r.EntryIds.Contains(_team.Id))))
        {
            var own = cup.Fixtures.Where(f => f.Match.Involves(_team.Id)).ToList();
            int entry = Math.Max(0, cup.Rounds.FindIndex(r => r.EntryIds.Contains(_team.Id)));
            long total = 0;
            // All matchdays of a league phase are one line
            var rows = cup.Rounds.Skip(entry).GroupBy(r => r.IsLeaguePhase ? "" : r.Name).Select(group =>
            {
                var round = group.First();
                long prize = ClubFinances.GetPrize(cup, round, _world);
                int matches = Math.Max(1, group.Sum(r => r.Dates.Count));
                int paid = own.Count(f => group.Contains(f.Round) && f.Date.Date <= today);
                total += prize * paid;
                return new PrizeRow(round.IsLeaguePhase ? Tr.T("League phase") : Tr.T(round.Name), matches == 1 ? FinanceViewModel.FormatFull(prize) : $"{matches} × {FinanceViewModel.FormatFull(prize)}",
                    paid >= matches ? Tr.T("received") : paid > 0 ? Tr.F($"{paid} of {matches} received") : own.Any(f => group.Contains(f.Round)) ? Tr.T("coming") : "");
            }).ToList();
            rows.Add(new PrizeRow(Tr.T("Received so far"), FinanceViewModel.FormatFull(total), "", true));
            Prizes.Add(new PrizeTable(cup.Name, rows));
        }
        HasNoPrizes = Prizes.Count == 0;
    }

    [RelayCommand]
    private void Sign(TvOfferRow? row)
    {
        if (row == null) return;
        _manager.Sign(row.Contract);
        ShowSigned(row.Name);
    }

    [RelayCommand]
    private void Negotiate(TvOfferRow? row)
    {
        if (row == null) return;
        Message = string.Empty;
        _deal.Open(new StationPartner(_manager, row.Contract, _world.Year, _getPlace), isSigned =>
        {
            if (isSigned) ShowSigned(row.Name);
            else Refresh();
        });
    }

    private void ShowSigned(string station)
    {
        Message = Tr.F($"{station} shows your matches from now on.");
        Refresh();
        _changed();
    }
}
