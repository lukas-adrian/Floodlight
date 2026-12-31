using System.Collections.Generic;
using System.Linq;

namespace Floodlight.Core.Models;

public class LeagueTable
{
    public List<LeagueTableEntry> Entries { get; } = new();

    private readonly LeagueSplit? _split;
    private readonly int _regularMatches;

    /// <summary>True as soon as the championship round and the relegation round have been formed.</summary>
    public bool IsSplit { get; private set; }

    public LeagueTable() { }

    /// <summary>Divides itself as soon as every team has played its regular matches.</summary>
    public LeagueTable(List<Team> teams, LeagueSplit? split, int regularMatches) : this(teams)
    {
        _split = split;
        _regularMatches = regularMatches;
    }

    public LeagueTable(List<Team> teams)
    {
        foreach (var team in teams)
        {
            Entries.Add(new LeagueTableEntry(team) { Deduction = team.PointsDeduction });
        }
    }

    /// <summary>Entries in table order: championship round first, then points, goal difference, goals scored.</summary>
    public List<LeagueTableEntry> GetSortedEntries() => Entries
        .OrderBy(e => e.IsInLowerGroup)
        .ThenByDescending(e => e.Points)
        .ThenByDescending(e => e.GoalDifference)
        .ThenByDescending(e => e.GoalsFor)
        .ToList();

    public void ProcessMatch(Team home, Team away, int homeGoals, int awayGoals)
    {
        var homeEntry = Entries.First(e => e.Team == home);
        var awayEntry = Entries.First(e => e.Team == away);

        homeEntry.Played++;
        awayEntry.Played++;

        homeEntry.GoalsFor += homeGoals;
        homeEntry.GoalsAgainst += awayGoals;
        awayEntry.GoalsFor += awayGoals;
        awayEntry.GoalsAgainst += homeGoals;

        if (homeGoals > awayGoals)
        {
            homeEntry.Won++;
            awayEntry.Lost++;
        }
        else if (awayGoals > homeGoals)
        {
            awayEntry.Won++;
            homeEntry.Lost++;
        }
        else
        {
            homeEntry.Drawn++;
            awayEntry.Drawn++;
        }

        if (_split != null && !IsSplit && Entries.All(e => e.Played >= _regularMatches)) Divide(_split);
    }

    private void Divide(LeagueSplit split)
    {
        SetUpperGroup(GetSortedEntries().Take(split.GroupSize).Select(e => e.Team.Id).ToHashSet());
        if (!split.HalvePoints) return;
        foreach (var entry in Entries.Where(e => e.Points > 0)) entry.SplitDeduction = entry.Points - entry.Points / 2;
    }

    /// <summary>Teams of the championship round. A save uses the drawn matches, because a later deduction must not change the groups.</summary>
    public void SetUpperGroup(IReadOnlySet<int> teamIds)
    {
        foreach (var entry in Entries) entry.IsInLowerGroup = !teamIds.Contains(entry.Team.Id);
        IsSplit = true;
    }
}
