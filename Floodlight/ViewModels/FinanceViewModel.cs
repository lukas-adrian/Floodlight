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

/// <summary>One category: booked so far, forecast for the end of the season, budget and the difference of both.</summary>
public record FinanceRow(string Name, string AmountText, string ForecastText, string BudgetText, string DifferenceText, string DifferenceColor,
    bool IsTotal = false);

/// <summary>Income or costs in the budget. LastText = the season before, empty if there is none.</summary>
public record BudgetRow(string Name, string AmountText, string LastText, bool IsTotal = false);

/// <summary>Balance at the end of a month. Width of the bar in pixels.</summary>
public record MonthRow(string Month, string AmountText, double Width, string Color);

/// <summary>Finances of the club in eight tabs: overview, budget, tickets, sponsors, television and prizes, bank, legal form and association.</summary>
public partial class FinanceViewModel : ViewModelBase
{
    public const string OverviewTab = "Overview";
    public const string BudgetTab = "Budget";
    public const string TicketsTab = "Tickets";
    public const string SponsorsTab = "Sponsors";
    public const string TelevisionTab = "Television";
    public const string BankTab = "Bank";
    public const string CompanyTab = "Company";
    public const string AssociationTab = "Association";

    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;
    private static string Neutral => StyleTheme.Text;
    private static string Grey => StyleTheme.SoftText;
    private const double BarWidth = 300;

    // Everything is calculated after the last key and not after each one
    public static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(400);

    private static readonly FinanceCategory[] Income =
    [
        FinanceCategory.Tickets, FinanceCategory.Television, FinanceCategory.Sponsors, FinanceCategory.Prizes, FinanceCategory.Sales,
        FinanceCategory.TransferIncome
    ];

    // Shown only if there is something
    private static readonly FinanceCategory[] Rare =
        [FinanceCategory.Donations, FinanceCategory.Fines, FinanceCategory.Interest, FinanceCategory.Company,
            FinanceCategory.Fans, FinanceCategory.Partners];

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _world;
    private readonly StadiumManager _stadium;
    private readonly DispatcherTimer _timer = new() { Interval = TypingPause };
    private bool _isRefreshing;

    public TicketsViewModel Tickets { get; }
    public SponsorsViewModel Sponsors { get; }
    // Popup for sponsors and stations
    public DealViewModel Deal { get; } = new();
    public TelevisionViewModel Television { get; }
    public BankViewModel Bank { get; }
    public CompanyViewModel Company { get; }
    public AssociationViewModel Association { get; }
    [ObservableProperty] private string _tab = OverviewTab;
    // Own window with everything for the new season, then the season begins
    [ObservableProperty] private bool _isSeasonStart;
    public Action? ContinueSeason { get; set; }

    // Decisions that are still open
    [ObservableProperty] private string _openText = string.Empty;

    [RelayCommand]
    private void Continue()
    {
        SavePlan();
        ContinueSeason?.Invoke();
    }

    public ObservableCollection<FinanceRow> Accounts { get; } = new();
    public ObservableCollection<MonthRow> Months { get; } = new();
    public ObservableCollection<BudgetRow> BudgetIncome { get; } = new();
    public ObservableCollection<BudgetRow> BudgetCosts { get; } = new();

    // The last two columns of the overview: budget or the season before
    [ObservableProperty] private bool _isLastSeasonCompared;
    [ObservableProperty] private string _compareText = string.Empty;
    [ObservableProperty] private bool _hasLastSeason;
    [ObservableProperty] private string _lastSeasonText = string.Empty;

    partial void OnIsLastSeasonComparedChanged(bool value) => Refresh();

    [ObservableProperty] private string _balanceText = string.Empty;
    [ObservableProperty] private string _balanceColor = Neutral;

    // Balance at the end of the season with everything that is expected
    [ObservableProperty] private string _planText = string.Empty;
    [ObservableProperty] private string _planColor = Neutral;
    [ObservableProperty] private string _planHint = string.Empty;
    [ObservableProperty] private string _resultText = string.Empty;
    [ObservableProperty] private string _resultColor = Neutral;

