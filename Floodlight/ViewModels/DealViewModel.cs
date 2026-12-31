using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Somebody at the table: a sponsor or a television station. The amounts have the same order as the names.</summary>
public abstract class DealPartner
{
    public abstract string Name { get; }
    public abstract string Info { get; }
    public abstract int MaxYears { get; }
    public abstract int Patience { get; }
    // False if the partner has left or somebody else has the contract
    public abstract bool IsThere { get; }
    public abstract bool CanSign { get; }
    public abstract List<string> Names { get; }
    public abstract List<long> Offer { get; }
    public abstract int OfferYears { get; }
    // Null before the first demand
    public abstract List<long>? Demanded { get; }
    public abstract int DemandedYears { get; }
    public abstract string GetWorthText(List<long> amounts);
    public abstract (DealAnswer Answer, string Text) Demand(List<long> amounts, int years);
    public abstract void Sign();

    public static string GetPatienceText(int patience) =>
        patience >= 4 ? Tr.T("in a good mood") : patience > DealTalk.LastWord ? Tr.T("is getting impatient") : Tr.T("last word");
}

public class SponsorPartner(StadiumManager manager, SponsorContract offer, int year) : DealPartner
{
    private readonly List<(string Name, Func<SponsorTerms, long> Get, Action<SponsorTerms, long> Set)> _parts = GetParts(offer.CrowdGoal);

    public override string Name => offer.Name;
    public override string Info => SponsorsViewModel.GetName(offer.Slot) + (offer.Boards == 0 ? "" : ", " + SponsorsViewModel.GetBoardsText(offer.Boards));
    public override int MaxYears => StadiumManager.MaxSponsorYears;
    public override int Patience => offer.Patience;
    public override bool IsThere => manager.Stadium.SponsorOffers.Contains(offer);
    public override bool CanSign => manager.CanSign(offer);
    public override List<string> Names => _parts.Select(p => p.Name).ToList();
    public override List<long> Offer => _parts.Select(p => p.Get(offer)).ToList();
    public override int OfferYears => offer.Until - year;
    public override List<long>? Demanded => offer.Demanded is { } demanded ? _parts.Select(p => p.Get(demanded)).ToList() : null;
    public override int DemandedYears => offer.DemandedYears;

    public static List<(string Name, Func<SponsorTerms, long> Get, Action<SponsorTerms, long> Set)> GetParts(int crowdGoal)
    {
        var parts = new List<(string, Func<SponsorTerms, long>, Action<SponsorTerms, long>)>
        {
            (Tr.T("per season"), t => t.PerSeason, (t, value) => t.PerSeason = value),
            (Tr.T("for every win in the league"), t => t.WinBonus, (t, value) => t.WinBonus = value)
        };
        if (crowdGoal > 0)
            parts.Add((Tr.F($"for every league match at home with {crowdGoal:N0} visitors"), t => t.CrowdBonus, (t, value) => t.CrowdBonus = value));
        parts.Add((Tr.T("for every round won in a cup"), t => t.RoundBonus, (t, value) => t.RoundBonus = value));
        parts.Add((Tr.T("for winning the national cup"), t => t.CupBonus, (t, value) => t.CupBonus = value));
        parts.Add((Tr.T("for the first place in the league"), t => t.TitleBonus, (t, value) => t.TitleBonus = value));
        return parts;
    }

    private SponsorTerms GetTerms(List<long> amounts)
    {
        var terms = new SponsorTerms();
        for (int i = 0; i < _parts.Count; i++) _parts[i].Set(terms, amounts[i]);
        return terms;
    }

    public override string GetWorthText(List<long> amounts) => SponsorsViewModel.FormatWorth(manager.GetWorth(GetTerms(amounts), offer.CrowdMatches));
    public override (DealAnswer Answer, string Text) Demand(List<long> amounts, int years) => manager.Negotiate(offer, GetTerms(amounts), years);
    public override void Sign() => manager.Sign(offer);
}

public class StationPartner(TelevisionManager manager, TvContract offer, int year, Func<double> getPlace) : DealPartner
{
    public override string Name => offer.Station;
    public override string Info => Tr.T("Television contract");
    public override int MaxYears => TelevisionManager.MaxYears;
    public override int Patience => offer.Patience;
    public override bool IsThere => manager.Offers.Contains(offer);
    public override bool CanSign => IsThere;
    public override List<string> Names => [Tr.T("per season"), Tr.T("more for the first place, nothing for the last")];
    public override List<long> Offer => [offer.Fixed, offer.PlaceMoney];
    public override int OfferYears => offer.Until - year;
    public override List<long>? Demanded => offer.DemandedFixed is { } amount ? [amount, offer.DemandedPlace] : null;
    public override int DemandedYears => offer.DemandedYears;
    public override string GetWorthText(List<long> amounts) => SponsorsViewModel.FormatWorth(amounts[0] + amounts[1] * getPlace());
    public override (DealAnswer Answer, string Text) Demand(List<long> amounts, int years) => manager.Negotiate(offer, amounts[0], amounts[1], years);
    public override void Sign() => manager.Sign(offer);
}

