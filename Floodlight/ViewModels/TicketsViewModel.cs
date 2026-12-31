using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Home match with its prices and what it will probably bring.</summary>
public partial class TicketRow : ObservableObject
{
    public required HomeMatch Match { get; init; }
    public required string Competition { get; init; }
    [ObservableProperty] private bool _isSelected;

    public string DateText => Match.Date.ToString("ddd, dd.MM.yyyy");
    public string Opponent => Match.Opponent.Name;
    // Derby or another special match, otherwise only a strong opponent
    public string TopText { get; init; } = Tr.T("Top match");
    public bool IsTopMatch => Match.IsTopMatch;
    public string PricesText => $"{Match.Prices.Standing} / {Match.Prices.Seat} / {Match.Prices.Vip}";
    public string PricesColor => Match.IsOwnPrice ? StyleTheme.Accent : StyleTheme.Text;
    // Rounded, nobody knows it exactly
    public string VisitorsText => Tr.F($"about {Math.Round(Match.Visitors.Visitors / 100.0) * 100:N0}");
    public string FillText => $"{100.0 * Match.Visitors.Visitors / Math.Max(1, Match.Visitors.Capacity):0} %";
    public string FillColor => Match.Visitors.Visitors >= Match.Visitors.Capacity * 0.97 ? StyleTheme.Good : StyleTheme.Text;
    public string IncomeText => FinanceViewModel.FormatFull(Match.Visitors.Income / 1000 * 1000);
}

