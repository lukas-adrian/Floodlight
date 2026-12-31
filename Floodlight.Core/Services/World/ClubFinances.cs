using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Income and costs of all clubs in the running season. The amounts follow the usual wages of a league,
/// so a club that pays usual wages stays about even.
/// </summary>
public class ClubFinances
{
    // Per season, as share of the usual wages: league and club for television, only the club for the others
    private const double Television = 0.36;
    public const double Sponsors = 0.28;
    private const double Operation = 0.24;
    // Per home match
    public const double Tickets = 0.027;

    private const long ChampionsLeagueMatch = 600_000;
    private const long EuropaLeagueMatch = 200_000;
    private const long ConferenceLeagueMatch = 100_000;

    /// <summary>They only move money, the club gets neither richer nor poorer.</summary>
    public static readonly FinanceCategory[] Moved = [FinanceCategory.BankLoans, FinanceCategory.Investments, FinanceCategory.Shares];

    public static IncomeRules Rules { get; } = IncomeRules.Load(PathService.IncomePath);

    /// <summary>Of the managed team, see TelevisionManager.</summary>
    public TvContract? TvContract { get; set; }

    private readonly Dictionary<(int TeamId, FinanceCategory Category), long> _accounts = new();

    /// <summary>Last day that has been booked.</summary>
    public DateTime BookedUntil { get; private set; }

    /// <summary>Tickets and sponsors of the managed team, the computer clubs get the usual amounts.</summary>
    public StadiumManager? Stadium { get; set; }

    /// <summary>Academy of the managed team, and its second team.</summary>
    public YouthService? Youth { get; set; }

    public ClubFinances(DateTime bookedUntil) => BookedUntil = bookedUntil;

    public IEnumerable<ClubAccount> Accounts => _accounts.Select(a => new ClubAccount
        { TeamId = a.Key.TeamId, Category = a.Key.Category, Amount = a.Value, BookedUntil = BookedUntil });

    /// <summary>For saves from before the finances, nothing is booked for the days before.</summary>
    public void Start(DateTime today) => BookedUntil = today.Date;

    public void Restore(ClubAccount account)
    {
        _accounts[(account.TeamId, account.Category)] = account.Amount;
        BookedUntil = account.BookedUntil;
    }

    /// <summary>Costs are negative.</summary>
    public long Get(Team team, FinanceCategory category) => _accounts.GetValueOrDefault((team.Id, category));

    public void Book(Team team, FinanceCategory category, double amount)
    {
        long rounded = (long)Math.Round(amount);
        team.TransferBudgetEur += rounded;
        _accounts[(team.Id, category)] = Get(team, category) + rounded;
    }

    /// <summary>Wages per season, with the own part for players on loan.</summary>
    public static double GetWages(Team team) =>
        team.Players.Sum(p => p.WageEur * (p.Terms.IsOnLoan ? p.Terms.LoanWageShare : 100) / 100.0);

    /// <summary>Pays for all matches, goals and clean sheets since the last time.</summary>
    public void PayBonuses(Team team, Player player, WorldSeason season)
    {
        var terms = player.Terms;
        var (matches, goals, cleanSheets) = season.GetTotals(player);
        long amount = (matches - terms.PaidMatches) * terms.AppearanceBonus + (goals - terms.PaidGoals) * terms.GoalBonus
                      + (cleanSheets - terms.PaidCleanSheets) * terms.CleanSheetBonus;
        (terms.PaidMatches, terms.PaidGoals, terms.PaidCleanSheets) = (matches, goals, cleanSheets);
        if (amount > 0) Book(team, FinanceCategory.Bonuses, -amount);
    }

