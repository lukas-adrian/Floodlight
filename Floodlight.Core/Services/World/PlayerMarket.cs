using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Wages and values. The database has none, so they follow from strength, age and contract.</summary>
public static class PlayerMarket
{
    private const double BaseWage = 10_000;
    private const long MinWage = 12_000;
    // One point of strength more than doubles the wage
    private const double Growth = 0.767;
    private const double YearsOfWage = 4.0;

    /// <summary>Usual wage per season.</summary>
    public static long GetWage(Player player) =>
        Math.Max(MinWage, Round(BaseWage * Math.Exp(Growth * (player.MainSkill - 3))));

    public static long GetValue(Player player, DateTime today) => GetValue(player, today, GetContractYears(player, today));

    /// <summary>Value with a contract of this length.</summary>
    public static long GetValue(Player player, DateTime today, int contractYears)
    {
        double age = player.GetAge(today) switch
        {
            <= 20 => 1.5,
            <= 23 => 1.3,
            <= 26 => 1.1,
            <= 29 => 0.9,
            <= 31 => 0.6,
            <= 34 => 0.3,
            _     => 0.12
        };
        // The club gets nothing any more when the contract is over
        double contract = contractYears switch { <= 1 => 0.65, 2 => 0.9, _ => 1.0 };
        return Round(BaseWage * Math.Exp(Growth * (player.MainSkill - 3)) * YearsOfWage * age * contract);
    }

    /// <summary>Seasons left, 1 = ends in this summer.</summary>
    public static int GetContractYears(Player player, DateTime today) =>
        player.ContractValidUntil - GetSeasonEnd(today) + 1;

    /// <summary>Year in which the running season ends.</summary>
    public static int GetSeasonEnd(DateTime today) => today.Month >= 7 ? today.Year + 1 : today.Year;

    /// <summary>Usual wages of a squad, measure for the size of a club.</summary>
    public static double GetLevel(Team team) => team.Players.Sum(p => (double)GetWage(p));

    // Usual wages of a top club. The amounts in the event files are meant for this size
    private const double TopClubLevel = 45_000_000;

    /// <summary>Size compared to a top club, for costs that are lower for small clubs.</summary>
    public static double GetSize(Team team) => Math.Clamp(GetLevel(team) / TopClubLevel, 0.03, 2.0);

    /// <summary>Strength of the players who usually play.</summary>
    public static double GetStrength(Team team) =>
        team.Players.OrderByDescending(p => p.MainSkill).Take(14).Select(p => p.MainSkill).DefaultIfEmpty(0).Average();

    /// <summary>Level of the regular players, measure for the juniors.</summary>
    public static double GetTopLevel(Team team) =>
        team.Players.OrderByDescending(p => p.MainSkill).Take(16).Select(p => p.MainSkill).DefaultIfEmpty(3).Average();

    /// <summary>Contracts for everybody without one. In a new game also the first balance of the clubs.</summary>
    public static void Initialize(IEnumerable<Team> teams, DateTime today, Random random)
    {
        int seasonEnd = GetSeasonEnd(today);
        foreach (var team in teams)
        {
            bool isNew = team.TransferBudgetEur == 0 && team.Players.All(p => p.WageEur == 0);
            foreach (var player in team.Players.Where(p => p.WageEur == 0))
            {
                player.WageEur = Round(GetWage(player) * (0.85 + random.NextDouble() * 0.25));
                // Imported players can already have one
                if (player.ContractValidUntil >= seasonEnd) continue;
                // Young players come with a longer contract
                player.ContractValidUntil = seasonEnd + (player.GetAge(today) <= 20 ? 2 : random.Next(0, 4));
            }
            if (isNew) team.TransferBudgetEur = Round(GetLevel(team) * 0.4);
        }
    }

    /// <summary>Two leading digits, 1,234,567 becomes 1,200,000.</summary>
    public static long Round(double amount)
    {
        if (Math.Abs(amount) < 10) return 0;
        double digits = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(amount))) - 1);
        return (long)(Math.Round(amount / digits) * digits);
    }
}
