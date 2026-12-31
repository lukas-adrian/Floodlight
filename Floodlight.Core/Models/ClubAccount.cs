namespace Floodlight.Core.Models;

public enum FinanceCategory
{
    Tickets,
    Television,
    Sponsors,
    Prizes,
    TransferIncome,
    Wages,
    Operation,
    TransferCosts,
    Bonuses,
    // Fan shop, catering, museum and concerts
    Sales,
    Construction,
    // Training camps and other events of the calendar
    Events,
    // Youth academy, and profit or loss of the second team
    Youth,
    // Rents, stands and parking around the stadium
    Grounds,
    Donations,
    // Of the association
    Fines,
    // Paid out and paid back, no income
    BankLoans,
    // Loans, overdraft, deposits and profits or losses with securities
    Interest,
    // Invested and taken back, no costs
    Investments,
    // Costs of the legal form and dividends
    Company,
    // Parts of the club sold or bought back, no income
    Shares,
    // Wages, courses and compensations of the trainers and helpers
    Staff,
    // Campaigns and money for away matches
    Fans,
    // Contracts with other clubs
    Partners
}

/// <summary>Sum of one category in the running season. The balance itself is Team.TransferBudgetEur.</summary>
public class ClubAccount
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public FinanceCategory Category { get; set; }
    public long Amount { get; set; }
    // Last day that is included, the same for all accounts
    public DateTime BookedUntil { get; set; }
}
