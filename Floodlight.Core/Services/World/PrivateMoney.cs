using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>What the manager does with his own money: funds, shares and donations. No shares of clubs.</summary>
public class PrivateMoney(ManagerCareer career, PrivateLifeFile file, Random random)
{
    public const int ShownWeeks = 52;
    private const double Fee = 0.01;
    private const int DaysBetweenDonations = 28;
    // All prices follow the market to some degree
    private const double MarketShare = 0.6;

    public List<InvestmentType> Investments => file.Investments;
    public List<DonationType> Donations => file.Donations;
    public bool IsUsable => Investments.Count > 0 || Donations.Count > 0;

    public Holding Get(InvestmentType type)
    {
        if (career.Holdings.TryGetValue(type.Id, out var holding)) return holding;
        career.Holdings[type.Id] = holding = new Holding { Price = type.Price };
        // The past year, so there is a curve from the beginning
        for (int week = 0; week < ShownWeeks; week++) holding.History.Add(holding.Price = Move(type, holding.Price, NextNormal()));
        return holding;
    }

    private double NextNormal() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

    private double Move(InvestmentType type, double price, double market)
    {
        double own = NextNormal(), dice = market * MarketShare + own * Math.Sqrt(1 - MarketShare * MarketShare);
        return Math.Max(0.5, price * Math.Exp((type.Growth - type.Risk * type.Risk / 2) / 52 + type.Risk * Math.Sqrt(1 / 52.0) * dice));
    }

    public void RunWeek()
    {
        double market = NextNormal();
        foreach (var type in Investments)
        {
            var holding = Get(type);
            holding.Price = Move(type, holding.Price, market);
            holding.History.Add(holding.Price);
            if (holding.History.Count > ShownWeeks + 1) holding.History.RemoveAt(0);
        }
    }

    public string Buy(InvestmentType type, long amount)
    {
        if (amount <= 0) return "";
        if (amount > career.Money) return Tr.T("Not enough money.");
        var holding = Get(type);
        career.Money -= amount;
        holding.Units += amount * (1 - Fee) / holding.Price;
        holding.Paid += amount;
        return Tr.F($"Bought: {type.Get()} for {amount:N0} euros, 1 % of it is the fee.");
    }

    /// <summary>Sells for this amount, or everything if there is less.</summary>
    public string Sell(InvestmentType type, long amount)
    {
        var holding = Get(type);
        if (amount <= 0 || holding.Units <= 0) return "";
        double share = Math.Min(1, amount / holding.Value);
        // Nobody needs a rest of a few cents
        if (share > 0.999) share = 1;
        long money = (long)(holding.Value * share);
        double gain = money - holding.Paid * share;
        career.Money += money;
        (holding.Units, holding.Paid) = share == 1 ? (0, 0) : (holding.Units * (1 - share), holding.Paid * (1 - share));
        return gain >= 0 ? Tr.F($"Sold for {money:N0} euros, a profit of {gain:N0} euros.") : Tr.F($"Sold for {money:N0} euros, a loss of {-gain:N0} euros.");
    }

    public string GetDonationObstacle(DonationType donation, DateTime today) =>
        career.LastDonation is { } last && (today - last).TotalDays < DaysBetweenDonations ? Tr.F($"Possible after {last.AddDays(DaysBetweenDonations):dd.MM.yyyy}.")
        : donation.Price > career.Money ? Tr.T("Not enough money.") : "";

    public string Donate(DonationType donation, DateTime today)
    {
        if (GetDonationObstacle(donation, today) is { Length: > 0 } obstacle) return obstacle;
        career.Money -= donation.Price;
        career.Donated += donation.Price;
        career.LastDonation = today;
        career.Image.Change(donation.Joy, donation.Joy * 0.6, donation.Joy * 0.3, 0);
        return Tr.F($"Thank you! {donation.Price:N0} euros: {donation.Get()}");
    }
}
