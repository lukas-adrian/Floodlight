using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

public enum LegalForm
{
    Members,
    Limited,
    Stock
}

/// <summary>What a new legal form needs and costs, amounts in percent of the usual wages.</summary>
public class LegalFormRules
{
    public double Trust { get; set; } = 60;
    public double Costs { get; set; } = 2;
    public double Yearly { get; set; } = 1;
    public double Fans { get; set; } = 3;
}

/// <summary>Kind of investor.</summary>
public class InvestorType
{
    public string Id { get; set; } = "";
    public double Price { get; set; } = 1;
    public double Dividend { get; set; }
    public int Ambition { get; set; }
    public double Patience { get; set; } = 1;
    public double Fans { get; set; }
    public Dictionary<string, string> Names { get; set; } = new();
    public Dictionary<string, string> About { get; set; } = new();

    public string Name => Get(Names, Id);
    public string Description => Get(About, "");

    private static string Get(Dictionary<string, string> texts, string missing) =>
        texts.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text) ? text : texts.GetValueOrDefault("en", missing);
}

/// <summary>Read from company.json. Made to be changed by hand.</summary>
public class CompanyRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public double ValueFactor { get; set; } = 2;
    public int MaxShare { get; set; } = 49;
    public List<int> Shares { get; set; } = new();
    public int MaxInvestors { get; set; } = 3;
    public int OfferDays { get; set; } = 28;
    public int SearchDays { get; set; } = 60;
    public double BuyBackFee { get; set; } = 15;
    public int WaitDays { get; set; } = 180;
    public int WeeksToVote { get; set; } = 4;
    public LegalFormRules Limited { get; set; } = new();
    public LegalFormRules Stock { get; set; } = new();
    public int StockTradeDays { get; set; } = 90;
    public double StockFee { get; set; } = 5;
    public List<int> Payouts { get; set; } = new();
    public List<InvestorType> Investors { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, there are no investors then.</summary>
    public static CompanyRules Load(string path)
    {
        try
        {
            var rules = JsonSerializer.Deserialize<CompanyRules>(File.ReadAllText(path), Options) ?? new();
            rules.MaxShare = Math.Clamp(rules.MaxShare, 0, 100);
            rules.Shares.RemoveAll(s => s < 1);
            rules.Investors.RemoveAll(i => i.Id == "");
            return rules;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new CompanyRules { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }
}

/// <summary>Owner of a part of the club, or somebody who wants to be one.</summary>
public class Investor
{
    public string TypeId { get; set; } = "";
    // Percent of the club
    public int Share { get; set; }
    public long Amount { get; set; }
    // Percent of the amount per year
    public double Dividend { get; set; }
    // Places better than the board wants
    public int Ambition { get; set; }
    // Since then an owner. For an offer the last day
    public DateTime Date { get; set; }
    // 0 to 100
    public double Mood { get; set; } = 60;
    public bool IsFinal { get; set; }
}

/// <summary>Legal form and owners of the club, part of ClubStadium.</summary>
public class ClubCompany
{
    public LegalForm Form { get; set; }
    // Day of the vote about the next form
    public DateTime? VoteDate { get; set; }
    // No new vote before this day
    public DateTime? BlockedUntil { get; set; }

    public List<Investor> Investors { get; set; } = new();
    public List<Investor> Offers { get; set; } = new();
    public DateTime? NextSearch { get; set; }

    // Stock exchange: percent of the club in other hands, number of all shares, mood of the market (1 = normal)
    public int FreeFloat { get; set; }
    public long ShareCount { get; set; }
    public double MarketMood { get; set; } = 1;
    public DateTime? NextTrade { get; set; }
    // Percent of the profit for the shareholders
    public int Payout { get; set; }
    // One entry per week, at most a year
    public List<double> Prices { get; set; } = new();
}