    // Budget: whole season, wages from today on. Amounts in euros
    [ObservableProperty] private decimal? _plannedPlace = 1;
    [ObservableProperty] private decimal _placeCount = 18;
    // First entry = no plan for the cup
    [ObservableProperty] private List<string> _cupRounds = new();
    [ObservableProperty] private int _plannedCupRound;
    [ObservableProperty] private bool _hasCup;
    [ObservableProperty] private long _plannedPurchases;
    [ObservableProperty] private long _plannedSales;
    [ObservableProperty] private long _plannedConstruction;
    [ObservableProperty] private long _plannedWages;
    [ObservableProperty] private string _freeText = string.Empty;
    [ObservableProperty] private string _freeColor = Neutral;
    [ObservableProperty] private string _wagesText = string.Empty;
    [ObservableProperty] private string _nextWagesText = string.Empty;
    [ObservableProperty] private string _lastPlaceText = string.Empty;
    [ObservableProperty] private string _lastCupText = string.Empty;
    [ObservableProperty] private string _lastPurchasesText = string.Empty;
    [ObservableProperty] private string _lastSalesText = string.Empty;
    [ObservableProperty] private string _lastConstructionText = string.Empty;
    [ObservableProperty] private string _lastWagesText = string.Empty;
    // Expected amounts before the last change of the budget
    private Dictionary<FinanceCategory, long> _planned = new();

    partial void OnPlannedPlaceChanged(decimal? value) => OnPlanChanged();
    partial void OnPlannedCupRoundChanged(int value) => OnPlanChanged();
    partial void OnPlannedPurchasesChanged(long value) => OnPlanChanged();
    partial void OnPlannedSalesChanged(long value) => OnPlanChanged();
    partial void OnPlannedConstructionChanged(long value) => OnPlanChanged();
    partial void OnPlannedWagesChanged(long value) => OnPlanChanged();

    private void OnPlanChanged()
    {
        if (_isRefreshing) return;
        _timer.Stop();
        _timer.Start();
    }

    public FinanceViewModel(Team team, GameWorld gameWorld, WorldSeason world, StadiumManager stadium, LicenceService licence, Func<ClubBoard> getBoard)
    {
        _team = team;
        _gameWorld = gameWorld;
        _world = world;
        _stadium = stadium;
        Tickets = new TicketsViewModel(team, gameWorld, world, stadium, GetPlannedPlace, OnIncomeChanged);
        Sponsors = new SponsorsViewModel(stadium, world.Year, Deal, OnIncomeChanged);
        Television = new TelevisionViewModel(team, gameWorld, world, GetPlannedPlace, Deal, OnIncomeChanged);
        Bank = new BankViewModel(team, gameWorld, stadium, Refresh);
        Company = new CompanyViewModel(team, gameWorld, stadium, getBoard, Refresh);
        Association = new AssociationViewModel(team, world, stadium, licence, GetExpectedBalance, Refresh);
        _timer.Tick += (_, _) => SavePlan();
    }

    /// <summary>Before the season tickets and contracts belong to the budget, later they are a difference to it.</summary>
    private void OnIncomeChanged()
    {
        if (IsSeasonStart) SavePlan();
        else Refresh();
    }

    /// <summary>First cup of the country with this team, null without one.</summary>
    public static Cup? GetNationalCup(WorldSeason world, Team team) =>
        world.Cups.FirstOrDefault(c => c is { CountryCode: not null, IsMain: true } && c.Rounds.Any(r => r.EntryIds.Contains(team.Id)));

    /// <summary>Short amount, 1,250,000 becomes 1.25 m.</summary>
    public static string FormatMoney(long amount) => Math.Abs(amount) switch
    {
        >= 10_000_000 => Tr.F($"€ {amount / 1e6:0.0} m"),
        >= 1_000_000  => Tr.F($"€ {amount / 1e6:0.00} m"),
        >= 1_000      => Tr.F($"€ {amount / 1e3:0} k"),
        _             => Tr.F($"€ {amount}")
    };

