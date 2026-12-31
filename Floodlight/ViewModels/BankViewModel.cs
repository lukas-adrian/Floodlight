using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record LoanRow(BankLoan Loan, string Name, string Details, string ButtonText);

public record DepositRow(BankDeposit Deposit, string Name, string Details, string ButtonText);

/// <summary>Fund or share with what the club has of it.</summary>
public record SecurityRow(Security Security, string Name, string About, string Price, string Change, string ChangeColor, string Value, string Profit, string ProfitColor);

/// <summary>Term of a loan or a deposit.</summary>
public partial class TermOption(int length, string text) : ObservableObject
{
    public int Length { get; } = length;
    public string Text { get; } = text;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Loans, deposits and securities, a tab of the finances.</summary>
public partial class BankViewModel : ViewModelBase
{
    public const double CurveWidth = 480;
    public const double CurveHeight = 90;
    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;
    private static string Grey => StyleTheme.SoftText;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly StadiumManager _stadium;
    private readonly Action _onChanged;

    private BankManager Bank => _stadium.Bank;
    private DateTime Today => _gameWorld.CurrentDate.Date;

    [ObservableProperty] private List<DetailRow> _facts = [];
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _messageColor = Good;
    [ObservableProperty] private string _bankError = string.Empty;

    // Asked once before the money goes
    private object? _asked;

    // Loan
    public List<TermOption> LoanTerms { get; private set; } = [];
    [ObservableProperty] private long _loanAmount;
    [ObservableProperty] private List<DetailRow> _loanFacts = [];
    [ObservableProperty] private string _loanLimitText = string.Empty;
    [ObservableProperty] private List<LoanRow> _loans = [];
    [ObservableProperty] private bool _hasNoLoans;

    // Deposit
    public List<TermOption> DepositTerms { get; private set; } = [];
    [ObservableProperty] private long _depositAmount;
    [ObservableProperty] private List<DetailRow> _depositFacts = [];
    [ObservableProperty] private List<DepositRow> _deposits = [];
    [ObservableProperty] private bool _hasNoDeposits;

    // Securities
    [ObservableProperty] private List<SecurityRow> _securities = [];
    [ObservableProperty] private SecurityRow? _selectedSecurity;
    [ObservableProperty] private long _securityAmount;
    [ObservableProperty] private string _securityHint = string.Empty;
    [ObservableProperty] private Points _curve = new();
    private bool _isRefreshing;

    partial void OnLoanAmountChanged(long value) => ShowLoanOffer();
    partial void OnDepositAmountChanged(long value) => ShowDepositOffer();
    partial void OnSelectedSecurityChanged(SecurityRow? value)
    {
        if (!_isRefreshing) ShowSecurity();
    }

    public BankViewModel(Team team, GameWorld gameWorld, StadiumManager stadium, Action onChanged)
    {
        _team = team;
        _gameWorld = gameWorld;
        _stadium = stadium;
        _onChanged = onChanged;
        LoanTerms = Bank.Rules.LoanYears.Select(y => new TermOption(y, y == 1 ? Tr.T("1 year") : Tr.F($"{y} years"))).ToList();
        DepositTerms = Bank.Rules.DepositMonths.Select(m => new TermOption(m, Tr.F($"{m} months"))).ToList();
        if (LoanTerms.Count > 0) LoanTerms[^1].IsSelected = true;
        if (DepositTerms.Count > 0) DepositTerms[0].IsSelected = true;
    }

    public void OnActivated()
    {
        (Message, LoanAmount, DepositAmount, SecurityAmount, _asked) = (string.Empty, 0, 0, 0, null);
        Refresh();
    }

    private static string Money(long amount) => FinanceViewModel.FormatFull(amount);

    private void Refresh()
    {
        BankError = Bank.Rules.Error;
        Facts =
        [
            new(Tr.T("Balance"), Money(_team.TransferBudgetEur)),
            new(Tr.T("Open loans"), Money(Bank.GetDebt())),
            new(Tr.T("Invested"), Money(Bank.GetInvested())),
            new(Tr.T("Overdraft interest"), $"{Bank.Rules.Overdraft:0.0} %")
        ];

        Loans = Bank.Data.Loans.Select(l => new LoanRow(l, Tr.F($"{Money(l.Remaining)} of {Money(l.Amount)}"),
            Tr.F($"{l.Rate:0.00} %, {Money(l.Payment)} per month until {l.End:MM/yyyy}"),
            _asked == l ? Tr.F($"Really? Fee {Money(Bank.GetRepaymentFee(l))}") : Tr.T("Pay back"))).ToList();
        HasNoLoans = Loans.Count == 0;
        Deposits = Bank.Data.Deposits.Select(d => new DepositRow(d, Money(d.Amount), Tr.F($"{d.Rate:0.00} %, on {d.Until:dd.MM.yyyy} with {Money(d.Interest)} interest"),
            _asked == d ? Tr.T("Really? No interest") : Tr.T("Break it"))).ToList();
        HasNoDeposits = Deposits.Count == 0;

        _isRefreshing = true;
        string? selected = SelectedSecurity?.Security.Id;
        Securities = Bank.Rules.Securities.Select(s =>
        {
            var prices = Bank.Data.Prices[s.Id];
            double change = 100 * (prices[^1] / prices[0] - 1);
            var holding = Bank.Data.Holdings.FirstOrDefault(h => h.Id == s.Id);
            long value = holding == null ? 0 : Bank.GetValue(holding), profit = value - (holding?.Cost ?? 0);
            return new SecurityRow(s, s.Name, s.Description, prices[^1].ToString("0.00"), prices.Count < 2 ? "" : $"{change:+0.0;-0.0;0.0} %", change < 0 ? Bad : Good,
                holding == null ? "" : FinanceViewModel.FormatMoney(value), holding == null ? "" : (profit > 0 ? "+" : "") + FinanceViewModel.FormatMoney(profit), profit < 0 ? Bad : Good);
        }).ToList();
        SelectedSecurity = Securities.FirstOrDefault(s => s.Security.Id == selected) ?? Securities.FirstOrDefault();
        _isRefreshing = false;

        ShowLoanOffer();
        ShowDepositOffer();
        ShowSecurity();
    }