    /// <summary>
    /// What the rest of the season will probably bring, with the present place, squad and prices. Only the cup matches
    /// that are already known, no transfers and no new construction. until = null for the whole season,
    /// expectedPlace = null for the present place, otherwise 1 for the first and 0 for the last.
    /// </summary>
    public Dictionary<FinanceCategory, long> Forecast(Team team, WorldSeason season, IEnumerable<CupBonus> cupBonuses,
        DateTime? until = null, double? expectedPlace = null)
    {
        var end = new DateTime(season.Year + 1, 6, 30);
        if (until < end) end = until.Value.Date;
        double share = Math.Max(0, (end - BookedUntil.Date).Days) / 365.0;
        var league = season.Get(team.League);
        var table = team.League.Table.GetSortedEntries();
        int index = table.FindIndex(e => e.Team.Id == team.Id);
        // Nobody knows the place before the first match
        double place = expectedPlace ?? (index < 0 || table[index].Played == 0 ? 0.5 : 1.0 - index / Math.Max(1.0, table.Count - 1.0));
        double level = PlayerMarket.GetLevel(team), leagueLevel = team.League.Teams.Average(PlayerMarket.GetLevel);
        double loanCosts = season.Leagues.SelectMany(l => l.League.Teams).SelectMany(t => t.Players)
            .Where(p => p.Terms.LoanOwnerId == team.Id).Sum(p => p.WageEur * (100 - p.Terms.LoanWageShare) / 100.0);
        double matches = league.Dates.Count(d => d.Date > BookedUntil.Date && d.Date.Date <= end) / Math.Max(1.0, league.Dates.Count);
        double bonuses = team.Players.Where(p => p.Terms.HasBonuses).Sum(p => matches * (
            p.Terms.AppearanceBonus * ContractValue.GetExpectedMatches(p, team) + p.Terms.GoalBonus * ContractValue.GetExpectedGoals(p, team)
            + p.Terms.CleanSheetBonus * ContractValue.GetExpectedCleanSheets(p, team)));

        var result = Enum.GetValues<FinanceCategory>().ToDictionary(c => c, _ => 0.0);
        result[FinanceCategory.Television] = GetTelevision(team, level, leagueLevel, place) * share;
        result[FinanceCategory.Operation] = -level * Operation * share;
        result[FinanceCategory.Wages] = -(GetWages(team) + loanCosts) * share;
        result[FinanceCategory.Bonuses] = -bonuses - cupBonuses.Sum(b => b.Amount);
        result[FinanceCategory.Prizes] = season.GetCupFixtures(team).Where(f => f.Date.Date > BookedUntil.Date && f.Date <= end)
            .Sum(f => (double)GetPrize(f.Cup, f.Round, season));
        if (Youth != null) result[FinanceCategory.Youth] = -Youth.GetCosts(Youth.State.Level) * share;
        if (Stadium != null)
            foreach (var (category, amount) in Stadium.Forecast(BookedUntil, end, expectedPlace)) result[category] += amount;
        return result.ToDictionary(r => r.Key, r => (long)Math.Round(r.Value));
    }

    /// <summary>Television money per season for a place in the middle.</summary>
    public static double GetUsualTelevision(Team team) =>
        (team.League.Teams.Average(PlayerMarket.GetLevel) + PlayerMarket.GetLevel(team)) / 2 * Television;

    /// <summary>Per season. The managed team may have an own contract.</summary>
    private double GetTelevision(Team team, double level, double leagueLevel, double place) =>
        TvContract is { } contract && contract.TeamId == team.Id && contract.LeagueId == team.League.Id ? contract.GetAmount(place)
            : (leagueLevel + level) / 2 * Television * (0.85 + place * 0.3);

    /// <summary>Both teams get it for a match. In a national cup every round pays twice as much as the one before.</summary>
    public static long GetPrize(Cup cup, CupRound round, WorldSeason season)
    {
        if (cup.CountryCode == null)
            // Also cups that somebody has made with the editor pay like the third one
            return cup.IsSupercup || cup.Id == "champions_league" && !round.IsQualifying ? ChampionsLeagueMatch
                : cup.Id == "europa_league" && !round.IsQualifying ? EuropaLeagueMatch : ConferenceLeagueMatch;
        var top = season.Leagues.Select(l => l.League).Where(l => l.Country?.Code == cup.CountryCode && l.Teams.Count > 0).MinBy(l => l.Tier);
        if (top == null) return 0;
        double final = top.Teams.Average(PlayerMarket.GetLevel) * Rules.CupFinal * (cup.IsMain ? 1 : Rules.OtherCups);
        return PlayerMarket.Round(final / Math.Pow(2, cup.Rounds.Count - 1 - cup.Rounds.IndexOf(round)) / Math.Max(1, round.Dates.Count));
    }

