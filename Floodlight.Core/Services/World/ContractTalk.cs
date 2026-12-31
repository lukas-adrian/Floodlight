using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

public enum ContractTalkKind { Start, Extension, NewClub }

/// <summary>
/// The manager talks with a president about the own contract. The club has a limit it does not tell. With every
/// demand above it the patience gets smaller, and the club comes a little closer.
/// </summary>
public class ContractTalk
{
    public const int MaxPatience = 4;
    public const int MaxYears = 5;
    // Demands above this share of the limit are not taken seriously
    private const double GreedyShare = 1.5;
    private const double Concession = 0.35;
    private const double PointsPerSeason = 48;
    private const double GoalChance = 0.5;
    // What the club wants to be paid for the clause, as share of the salary
    private const double ClauseShare = 0.1;
    private const int UsualYears = 3;
    // Every year more or less than usual
    private const double YearShare = 0.04;

    private readonly ClubBoard _board;
    private readonly DateTime _today;
    private readonly double _titleChance;
    private readonly double _limit;

    public ContractTalkKind Kind { get; }
    public Team Team { get; }
    public string President => _board.President;
    public int Patience { get; private set; } = MaxPatience;
    public bool IsOver => IsAgreed || Patience <= 0;
    public bool IsAgreed { get; private set; }
    /// <summary>What the club would sign at once.</summary>
    public ManagerContract Offer { get; private set; }

    public ContractTalk(ContractTalkKind kind, Team team, ClubBoard board, ManagerContract offer, DateTime today, Random random, double talent = 0)
    {
        (Kind, Team, _board, Offer, _today) = (kind, team, board, offer, today);
        _titleChance = board.GoalPlace switch { 1 => 0.6, <= 3 and > 0 => 0.3, _ => 0.1 };
        // A board that trusts the manager gives more
        double trust = kind == ContractTalkKind.Extension ? (board.Trust - 75) * 0.006 : 0;
        _limit = GetValue(offer) * (1.06 + random.NextDouble() * 0.16 + Math.Max(0, trust) + Math.Max(-0.04, talent * 0.06));
    }

    private int GetYears(ManagerContract contract) => contract.Until.Year - PlayerMarket.GetSeasonEnd(_today) + 1;

    /// <summary>What a contract costs the club per season, on average.</summary>
    public double GetValue(ManagerContract contract) =>
        (contract.Salary * (1 + (contract.HasReleaseClause ? ClauseShare : 0)) + contract.PointBonus * PointsPerSeason
            + contract.TitleBonus * _titleChance + contract.GoalBonus * GoalChance) * (1 + Math.Abs(GetYears(contract) - UsualYears) * YearShare);

    /// <summary>Returns the answer of the president.</summary>
    public string Demand(ManagerContract demand)
    {
        if (IsOver) return "";
        double share = GetValue(demand) / _limit;
        if (share <= 1)
        {
            (Offer, IsAgreed) = (demand, true);
            return Tr.F($"{President}: Agreed. Your contract runs until {demand.Until:dd.MM.yyyy}.");
        }

        Patience = Math.Max(0, Patience - (share > GreedyShare ? 2 : 1));
        if (Patience == 0)
            return Kind == ContractTalkKind.Start ? Tr.F($"{President}: Enough of that. You get our first offer, and now to work!")
                : Tr.F($"{President}: Then we have nothing more to talk about.");
        double raise = 1 + (_limit / GetValue(Offer) - 1) * Concession;
        Offer = new ManagerContract
        {
            Salary = Raise(Offer.Salary, raise), PointBonus = Raise(Offer.PointBonus, raise), TitleBonus = Raise(Offer.TitleBonus, raise),
            GoalBonus = Raise(Offer.GoalBonus, raise), Until = Offer.Until, HasReleaseClause = Offer.HasReleaseClause
        };
        return share > GreedyShare ? Tr.F($"{President}: Are you joking? We are not made of money.")
            : share < 1.07 ? Tr.F($"{President}: We are close. A little less and I will sign.")
            : Tr.F($"{President}: That is too much. I can go up a little.");
    }

    public string Accept()
    {
        if (IsOver) return "";
        IsAgreed = true;
        return Tr.F($"{President}: Agreed. Your contract runs until {Offer.Until:dd.MM.yyyy}.");
    }

    // Rounding must not lift it above the limit
    private static long Raise(long value, double factor) => Math.Max(value, (long)Math.Floor(value * factor / 100) * 100);
}