/// <summary>One part of the contract.</summary>
public partial class DealRow : ObservableObject
{
    public required string Name { get; init; }
    [ObservableProperty] private string _offerText = string.Empty;
    [ObservableProperty] private string _demandedText = string.Empty;
    [ObservableProperty] private long _amount;
}

/// <summary>Popup of the finances. The player can leave it at any time and talk with somebody else, nothing is lost.</summary>
public partial class DealViewModel : ViewModelBase
{
    private DealPartner? _partner;
    // Called after every demand and with true after the signature
    private Action<bool> _changed = _ => { };

    public ObservableCollection<DealRow> Rows { get; } = new();
    public ObservableCollection<string> YearOptions { get; } = new();

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _info = string.Empty;
    [ObservableProperty] private string _patienceText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private int _yearIndex;
    [ObservableProperty] private string _offerYears = string.Empty;
    [ObservableProperty] private string _demandedYears = string.Empty;
    [ObservableProperty] private string _offerWorth = string.Empty;
    [ObservableProperty] private string _demandedWorth = string.Empty;
    [ObservableProperty] private string _demandWorth = string.Empty;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(DemandCommand))] private bool _canDemand;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SignCommand))] private bool _canSign;

    public static string GetYearsText(int years) => years == 1 ? Tr.T("1 year") : Tr.F($"{years} years");

    public void Open(DealPartner partner, Action<bool> changed)
    {
        (_partner, _changed) = (partner, changed);
        Title = Tr.F($"Negotiate with {partner.Name}");
        Info = partner.Info;
        Message = string.Empty;
        YearOptions.Clear();
        for (int years = 1; years <= partner.MaxYears; years++) YearOptions.Add(GetYearsText(years));
        YearIndex = Math.Clamp(partner.Demanded == null ? partner.OfferYears : partner.DemandedYears, 1, partner.MaxYears) - 1;
        // The own demand stays in the fields as long as the partner has not agreed to it. Otherwise a bit more than the offer
        var start = partner.Demanded is { } last && !last.SequenceEqual(partner.Offer) ? last : partner.Offer.Select(DealTalk.GetFirstDemand).ToList();
        foreach (var row in Rows) row.PropertyChanged -= OnRowChanged;
        Rows.Clear();
        for (int i = 0; i < start.Count; i++)
        {
            var row = new DealRow { Name = partner.Names[i], Amount = start[i] };
            row.PropertyChanged += OnRowChanged;
            Rows.Add(row);
        }
        Show();
        IsOpen = true;
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DealRow.Amount)) ShowDemandWorth();
    }

    private void ShowDemandWorth() => DemandWorth = _partner?.GetWorthText(Rows.Select(r => r.Amount).ToList()) ?? "";

    private void Show()
    {
        if (_partner is not { } partner) return;
        bool isThere = partner.IsThere;
        for (int i = 0; i < Rows.Count; i++)
        {
            Rows[i].OfferText = isThere ? FinanceViewModel.FormatFull(partner.Offer[i]) : "–";
            Rows[i].DemandedText = partner.Demanded is { } amounts ? FinanceViewModel.FormatFull(amounts[i]) : "–";
        }
        OfferYears = isThere ? GetYearsText(partner.OfferYears) : "–";
        DemandedYears = partner.Demanded == null ? "–" : GetYearsText(partner.DemandedYears);
        OfferWorth = isThere ? partner.GetWorthText(partner.Offer) : "–";
        DemandedWorth = partner.Demanded is { } demanded ? partner.GetWorthText(demanded) : "–";
        ShowDemandWorth();
        PatienceText = isThere ? DealPartner.GetPatienceText(partner.Patience) : Tr.T("gone");
        CanDemand = isThere && partner.Patience > DealTalk.LastWord;
        CanSign = partner.CanSign;
    }

    [RelayCommand(CanExecute = nameof(CanDemand))]
    private void Demand()
    {
        if (_partner == null) return;
        Message = _partner.Demand(Rows.Select(r => r.Amount).ToList(), YearIndex + 1).Text;
        Show();
        _changed(false);
    }

    [RelayCommand(CanExecute = nameof(CanSign))]
    private void Sign()
    {
        if (_partner == null) return;
        _partner.Sign();
        Close();
        _changed(true);
    }

    [RelayCommand]
    public void Close() => IsOpen = false;
}