    /// <summary>Whole amount with separators.</summary>
    public static string FormatFull(long amount) => Tr.F($"€ {amount:N0}");

    public static string GetName(FinanceCategory category) => category switch
    {
        FinanceCategory.TransferIncome => Tr.T("Players sold"),
        FinanceCategory.TransferCosts  => Tr.T("Players bought"),
        FinanceCategory.Operation      => Tr.T("Stadium and staff"),
        FinanceCategory.Prizes         => Tr.T("Cup prize money"),
        FinanceCategory.Youth          => Tr.T("Youth and second team"),
        FinanceCategory.Grounds        => Tr.T("Club grounds"),
        FinanceCategory.BankLoans      => Tr.T("Loans of the bank"),
        FinanceCategory.Interest       => Tr.T("Interest and shares"),
        FinanceCategory.Investments    => Tr.T("Invested money"),
        FinanceCategory.Company        => Tr.T("Legal form and dividends"),
        FinanceCategory.Partners       => Tr.T("Partner clubs"),
        FinanceCategory.Fans           => Tr.T("Care for the fans"),
        FinanceCategory.Staff          => Tr.T("Trainers and helpers"),
        FinanceCategory.Shares         => Tr.T("Parts of the club"),
        FinanceCategory.Sales          => Tr.T("Shop, catering, events"),
        _                              => Tr.Name(category)
    };

    public void OnActivated()
    {
        LoadPlan();
        Refresh();
        Sponsors.Message = string.Empty;
        Deal.Close();
        ShowTab(Tab);
    }

    /// <summary>The prices of one home match for other screens.</summary>
    public TicketsViewModel GetTickets(DateTime date, int opponentId)
    {
        // The estimate of the visitors needs the place of the budget
        if (PlannedPlace == null) LoadPlan();
        Tickets.Show(date, opponentId);
        return Tickets;
    }

    [RelayCommand]
    private void ShowTab(string? tab)
    {
        if (tab == null) return;
        if (tab == TicketsTab) Tickets.Refresh();
        if (tab == SponsorsTab) Sponsors.Refresh();
        if (tab == TelevisionTab) Television.Refresh();
        if (tab == BankTab) Bank.OnActivated();
        if (tab == CompanyTab) Company.OnActivated();
        if (tab == AssociationTab) Association.OnActivated();
        Tab = tab;
    }

    /// <summary>The saved budget. At the start of a season the office makes the first one.</summary>
    private void LoadPlan()
    {
        _isRefreshing = true;
        var plan = _gameWorld.TransferState.FinancePlan;
        PlaceCount = _team.League.Teams.Count;
        bool isNew = plan == null || plan.Year != _world.Year;
        PlannedPlace = isNew ? GetPresentPlace() : Math.Clamp(plan!.Place, 1, PlaceCount);
        var cup = GetNationalCup(_world, _team);
        HasCup = cup != null;
        CupRounds = [Tr.T("not planned"), .. (cup?.Rounds ?? []).Select(r => Tr.T(r.Name))];
        PlannedCupRound = cup == null ? 0 : Math.Clamp(isNew ? cup.Rounds.FindIndex(r => r.EntryIds.Contains(_team.Id)) : plan!.CupRound, -1, cup.Rounds.Count - 1) + 1;
        PlannedPurchases = isNew ? 0 : plan!.Purchases;
        PlannedSales = isNew ? 0 : plan!.Sales;
        PlannedConstruction = isNew ? 0 : plan!.Construction;
        PlannedWages = 0;
        _isRefreshing = false;
        _planned = GetPlanned();
        if (isNew) SavePlan();
    }

    /// <summary>Takes over what really happened in the season before. The place only fits in the same league.</summary>
    [RelayCommand]
    private void CopyLastSeason()
    {
        if (_gameWorld.TransferState.LastSeason is not { } last) return;
        _isRefreshing = true;
        PlannedPlace = last.LeagueId == _team.League.Id ? Math.Clamp(last.Place, 1, PlaceCount) : GetPresentPlace();
        if (HasCup) PlannedCupRound = Math.Clamp(last.CupRound + 1, 0, CupRounds.Count - 1);
        (PlannedPurchases, PlannedSales, PlannedConstruction) = (last.Purchases, last.Sales, last.Construction);
        _isRefreshing = false;
        SavePlan();
    }

