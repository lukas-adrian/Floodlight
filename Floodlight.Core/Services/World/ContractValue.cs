using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>What a contract is worth for the player per season. Wage and bonuses can replace each other.</summary>
public static class ContractValue
{
    // Bonuses are not certain
    private const double BonusShare = 0.85;
    private const double SuccessChance = 0.2;
    private const double CleanSheetShare = 0.3;
    // A way out is worth something, a wrong length costs something
    private const double ReleaseClauseBonus = 1.05;
    private const double YearPenalty = 0.04;

    /// <summary>Matches in a season, depends on the strength compared to the team.</summary>
    public static int GetExpectedMatches(Player player, Team team)
    {
        double difference = player.MainSkill - PlayerMarket.GetStrength(team);
        return difference >= 0 ? 32 : difference >= -1 ? 22 : 10;
    }

    public static double GetExpectedGoals(Player player, Team team) => GetExpectedMatches(player, team) * player.Position switch
    {
        Position.ST => 0.45,
        Position.RW or Position.LW => 0.25,
        Position.AM => 0.2,
        Position.RM or Position.LM or Position.CM => 0.12,
        Position.GK => 0,
        _ => 0.05
    };

    public static double GetExpectedCleanSheets(Player player, Team team) =>
        player.Position == Position.GK ? GetExpectedMatches(player, team) * CleanSheetShare : 0;

    /// <summary>Young players want to stay free, older ones want safety.</summary>
    public static int GetPreferredYears(Player player, DateTime today) => player.GetAge(today) switch
    {
        <= 21 => 3,
        <= 30 => 4,
        <= 33 => 3,
        _     => 2
    };

    public static double Get(ContractOffer offer, Player player, Team team, DateTime today)
    {
        double value = offer.Wage + BonusShare * (offer.AppearanceBonus * GetExpectedMatches(player, team)
            + offer.GoalBonus * GetExpectedGoals(player, team) + offer.CleanSheetBonus * GetExpectedCleanSheets(player, team)
            + offer.SuccessBonus * SuccessChance);
        if (offer.ReleaseClause > 0 && offer.ReleaseClause <= PlayerMarket.GetValue(player, today, offer.Years) * 2.5) value *= ReleaseClauseBonus;
        return value * (1 - YearPenalty * Math.Abs(offer.Years - GetPreferredYears(player, today)));
    }

    /// <summary>A usual contract with this value: a part of the money comes as bonus.</summary>
    public static ContractOffer Create(double value, Player player, Team team, DateTime today)
    {
        double goals = GetExpectedGoals(player, team), cleanSheets = GetExpectedCleanSheets(player, team);
        var offer = new ContractOffer
        {
            Years = GetPreferredYears(player, today),
            AppearanceBonus = PlayerMarket.Round(value * 0.05 / GetExpectedMatches(player, team)),
            GoalBonus = goals >= 3 ? PlayerMarket.Round(value * 0.08 / goals) : 0,
            CleanSheetBonus = cleanSheets > 0 ? PlayerMarket.Round(value * 0.06 / cleanSheets) : 0
        };
        // The rest is wage, rounded up so the contract reaches the value
        long wage = (long)Math.Ceiling(value - Get(offer, player, team, today));
        return offer with { Wage = (long)Math.Ceiling(wage / 1000.0) * 1000 };
    }
}
