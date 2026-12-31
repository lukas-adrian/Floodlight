using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>
/// The association checks the managed club: debts at the end of the season lead to a condition for the next one,
/// a broken condition costs money and points. Also the donations. Computer clubs sell players instead.
/// </summary>
public class LicenceService
{
    // Limits and fines as parts of the wages of a usual squad of this strength, so they fit every league
    private const double SmallDebt = 0.1;
    private const double Tolerance = 0.002;
    private const double LightBreach = 0.02;
    private const double MediumBreach = 0.08;
    private const int YearsOnRecord = 5;
    private const int MaxChecks = 6;
    private const int PointsPerStep = 3;

    private static readonly double[] Fines = [0.01, 0.02, 0.04];

    // Donations: most of the effect comes from the first percent of the wages
    private const double MaxDonationMood = 8;
    private const double DonationScale = 0.01;
    private const double MaxDonationFame = 0.1;

    private readonly GameWorld _gameWorld;

    public Licence Licence => _gameWorld.TransferState.Licence;

    public LicenceService(GameWorld gameWorld) => _gameWorld = gameWorld;

    /// <summary>Balance the club needs at the end of this season. Without a condition there is none.</summary>
    public long? GetRequired(int year) => Licence.Year == year ? Licence.RequiredBalance : null;

    // --- Winter ---

    /// <summary>After the transfer window in winter somebody of the association visits the club. expected = balance at the end of the season.</summary>
    public string RunWeek(Team team, int year, DateTime today, long expected)
    {
        if (today < new DateTime(year + 1, 2, 1) || Licence.WarnedYear == year) return "";
        Licence.WarnedYear = year;
        long required = GetRequired(year) ?? 0;
        if (expected >= required) return "";
        return GetRequired(year) != null
            ? Tr.F($"Visit of the association: You need a balance of {required:N0} € on 30 June, {expected:N0} € are expected. A fine and a deduction of points are possible.")
            : Tr.F($"Visit of the association: Your club will probably be in debt at the end of the season ({expected:N0} €). There may be conditions for the next season.");
    }

    // --- End of the season ---

    /// <summary>Call this after the end of the season, with the tables of the new one. Returns news.</summary>
    public List<string> EndSeason(Team team, WorldSeason season)
    {
        var news = new List<string>();
        double level = PlayerMarket.GetLevel(team);
        // Investments count, a loan of the last months does not
        long bank = season.Finances.Stadium?.Bank.GetAssociationValue(new DateTime(season.Year + 1, 6, 30)) ?? 0;
        long balance = team.TransferBudgetEur + bank;
        if (GetRequired(season.Year) is { } required)
        {
            long missing = required - balance;
            int step = missing <= level * Tolerance ? 0 : missing <= level * LightBreach ? 1 : missing <= level * MediumBreach ? 2 : 3;
            // Who has been fined before is treated harder
            if (step is 1 or 2 && Licence.Checks.Any(c => c.Points > 0 && season.Year - c.Year <= YearsOnRecord)) step++;
            long fine = step == 0 ? 0 : PlayerMarket.Round(level * Fines[step - 1]);
            int points = step * PointsPerStep;
            Licence.Checks.Insert(0, new LicenceCheck(season.Year, required, balance, fine, points));
            if (Licence.Checks.Count > MaxChecks) Licence.Checks.RemoveAt(MaxChecks);
            if (step == 0) news.Add(Tr.T("Association: You have met the condition of the last season."));
            else
            {
                // The new account is not open yet, so the fine still belongs to the old season
                season.Finances.Book(team, FinanceCategory.Fines, -fine);
                balance = team.TransferBudgetEur + bank;
                Deduct(team, points);
                news.Add(Tr.F($"Association: You have not met the condition. Fine {fine:N0} €, and the new season starts with {points} points less."));
            }
        }

        Licence.Year = season.Year + 1;
        // Small debts have to be gone, big ones have to be halved
        Licence.RequiredBalance = balance >= 0 ? null : -balance <= level * SmallDebt ? 0 : -PlayerMarket.Round(-balance / 2.0);
        if (Licence.RequiredBalance is { } next)
            news.Add(Tr.F($"Association: Your club is in debt. On 30 June {season.Year + 2} the balance has to be at least {next:N0} €."));
        return news;
    }

    private void Deduct(Team team, int points)
    {
        _gameWorld.TransferState.PointsDeductions[team.Id] = points;
        ApplyDeductions(_gameWorld);
    }

    /// <summary>Puts the deductions into the tables, also after loading.</summary>
    public static void ApplyDeductions(GameWorld gameWorld)
    {
        foreach (var team in gameWorld.Teams.Values)
        {
            team.PointsDeduction = gameWorld.TransferState.PointsDeductions.GetValueOrDefault(team.Id);
            if (team.PointsDeduction != 0 && team.League?.Table?.Entries.FirstOrDefault(e => e.Team.Id == team.Id) is { } entry)
                entry.Deduction = team.PointsDeduction;
        }
    }

    // --- Donations ---

    private static double GetDonationEffect(Team team, long amount) => 1 - Math.Exp(-amount / (PlayerMarket.GetLevel(team) * DonationScale));

    public long GetDonated(int year) => Licence.DonationYear == year ? Licence.Donated : 0;

    /// <summary>Part of the possible effect that this amount would add, 0 to 1. The same money helps less the second time.</summary>
    public double GetEffect(Team team, int year, long amount) =>
        GetDonationEffect(team, GetDonated(year) + amount) - GetDonationEffect(team, GetDonated(year));

    public (bool Success, string Text) Donate(Team team, WorldSeason season, long amount)
    {
        if (amount <= 0) return (false, Tr.T("Enter an amount first."));
        if (amount > team.TransferBudgetEur) return (false, Tr.T("You do not have that much money."));
        double effect = GetEffect(team, season.Year, amount);
        Licence.Donated = GetDonated(season.Year) + amount;
        Licence.DonationYear = season.Year;
        season.Finances.Book(team, FinanceCategory.Donations, -amount);
        season.Finances.Stadium?.ChangeFanMood(effect * MaxDonationMood);
        team.Reputation = Math.Round(Math.Max(PlayerMarket.GetStrength(team), team.Reputation) + effect * MaxDonationFame, 3);
        return (true, effect >= 0.3 ? Tr.T("The whole town talks about your donation.") : effect >= 0.08 ? Tr.T("The fans are happy about the donation.")
            : Tr.T("Thank you. Hardly anybody has noticed it."));
    }
}