    /// <summary>What the association will see at the end of the season with the saved budget, see BankManager.GetAssociationValue.</summary>
    public long GetExpectedBalance()
    {
        if (PlannedPlace == null) LoadPlan();
        return _team.TransferBudgetEur + GetPlanned().Values.Sum() + _stadium.Bank.GetAssociationValue(new DateTime(_world.Year + 1, 6, 30));
    }

    /// <summary>Money at the end of the season as on the finance page, if a player is bought for this fee.</summary>
    public long GetBalanceAfterPurchase(long fee)
    {
        if (PlannedPlace == null) LoadPlan();
        // Money that is planned for players is already taken off
        long open = Math.Max(0, PlannedPurchases - Math.Abs(_world.Finances.Get(_team, FinanceCategory.TransferCosts)));
        return _team.TransferBudgetEur + GetPlanned().Values.Sum() - Math.Max(0, fee - open);
    }

    /// <summary>Before the first match the place of the squad compared to the league.</summary>
    private int GetPresentPlace()
    {
        var table = _team.League.Table.GetSortedEntries();
        int index = table.FindIndex(e => e.Team.Id == _team.Id);
        return index >= 0 && table[index].Played > 0 ? index + 1
            : _team.League.Teams.Count(t => PlayerMarket.GetStrength(t) > PlayerMarket.GetStrength(_team)) + 1;
    }

    /// <summary>1 for the first place and 0 for the last.</summary>
    private double GetPlannedPlace() => 1.0 - (double)((PlannedPlace ?? 1) - 1) / Math.Max(1.0, (double)PlaceCount - 1.0);

    /// <summary>Expected and still planned amounts of a category up to this day, without what is already booked.</summary>
    private Dictionary<FinanceCategory, long> GetPlanned(DateTime? until = null)
    {
        var result = _world.Finances.Forecast(_team, _world, _gameWorld.TransferState.CupBonuses, until, GetPlannedPlace());
        // What is already spent does not have to be planned any more
        long Open(long planned, FinanceCategory category) => Math.Max(0, planned - Math.Abs(_world.Finances.Get(_team, category)));
        result[FinanceCategory.TransferCosts] -= Open(PlannedPurchases, FinanceCategory.TransferCosts);
        result[FinanceCategory.TransferIncome] += Open(PlannedSales, FinanceCategory.TransferIncome);
        result[FinanceCategory.Construction] -= Open(PlannedConstruction, FinanceCategory.Construction);
        var end = until ?? new DateTime(_world.Year + 1, 6, 30);
        result[FinanceCategory.Prizes] += GetPlannedPrizes(end);
        result[FinanceCategory.Wages] -= (long)((double)PlannedWages * Math.Max(0, (end.Date - _world.Finances.BookedUntil.Date).Days) / 365.0);
        return result;
    }

    /// <summary>Rounds of the national cup that are planned, but not drawn yet. Nothing after a defeat.</summary>
    private long GetPlannedPrizes(DateTime until)
    {
        if (PlannedCupRound <= 0 || GetNationalCup(_world, _team) is not { } cup) return 0;
        foreach (var drawn in cup.Rounds.Where(r => r.IsFinished))
        {
            int match = drawn.Legs[^1].FindIndex(m => m.Involves(_team.Id));
            if (match >= 0 && drawn.GetWinner(match) != _team.Id) return 0;
        }
        int entry = cup.Rounds.FindIndex(r => r.EntryIds.Contains(_team.Id));
        return cup.Rounds.Where((r, index) => index >= entry && index < PlannedCupRound && !r.IsDrawn)
            .Sum(r => r.Dates.Count(d => d.Date <= until.Date) * ClubFinances.GetPrize(cup, r, _world));
    }

