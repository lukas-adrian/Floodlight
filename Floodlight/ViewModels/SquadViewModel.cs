using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

using Floodlight.Controls;
using Floodlight.Core.Services;

namespace Floodlight.ViewModels;

/// <summary>Column of the squad list. GetSort is compared, GetText is shown.</summary>
public partial class SquadColumn(string key, string head, double width, Func<Player, string> getText, Func<Player, IComparable> getSort,
    bool isDefault = false, string? name = null, Func<Player, string>? getColor = null, bool isUpFirst = false) : ObservableObject, IColumnCell
{
    public string Key { get; } = key;
    public string Head { get; } = head;
    // The head is short, the choice has the whole name
    public string Name { get; } = name ?? head;
    public double Width { get; } = width;
    public Func<Player, string> GetText { get; } = getText;
    public Func<Player, IComparable> GetSort { get; } = getSort;
    public Func<Player, string>? GetColor { get; } = getColor;
    public bool IsDefault { get; } = isDefault;
    // Names from A to Z, but the strongest player on top
    public bool IsUpFirst { get; } = isUpFirst;

    [ObservableProperty] private bool _isVisible;
    // Direction of the sorting, empty without
    [ObservableProperty] private string _arrow = string.Empty;
}

public record SquadCell(double Width, string Text, string Color) : IColumnCell;

/// <summary>Own player with the chosen columns.</summary>
public partial class SquadRow(Player player, List<SquadCell> cells, bool canExtend) : ObservableObject, ISelectableRow
{
    public Player Player { get; } = player;
    public List<SquadCell> Cells { get; } = cells;
    public bool CanExtend { get; } = canExtend;
    [ObservableProperty] private bool _isSelected;
    public string Name => Player.ShortName;
    public bool IsInjured => Player.InjuryDaysRemaining > 0;
    public bool IsForSale => Player.Terms.IsForSale;
    public bool IsForLoan => Player.Terms.IsForLoan;
    public bool CanLeave => !Player.Terms.IsOnLoan && Player.Terms.NextTeamId == null;
    public bool HasOption => Player.Terms.BuyOption.HasValue && Player.Terms.IsOnLoan;
}

/// <summary>Own player in one of the short lists: injured, loans, next season.</summary>
public partial class SquadInfoRow(Player player, int age, string first, string second, string third, string color) : ObservableObject, ISelectableRow
{
    public Player Player { get; } = player;
    public int Age { get; } = age;
    public string First { get; } = first;
    public string Second { get; } = second;
    public string Third { get; } = third;
    public string Color { get; } = color;
    // Only for injured players
    public Func<Player, List<PlayerMenuEntry>>? GetVisits { get; init; }
    [ObservableProperty] private bool _isSelected;
    public bool CanVisit => GetVisits != null;
    // Instead of the button: when or why not
    public string VisitNote { get; init; } = "";
    public string ThirdColor { get; init; } = StyleTheme.Text;
    public string Name => Player.ShortName;
    public Position Position => Player.Position;
    public string StrengthText => Player.MainSkill.ToString("0.0");
}

/// <summary>All own players in one table: strength, fitness, matches and contracts. The player chooses columns and order.</summary>
public partial class SquadViewModel : ViewModelBase
{
    private const int RowsPerPage = 28;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _world;
    private readonly TransferMarket _market;
    // Lineup and calendar have to follow
    private readonly Action _changed;
    private readonly SettingsService _settings = new();

    public PagedList<SquadRow> Players { get; } = new(RowsPerPage);
    // Injured, loans or the squad of the next season, see SquadList
    public PagedList<SquadInfoRow> SquadInfo { get; } = new(23);

    public List<SquadColumn> Columns { get; }
    [ObservableProperty] private List<SquadColumn> _visibleColumns = new();
    // The buttons for the transfer list and the loan list need much space
    [ObservableProperty] private bool _showOffers;

    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _summary = string.Empty;

