using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Club in the list of possible partners.</summary>
public record PartnerChoice(Team Team)
{
    public override string ToString() => $"{Team.Name} ({PlayerMarket.GetStrength(Team):0.0})";
}

/// <summary>Own player who could play for the partner.</summary>
public record LendingChoice(Player Player)
{
    public override string ToString() => $"{Player.ShortName} ({Player.MainSkill:0.0})";
}

/// <summary>A running contract with everything that can be done with it.</summary>
public partial class PartnerRow(ClubPartner partner, Team team) : ObservableObject
{
    public ClubPartner Partner { get; } = partner;
    public Team Team { get; } = team;
    public List<DetailRow> Facts { get; init; } = [];
    public bool CanExtend { get; init; }
    public string EndText { get; init; } = "";
    public bool HasLoans { get; init; }
    public List<LendingChoice> Players { get; init; } = [];
    public bool CanLend => HasLoans && Players.Count > 0;
    public string LendingHint { get; init; } = "";
    public string WeakText { get; init; } = "";
    public bool HasWeak => WeakText != "";
    [ObservableProperty] private LendingChoice? _selectedPlayer;
}

/// <summary>Cooperation with other clubs, a tab of the transfers.</summary>
public partial class PartnersViewModel : ViewModelBase
{
    private const int MaxWeakNames = 6;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly StadiumManager _stadium;
    private readonly TransferMarket _market;
    private readonly Action _changed;

    private PartnerManager Partners => _stadium.Partners;

    [ObservableProperty] private List<PartnerRow> _rows = [];
    [ObservableProperty] private bool _hasNoPartners;
    [ObservableProperty] private string _message = string.Empty;

    public List<LeagueFilter> Leagues { get; }
    [ObservableProperty] private LeagueFilter? _selectedLeague;
    [ObservableProperty] private List<PartnerChoice> _clubs = [];
    [ObservableProperty] private PartnerChoice? _selectedClub;
    [ObservableProperty] private bool _withLoans = true;
    [ObservableProperty] private bool _withPrices;
    [ObservableProperty] private bool _withYouth;
    [ObservableProperty] private List<DetailRow> _offerFacts = [];
    [ObservableProperty] private string _obstacle = string.Empty;
    [ObservableProperty] private bool _canPropose;

    // Advantages with the numbers of partners.json
    public string LoansText { get; }
    public string PricesText { get; }
    public string YouthText { get; } = Tr.T("Exchange of juniors: one talent joins the academy every summer");

    private PartnerTopics Topics => (WithLoans ? PartnerTopics.Loans : 0) | (WithPrices ? PartnerTopics.Prices : 0) | (WithYouth ? PartnerTopics.Youth : 0);

    partial void OnSelectedLeagueChanged(LeagueFilter? value) => ShowClubs();
    partial void OnSelectedClubChanged(PartnerChoice? value) => ShowOffer();
    partial void OnWithLoansChanged(bool value) => ShowOffer();
    partial void OnWithPricesChanged(bool value) => ShowOffer();
    partial void OnWithYouthChanged(bool value) => ShowOffer();

    public PartnersViewModel(Team team, GameWorld gameWorld, StadiumManager stadium, TransferMarket market, List<LeagueFilter> leagues, Action changed)
    {
        _team = team;
        _gameWorld = gameWorld;
        _stadium = stadium;
        _market = market;
        _changed = changed;
        var rules = stadium.Partners.Rules;
        LoansText = Tr.F($"Loans: {rules.LoanFee:0} % of the usual fee, and our players get matches there");
        PricesText = Tr.F($"Prices: players of the partner cost {100 - rules.Price:0} % less");
        Leagues = leagues.Where(l => l.League != null && l.League.Id != team.League.Id).ToList();
        _selectedLeague = Leagues.FirstOrDefault();
    }

    public void OnActivated()
    {
        Message = string.Empty;
        Refresh();
    }

    private void Refresh()
    {
        var today = _gameWorld.CurrentDate;
        Rows = Partners.Data.Items.Select(p => CreateRow(p, today)).ToList();
        HasNoPartners = Rows.Count == 0;
        ShowClubs();
    }

