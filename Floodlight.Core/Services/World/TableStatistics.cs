using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

public enum TableKind
{
    Normal,
    Home,
    Away,
    FirstRound,
    SecondRound,
    FirstHalf,
    SecondHalf,
    TwoPoints,
    Forecast,
    GoalsScored,
    GoalsConceded,
    GoalDifference,
    TotalGoals,
    Results
}

/// <summary>Finished match. The half time is only known if there is a report.</summary>
public record TableMatch(Team Home, Team Away, int Matchday, int HomeGoals, int AwayGoals, MatchReport? Report);

/// <summary>Average of many simulated ends of the season. Chances from 0 to 1.</summary>
public record ForecastRow(LeagueTableEntry Entry, double Points, double Champion, double Relegation);

/// <summary>All the other tables that can be made from the results of a season.</summary>
public static class TableStatistics
{
    /// <summary>Sorted like the normal table. Deductions of the association do not count here.</summary>
    public static List<LeagueTableEntry> Build(IEnumerable<Team> teams, IEnumerable<TableMatch> matches, TableKind kind, int regularMatchdays)
    {
        var entries = teams.ToDictionary(t => t.Id, t => new LeagueTableEntry(t));
        foreach (var match in matches)
        {
            if (kind == TableKind.FirstRound && match.Matchday > regularMatchdays / 2) continue;
            if (kind == TableKind.SecondRound && match.Matchday <= regularMatchdays / 2) continue;
            var (home, away) = (match.HomeGoals, match.AwayGoals);
            if (kind is TableKind.FirstHalf or TableKind.SecondHalf)
            {
                if (match.Report is not { } report) continue;
                (home, away) = kind == TableKind.FirstHalf ? (report.HalfTimeHome, report.HalfTimeAway) : (home - report.HalfTimeHome, away - report.HalfTimeAway);
            }
            if (kind != TableKind.Away && entries.TryGetValue(match.Home.Id, out var homeEntry)) Add(homeEntry, home, away);
            if (kind != TableKind.Home && entries.TryGetValue(match.Away.Id, out var awayEntry)) Add(awayEntry, away, home);
        }

        var sorted = entries.Values.OrderByDescending(e => kind == TableKind.TwoPoints ? GetTwoPoints(e) : e.Points)
            .ThenByDescending(e => e.GoalDifference).ThenByDescending(e => e.GoalsFor);
        return (kind switch
        {
            TableKind.GoalsScored    => entries.Values.OrderByDescending(e => e.GoalsFor).ThenBy(e => e.Played),
            TableKind.GoalsConceded  => entries.Values.OrderBy(e => e.GoalsAgainst).ThenByDescending(e => e.Played),
            TableKind.GoalDifference => entries.Values.OrderByDescending(e => e.GoalDifference).ThenByDescending(e => e.GoalsFor),
            TableKind.TotalGoals     => entries.Values.OrderByDescending(e => e.GoalsFor + e.GoalsAgainst).ThenBy(e => e.Played),
            _                        => sorted
        }).ToList();
    }

    public static int GetTwoPoints(LeagueTableEntry entry) => entry.Won * 2 + entry.Drawn;

    private static void Add(LeagueTableEntry entry, int scored, int conceded)
    {
        entry.Played++;
        entry.GoalsFor += scored;
        entry.GoalsAgainst += conceded;
        if (scored > conceded) entry.Won++;
        else if (scored == conceded) entry.Drawn++;
        else entry.Lost++;
    }

    // --- Forecast ---

    private const int Runs = 2000;
    private const double DrawChance = 0.24;
    // Strength is worth about 0.25 points per match, see BoardRoom
    private const double StrengthWeight = 0.44;
    private const double HomeAdvantage = 0.33;
    // After so many matches the results count as much as the squad
    private const double MatchesForForm = 15;

    /// <summary>Plays the open matches many times with the strength of the squads and the results so far. The same table always gives the same forecast.</summary>
    public static List<ForecastRow> Forecast(LeagueSeason season)
    {
        var table = season.League.Table.GetSortedEntries();
        if (table.Count < 2) return [];
        var strengths = table.ToDictionary(e => e.Team.Id, e => PlayerMarket.GetStrength(e.Team));
        double average = strengths.Values.Average();
        double averagePoints = table.Sum(e => e.Played) is > 0 and var played ? (double)table.Sum(e => e.EarnedPoints) / played : 0;
        var index = table.Select((e, i) => (e.Team.Id, i)).ToDictionary(t => t.Id, t => t.i);
        var power = table.Select(e =>
        {
            double squad = (strengths[e.Team.Id] - average) * StrengthWeight;
            if (e.Played == 0) return squad;
            double form = ((double)e.EarnedPoints / e.Played - averagePoints) / (3 * (1 - DrawChance) * 0.25);
            double weight = e.Played / (e.Played + MatchesForForm);
            return squad * (1 - weight) + form * weight;
        }).ToArray();
        var open = season.Fixtures.SelectMany((round, i) => round.Where(m => season.Results.GetResult(m.Home, m.Away, i + 1) == null))
            .Select(m => (Home: index[m.Home.Id], Away: index[m.Away.Id])).Select(m => (m.Home, m.Away,
                Win: (1 - DrawChance) / (1 + Math.Exp(-(power[m.Home] - power[m.Away] + HomeAdvantage))))).ToArray();

        int count = table.Count;
        int relegated = season.League.Rules?.RelegationSpots ?? 0;
        var sums = new double[count];
        var champions = new int[count];
        var downs = new int[count];
        var random = new Random(season.League.Id * 1000 + season.Results.LastMatchday);
        var points = new double[count];
        var order = new int[count];
        for (int run = 0; run < Runs; run++)
        {
            // Less than a point, decides who is in front with the same points
            for (int i = 0; i < count; i++)
            {
                points[i] = table[i].Points + table[i].GoalDifference * 0.002 + random.NextDouble() * 0.1;
                order[i] = i;
            }
            foreach (var (home, away, win) in open)
            {
                double roll = random.NextDouble();
                if (roll < win) points[home] += 3;
                else if (roll < win + DrawChance)
                {
                    points[home]++;
                    points[away]++;
                }
                else points[away] += 3;
            }
            for (int i = 0; i < count; i++) sums[i] += points[i];
            Array.Sort(order, (a, b) => table[a].IsInLowerGroup != table[b].IsInLowerGroup ? table[a].IsInLowerGroup.CompareTo(table[b].IsInLowerGroup) : points[b].CompareTo(points[a]));
            champions[order[0]]++;
            for (int i = count - relegated; i < count; i++) downs[order[i]]++;
        }
        return table.Select((e, i) => new ForecastRow(e, sums[i] / Runs, (double)champions[i] / Runs, (double)downs[i] / Runs))
            .OrderBy(r => r.Entry.IsInLowerGroup).ThenByDescending(r => r.Points).ToList();
    }
}