    /// <summary>Books everything after BookedUntil up to this day, at most to the end of the season.</summary>
    public void BookUntil(DateTime until, WorldSeason season)
    {
        var end = new DateTime(season.Year + 1, 6, 30);
        if (until > end) until = end;
        if (until.Date <= BookedUntil.Date) return;
        double share = (until.Date - BookedUntil.Date).Days / 365.0;
        int? managedId = Stadium?.Stadium.TeamId;
        Stadium?.Book(BookedUntil, until);
        var second = Youth?.SecondTeam;
        long secondBefore = second?.TransferBudgetEur ?? 0;

        // The owner pays the part of the wage that the club of the loan does not pay
        var loanCosts = season.Leagues.SelectMany(l => l.League.Teams).SelectMany(t => t.Players).Where(p => p.Terms.IsOnLoan)
            .GroupBy(p => p.Terms.LoanOwnerId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.WageEur * (100 - p.Terms.LoanWageShare) / 100.0));

        foreach (var league in season.Leagues)
        {
            var teams = league.League.Teams;
            var levels = teams.ToDictionary(t => t.Id, PlayerMarket.GetLevel);
            double leagueLevel = levels.Values.Average();
            var places = league.League.Table.GetSortedEntries().Select((e, index) => (e.Team.Id, index))
                .ToDictionary(e => e.Id, e => 1.0 - e.index / Math.Max(1.0, teams.Count - 1.0));

            foreach (var team in teams)
            {
                // 1 = first, 0 = last
                double place = places.GetValueOrDefault(team.Id, 0.5);
                Book(team, FinanceCategory.Television, GetTelevision(team, levels[team.Id], leagueLevel, place) * share);
                if (team.Id != managedId) Book(team, FinanceCategory.Sponsors, levels[team.Id] * Sponsors * share * (0.85 + place * 0.3));
                Book(team, FinanceCategory.Operation, -levels[team.Id] * Operation * share);
                Book(team, FinanceCategory.Wages, -(GetWages(team) + loanCosts.GetValueOrDefault(team.Id)) * share);
                foreach (var player in team.Players.Where(p => p.Terms.HasBonuses)) PayBonuses(team, player, season);
            }

            // More people come to a successful team
            for (int day = 0; day < league.Fixtures.Count; day++)
            {
                if (league.Dates[day].Date <= BookedUntil.Date || league.Dates[day].Date > until.Date) continue;
                foreach (var (home, _) in league.Fixtures[day].Where(m => m.Home.Id != managedId))
                    Book(home, FinanceCategory.Tickets, levels[home.Id] * Tickets * (0.85 + places.GetValueOrDefault(home.Id, 0.5) * 0.3));
            }
        }

        foreach (var cup in season.Cups)
        {
            var prizes = new Dictionary<CupRound, long>();
            foreach (var fixture in cup.Fixtures.Where(f => f.Date.Date > BookedUntil.Date && f.Date.Date <= until.Date))
            {
                var home = season.GetTeam(fixture.Match.HomeId);
                if (home.Id != managedId) Book(home, FinanceCategory.Tickets, PlayerMarket.GetLevel(home) * Tickets);
                if (!prizes.TryGetValue(fixture.Round, out long prize)) prizes[fixture.Round] = prize = GetPrize(cup, fixture.Round, season);
                if (prize == 0) continue;
                Book(home, FinanceCategory.Prizes, prize);
                Book(season.GetTeam(fixture.Match.AwayId), FinanceCategory.Prizes, prize);
            }
        }
        if (Youth != null)
        {
            var first = season.GetTeam(Youth.State.TeamId);
            Book(first, FinanceCategory.Youth, -Youth.GetCosts(Youth.State.Level) * share);
            // The first team pays for the losses of the second one and gets its profit
            if (second != null)
            {
                long profit = second.TransferBudgetEur - secondBefore;
                Book(first, FinanceCategory.Youth, profit);
                Book(second, FinanceCategory.Youth, -profit);
            }
        }
        BookedUntil = until.Date;
    }
}