    private PartnerRow CreateRow(ClubPartner partner, DateTime today)
    {
        var club = _gameWorld.Teams[partner.TeamId];
        bool hasLoans = partner.Topics.HasFlag(PartnerTopics.Loans);
        var players = hasLoans ? _team.Players.Where(p => Partners.GetLendingObstacle(p, club, today) == "").OrderBy(p => p.GetAge(today)).ThenByDescending(p => p.MainSkill)
            .Select(p => new LendingChoice(p)).ToList() : [];
        var topics = new List<string>();
        if (hasLoans) topics.Add(Tr.T("Loans"));
        if (partner.Topics.HasFlag(PartnerTopics.Prices)) topics.Add(Tr.T("Prices"));
        if (partner.Topics.HasFlag(PartnerTopics.Youth)) topics.Add(Tr.T("Juniors"));
        var away = club.Players.Where(p => p.Terms.LoanOwnerId == _team.Id).Select(p => p.ShortName).ToList();
        return new PartnerRow(partner, club)
        {
            HasLoans = hasLoans, Players = players, SelectedPlayer = players.FirstOrDefault(),
            LendingHint = !hasLoans ? "" : !TransferMarket.IsOpen(today) ? Tr.T("The transfer window is closed.")
                : players.Count == 0 ? Tr.T("Nobody fits. The contract has to run for two years, and the player has to be good enough to play there.")
                : Tr.F($"No fee, but {club.Name} pays {Partners.Rules.WageShare} % of the wage. The player comes back in the summer."),
            WeakText = GetWeakText(club, today),
            CanExtend = Partners.CanExtend(partner, today),
            EndText = Tr.F($"End now ({FinanceViewModel.FormatMoney(Partners.GetSeverance(partner, today))})"),
            Facts =
            [
                new(Tr.T("League"), club.League.Name), new(Tr.T("Strength"), PlayerMarket.GetStrength(club).ToString("0.0")),
                new(Tr.T("Agreed"), string.Join(", ", topics)), new(Tr.T("Costs per season"), FinanceViewModel.FormatFull(partner.Costs)),
                new(Tr.T("Until"), Tr.F($"June 30th, {partner.Until}")), new(Tr.T("Our players there"), away.Count == 0 ? "-" : string.Join(", ", away))
            ]
        };
    }

    /// <summary>Who is missing in the choice because the partner is too strong, the youngest first.</summary>
    private string GetWeakText(Team club, DateTime today)
    {
        var weak = Partners.GetTooWeak(club, today).OrderBy(p => p.GetAge(today)).ThenByDescending(p => p.MainSkill).ToList();
        if (weak.Count == 0) return "";
        // Rounded up, the shown strength is always enough
        double min = Math.Ceiling(PartnerManager.GetMinStrength(club) * 10) / 10;
        string names = string.Join(", ", weak.Take(MaxWeakNames).Select(p => $"{p.ShortName} {p.MainSkill:0.0}"));
        if (weak.Count > MaxWeakNames) names = Tr.F($"{names} and {weak.Count - MaxWeakNames} more");
        return Tr.F($"Too weak for {club.Name} (at least {min:0.0}): {names}");
    }

    private void ShowClubs()
    {
        int? selected = SelectedClub?.Team.Id;
        Clubs = SelectedLeague?.League?.Teams.Where(t => t.FirstTeamId == null).OrderBy(t => t.Name).Select(t => new PartnerChoice(t)).ToList() ?? [];
        SelectedClub = Clubs.FirstOrDefault(c => c.Team.Id == selected) ?? Clubs.FirstOrDefault();
        ShowOffer();
    }

    private void ShowOffer()
    {
        if (SelectedClub?.Team is not { } club)
        {
            (OfferFacts, Obstacle, CanPropose) = ([], "", false);
            return;
        }
        Obstacle = Partners.GetObstacle(club, _gameWorld.CurrentDate);
        CanPropose = Obstacle == "" && Topics != PartnerTopics.None;
        OfferFacts =
        [
            new(Tr.T("Costs per season"), FinanceViewModel.FormatFull(Partners.GetCosts(club, Topics))),
            new(Tr.T("Length"), Tr.F($"{Partners.Rules.Years} seasons")),
            new(Tr.T("Interest"), Partners.GetChance(club, Topics) switch
            {
                <= 0   => Tr.T("none"), < 0.3 => Tr.T("low"), < 0.6 => Tr.T("medium"), _ => Tr.T("high")
            })
        ];
    }

    private void Finish(string text)
    {
        Message = text;
        Refresh();
        _changed();
        // The other screens may have cleared it
        Message = text;
    }

    [RelayCommand]
    private void Propose()
    {
        if (SelectedClub?.Team is { } club) Finish(Partners.Propose(club, Topics, _gameWorld.CurrentDate, Random.Shared).Text);
    }

    [RelayCommand]
    private void Extend(PartnerRow? row)
    {
        if (row == null) return;
        Partners.Extend(row.Partner, _gameWorld.CurrentDate);
        Finish(Tr.F($"The contract with {row.Team.Name} now runs until June 30th, {row.Partner.Until}."));
    }

    [RelayCommand]
    private void End(PartnerRow? row)
    {
        if (row != null) Finish(Partners.End(row.Partner, _gameWorld.CurrentDate));
    }

    [RelayCommand]
    private void Lend(PartnerRow? row)
    {
        if (row?.SelectedPlayer?.Player is not { } player) return;
        string obstacle = Partners.Lend(_market, player, row.Team, _gameWorld.CurrentDate);
        Finish(obstacle != "" ? obstacle : Tr.F($"{player.ShortName} plays for {row.Team.Name} until the summer."));
    }
}
