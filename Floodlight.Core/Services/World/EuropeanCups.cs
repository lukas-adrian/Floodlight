using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Qualification and league phase of the European cups. They belong together: the losers of a qualification
/// go on in the next cup, so all league phases are drawn on the day on which the last qualification ends.
/// </summary>
public static class EuropeanCups
{
    public static double GetStrength(Team team) =>
        team.Players.OrderByDescending(p => p.MainSkill).Take(14).Select(p => p.MainSkill).DefaultIfEmpty(0).Average();

    /// <summary>A strong team against a weak one, if possible from different countries. The strong team has the second leg at home.</summary>
    public static void DrawQualifying(CupRound round, List<Team> teams, Random random)
    {
        var ranked = teams.OrderByDescending(GetStrength).ToList();
        var strong = ranked.Take(teams.Count / 2).ToList();
        var weak = ranked.Skip(teams.Count / 2).ToList();
        for (int attempt = 0; attempt < 200; attempt++)
        {
            weak = weak.OrderBy(_ => random.Next()).ToList();
            if (strong.Zip(weak).All(p => p.First.League.Country?.Code != p.Second.League.Country?.Code)) break;
        }
        round.Legs = [strong.Zip(weak).Select(p => new CupMatch { HomeId = p.Second.Id, AwayId = p.First.Id }).ToList()];
        if (round.Dates.Count > 1) round.Legs.Add(round.Legs[0].Select(m => new CupMatch { HomeId = m.AwayId, AwayId = m.HomeId }).ToList());
    }

    /// <summary>Does nothing as long as a qualification is running, or if everything is already drawn.</summary>
    public static void DrawLeaguePhases(IReadOnlyList<Cup> cups, IReadOnlyDictionary<int, Team> teams, Random random)
    {
        var open = cups.Where(c => c.Rounds.FirstOrDefault(r => r.IsLeaguePhase) is { IsDrawn: false }).ToList();
        if (open.Any(c => c.Rounds.Any(r => r is { IsQualifying: true, IsFinished: false }))) return;

        var joining = open.ToDictionary(c => c.Id, _ => new List<int>());
        foreach (var cup in open)
        {
            foreach (var round in cup.Rounds.Where(r => r.IsQualifying))
            {
                for (int i = 0; i < round.Legs[^1].Count; i++)
                {
                    int winner = round.GetWinner(i)!.Value, loser = round.Legs[^1][i].HomeId + round.Legs[^1][i].AwayId - winner;
                    joining[cup.Id].Add(winner);
                    if (cup.LosersTo != null && joining.TryGetValue(cup.LosersTo, out var next)) next.Add(loser);
                }
            }
        }
        foreach (var cup in open)
        {
            var matchdays = cup.Rounds.Where(r => r.IsLeaguePhase).ToList();
            var ids = matchdays[0].EntryIds.Concat(joining[cup.Id]).OrderByDescending(id => GetStrength(teams[id])).ToList();
            var drawn = DrawLeaguePhase(ids, ids.ToDictionary(id => id, id => teams[id].League.Country?.Code ?? ""), matchdays.Count, random);
            (cup.Seeds, matchdays[0].EntryIds) = (ids, ids.ToList());
            foreach (int id in ids) cup.Tiers.TryAdd(id, 1);
            for (int i = 0; i < matchdays.Count; i++) (matchdays[i].Places, matchdays[i].Legs) = (ids.Count, [drawn[i]]);
        }
    }

    /// <summary>
    /// Everybody has one match per matchday, never twice against the same team or against one of the
    /// own country, and half of the matches at home.
    /// </summary>
    private static List<List<CupMatch>> DrawLeaguePhase(List<int> teams, Dictionary<int, string> countryOf, int matchdays, Random random)
    {
        // Too many teams of one country, then they also play against each other
        for (int round = 0; ; round++)
        {
            bool isMixed = round >= 20;
            var pairs = new List<List<(int First, int Second)>>();
            var played = new HashSet<(int, int)>();
            for (int attempt = 0; attempt < 500 && pairs.Count < matchdays; attempt++)
            {
                if (TryPair(teams, countryOf, played, isMixed, random) is not { } matchday) continue;
                pairs.Add(matchday);
                foreach (var (first, second) in matchday)
                {
                    played.Add((first, second));
                    played.Add((second, first));
                }
            }
            if (pairs.Count == matchdays) return AssignHomeRight(teams, pairs);
        }
    }

    private static List<(int, int)>? TryPair(List<int> teams, Dictionary<int, string> countryOf, HashSet<(int, int)> played, bool isMixed, Random random)
    {
        var open = teams.OrderBy(_ => random.Next()).ToList();
        var result = new List<(int, int)>();
        while (open.Count > 0)
        {
            int first = open[^1];
            open.RemoveAt(open.Count - 1);
            int index = open.FindIndex(o => (isMixed || countryOf[o] != countryOf[first]) && !played.Contains((first, o)));
            if (index < 0) return null;
            result.Add((first, open[index]));
            open.RemoveAt(index);
        }
        return result;
    }

    /// <summary>
    /// Follows the matches from team to team in closed circles. Everybody is left as often as reached,
    /// so everybody has as many home as away matches.
    /// </summary>
    private static List<List<CupMatch>> AssignHomeRight(List<int> teams, List<List<(int First, int Second)>> pairs)
    {
        var result = pairs.Select(p => p.Select(_ => new CupMatch()).ToList()).ToList();
        var open = teams.ToDictionary(t => t, _ => new List<(int Day, int Index)>());
        for (int day = 0; day < pairs.Count; day++)
        {
            for (int i = 0; i < pairs[day].Count; i++)
            {
                open[pairs[day][i].First].Add((day, i));
                open[pairs[day][i].Second].Add((day, i));
            }
        }

        foreach (int start in teams)
        {
            int team = start;
            while (open[team].Count > 0)
            {
                var (day, index) = open[team][0];
                var (first, second) = pairs[day][index];
                int other = first == team ? second : first;
                open[team].Remove((day, index));
                open[other].Remove((day, index));
                result[day][index].HomeId = team;
                result[day][index].AwayId = other;
                team = other;
            }
        }
        return result;
    }
}
