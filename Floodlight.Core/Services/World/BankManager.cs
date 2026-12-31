using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Loans, deposits and securities of the managed club. Computer clubs have none.</summary>
public class BankManager
{
    private const double MinBaseRate = 1.5;
    private const double MaxBaseRate = 6;
    private const double RateStep = 0.3;
    private const double MinDepositRate = 0.25;
    private const double StartPrice = 100;
    private const double MinPrice = 1;
    private const int PriceHistory = 53;

    private readonly StadiumManager _stadium;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public BankRules Rules { get; } = BankRules.Load(PathService.BankPath);
    public ClubBank Data { get; }

    public BankManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _stadium = stadium;
        _team = team;
        _season = season;
        // Also for saves from before the bank
        Data = stadium.Stadium.Bank ??= new ClubBank();
        foreach (var security in Rules.Securities.Where(s => !Data.Prices.TryGetValue(s.Id, out var prices) || prices.Count == 0))
            Data.Prices[security.Id] = [StartPrice];
    }

    private void Book(FinanceCategory category, double amount) => _season.Finances.Book(_team, category, amount);

    // --- Loans ---

    public long GetDebt() => Data.Loans.Sum(l => l.Remaining);

    /// <summary>What the bank would still lend. Debts on the account count too.</summary>
    public long GetFreeCredit() => Data.Loans.Count >= Rules.MaxLoans ? 0
        : (long)Math.Max(0, PlayerMarket.GetLevel(_team) * Rules.LoanLimit - GetDebt() - Math.Max(0, -_team.TransferBudgetEur));

    /// <summary>More debts and a longer term make it more expensive.</summary>
    public double GetLoanRate(long amount, int years)
    {
        double used = (GetDebt() + amount) / Math.Max(1, PlayerMarket.GetLevel(_team) * Rules.LoanLimit);
        return Math.Round(Data.BaseRate + Rules.LoanSurcharge + Rules.RiskSurcharge * Math.Clamp(used, 0, 1) + (years - 1) * 0.2, 2);
    }

    public static long GetPayment(long amount, double rate, int years)
    {
        double month = rate / 1200;
        return (long)Math.Ceiling(month <= 0 ? amount / (years * 12.0) : amount * month / (1 - Math.Pow(1 + month, -years * 12)));
    }

    public (bool Success, string Text) TakeLoan(long amount, int years, DateTime today)
    {
        if (amount <= 0) return (false, Tr.T("Enter an amount first."));
        if (Data.Loans.Count >= Rules.MaxLoans) return (false, Tr.F($"Not more than {Rules.MaxLoans} loans at the same time."));
        if (!Rules.LoanYears.Contains(years) || amount > GetFreeCredit()) return (false, Tr.F($"The bank lends you {GetFreeCredit():N0} € at most."));
        double rate = GetLoanRate(amount, years);
        var first = new DateTime(today.Year, today.Month, 1).AddMonths(1);
        // The first month should be nearly complete
        if ((first - today.Date).TotalDays < 20) first = first.AddMonths(1);
        Data.Loans.Add(new BankLoan
        {
            Amount = amount, Remaining = amount, Rate = rate, Payment = GetPayment(amount, rate, years), Start = today.Date, NextPayment = first,
            End = first.AddMonths(years * 12 - 1)
        });
        Book(FinanceCategory.BankLoans, amount);
        return (true, Tr.F($"The bank has paid out {amount:N0} €."));
    }

    public long GetRepaymentFee(BankLoan loan) => (long)Math.Round(loan.Remaining * Rules.RepaymentFee / 100);

    public (bool Success, string Text) Repay(BankLoan loan)
    {
        if (!Data.Loans.Contains(loan)) return (false, "");
        if (loan.Remaining + GetRepaymentFee(loan) > _team.TransferBudgetEur) return (false, Tr.T("You do not have that much money."));
        Book(FinanceCategory.Interest, -GetRepaymentFee(loan));
        Book(FinanceCategory.BankLoans, -loan.Remaining);
        Data.Loans.Remove(loan);
        return (true, Tr.T("The loan is paid back."));
    }

    /// <summary>Interest and repayment of the next month.</summary>
    private static (long Interest, long Principal) GetNextPayment(BankLoan loan)
    {
        long interest = (long)Math.Round(loan.Remaining * loan.Rate / 1200);
        // The last payment takes the rest
        long principal = loan.NextPayment >= loan.End ? loan.Remaining : Math.Clamp(loan.Payment - interest, 0, loan.Remaining);
        return (interest, principal);
    }

    private static BankLoan Copy(BankLoan loan) => new()
        { Amount = loan.Amount, Remaining = loan.Remaining, Rate = loan.Rate, Payment = loan.Payment, Start = loan.Start, NextPayment = loan.NextPayment, End = loan.End };

    /// <summary>Pays until this day. Returns the sums.</summary>
    private static (long Interest, long Principal) Pay(BankLoan loan, DateTime until)
    {
        long interest = 0, principal = 0;
        while (loan.Remaining > 0 && loan.NextPayment.Date <= until.Date)
        {
            var (i, p) = GetNextPayment(loan);
            loan.Remaining -= p;
            loan.NextPayment = loan.NextPayment.AddMonths(1);
            (interest, principal) = (interest + i, principal + p);
        }
        return (interest, principal);
    }

    // --- Deposits and securities ---

    public double GetPrice(string id) => Data.Prices.TryGetValue(id, out var prices) && prices.Count > 0 ? prices[^1] : 0;

    public long GetValue(SecurityHolding holding) => (long)(holding.Units * GetPrice(holding.Id));

    /// <summary>Deposits without interest and the present value of the securities.</summary>
    public long GetInvested() => Data.Deposits.Sum(d => d.Amount) + Data.Holdings.Sum(GetValue);

    /// <summary>What the board still allows, and what is on the account.</summary>
    public long GetFreeInvestment() => (long)Math.Max(0, Math.Min(_team.TransferBudgetEur,
        PlayerMarket.GetLevel(_team) * Rules.InvestLimit - Data.Deposits.Sum(d => d.Amount) - Data.Holdings.Sum(h => h.Cost)));

    private string GetInvestmentObstacle(long amount) => amount <= 0 ? Tr.T("Enter an amount first.")
        : amount > _team.TransferBudgetEur ? Tr.T("You do not have that much money.")
        : amount > GetFreeInvestment() ? Tr.F($"The board allows {GetFreeInvestment():N0} € more at most. This is a football club!") : "";

    public double GetDepositRate(int months)
    {
        int index = Rules.DepositMonths.IndexOf(months);
        return Math.Round(Math.Max(MinDepositRate, Data.BaseRate - 1 + Rules.DepositBonus.ElementAtOrDefault(index)), 2);
    }

    public static long GetInterest(long amount, double rate, int months) => (long)(amount * (Math.Pow(1 + rate / 100, months / 12.0) - 1));

    public (bool Success, string Text) OpenDeposit(long amount, int months, DateTime today)
    {
        if (GetInvestmentObstacle(amount) is { Length: > 0 } obstacle) return (false, obstacle);
        if (!Rules.DepositMonths.Contains(months) || Data.Deposits.Count >= Rules.MaxDeposits)
            return (false, Tr.F($"Not more than {Rules.MaxDeposits} deposits at the same time."));
        double rate = GetDepositRate(months);
        Data.Deposits.Add(new BankDeposit { Amount = amount, Rate = rate, Interest = GetInterest(amount, rate, months), Start = today.Date, Until = today.Date.AddMonths(months) });
        Book(FinanceCategory.Investments, -amount);
        return (true, Tr.F($"The money is back on {today.AddMonths(months):dd.MM.yyyy}, with interest."));
    }

    /// <summary>The money comes back at once, but without interest.</summary>
    public (bool Success, string Text) BreakDeposit(BankDeposit deposit)
    {
        if (!Data.Deposits.Remove(deposit)) return (false, "");
        Book(FinanceCategory.Investments, deposit.Amount);
        return (true, Tr.T("The money is back. The bank keeps the interest."));
    }

    public (bool Success, string Text) Buy(Security security, long amount)
    {
        if (GetInvestmentObstacle(amount) is { Length: > 0 } obstacle) return (false, obstacle);
        if (GetPrice(security.Id) <= 0) return (false, "");
        var holding = Data.Holdings.FirstOrDefault(h => h.Id == security.Id);
        if (holding == null) Data.Holdings.Add(holding = new SecurityHolding { Id = security.Id });
        holding.Units += amount / GetPrice(security.Id);
        holding.Cost += amount;
        Book(FinanceCategory.Investments, -amount);
        return (true, Tr.F($"{security.Name}: bought for {amount:N0} €."));
    }

    /// <summary>amount = present value of the part that is sold. More than there is sells everything.</summary>
    public (bool Success, string Text) Sell(Security security, long amount)
    {
        if (amount <= 0) return (false, Tr.T("Enter an amount first."));
        if (Data.Holdings.FirstOrDefault(h => h.Id == security.Id) is not { } holding) return (false, Tr.T("You do not own any of them."));
        long value = GetValue(holding);
        double part = value <= amount ? 1 : amount / (double)value;
        long cost = part >= 1 ? holding.Cost : (long)(holding.Cost * part), money = (long)(value * part * (1 - security.Fee / 100));
        holding.Units *= 1 - part;
        holding.Cost -= cost;
        if (part >= 1) Data.Holdings.Remove(holding);
        // Only the difference is a profit or a loss
        Book(FinanceCategory.Investments, cost);
        Book(FinanceCategory.Interest, money - cost);
        return (true, money >= cost ? Tr.F($"{security.Name}: sold for {money:N0} €, a profit of {money - cost:N0} €.")
            : Tr.F($"{security.Name}: sold for {money:N0} €, a loss of {cost - money:N0} €."));
    }

    // --- Booking ---

    /// <summary>One day: payments, deposits, overdraft and the prices of the week.</summary>
    public void RunDay(DateTime day, Random random)
    {
        if (_team.TransferBudgetEur < 0) Book(FinanceCategory.Interest, _team.TransferBudgetEur * Rules.Overdraft / 100 / 365);
        foreach (var loan in Data.Loans.ToList())
        {
            var (interest, principal) = Pay(loan, day);
            if (interest != 0) Book(FinanceCategory.Interest, -interest);
            if (principal != 0) Book(FinanceCategory.BankLoans, -principal);
            if (loan.Remaining > 0) continue;
            Data.Loans.Remove(loan);
            _stadium.Stadium.AddNews(day, Tr.F($"The loan of {loan.Amount:N0} € is paid back."));
        }
        foreach (var deposit in Data.Deposits.Where(d => d.Until.Date <= day.Date).ToList())
        {
            Data.Deposits.Remove(deposit);
            Book(FinanceCategory.Investments, deposit.Amount);
            Book(FinanceCategory.Interest, deposit.Interest);
            _stadium.Stadium.AddNews(day, Tr.F($"Deposit of {deposit.Amount:N0} € is back, interest {deposit.Interest:N0} €."));
        }
        if (day.Day == 1 && day.Month % 3 == 1) Data.BaseRate = Math.Round(Math.Clamp(Data.BaseRate + GetNormal(random) * RateStep, MinBaseRate, MaxBaseRate), 2);
        if (day.DayOfWeek != DayOfWeek.Friday) return;
        foreach (var security in Rules.Securities)
        {
            var prices = Data.Prices[security.Id];
            double swing = security.Swing / 100;
            // The usual gain is what comes out on average, not in the middle
            double week = (Math.Log(1 + security.Yearly / 100) - swing * swing / 2) / 52 + swing / Math.Sqrt(52) * GetNormal(random);
            prices.Add(Math.Round(Math.Max(MinPrice, prices[^1] * Math.Exp(week)), 2));
            if (prices.Count > PriceHistory) prices.RemoveAt(0);
        }
    }

    private static double GetNormal(Random random) =>
        Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

    /// <summary>Payments and deposits that end in these days. Nobody knows the prices of the securities.</summary>
    public List<(FinanceCategory Category, double Amount)> Forecast(DateTime until)
    {
        var payments = Data.Loans.Select(l => Pay(Copy(l), until)).ToList();
        var deposits = Data.Deposits.Where(d => d.Until.Date <= until.Date).ToList();
        return
        [
            (FinanceCategory.BankLoans, -payments.Sum(p => p.Principal)),
            (FinanceCategory.Interest, deposits.Sum(d => d.Interest) - payments.Sum(p => p.Interest)),
            (FinanceCategory.Investments, deposits.Sum(d => d.Amount))
        ];
    }

    /// <summary>
    /// What the association adds to the balance on this day: investments belong to the club,
    /// but money borrowed since January is not its own. Otherwise everybody would take a loan in June.
    /// </summary>
    public long GetAssociationValue(DateTime end)
    {
        var january = new DateTime(end.Year, 1, 1);
        long borrowed = Data.Loans.Where(l => l.Start >= january && l.Start <= end).Sum(l =>
        {
            var copy = Copy(l);
            Pay(copy, end);
            return copy.Remaining;
        });
        return Data.Deposits.Where(d => d.Until.Date > end.Date).Sum(d => d.Amount) + Data.Holdings.Sum(GetValue) - borrowed;
    }

    /// <summary>The manager leaves. The club sells everything and pays its debts, the next one starts without the bank.</summary>
    public static void Close(Team team, ClubStadium stadium)
    {
        if (stadium.Bank is not { } bank) return;
        double value = bank.Holdings.Sum(h => h.Units * (bank.Prices.GetValueOrDefault(h.Id)?.LastOrDefault() ?? 0));
        team.TransferBudgetEur += bank.Deposits.Sum(d => d.Amount) + (long)value - bank.Loans.Sum(l => l.Remaining);
        bank.Loans.Clear();
        bank.Deposits.Clear();
        bank.Holdings.Clear();
    }
}