    /// <summary>
    /// Every change is kept at once, there is no button for it. Before the season the whole expectation is the budget.
    /// During the season only the change itself moves it, so the differences so far stay visible.
    /// </summary>
    private void SavePlan()
    {
        var planned = GetPlanned();
        if (!IsSeasonStart && _gameWorld.TransferState.FinancePlan is { } old && old.Year == _world.Year && old.LeagueId == _team.League.Id)
        {
            (old.Place, old.CupRound, old.Purchases, old.Sales, old.Construction) =
                ((int)(PlannedPlace ?? 1), PlannedCupRound - 1, PlannedPurchases, PlannedSales, PlannedConstruction);
            // More wages from today on are only a look ahead
            foreach (var (category, amount) in planned.Where(p => p.Key != FinanceCategory.Wages))
                old.Amounts[category] = old.Amounts.GetValueOrDefault(category) + amount - _planned.GetValueOrDefault(category);
            Refresh();
            return;
        }
        _gameWorld.TransferState.FinancePlan = new FinancePlan
        {
            Year = _world.Year, LeagueId = _team.League.Id, Place = (int)(PlannedPlace ?? 1), CupRound = PlannedCupRound - 1, Purchases = PlannedPurchases, Sales = PlannedSales, Construction = PlannedConstruction,
            Amounts = planned.ToDictionary(p => p.Key, p => p.Value + _world.Finances.Get(_team, p.Key))
        };
        Refresh();
    }

    private void ShowMonths()
    {
        var booked = _world.Finances.BookedUntil.Date;
        var end = new DateTime(_world.Year + 1, 6, 30);
        var balances = new List<(DateTime Month, long Amount)>();
        for (var month = new DateTime(booked.Year, booked.Month, 1); month <= end; month = month.AddMonths(1))
            balances.Add((month, _team.TransferBudgetEur + GetPlanned(month.AddMonths(1).AddDays(-1)).Values.Sum()));

        Months.Clear();
        double highest = Math.Max(1, balances.Select(b => Math.Abs(b.Amount)).DefaultIfEmpty(1).Max());
        foreach (var (month, amount) in balances)
            Months.Add(new MonthRow(GetMonthName(month), FormatFull(amount), Math.Max(2, BarWidth * Math.Abs(amount) / highest), amount < 0 ? Bad : StyleTheme.Accent));

        long lowest = balances.Select(b => b.Amount).Append(_team.TransferBudgetEur).Min();
        FreeColor = lowest < 0 ? Bad : Good;
        FreeText = lowest < 0 ? Tr.F($"The money is not enough: {FormatFull(-lowest)} are missing at the lowest point.")
            : Tr.F($"Free on top of the budget: {FormatFull(lowest)}, then the club never gets into debt.");
    }

    /// <summary>Jan, Feb, Mar. The short names of the system are not equally long.</summary>
    private static string GetMonthName(DateTime month)
    {
        string name = month.ToString("MMMM");
        return name.Length > 3 ? name[..3] : name;
    }

