using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

public enum SeriesKind
{
    Unbeaten,
    Wins,
    Winless,
    Defeats,
    CleanSheets,
    Scored,
    NoGoal
}

/// <summary>Matches in a row, the series that still goes on and the longest one.</summary>
public record TeamSeries(Team Team, int Current, int Longest);

/// <summary>All matches against one opponent.</summary>
public record OpponentRecord(Team Team, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst)
{
    public int Played => Won + Drawn + Lost;
    public double PointsPerMatch => Played > 0 ? (Won * 3.0 + Drawn) / Played : 0;
}

/// <summary>Goals of every quarter of an hour, added time belongs to the last one of the half.</summary>
public record GoalMinutes(int[] Scored, int[] Conceded, int Missing);

/// <summary>Series, places and opponents, made from the results.</summary>
public static class ClubStatistics
{
    public const int Quarters = 6;

    private static bool Counts(SeriesKind kind, int scored, int conceded) => kind switch
    {
        SeriesKind.Unbeaten    => scored >= conceded,
        SeriesKind.Wins        => scored > conceded,
        SeriesKind.Winless     => scored <= conceded,
        SeriesKind.Defeats     => scored < conceded,
        SeriesKind.CleanSheets => conceded == 0,
        SeriesKind.Scored      => scored > 0,
        _                      => scored == 0
    };

    /// <summary>The matches have to be in the order in which they were played.</summary>
    public static TeamSeries GetSeries(Team team, IEnumerable<TableMatch> matches, SeriesKind kind)
    {
        int current = 0, longest = 0;
        foreach (var match in matches)
        {
            if (match.Home.Id != team.Id && match.Away.Id != team.Id) continue;
            bool isHome = match.Home.Id == team.Id;
            current = Counts(kind, isHome ? match.HomeGoals : match.AwayGoals, isHome ? match.AwayGoals : match.HomeGoals) ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }
        return new TeamSeries(team, current, longest);
    }

    /// <summary>The longest series first, with the same length the one that still goes on.</summary>
    public static List<TeamSeries> GetSeries(IEnumerable<Team> teams, IEnumerable<TableMatch> matches, SeriesKind kind)
    {
        var sorted = matches.OrderBy(m => m.Matchday).ToList();
        return teams.Select(t => GetSeries(t, sorted, kind)).OrderByDescending(s => s.Longest).ThenByDescending(s => s.Current).ThenBy(s => s.Team.Name).ToList();
    }

    /// <summary>Place of a team after every matchday. Deductions of the association do not count.</summary>
    public static List<int> GetPlaces(List<Team> teams, List<TableMatch> matches, Team team, int regularMatchdays, LeagueSplit? split)
    {
        var places = new List<int>();
        if (matches.Count == 0) return places;
        HashSet<int>? upper = null;
        var halved = new Dictionary<int, int>();
        for (int day = 1; day <= matches.Max(m => m.Matchday); day++)
        {
            var table = TableStatistics.Build(teams, matches.Where(m => m.Matchday <= day), TableKind.Normal, regularMatchdays);
            if (upper != null)
                table = table.OrderByDescending(e => upper.Contains(e.Team.Id)).ThenByDescending(e => e.Points - halved.GetValueOrDefault(e.Team.Id))
                    .ThenByDescending(e => e.GoalDifference).ThenByDescending(e => e.GoalsFor).ToList();
            places.Add(table.FindIndex(e => e.Team.Id == team.Id) + 1);
            // From now on nobody can change the group
            if (split == null || day != regularMatchdays) continue;
            upper = table.Take(split.GroupSize).Select(e => e.Team.Id).ToHashSet();
            if (split.HalvePoints) halved = table.ToDictionary(e => e.Team.Id, e => e.Points - e.Points / 2);
        }
        return places;
    }

    public static List<OpponentRecord> GetOpponents(Team team, IEnumerable<TableMatch> matches) => matches
        .Where(m => m.Home.Id == team.Id || m.Away.Id == team.Id)
        .Select(m => m.Home.Id == team.Id ? (Opponent: m.Away, Scored: m.HomeGoals, Conceded: m.AwayGoals) : (Opponent: m.Home, Scored: m.AwayGoals, Conceded: m.HomeGoals))
        .GroupBy(m => m.Opponent.Id)
        .Select(g => new OpponentRecord(g.First().Opponent, g.Count(m => m.Scored > m.Conceded), g.Count(m => m.Scored == m.Conceded),
            g.Count(m => m.Scored < m.Conceded), g.Sum(m => m.Scored), g.Sum(m => m.Conceded))).ToList();

    /// <summary>Missing = matches without a report.</summary>
    public static GoalMinutes GetGoalMinutes(Team team, IEnumerable<TableMatch> matches)
    {
        var result = (Scored: new int[Quarters], Conceded: new int[Quarters], Missing: 0);
        foreach (var match in matches.Where(m => m.Home.Id == team.Id || m.Away.Id == team.Id))
        {
            if (match.Report is not { } report)
            {
                result.Missing++;
                continue;
            }
            foreach (var goal in report.Events.Where(MatchReport.IsGoal))
                (goal.IsHomeTeam == (match.Home.Id == team.Id) ? result.Scored : result.Conceded)[Math.Clamp((goal.Minute - 1) / 15, 0, Quarters - 1)]++;
        }
        return new GoalMinutes(result.Scored, result.Conceded, result.Missing);
    }
}
