using System.Text.Json.Serialization;

namespace Floodlight.Core.Models;

/// <summary>What a club offers to a player, or what the player wants. All amounts in euros.</summary>
public record ContractOffer
{
    public long Wage { get; init; }
    public int Years { get; init; } = 2;
    public long AppearanceBonus { get; init; }
    public long GoalBonus { get; init; }
    // Only for goalkeepers
    public long CleanSheetBonus { get; init; }
    // Championship or promotion
    public long SuccessBonus { get; init; }
    // Any club that pays this gets the player. 0 = none
    public long ReleaseClause { get; init; }
}

/// <summary>Everything of a contract besides wage and end. Stored as JSON in an own table.</summary>
public class PlayerTerms
{
    public long AppearanceBonus { get; set; }
    public long GoalBonus { get; set; }
    public long CleanSheetBonus { get; set; }
    public long SuccessBonus { get; set; }
    public long ReleaseClause { get; set; }

    // Bonuses that are already paid in this season
    public int PaidMatches { get; set; }
    public int PaidGoals { get; set; }
    public int PaidCleanSheets { get; set; }

    // Loan until the end of the season: owner, share of the wage in percent that the club of the loan pays, and
    // the fee for which it may keep the player
    public int? LoanOwnerId { get; set; }
    public int LoanWageShare { get; set; } = 100;
    public long? BuyOption { get; set; }

    // Signed with this club for the time after the running contract
    public int? NextTeamId { get; set; }
    public ContractOffer? NextContract { get; set; }

    // Own players who are offered to other clubs
    public bool IsForSale { get; set; }
    public bool IsForLoan { get; set; }

    [JsonIgnore] public bool IsOnLoan => LoanOwnerId.HasValue;
    [JsonIgnore] public bool HasBonuses => AppearanceBonus > 0 || GoalBonus > 0 || CleanSheetBonus > 0 || SuccessBonus > 0;
    [JsonIgnore] public bool IsEmpty => !HasBonuses && ReleaseClause == 0 && !IsOnLoan && NextTeamId == null && !IsForSale && !IsForLoan;
}

public class PlayerTermsRecord
{
    public int Id { get; set; }
    public int PlayerId { get; set; }
    public string Json { get; set; } = "";
}