    private void Refresh()
    {
        _timer.Stop();
        BalanceText = FormatFull(_team.TransferBudgetEur);
        BalanceColor = _team.TransferBudgetEur < 0 ? Bad : Good;

        Accounts.Clear();
        BudgetIncome.Clear();
        BudgetCosts.Clear();
        long sum = 0, forecastSum = 0, income = 0, costs = 0;
        var forecast = _planned = GetPlanned();
        var last = _gameWorld.TransferState.LastSeason;
        HasLastSeason = last != null;
        LastSeasonText = last == null ? "" : $"{last.Year}/{(last.Year + 1) % 100:00}";
        LastPlaceText = last == null ? "" : $"{last.Place}.";
        LastCupText = last == null || !HasCup || last.CupRound < 0 || last.CupRound + 1 >= CupRounds.Count ? "" : CupRounds[last.CupRound + 1];
        (LastPurchasesText, LastSalesText, LastConstructionText) = last == null ? ("", "", "")
            : (FormatFull(last.Purchases), FormatFull(last.Sales), FormatFull(last.Construction));
        LastWagesText = last == null ? "" : Tr.F($"Wages last season: {FormatFull(-last.Amounts.GetValueOrDefault(FinanceCategory.Wages))}");
        var open = Sponsors.GetOpen();
        if (Television.HasOffers) open.Insert(0, Tr.T("Television"));
        OpenText = open.Count == 0 ? Tr.T("All contracts are signed.") : Tr.F($"Still open: {string.Join(", ", open)}");
        bool isLastCompared = IsLastSeasonCompared && last != null;
        CompareText = isLastCompared ? LastSeasonText : Tr.T("Budget");
        var plan = (isLastCompared ? last : _gameWorld.TransferState.FinancePlan)?.Amounts ?? new();
        long lastIncome = 0, lastCosts = 0;
        string GetLast(long amount) => last == null ? "" : FormatFull(amount);
        FinanceRow GetRow(string name, long amount, long total, long planned, bool isTotal = false)
        {
            // Small differences are not worth a colour
            long difference = total - planned, limit = Math.Max(1000, Math.Abs(planned) / 50);
            return new FinanceRow(name, FormatFull(amount), FormatFull(total), FormatFull(planned), (difference > 0 ? "+" : "") + FormatFull(difference),
                difference < -limit ? Bad : difference > limit ? Good : Grey, isTotal);
        }
        foreach (var category in Enum.GetValues<FinanceCategory>())
        {
            long amount = _world.Finances.Get(_team, category), total = amount + forecast[category];
            if (ClubFinances.Moved.Contains(category)) continue;
            sum += amount;
            forecastSum += forecast[category];
            long before = last?.Amounts.GetValueOrDefault(category) ?? 0;
            if (Rare.Contains(category) && total == 0 && before == 0) continue;
            Accounts.Add(GetRow(GetName(category), amount, total, plan.GetValueOrDefault(category)));
            // The grounds and the youth can bring money or cost some
            bool isIncome = Income.Contains(category) || total > 0;
            (isIncome ? BudgetIncome : BudgetCosts).Add(new BudgetRow(GetName(category), FormatFull(Math.Abs(total)), GetLast(isIncome ? before : -before)));
            if (isIncome) (income, lastIncome) = (income + total, lastIncome + before);
            else (costs, lastCosts) = (costs - total, lastCosts - before);
        }
        long result = sum + forecastSum;
        Accounts.Add(GetRow(Tr.T("Result of the season"), sum, result, plan.Where(p => !ClubFinances.Moved.Contains(p.Key)).Sum(p => p.Value), true));
        // Below the result, because they do not belong to it
        foreach (var category in ClubFinances.Moved)
        {
            long amount = _world.Finances.Get(_team, category), total = amount + forecast[category];
            if (amount != 0 || total != 0) Accounts.Add(GetRow(GetName(category), amount, total, plan.GetValueOrDefault(category)));
        }
        BudgetIncome.Add(new BudgetRow(Tr.T("Income"), FormatFull(income), GetLast(lastIncome), true));
        BudgetCosts.Add(new BudgetRow(Tr.T("Costs"), FormatFull(costs), GetLast(lastCosts), true));
        ResultText = FormatFull(result);
        ResultColor = result < 0 ? Bad : Good;

        ShowMonths();
        long end = _team.TransferBudgetEur + forecastSum + ClubFinances.Moved.Sum(c => forecast[c]);
        PlanText = FormatFull(end);
        PlanColor = end < 0 ? Bad : Good;
        PlanHint = end < 0 ? Tr.T("The club will be in debt. Sell players, save wages or find more income.")
            : result < 0 ? Tr.T("The season makes a loss, but the club can afford it.")
            : Tr.T("The club can invest this money.");
        WagesText = Tr.F($"Wages per season today: {FormatFull((long)ClubFinances.GetWages(_team))}");
        long next = (long)_team.Players.Where(p => p.ContractValidUntil > _world.Year + 1 && !p.Terms.IsOnLoan).Sum(p => (double)p.WageEur);
        NextWagesText = Tr.F($"Wages next season with the present contracts: {FormatFull(next)}");
    }
}
