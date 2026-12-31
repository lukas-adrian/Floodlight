using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

/// <summary>Fund or share that the club can buy.</summary>
public class Security
{
    public string Id { get; set; } = "";
    // Percent per year
    public double Yearly { get; set; }
    public double Swing { get; set; }
    public double Fee { get; set; }
    public Dictionary<string, string> Names { get; set; } = new();
    public Dictionary<string, string> About { get; set; } = new();

    public string Name => Get(Names, Id);
    public string Description => Get(About, "");

    private static string Get(Dictionary<string, string> texts, string missing) =>
        texts.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text) ? text : texts.GetValueOrDefault("en", missing);
}

/// <summary>Rules of the bank, read from bank.json. Made to be changed by hand.</summary>
public class BankRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public double LoanLimit { get; set; } = 0.75;
    public int MaxLoans { get; set; } = 3;
    public List<int> LoanYears { get; set; } = new();
    public double LoanSurcharge { get; set; } = 2;
    public double RiskSurcharge { get; set; } = 3;
    public double RepaymentFee { get; set; } = 1;
    public int MaxDeposits { get; set; } = 4;
    public List<int> DepositMonths { get; set; } = new();
    public List<double> DepositBonus { get; set; } = new();
    public double InvestLimit { get; set; } = 1;
    public double Overdraft { get; set; } = 10;
    public List<Security> Securities { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, the bank is closed then.</summary>
    public static BankRules Load(string path)
    {
        try
        {
            var rules = JsonSerializer.Deserialize<BankRules>(File.ReadAllText(path), Options) ?? new();
            rules.LoanYears.RemoveAll(y => y < 1);
            rules.DepositMonths.RemoveAll(m => m < 1);
            rules.Securities.RemoveAll(s => s.Id == "");
            return rules;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new BankRules { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }
}

/// <summary>Paid back in equal monthly amounts, on the first of the month.</summary>
public class BankLoan
{
    public long Amount { get; set; }
    public long Remaining { get; set; }
    // Percent per year, fixed for the whole term
    public double Rate { get; set; }
    public long Payment { get; set; }
    public DateTime Start { get; set; }
    public DateTime NextPayment { get; set; }
    public DateTime End { get; set; }
}

public class BankDeposit
{
    public long Amount { get; set; }
    public double Rate { get; set; }
    public long Interest { get; set; }
    public DateTime Start { get; set; }
    public DateTime Until { get; set; }
}

public class SecurityHolding
{
    public string Id { get; set; } = "";
    public double Units { get; set; }
    // What the club has paid for them
    public long Cost { get; set; }
}

/// <summary>Everything the club has at the bank, part of ClubStadium.</summary>
public class ClubBank
{
    // Percent per year, changes a little every quarter
    public double BaseRate { get; set; } = 3.5;
    public List<BankLoan> Loans { get; set; } = new();
    public List<BankDeposit> Deposits { get; set; } = new();
    public List<SecurityHolding> Holdings { get; set; } = new();
    // Price of every security, the last one is the present one. One entry per week, at most a year
    public Dictionary<string, List<double>> Prices { get; set; } = new();
}