    private void ShowLoanOffer()
    {
        long free = Bank.GetFreeCredit();
        LoanLimitText = Bank.Data.Loans.Count >= Bank.Rules.MaxLoans ? Tr.F($"Not more than {Bank.Rules.MaxLoans} loans at the same time.") : Tr.F($"The bank lends you {free:N0} € at most.");
        if (LoanTerms.FirstOrDefault(t => t.IsSelected) is not { } term) return;
        double rate = Bank.GetLoanRate(LoanAmount, term.Length);
        long payment = LoanAmount <= 0 ? 0 : BankManager.GetPayment(LoanAmount, rate, term.Length);
        LoanFacts =
        [
            new(Tr.T("Interest rate"), $"{rate:0.00} %"), new(Tr.T("Per month"), Money(payment)),
            new(Tr.T("Costs in total"), Money(Math.Max(0, payment * 12 * term.Length - LoanAmount)))
        ];
    }

    private void ShowDepositOffer()
    {
        if (DepositTerms.FirstOrDefault(t => t.IsSelected) is not { } term) return;
        double rate = Bank.GetDepositRate(term.Length);
        DepositFacts = [new(Tr.T("Interest rate"), $"{rate:0.00} %"), new(Tr.T("Interest at the end"), Money(BankManager.GetInterest(Math.Max(0, DepositAmount), rate, term.Length)))];
    }

    private void ShowSecurity()
    {
        if (SelectedSecurity is not { Security: var security })
        {
            (Curve, SecurityHint) = (new Points(), "");
            return;
        }
        SecurityHint = Tr.F($"{security.Name}: selling costs {security.Fee:0.0} %. You can invest {Bank.GetFreeInvestment():N0} € more.");
        var prices = Bank.Data.Prices[security.Id];
        double low = prices.Min(), range = Math.Max(1, prices.Max() - low);
        Curve = new Points(prices.Count < 2 ? [new Point(0, CurveHeight / 2), new Point(CurveWidth, CurveHeight / 2)]
            : prices.Select((p, i) => new Point(CurveWidth * i / (prices.Count - 1), CurveHeight * (0.95 - 0.9 * (p - low) / range))));
    }

    private void Finish((bool Success, string Text) result)
    {
        _asked = null;
        (Message, MessageColor) = (result.Text, result.Success ? Good : Bad);
        if (result.Success) _onChanged();
        Refresh();
    }

    // Loans and deposits cannot be undone without a loss
    private bool Ask(object subject)
    {
        if (_asked == subject) return true;
        _asked = subject;
        Message = string.Empty;
        Refresh();
        return false;
    }

    [RelayCommand]
    private void SelectLoanTerm(TermOption? option)
    {
        foreach (var term in LoanTerms) term.IsSelected = term == option;
        ShowLoanOffer();
    }

    [RelayCommand]
    private void SelectDepositTerm(TermOption? option)
    {
        foreach (var term in DepositTerms) term.IsSelected = term == option;
        ShowDepositOffer();
    }

    [RelayCommand]
    private void TakeLoan()
    {
        if (LoanTerms.FirstOrDefault(t => t.IsSelected) is not { } term) return;
        var result = Bank.TakeLoan(LoanAmount, term.Length, Today);
        if (result.Success) LoanAmount = 0;
        Finish(result);
    }

    [RelayCommand]
    private void Repay(LoanRow? row)
    {
        if (row != null && Ask(row.Loan)) Finish(Bank.Repay(row.Loan));
    }

    [RelayCommand]
    private void OpenDeposit()
    {
        if (DepositTerms.FirstOrDefault(t => t.IsSelected) is not { } term) return;
        var result = Bank.OpenDeposit(DepositAmount, term.Length, Today);
        if (result.Success) DepositAmount = 0;
        Finish(result);
    }

    [RelayCommand]
    private void BreakDeposit(DepositRow? row)
    {
        if (row != null && Ask(row.Deposit)) Finish(Bank.BreakDeposit(row.Deposit));
    }

    [RelayCommand]
    private void BuySecurity()
    {
        if (SelectedSecurity is { } row) Finish(Bank.Buy(row.Security, SecurityAmount));
    }

    [RelayCommand]
    private void SellSecurity()
    {
        if (SelectedSecurity is { } row) Finish(Bank.Sell(row.Security, SecurityAmount));
    }

    [RelayCommand]
    private void SellAll()
    {
        if (SelectedSecurity is { } row) Finish(Bank.Sell(row.Security, long.MaxValue));
    }
}
