using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Fixtures of a season: everybody against everybody, rounds times.</summary>
public static class FixtureGenerator
{
    private const int MaxStreak = 2;
    private const int SplitAttempts = 300;

    public static List<(Team Home, Team Away)[]> Generate(IEnumerable<Team> teams, int rounds, Random random)
    {
        var list = teams.OrderBy(_ => random.Next()).Cast<Team?>().ToList();

        // Ghost team for odd numbers, its opponent has no match. It has to keep its place,
        // then home and away always alternate for all the others
        if (list.Count % 2 != 0) list.Insert(0, null);

        int numTeams = list.Count;
        var firstRound = new List<(Team Home, Team Away)[]>();
        for (int matchday = 0; matchday < numTeams - 1; matchday++)
        {
            var matches = new List<(Team Home, Team Away)>();
            for (int i = 0; i < numTeams / 2; i++)
            {
                var first = list[i];
                var second = list[numTeams - 1 - i];
                if (first == null || second == null) continue;

                // Alternate home and away, team 0 never changes its place
                bool isFirstHome = i == 0 ? matchday % 2 == 0 : i % 2 != 0;
                matches.Add(isFirstHome ? (first, second) : (second, first));
            }
            firstRound.Add(matches.ToArray());

            // Team 0 stays, all others move on
            var last = list[^1];
            list.RemoveAt(list.Count - 1);
            list.Insert(1, last);
        }

        // The second half has the same order as the first. Started at the right matchday, nobody gets three home
        // or away matches in a row. Only with four teams this is not possible
        var plans = Enumerable.Range(0, firstRound.Count)
            .Select(start => Repeat(firstRound.Skip(start).Concat(firstRound.Take(start)).ToList(), rounds))
            .Where(f => GetLongestStreak(f) <= MaxStreak).ToList();
        if (plans.Count > 0) return plans[random.Next(plans.Count)];

        var fixtures = firstRound.ToList();
        for (int round = 1; round < rounds; round++)
        {
            bool isSwapped = round % 2 != 0;
            var matchdays = isSwapped ? Swap(firstRound) : firstRound;

            // The round may start in the middle, so nobody gets three home or away matches in a row
            var starts = Enumerable.Range(0, matchdays.Count)
                .Select(start => matchdays.Skip(start).Concat(matchdays.Take(start)).ToList());
            fixtures = starts.Select(r => fixtures.Concat(r).ToList())
                .FirstOrDefault(f => GetLongestStreak(f) <= MaxStreak) ?? fixtures.Concat(matchdays).ToList();
        }
        return fixtures;
    }

    /// <summary>The same matchdays again and again, home and away change every time.</summary>
    private static List<(Team Home, Team Away)[]> Repeat(List<(Team Home, Team Away)[]> matchdays, int rounds)
    {
        var swapped = Swap(matchdays);
        return Enumerable.Range(0, rounds).SelectMany(round => round % 2 == 0 ? matchdays : swapped).ToList();
    }

    private static List<(Team Home, Team Away)[]> Swap(List<(Team Home, Team Away)[]> matchdays) =>
        matchdays.Select(matches => matches.Select(m => (m.Away, m.Home)).ToArray()).ToList();

    /// <summary>
    /// Championship round and relegation round, both on the same matchdays. The matches of the upper group come first.
    /// before = matches so far, so nobody gets too many home or away matches in a row.
    /// </summary>
    public static List<(Team Home, Team Away)[]> GenerateSplit(IReadOnlyList<Team> upper, IReadOnlyList<Team> lower, int rounds,
        List<(Team Home, Team Away)[]> before, Random random)
    {
        var recent = before.TakeLast(MaxStreak + 1).ToList();
        List<(Team Home, Team Away)[]>? best = null;
        int bestStreak = int.MaxValue;
        for (int attempt = 0; attempt < SplitAttempts && bestStreak > MaxStreak; attempt++)
        {
            var groups = new[] { upper, lower }.Select(g => Generate(g, rounds, random)).ToList();
            var fixtures = Enumerable.Range(0, groups.Max(g => g.Count))
                .Select(day => groups.SelectMany(g => day < g.Count ? g[day] : []).ToArray()).ToList();
            int streak = GetLongestStreak(recent.Concat(fixtures).ToList());
            if (streak >= bestStreak) continue;
            (best, bestStreak) = (fixtures, streak);
        }
        return best!;
    }

    /// <summary>Most home or away matches in a row of any team.</summary>
    public static int GetLongestStreak(List<(Team Home, Team Away)[]> fixtures)
    {
        var streaks = new Dictionary<Team, (bool IsHome, int Length)>();
        int longest = 0;

        void Add(Team team, bool isHome)
        {
            int length = streaks.TryGetValue(team, out var last) && last.IsHome == isHome ? last.Length + 1 : 1;
            streaks[team] = (isHome, length);
            longest = Math.Max(longest, length);
        }

        foreach (var (home, away) in fixtures.SelectMany(f => f))
        {
            Add(home, true);
            Add(away, false);
        }
        return longest;
    }
}
