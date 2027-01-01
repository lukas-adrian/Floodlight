using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using System.Windows.Input;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Player of another club. Price = asking price or value. CanDeal = false for own players.</summary>
public record TransferRow(Player Player, Team Team, int Age, long Price, string WageText, bool IsWatched, bool CanDeal, string Status = "") : IPlayerRow
{
    // Filled star = on the watchlist
    public string StarText => IsWatched ? "\u2605" : "\u2606";
    public string ContractText => $"06/{Player.ContractValidUntil}";

    public string Name => Player.ShortName;
    public Position Position => Player.Position;
    public string StrengthText => Player.MainSkill.ToString("0.0");
    public string TeamName => Team.Name;
    public string PriceText => FinanceViewModel.FormatMoney(Price);
    public string TalentText => TalentChoice.GetName(Player.Talent);
}

/// <summary>Entry of the talent filter, players with less are left out. Player.Talent counts from 0 to 4.</summary>
public record TalentChoice(int Talent)
{
    private static readonly Talent[] Talents = [Core.Models.Talent.None, Core.Models.Talent.Low, Core.Models.Talent.Normal, Core.Models.Talent.High, Core.Models.Talent.Mega];
    public static string GetName(int talent) => Tr.Name(Talents[Math.Clamp(talent, 0, Talents.Length - 1)]);
    public override string ToString() => Talent == 0 ? Tr.T("Every talent") : Talent == 4 ? GetName(4) : Tr.F($"from {GetName(Talent)}");
}

/// <summary>Value = market value of the own player, to compare with the offer.</summary>
public record OfferRow(TransferOffer Offer, Player Player, string Text, string ValidText, string ValueText = "")
{
    public bool CanAskForMore => !Offer.IsFinal;
    public string ListedText => GetListedText(Offer, Player);

    /// <summary>Reminds the manager that the own club has asked for this offer, otherwise empty.</summary>
    public static string GetListedText(TransferOffer offer, Player player) => offer.IsLoan
        ? player.Terms.IsForLoan ? Tr.T("You have put him up for loan.") : ""
        : player.Terms.IsForSale ? Tr.T("You have put him up for sale.") : "";
}

public record AppointmentRow(Appointment Appointment, Player Player, string DateText, string Text)
{
    public ICommand ShowPlayerCommand { get; } = new RelayCommand(() => WeakReferenceMessenger.Default.Send(new ShowPlayerDetailMessage(Player, null)));
}

/// <summary>Entry of the position filter, null = all.</summary>
public record PositionChoice(Position? Position)
{
    public override string ToString() => Position is { } position ? Tr.Short(position) : Tr.T("All positions");
}

/// <summary>Entry of the league filter, null = all.</summary>
public record LeagueFilter(League? League)
{
    public override string ToString() => League == null ? Tr.T("All leagues") : $"{League.Country?.Code} - {League.Name}";
}

/// <summary>Transfer market with tabs: search, watchlist, own players, offers and appointments, news.</summary>
public partial class TransferViewModel : ViewModelBase
{
    public const string MarketTab = "Market";
    public const string WatchlistTab = "Watchlist";
    public const string OffersTab = "Offers";
    public const string NewsTab = "News";
    public const string PartnersTab = "Partners";

    // Ten pages, nobody turns over more
    private const int MaxRows = 200;
    private const int RowsPerPage = 20;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly TransferMarket _market;
    // Lineup and calendar have to follow
    private readonly Action _changed;