/// <summary>Entry of the discount for season tickets.</summary>
public record PriceChoice(int Percent, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Ticket prices for all matches and for single ones, a tab of the finances.</summary>
public partial class TicketsViewModel : ViewModelBase
{
    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _world;
    private readonly StadiumManager _manager;
    // 1 for the first place and 0 for the last, as in the budget
    private readonly Func<double> _getPlace;
    private readonly Action _changed;
    private readonly DispatcherTimer _timer = new() { Interval = FinanceViewModel.TypingPause };
    // The fields are filled in, not changed by the player
    private bool _isRefreshing;

    public ObservableCollection<TicketRow> Matches { get; } = new();
    [ObservableProperty] private decimal? _standingPrice;
    [ObservableProperty] private decimal? _seatPrice;
    [ObservableProperty] private decimal? _vipPrice;
    [ObservableProperty] private decimal? _surcharge;
    public List<PriceChoice> SeasonDiscounts { get; } =
        StadiumManager.SeasonTicketDiscounts.Select(d => new PriceChoice(d, d == 0 ? Tr.T("None") : $"{d} %")).ToList();
    [ObservableProperty] private PriceChoice? _seasonDiscount;
    [ObservableProperty] private string _seasonText = string.Empty;
    [ObservableProperty] private bool _canSellSeason;
    [ObservableProperty] private string _usualText = string.Empty;
    [ObservableProperty] private string _totalText = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private TicketRow? _selected;
    [ObservableProperty] private decimal? _matchStanding;
    [ObservableProperty] private decimal? _matchSeat;
    [ObservableProperty] private decimal? _matchVip;
    [ObservableProperty] private string _matchTitle = string.Empty;
    [ObservableProperty] private string _matchText = string.Empty;
    public bool HasSelection => Selected != null;

    public TicketsViewModel(Team team, GameWorld gameWorld, WorldSeason world, StadiumManager manager, Func<double> getPlace, Action changed)
    {
        _team = team;
        _gameWorld = gameWorld;
        _world = world;
        _manager = manager;
        _getPlace = getPlace;
        _changed = changed;
        _timer.Tick += (_, _) => Apply();
    }

    partial void OnStandingPriceChanged(decimal? value) => SetGeneral();
    partial void OnSeatPriceChanged(decimal? value) => SetGeneral();
    partial void OnVipPriceChanged(decimal? value) => SetGeneral();
    partial void OnMatchStandingChanged(decimal? value) => SetMatch();
    partial void OnMatchSeatChanged(decimal? value) => SetMatch();
    partial void OnMatchVipChanged(decimal? value) => SetMatch();

    partial void OnSurchargeChanged(decimal? value)
    {
        if (_isRefreshing || value == null) return;
        _manager.Stadium.TopMatchSurcharge = (int)Math.Clamp(value.Value, 0, StadiumManager.MaxSurcharge);
        Restart();
    }

    partial void OnSeasonDiscountChanged(PriceChoice? value)
    {
        if (_isRefreshing || value == null) return;
        _manager.Stadium.SeasonTicketDiscount = value.Percent;
        ShowSeasonTickets();
        _changed();
    }

    private void ShowSeasonTickets()
    {
        var sold = _manager.GetSeasonTickets();
        CanSellSeason = _manager.Stadium.SeasonTickets?.Year != _world.Year;
        var plan = sold ?? _manager.GetSeasonTicketPlan();
        SeasonText = sold is { Count: > 0 } ? Tr.F($"Sold: {sold.Count:N0} for {FinanceViewModel.FormatFull(sold.Income)}. The discount counts again from next summer.")
            : plan.Count == 0 ? Tr.T("Everybody buys single tickets.")
            : Tr.F($"About {Math.Round(plan.Count / 10.0) * 10:N0} for {FinanceViewModel.FormatFull(plan.Income / 1000 * 1000)}, sold on July 15th.");
    }

    private void SetGeneral()
    {
        // An empty field while typing
        if (_isRefreshing || StandingPrice == null || SeatPrice == null || VipPrice == null) return;
        _manager.SetPrices(new TicketPrices((int)StandingPrice, (int)SeatPrice, (int)VipPrice));
        Restart();
    }

    private void SetMatch()
    {
        if (_isRefreshing || Selected == null || MatchStanding == null || MatchSeat == null || MatchVip == null) return;
        _manager.SetMatchPrices(Selected.Match.Date, Selected.Match.Opponent.Id, new TicketPrices((int)MatchStanding, (int)MatchSeat, (int)MatchVip));
        Restart();
    }

    /// <summary>The price counts at once, the lists follow after the last key.</summary>
    private void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }

    private void Apply()
    {
        ShowSeasonTickets();
        ShowMatches();
        _changed();
    }

    public void Refresh()
    {
        _isRefreshing = true;
        var prices = _manager.GetPrices();
        (StandingPrice, SeatPrice, VipPrice) = (prices.Standing, prices.Seat, prices.Vip);
        Surcharge = _manager.Stadium.TopMatchSurcharge;
        var usual = _manager.GetUsualPrices();
        UsualText = Tr.F($"Usual: {usual.Standing} / {usual.Seat} / {usual.Vip}");
        SeasonDiscount = SeasonDiscounts.FirstOrDefault(d => d.Percent == _manager.Stadium.SeasonTicketDiscount);
        _isRefreshing = false;
        ShowSeasonTickets();
        ShowMatches();
        ShowSelection();
    }

    /// <summary>Selects one match, used outside of the finances. Without a home match on this day nothing is selected.</summary>
    public void Show(DateTime date, int opponentId)
    {
        Refresh();
        foreach (var match in Matches) match.IsSelected = false;
        Selected = Matches.FirstOrDefault(m => m.Match.Date.Date == date.Date && m.Match.Opponent.Id == opponentId);
        if (Selected != null) Selected.IsSelected = true;
        ShowSelection();
    }

    private void ShowMatches()
    {
        _timer.Stop();
        var selected = Selected?.Match;
        var cups = _world.GetCupFixtures(_team);
        Matches.Clear();
        foreach (var match in _manager.GetNextHomeMatches(_gameWorld.CurrentDate, _getPlace()))
            Matches.Add(new TicketRow
            {
                Match = match,
                TopText = ClubTieText.GetMatch(_manager.GetTie(match.Opponent)) ?? Tr.T("Top match"),
                Competition = match.IsLeague ? Tr.T("League") : cups.FirstOrDefault(f => f.Date.Date == match.Date.Date)?.Cup.Name ?? Tr.T("Cup")
            });
        Selected = Matches.FirstOrDefault(m => m.Match.Date == selected?.Date && m.Match.Opponent == selected.Opponent) ?? Matches.FirstOrDefault();
        if (Selected != null) Selected.IsSelected = true;
        ShowText();
        long total = Matches.Sum(m => m.Match.Visitors.Income);
        TotalText = Tr.F($"{Matches.Count} home matches, {FinanceViewModel.FormatFull(total / 1000 * 1000)} expected");
    }

    private void ShowSelection()
    {
        _isRefreshing = true;
        (MatchStanding, MatchSeat, MatchVip) = (Selected?.Match.Prices.Standing, Selected?.Match.Prices.Seat, Selected?.Match.Prices.Vip);
        _isRefreshing = false;
        ShowText();
    }

    private void ShowText()
    {
        MatchTitle = Selected == null ? Tr.T("No home match in sight") : $"{Selected.Opponent}, {Selected.DateText}";
        MatchText = Selected == null ? "" : (Selected.IsTopMatch ? Tr.F($"{Selected.TopText}: the fans accept higher prices.") : Tr.T("Usual match: higher prices keep people away."))
            + "\n" + (Selected.Match.IsOwnPrice ? Tr.T("This match has prices of its own.") : Tr.T("The prices of all matches count here."));
    }

    [RelayCommand]
    private void Select(TicketRow? row)
    {
        if (row == null) return;
        if (_timer.IsEnabled)
        {
            // Typed prices of the match before
            Apply();
            row = Matches.FirstOrDefault(m => m.Match.Date == row.Match.Date && m.Match.Opponent == row.Match.Opponent) ?? row;
        }
        foreach (var match in Matches) match.IsSelected = match == row;
        Selected = row;
        ShowSelection();
    }

    /// <summary>The prices of all matches count for this one again.</summary>
    [RelayCommand]
    private void ResetMatch()
    {
        if (Selected == null) return;
        _manager.SetMatchPrices(Selected.Match.Date, Selected.Match.Opponent.Id, null);
        Refresh();
        _changed();
    }

    [RelayCommand]
    private void UseUsualPrices()
    {
        _manager.SetPrices(null);
        Refresh();
        _changed();
    }
}
