using System.Text.Json;

namespace Floodlight.Core.Models;

/// <summary>Values of partners.json.</summary>
public class PartnerRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public int MaxPartners { get; set; } = 2;
    public int Years { get; set; } = 2;
    public double LoanCosts { get; set; } = 0.4;
    public double PriceCosts { get; set; } = 0.6;
    public double YouthCosts { get; set; } = 0.4;
    public double LoanFee { get; set; } = 50;
    public double LoanStronger { get; set; } = 1;
    public int WageShare { get; set; } = 50;
    public double MatchTime { get; set; } = 80;
    public double Price { get; set; } = 90;
    public int WaitingDays { get; set; } = 120;
    public double Severance { get; set; } = 50;

    /// <summary>A mistake in the file must not stop the game, the usual values count then.</summary>
    public static PartnerRules Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<PartnerRules>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new PartnerRules();
        }
    }
}

[Flags]
public enum PartnerTopics
{
    None = 0,
    Loans = 1,
    Prices = 2,
    Youth = 4
}

public class ClubPartner
{
    public int TeamId { get; set; }
    public PartnerTopics Topics { get; set; }
    // The contract ends on 30 June of this year
    public int Until { get; set; }
    // Per season
    public long Costs { get; set; }
}

/// <summary>Contracts with other clubs, part of ClubStadium.</summary>
public class ClubPartners
{
    public List<ClubPartner> Items { get; set; } = new();
    // Team id: nobody talks about it before this date
    public Dictionary<int, DateTime> Refusals { get; set; } = new();
}