    public const string PlayersList = "Players";
    public const string InjuredList = "Injured";
    public const string LoansList = "Loans";
    public const string NextSeasonList = "NextSeason";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlayersList), nameof(IsInjuredList), nameof(IsLoansList), nameof(IsNextSeasonList))]
    private string _squadList = PlayersList;
    public bool IsPlayersList => SquadList == PlayersList;
    public bool IsInjuredList => SquadList == InjuredList;
    public bool IsLoansList => SquadList == LoansList;
    public bool IsNextSeasonList => SquadList == NextSeasonList;

    [ObservableProperty] private string _injuredTitle = string.Empty;
    [ObservableProperty] private string _loansTitle = string.Empty;
    [ObservableProperty] private string _squadInfoText = string.Empty;
    // Heads of the three columns that differ
    [ObservableProperty] private string _firstHead = string.Empty;
    [ObservableProperty] private string _secondHead = string.Empty;
    [ObservableProperty] private string _thirdHead = string.Empty;

    /// <summary>Presents for a visit to an injured player.</summary>
    public Func<Player, List<PlayerMenuEntry>>? GetVisits { get; set; }
    public HumorService? Humor { get; set; }
    public Action? ShowNumbers { get; set; }

    [RelayCommand]
    private void OpenNumbers() => ShowNumbers?.Invoke();

    public SquadViewModel(Team team, GameWorld gameWorld, WorldSeason world, TransferMarket market, Action changed)
    {
        _team = team;
        _gameWorld = gameWorld;
        _world = world;
        _market = market;
        _changed = changed;
        Columns = CreateColumns();

        var settings = _settings.Settings;
        _showOffers = settings.SquadOffers;
        foreach (var column in Columns)
        {
            column.IsVisible = settings.SquadColumns?.Contains(column.Key) ?? column.IsDefault;
            column.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SquadColumn.IsVisible)) SaveColumns();
            };
        }
        ShowArrow();
    }

    private DateTime Today => _gameWorld.CurrentDate;

    private int GetSince(Player player) => _world.Finances.Stadium?.Staff.GetSince(player) ?? _world.Year;

    private List<SquadColumn> CreateColumns()
    {
        string Number(int count) => count == 0 ? "-" : count.ToString();
        string Low(double value, double limit) => value < limit ? Bad : Neutral;
        return
        [
            new("Number", Tr.T("No"), 34, p => Number(p.ClubJerseyNumber), p => p.ClubJerseyNumber, true, Tr.T("Shirt number"), isUpFirst: true),
            new("Name", Tr.T("Name"), 135, p => p.ShortName, p => p.ShortName, true, isUpFirst: true),
            new("Position", Tr.T("Pos"), 46, p => Tr.Short(p.Position), p => (int)p.Position, true, Tr.T("Position"), isUpFirst: true),
            new("Age", Tr.T("Age"), 48, p => p.GetAge(Today).ToString(), p => -p.DateOfBirth.Ticks, true, isUpFirst: true),
            new("Strength", Tr.T("St"), 46, p => p.MainSkill.ToString("0.0"), p => p.MainSkill, true, Tr.T("Strength")),
            new("Talent", Tr.T("Talent"), 92, p => TalentChoice.GetName(p.Talent), p => p.Talent, true),
            new("Form", Tr.T("Form"), 50, p => p.Form.ToString("0"), p => p.Form, true),
            new("Condition", Tr.T("Condition"), 74, p => $"{p.Condition:0} %", p => p.Condition, true),
            new("Freshness", Tr.T("Freshness"), 60, p => $"{p.Freshness:0} %", p => p.Freshness, true, getColor: p => Low(p.Freshness, 60)),
            new("Motivation", Tr.T("Motivation"), 76, p => $"{p.Motivation:0} %", p => p.Motivation, getColor: p => Low(p.Motivation, 40)),
            new("Matches", Tr.T("Matches"), 54, p => Number(GetStats(p).Matches), p => GetStats(p).Matches, true),
            new("Goals", Tr.T("Goals"), 48, p => Number(GetStats(p).Goals), p => GetStats(p).Goals, true),
            new("Assists", Tr.T("Assists"), 68, p => Number(GetStats(p).Assists), p => GetStats(p).Assists),
            new("Cards", Tr.T("Cards"), 60, p => $"{GetStats(p).Yellow} / {GetStats(p).Red}", p => GetStats(p).Yellow + 100 * GetStats(p).Red, name: Tr.T("Yellow and red cards")),
            new("Rating", Tr.T("Rating"), 50, p => GetStats(p).Rating is { } note ? MatchNoteText.Get(note, "0.00") : "-", p => GetStats(p).Rating ?? 0, true),
            new("Status", Tr.T("Status"), 115, GetStatus, GetStatus, true, getColor: _ => Bad),
            new("Value", Tr.T("Value"), 88, p => FinanceViewModel.FormatMoney(PlayerMarket.GetValue(p, Today)), p => PlayerMarket.GetValue(p, Today), true),
            new("Wage", Tr.T("Wage"), 88, p => FinanceViewModel.FormatMoney(p.WageEur), p => p.WageEur, true),
            new("Until", Tr.T("Until"), 64, p => $"06/{p.ContractValidUntil}", p => p.ContractValidUntil, true, Tr.T("Contract until"),
                p => PlayerMarket.GetContractYears(p, Today) <= 1 ? Bad : Neutral, isUpFirst: true),
            new("Since", Tr.T("Since"), 56, p => GetSince(p).ToString(), p => -GetSince(p), name: Tr.T("At the club since")),
            new("Extras", Tr.T("Bonuses and clauses"), 150, p => GetExtras(p.Terms), p => GetExtras(p.Terms)),
            new("Foot", Tr.T("Foot"), 70, p => Tr.Name(p.StrongFoot, "_Long"), p => (int)p.StrongFoot, isUpFirst: true),
            new("Nation", Tr.T("Nationality"), 100, GetNation, GetNation, isUpFirst: true)
        ];
    }

    private string GetNation(Player player) =>
        player.NationalityId is { } id ? _gameWorld.Countries.GetValueOrDefault(id)?.Name ?? "-" : "-";

    private static string GetStatus(Player player) => PlayerAvailability.GetText(player);

    private record Stats(int Matches, int Goals, int Assists, int Yellow, int Red, double? Rating);

    // Only for one refresh, every column and the sorting ask for them
    private readonly Dictionary<int, Stats> _stats = new();

    /// <summary>This season in all competitions, the note is from the league.</summary>
    private Stats GetStats(Player player)
    {
        if (_stats.TryGetValue(player.Id, out var known)) return known;
        var league = _world.Leagues.Select(l => l.Results.GetStats(player)).OfType<TopScorerEntry>().ToList();
        var cups = _world.Cups.Select(c => c.GetStats(player.Id)).Where(s => s != null).ToList();
        return _stats[player.Id] = new Stats(league.Sum(s => s.Matches) + cups.Sum(s => s!.Matches), league.Sum(s => s.Goals) + cups.Sum(s => s!.Goals),
            league.Sum(s => s.Assists) + cups.Sum(s => s!.Assists), league.Sum(s => s.YellowCards) + cups.Sum(s => s!.YellowCards),
            league.Sum(s => s.RedCards) + cups.Sum(s => s!.RedCards), league.LastOrDefault(s => s.AverageRating != null)?.AverageRating);
    }

    public void OnActivated()
    {
        Message = string.Empty;
        Refresh();
    }

    public void Refresh()
    {
        ShowPlayers();
        ShowSquadInfo();
    }

    // Stays marked after sorting and in the other lists
    private Player? _selected;

    public void Select(Player player)
    {
        _selected = player;
        MarkSelected();
    }

    private void MarkSelected()
    {
        foreach (var row in Players.All.Concat<ISelectableRow>(SquadInfo.All)) row.IsSelected = row.Player == _selected;
    }

    [RelayCommand]
    private void ShowSquadList(string list) => SquadList = list;

    partial void OnSquadListChanged(string value) => ShowSquadInfo(isNew: true);

    private void ShowPlayers(bool isNewOrder = false)
    {
        _stats.Clear();
        VisibleColumns = Columns.Where(c => c.IsVisible).ToList();
        // Without sorting like in the lineup: from the goalkeeper to the striker, the best ones first
        var players = _team.Players.OrderBy(p => p.Position).ThenByDescending(p => p.MainSkill);
        if (Columns.FirstOrDefault(c => c.Key == _settings.Settings.SquadSorting) is { } sorting)
            players = _settings.Settings.IsSquadSortedUp
                ? _team.Players.OrderBy(sorting.GetSort).ThenByDescending(p => p.MainSkill)
                : _team.Players.OrderByDescending(sorting.GetSort).ThenByDescending(p => p.MainSkill);

        var today = Today;
        Players.Set(players.Select(player => new SquadRow(player,
            VisibleColumns.Select(c => new SquadCell(c.Width, c.GetText(player), c.GetColor?.Invoke(player) ?? Neutral)).ToList(),
            TransferMarket.CanExtend(player, today) && !player.Terms.IsOnLoan && player.Terms.NextTeamId == null)), isNewOrder);
        MarkSelected();

        var all = _team.Players;
        Summary = all.Count == 0 ? "" : Tr.F($"{all.Count} players, on average {all.Average(p => p.GetAge(today)):0.0} years old and strength {all.Average(p => p.MainSkill):0.0}. Market value {FinanceViewModel.FormatMoney(all.Sum(p => PlayerMarket.GetValue(p, today)))}, wages {FinanceViewModel.FormatMoney(all.Sum(p => p.WageEur))} per season.");
    }

    // --- Columns and order ---

    private bool _isResetting;

    private void SaveColumns()
    {
        if (_isResetting) return;
        _settings.Change(s => s.SquadColumns = Columns.Where(c => c.IsVisible).Select(c => c.Key).ToList());
        ShowPlayers();
    }

    partial void OnShowOffersChanged(bool value) => _settings.Change(s => s.SquadOffers = value);

    [RelayCommand]
    private void ResetColumns()
    {
        _isResetting = true;
        foreach (var column in Columns) column.IsVisible = column.IsDefault;
        _isResetting = false;
        ShowOffers = true;
        SetSorting(null, false);
        _settings.Change(s => s.SquadColumns = null);
    }

    /// <summary>A click on the head: one direction, then the other one, then no sorting.</summary>
    [RelayCommand]
    private void Sort(SquadColumn? column)
    {
        if (column == null) return;
        var settings = _settings.Settings;
        if (settings.SquadSorting != column.Key) SetSorting(column.Key, column.IsUpFirst);
        else if (settings.IsSquadSortedUp == column.IsUpFirst) SetSorting(column.Key, !column.IsUpFirst);
        else SetSorting(null, false);
    }

    private void SetSorting(string? key, bool isUp)
    {
        _settings.Change(s => (s.SquadSorting, s.IsSquadSortedUp) = (key, isUp));
        ShowArrow();
        ShowPlayers(isNewOrder: true);
    }

    private void ShowArrow()
    {
        foreach (var column in Columns)
            column.Arrow = column.Key != _settings.Settings.SquadSorting ? "" : _settings.Settings.IsSquadSortedUp ? "\u25B2" : "\u25BC";
    }

    // --- Contracts ---

    [RelayCommand]
    private void Extend(SquadRow? row)
    {
        if (row is { CanExtend: true }) WeakReferenceMessenger.Default.Send(new PlanAppointmentMessage(row.Player));
    }

    [RelayCommand]
    private void ToggleSale(SquadRow? row)
    {
        if (row == null) return;
        row.Player.Terms.IsForSale = !row.Player.Terms.IsForSale;
        Finish(row.IsForSale ? Tr.F($"{row.Name} is on the transfer list. Offers come in the transfer window.") : Tr.F($"{row.Name} is not for sale any more."));
    }

    [RelayCommand]
    private void ToggleLoan(SquadRow? row)
    {
        if (row == null) return;
        row.Player.Terms.IsForLoan = !row.Player.Terms.IsForLoan;
        Finish(row.IsForLoan ? Tr.F($"Other clubs can loan {row.Name}. The contract has to last longer than this season.") : Tr.F($"{row.Name} is not for loan any more."));
    }

    [RelayCommand]
    private void UseOption(SquadRow? row)
    {
        if (row == null) return;
        string obstacle = _market.UseOption(row.Player, _team, _gameWorld.CurrentDate);
        Finish(obstacle != "" ? obstacle : Tr.F($"{row.Name} stays until 30.06.{row.Player.ContractValidUntil}."));
    }

    private void Finish(string message)
    {
        Message = message;
        _changed();
        Refresh();
    }

    private string GetExtras(PlayerTerms terms)
    {
        if (terms.LoanOwnerId is { } owner) return Tr.F($"on loan from {_gameWorld.Teams[owner].Name}");
        if (terms.NextTeamId is { } next) return Tr.F($"goes to {_gameWorld.Teams[next].Name}");
        var extras = new[]
        {
            (terms.AppearanceBonus, Tr.T("match")), (terms.GoalBonus, Tr.T("goal")), (terms.CleanSheetBonus, Tr.T("clean sheet")),
            (terms.SuccessBonus, Tr.T("success")), (terms.ReleaseClause, Tr.T("clause"))
        }.Where(e => e.Item1 > 0).Select(e => $"{e.Item2} {FinanceViewModel.FormatMoney(e.Item1)}");
        return string.Join(", ", extras);
    }

    // --- Injured, loans, next season ---

    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;
    private static string Neutral => StyleTheme.Text;

    private void ShowSquadInfo(bool isNew = false)
    {
        var today = _gameWorld.CurrentDate;
        var injured = _team.Players.Where(p => p.InjuryDaysRemaining > 0).OrderByDescending(p => p.InjuryDaysRemaining).ToList();
        var away = _gameWorld.Leagues.Values.SelectMany(l => l.Teams).Where(t => t != _team).SelectMany(t => t.Players.Select(p => (Player: p, Team: t)))
            .Where(p => p.Player.Terms.LoanOwnerId == _team.Id).OrderByDescending(p => p.Player.MainSkill).ToList();
        var borrowed = _team.Players.Where(p => p.Terms.IsOnLoan).OrderByDescending(p => p.MainSkill).ToList();
        InjuredTitle = Tr.T("Injured") + TransferViewModel.GetCount(injured.Count);
        LoansTitle = Tr.T("Loans") + TransferViewModel.GetCount(away.Count + borrowed.Count);

        SquadInfoRow Row(Player player, string first, string second, string third, string color) =>
            new(player, player.GetAge(today), first, second, third, color);
        string Option(Player player) => player.Terms.BuyOption is { } fee ? FinanceViewModel.FormatMoney(fee) : Tr.T("None");

        var rows = new List<SquadInfoRow>();
        SquadInfoText = string.Empty;
        switch (SquadList)
        {
            case InjuredList:
                (FirstHead, SecondHead, ThirdHead) = (Tr.T("Days left"), Tr.T("Back on"), Tr.T("Last visit"));
                rows.AddRange(injured.Select(p => GetInjuredRow(p, today.Date)));
                if (rows.Count == 0) SquadInfoText = Tr.T("Nobody is injured.");
                break;
            case LoansList:
                (FirstHead, SecondHead, ThirdHead) = (Tr.T("Club"), Tr.T("Wage paid by the club of the loan"), Tr.T("Buy option"));
                rows.AddRange(away.Select(p => Row(p.Player, Tr.F($"loaned to {p.Team.Name}"), $"{p.Player.Terms.LoanWageShare} %", Option(p.Player), Neutral)));
                rows.AddRange(borrowed.Select(p => Row(p, Tr.F($"on loan from {_gameWorld.Teams[p.Terms.LoanOwnerId!.Value].Name}"),
                    $"{p.Terms.LoanWageShare} %", Option(p), StyleTheme.Info)));
                SquadInfoText = rows.Count == 0 ? Tr.T("Nobody is on loan.") : Tr.T("All loans end on 30 June.");
                break;
            case NextSeasonList:
                (FirstHead, SecondHead, ThirdHead) = (Tr.T("Next season"), Tr.T("Wage"), Tr.T("Contract until"));
                rows.AddRange(GetNextSeason(today, away.Select(a => a.Player), Row));
                break;
        }
        SquadInfo.Set(rows, isNew);
        MarkSelected();
    }

    private SquadInfoRow GetInjuredRow(Player player, DateTime today)
    {
        var (last, isWaiting) = Humor?.GetVisitInfo(player, today) ?? default;
        bool canVisit = Humor?.CanVisit(player, today) == true;
        return new SquadInfoRow(player, player.GetAge(today), player.InjuryDaysRemaining.ToString(), $"{today.AddDays(player.InjuryDaysRemaining):dd.MM.yyyy}",
            last is { } visit ? $"{visit:dd.MM.yyyy}" : Tr.T("not yet"), player.InjuryDaysRemaining > 28 ? Bad : Neutral)
        {
            GetVisits = canVisit ? GetVisits : null,
            VisitNote = canVisit ? "" : last != null ? Tr.T("visited") : Tr.T("back soon"),
            ThirdColor = isWaiting ? Bad : Neutral
        };
    }

    /// <summary>Who is there after 30 June with the present contracts, new players on top and those who leave at the end.</summary>
    private List<SquadInfoRow> GetNextSeason(DateTime today, IEnumerable<Player> away, Func<Player, string, string, string, string, SquadInfoRow> row)
    {
        int end = PlayerMarket.GetSeasonEnd(today);
        SquadInfoRow Stays(Player player, string text, string color) =>
            row(player, text, FinanceViewModel.FormatMoney(player.WageEur), $"30.06.{player.ContractValidUntil}", color);

        var signed = _gameWorld.Leagues.Values.SelectMany(l => l.Teams).SelectMany(t => t.Players).Where(p => p.Terms.NextTeamId == _team.Id && p.TeamId != _team.Id)
            .OrderByDescending(p => p.MainSkill).ToList();
        var back = away.Where(p => p.ContractValidUntil > end && p.Terms.NextTeamId == null).ToList();
        var staying = _team.Players.Where(p => !p.Terms.IsOnLoan && p.ContractValidUntil > end && p.Terms.NextTeamId == null).OrderByDescending(p => p.MainSkill).ToList();
        var leaving = _team.Players.Except(staying).OrderByDescending(p => p.MainSkill).ToList();

        var next = signed.Concat(back).Concat(staying).ToList();
        double wages = signed.Sum(p => (double)(p.Terms.NextContract?.Wage ?? 0)) + back.Concat(staying).Sum(p => (double)p.WageEur);
        long spent = _gameWorld.Transfers.Where(t => t.To == _team && t.Date >= _gameWorld.PreSeasonStartDate && t.Kind != TransferKind.LoanEnd).Sum(t => t.Fee);
        SquadInfoText = Tr.F($"{next.Count} players, {next.Count(p => p.Position == Position.GK)} of them goalkeepers. Strength of the best 14: {next.OrderByDescending(p => p.MainSkill).Take(14).Select(p => p.MainSkill).DefaultIfEmpty(0).Average():0.0}. Wages: {FinanceViewModel.FormatMoney((long)wages)}. Spent on players in this season: {FinanceViewModel.FormatMoney(spent)}.");

        return signed.Select(p => row(p, Tr.T("new"), FinanceViewModel.FormatMoney(p.Terms.NextContract?.Wage ?? 0),
                p.Terms.NextContract is { } contract ? $"30.06.{end + contract.Years}" : "", Good))
            .Concat(back.Select(p => Stays(p, Tr.T("comes back from the loan"), Good)))
            .Concat(staying.Select(p => Stays(p, Tr.T("stays"), Neutral)))
            .Concat(leaving.Select(p => row(p, p.Terms.LoanOwnerId is { } owner ? Tr.F($"back to {_gameWorld.Teams[owner].Name}")
                : p.Terms.NextTeamId is { } club ? Tr.F($"goes to {_gameWorld.Teams[club].Name}") : Tr.T("contract ends"), "", $"30.06.{end}", Bad)))
            .ToList();
    }
}