    // The market has a second line of filters
    public PagedList<TransferRow> Market { get; } = new(RowsPerPage - 2);
    public PagedList<TransferRow> Watchlist { get; } = new(RowsPerPage);
    public PagedList<OfferRow> Offers { get; } = new(8);
    public PagedList<AppointmentRow> Appointments { get; } = new(RowsPerPage);
    public PagedList<string> News { get; } = new(12);
    public PagedList<string> Latest { get; } = new(24);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarket))]
    [NotifyPropertyChangedFor(nameof(IsWatchlist))]
    [NotifyPropertyChangedFor(nameof(IsOffers))]
    [NotifyPropertyChangedFor(nameof(IsNews))]
    [NotifyPropertyChangedFor(nameof(IsPartners))]
    private string _tab = MarketTab;
    public bool IsMarket => Tab == MarketTab;
    public bool IsWatchlist => Tab == WatchlistTab;
    public bool IsOffers => Tab == OffersTab;
    public bool IsNews => Tab == NewsTab;
    public bool IsPartners => Tab == PartnersTab;
    public PartnersViewModel? Partners { get; }

    public List<LeagueFilter> LeagueFilters { get; }
    [ObservableProperty] private LeagueFilter _selectedLeague;
    [ObservableProperty] private decimal? _maxAge = HighestAge;
    // 0 = no limit
    [ObservableProperty] private long _maxPrice;
    private const int HighestAge = 45;

    public List<PositionChoice> Positions { get; } =
        PlayerGenerator.AllPositions.Select(p => new PositionChoice(p)).Prepend(new PositionChoice((Position?)null)).ToList();
    public List<string> Filters { get; } = [Tr.T("All players"), Tr.T("Can be loaned"), Tr.T("Contract ends")];

    public List<TalentChoice> Talents { get; } = Enumerable.Range(0, 5).Select(t => new TalentChoice(t)).ToList();
    [ObservableProperty] private TalentChoice _selectedTalent;
    partial void OnSelectedTalentChanged(TalentChoice value) => RefreshMarket(isNewSearch: true);
    // Young talents are often not strong yet, they would never be on the first pages
    public List<string> Sortings { get; } = [Tr.T("Strongest first"), Tr.T("Biggest talents first"), Tr.T("Youngest first"), Tr.T("Cheapest first")];
    [ObservableProperty] private string _selectedSorting;
    partial void OnSelectedSortingChanged(string value) => RefreshMarket(isNewSearch: true);

    [ObservableProperty] private PositionChoice _selectedPosition;
    [ObservableProperty] private string _selectedFilter;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private decimal _minStrength;
    [ObservableProperty] private bool _onlyAffordable = true;
    // Without it also players are shown who only laugh about the club
    [ObservableProperty] private bool _onlyInterested = true;
    [ObservableProperty] private string _balanceText = string.Empty;
    [ObservableProperty] private string _windowText = string.Empty;
    [ObservableProperty] private string _reputationText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _hasNoOffers;
    [ObservableProperty] private bool _hasNoAppointments;
    [ObservableProperty] private bool _hasNoMarket;
    [ObservableProperty] private bool _hasNoWatchlist;
    [ObservableProperty] private string _offersTitle = string.Empty;
    [ObservableProperty] private string _watchlistTitle = string.Empty;

    public TransferViewModel(Team team, GameWorld gameWorld, TransferMarket market, Action changed, StadiumManager? stadium = null)
    {
        _team = team;
        _gameWorld = gameWorld;
        _market = market;
        _changed = changed;
        _selectedPosition = Positions[0];
        _selectedFilter = Filters[0];
        _selectedTalent = Talents[0];
        _selectedSorting = Sortings[0];
        LeagueFilters = gameWorld.Leagues.Values.OrderByDescending(l => l.CountryId == team.League.CountryId).ThenBy(l => l.Country?.Code)
            .ThenBy(l => l.Tier).ThenBy(l => l.Id).Select(l => new LeagueFilter(l)).Prepend(new LeagueFilter((League?)null)).ToList();
        _selectedLeague = LeagueFilters[0];
        if (stadium != null) Partners = new PartnersViewModel(team, gameWorld, stadium, market, LeagueFilters, changed);
    }

    public void OnActivated()
    {
        if (IsPartners) Partners?.OnActivated();
        Message = string.Empty;
        // Only players who help the team are shown at first
        if (MinStrength == 0) MinStrength = Math.Floor((decimal)PlayerMarket.GetStrength(_team));
        Refresh();
    }

    partial void OnSelectedPositionChanged(PositionChoice value) => RefreshMarket(isNewSearch: true);
    partial void OnSelectedFilterChanged(string value) => RefreshMarket(isNewSearch: true);
    partial void OnSearchTextChanged(string value) => RefreshMarket(isNewSearch: true);
    partial void OnMinStrengthChanged(decimal value) => RefreshMarket(isNewSearch: true);
    partial void OnSelectedLeagueChanged(LeagueFilter value) => RefreshMarket(isNewSearch: true);
    partial void OnMaxAgeChanged(decimal? value) => RefreshMarket(isNewSearch: true);
    partial void OnMaxPriceChanged(long value) => RefreshMarket(isNewSearch: true);
    partial void OnOnlyAffordableChanged(bool value) => RefreshMarket(isNewSearch: true);
    partial void OnOnlyInterestedChanged(bool value) => RefreshMarket(isNewSearch: true);

    public void Refresh()
    {
        var today = _gameWorld.CurrentDate;
        var state = _gameWorld.TransferState;
        BalanceText = FinanceViewModel.FormatMoney(_team.TransferBudgetEur);
        double attraction = ClubReputation.GetAttraction(_team);
        ReputationText = Tr.F($"Good name {attraction:0.0}, players up to strength {attraction + 2:0.0} are interested");
        WindowText = TransferMarket.IsOpen(today) ? Tr.T("Transfer window is open") : Tr.T("Transfer window is closed (open in July, August and January)");

        Offers.Set(state.Offers.Where(o => _gameWorld.Players.ContainsKey(o.PlayerId)).Select(offer =>
        {
            var player = _gameWorld.Players[offer.PlayerId];
            var club = _gameWorld.Teams[offer.TeamId];
            return new OfferRow(offer, player, $"{club.Name} ({club.League.Name}): {FinanceViewModel.FormatMoney(offer.Fee)} "
                + (offer.IsLoan ? Tr.F($"for a loan of {player.ShortName}") + (offer.BuyOption is { } option ? Tr.F($", buy option {FinanceViewModel.FormatMoney(option)}") : Tr.T(", no buy option"))
                    : Tr.F($"for {player.ShortName}")), Tr.F($"until {offer.ValidUntil:dd.MM.}"),
                Tr.F($"Market value {FinanceViewModel.FormatMoney(PlayerMarket.GetValue(player, today))}, strength {player.MainSkill:0.0}, talent: {TalentChoice.GetName(player.Talent)}"));
        }));
        HasNoOffers = Offers.Page.Count == 0;

        Appointments.Set(state.Appointments.Where(a => _gameWorld.Players.ContainsKey(a.PlayerId)).OrderBy(a => a.Date)
            .Select(a => new AppointmentRow(a, _gameWorld.Players[a.PlayerId], a.Date.ToString("dd.MM.yyyy"), GetText(a, _gameWorld.Players[a.PlayerId]))));
        HasNoAppointments = Appointments.Page.Count == 0;
        OffersTitle = Tr.T("Offers and appointments") + GetCount(state.Offers.Count + state.Appointments.Count);

        // Those who retired are gone, those of the own team are not interesting any more
        var watched = state.Watchlist.Where(_gameWorld.Players.ContainsKey).Select(id => _gameWorld.Players[id])
            .Where(p => p.TeamId is { } teamId && teamId != _team.Id).OrderByDescending(p => p.MainSkill).ToList();
        Watchlist.Set(watched.Select(p => CreateRow(p, _gameWorld.Teams[p.TeamId!.Value], today)));
        HasNoWatchlist = watched.Count == 0;
        WatchlistTitle = Tr.T("Watchlist") + GetCount(watched.Count);

        News.Set(state.News.Select(n => $"{n.Date:dd.MM.}  {n.Text}"));
        Latest.Set(_gameWorld.Transfers.Where(t => t.Date >= _gameWorld.PreSeasonStartDate && t.Kind != TransferKind.LoanEnd)
            .OrderByDescending(t => t.To == _team || t.From == _team).ThenByDescending(t => t.Fee).Take(MaxRows)
            .Select(t => $"{t.Player.ShortName} ({t.Player.MainSkill:0.0}): {t.From?.Name} > {t.To.Name}, "
                + (t.Kind == TransferKind.Loan ? Tr.T("loan") : t.Fee > 0 ? FinanceViewModel.FormatMoney(t.Fee) : Tr.T("free"))));
        RefreshMarket();
    }

    internal static string GetCount(int count) => count > 0 ? $" ({count})" : "";

    /// <summary>Player of another club with what he costs.</summary>
    private TransferRow CreateRow(Player player, Team club, DateTime today) => CreateRow(player, club, _team, _gameWorld, _market, today);

    public static TransferRow CreateRow(Player player, Team club, Team team, GameWorld gameWorld, TransferMarket market, DateTime today)
    {
        bool isOwn = club.Id == team.Id || club.FirstTeamId == team.Id;
        return new TransferRow(player, club, player.GetAge(today), market.GetAskingPrice(player, club, today),
            FinanceViewModel.FormatMoney(isOwn ? player.WageEur : TransferMarket.GetWageDemand(player, team)),
            gameWorld.TransferState.IsWatched(player), !isOwn, GetStatus(player, gameWorld));
    }

    /// <summary>For the list and the calendar.</summary>
    public static string GetText(Appointment appointment, Player player) => appointment.Kind switch
    {
        AppointmentKind.Buy    => Tr.F($"Buy {player.ShortName}"),
        AppointmentKind.Loan   => Tr.F($"Loan {player.ShortName}"),
        AppointmentKind.Free   => Tr.F($"Free transfer {player.ShortName}"),
        _                      => Tr.F($"Contract {player.ShortName}")
    };

    /// <summary>Why a player can not change the club at the moment, mostly empty.</summary>
    private static string GetStatus(Player player, GameWorld gameWorld)
    {
        var terms = player.Terms;
        if (terms.LoanOwnerId is { } owner)
            return Tr.F($"on loan from {gameWorld.Teams[owner].Name}") + (terms.BuyOption is { } fee ? Tr.F($", option {FinanceViewModel.FormatMoney(fee)}") : "");
        return terms.NextTeamId is { } next ? Tr.F($"goes to {gameWorld.Teams[next].Name}") : "";
    }

    [RelayCommand]
    private void ShowTab(string tab)
    {
        if (tab == PartnersTab) Partners?.OnActivated();
        Tab = tab;
    }

    [RelayCommand]
    private void ToggleWatched(TransferRow? row)
    {
        if (row != null) WeakReferenceMessenger.Default.Send(new WatchPlayerMessage(row.Player));
    }

    private void RefreshMarket(bool isNewSearch = false)
    {
        var today = _gameWorld.CurrentDate;
        bool isLoan = SelectedFilter == Filters[1], isFree = SelectedFilter == Filters[2];
        var rows = new List<TransferRow>();
        var players = _gameWorld.Leagues.Values.SelectMany(l => l.Teams).Where(t => t.Id != _team.Id && t.FirstTeamId != _team.Id)
            .Where(t => SelectedLeague.League == null || t.League.Id == SelectedLeague.League.Id)
            .SelectMany(t => t.Players.Select(p => (Player: p, Team: t)))
            .Where(p => (SelectedPosition.Position == null || p.Player.Position == SelectedPosition.Position)
                && (MaxAge is null or >= HighestAge || p.Player.GetAge(today) <= MaxAge)
                && p.Player.Talent >= SelectedTalent.Talent
                && p.Player.MainSkill >= (double)MinStrength && (!OnlyInterested || TransferMarket.IsInterested(p.Player, _team))
                && !p.Player.Terms.IsOnLoan && p.Player.Terms.NextTeamId == null
                && (SearchText.Length < 2 || p.Player.FullName.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase)
                    || p.Team.Name.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase))
                && (!isLoan || _market.CanBeBorrowed(p.Player, p.Team, _team, today))
                && (!isFree || PlayerMarket.GetContractYears(p.Player, today) <= 1)
                && (isLoan || isFree || !OnlyAffordable || PlayerMarket.GetValue(p.Player, today) <= _team.TransferBudgetEur))
            .OrderByDescending(p => p.Player.MainSkill);
        int sorting = Sortings.IndexOf(SelectedSorting);
        if (sorting == 1) players = players.OrderByDescending(p => p.Player.Talent).ThenByDescending(p => p.Player.MainSkill);
        if (sorting == 2) players = players.OrderByDescending(p => p.Player.DateOfBirth);
        if (sorting == 3) players = players.OrderBy(p => _market.GetAskingPrice(p.Player, p.Team, today));
        foreach (var (player, team) in players)
        {
            var row = CreateRow(player, team, today);
            if (OnlyAffordable && !isLoan && !isFree && row.Price > _team.TransferBudgetEur) continue;
            if (MaxPrice > 0 && !isLoan && !isFree && row.Price > MaxPrice) continue;
            rows.Add(row);
            if (rows.Count == MaxRows) break;
        }
        Market.Set(rows, isNewSearch);
        HasNoMarket = rows.Count == 0;
    }

    [RelayCommand]
    private void Plan(TransferRow? row)
    {
        if (row != null) WeakReferenceMessenger.Default.Send(new PlanAppointmentMessage(row.Player));
    }

    [RelayCommand]
    private void Cancel(AppointmentRow? row)
    {
        if (row == null) return;
        _gameWorld.TransferState.Appointments.Remove(row.Appointment);
        Finish(Tr.F($"The appointment about {row.Player.ShortName} is cancelled."));
    }

    [RelayCommand]
    private void AcceptOffer(OfferRow? row)
    {
        if (row == null) return;
        string obstacle = _market.Accept(row.Offer, _team, _gameWorld.CurrentDate);
        Finish(obstacle != "" ? obstacle : Tr.F($"{row.Player.ShortName} goes to {_gameWorld.Teams[row.Offer.TeamId].Name}."));
    }

    [RelayCommand]
    private void AskForMore(OfferRow? row)
    {
        if (row != null) Finish(_market.AskForMore(row.Offer, _gameWorld.CurrentDate));
    }

    [RelayCommand]
    private void Decline(OfferRow? row)
    {
        if (row == null) return;
        _gameWorld.TransferState.Offers.Remove(row.Offer);
        Finish(Tr.F($"You decline the offer for {row.Player.ShortName}."));
    }

    private void Finish(string message)
    {
        Message = message;
        _changed();
        Refresh();
    }
}
