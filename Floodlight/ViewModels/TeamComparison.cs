using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>One value of two teams side by side, the better one is highlighted.</summary>
public record CompareRow(string Name, string First, string Second, bool IsFirstBetter = false, bool IsSecondBetter = false);

/// <summary>One of the last matches: green = won, orange = draw, red = lost.</summary>
public record FormRow(string ResultText, string Color, string Details, bool IsWon = false, bool IsLost = false);

/// <summary>Compares two teams before they meet.</summary>
public static class TeamComparison
{
    private const int LastMatches = 6;

    public static List<CompareRow> Build(Team first, Team second, WorldSeason world, DateTime today)
    {
        static CompareRow Compare(string name, double a, double b, Func<double, string> format) => new(name, format(a), format(b), a > b, b > a);
        static double Age(Team team, DateTime today) => team.Players.Count > 0 ? team.Players.Average(p => p.GetAge(today)) : 0;

        return
        [
            new(Tr.T("League"), first.League.Name, second.League.Name),
            new(Tr.T("Place"), GetPlace(first), GetPlace(second)),
            Compare(Tr.T("Strength"), PlayerMarket.GetStrength(first), PlayerMarket.GetStrength(second), v => v.ToString("0.0")),
            Compare(Tr.T("Market value"), first.Players.Sum(p => PlayerMarket.GetValue(p, today)), second.Players.Sum(p => PlayerMarket.GetValue(p, today)),
                v => FinanceViewModel.FormatMoney((long)v)),
            new(Tr.T("Average age"), Age(first, today).ToString("0.0"), Age(second, today).ToString("0.0")),
            new(Tr.T("Best player"), GetBest(first), GetBest(second)),
            new(Tr.T("Best scorer"), GetScorer(first, world), GetScorer(second, world))
        ];
    }

    /// <summary>How fit the teams are today and who is missing.</summary>
    public static List<CompareRow> BuildFitness(Team first, Team second, Competition competition)
    {
        static double Average(Team team, Func<Player, double> value) =>
            team.Players.OrderByDescending(p => p.MainSkill).Take(14).Select(value).DefaultIfEmpty(0).Average();
        CompareRow Compare(string name, Func<Player, double> value)
        {
            double a = Math.Round(Average(first, value)), b = Math.Round(Average(second, value));
            return new CompareRow(name, a.ToString("0"), b.ToString("0"), a > b, b > a);
        }
        int Missing(Team team) => team.Players.Count(p => !PlayerAvailability.IsAvailable(p, competition));
        int missingFirst = Missing(first), missingSecond = Missing(second);
        return
        [
            Compare(Tr.T("Freshness"), p => p.Freshness),
            Compare(Tr.T("Condition"), p => p.Condition),
            new(Tr.T("Injured or banned"), missingFirst.ToString(), missingSecond.ToString(), missingFirst < missingSecond, missingSecond < missingFirst)
        ];
    }

    private static string GetPlace(Team team)
    {
        var table = team.League.Table.GetSortedEntries();
        int index = table.FindIndex(e => e.Team.Id == team.Id);
        return index >= 0 && table[index].Played > 0 ? $"{index + 1}." : "-";
    }

    private static string GetBest(Team team) => team.Players.MaxBy(p => p.MainSkill) is { } best ? $"{best.ShortName} ({best.MainSkill:0.0})" : "-";

    private static string GetScorer(Team team, WorldSeason world) =>
        team.Players.Select(p => (Player: p, world.GetTotals(p).Goals)).MaxBy(p => p.Goals) is { Goals: > 0 } best ? $"{best.Player.ShortName} ({best.Goals})" : "-";

    /// <summary>Lost the last match of this season against this club.</summary>
    public static bool HasLostLast(Team team, Team opponent, WorldSeason world) =>
        GetMatches(team, world).Where(m => m.Opponent.Id == opponent.Id).OrderBy(m => m.Date).LastOrDefault() is { Opponent: not null } last
        && (last.Home != last.Away ? last.Home - last.Away : last.Penalties) * (last.IsHome ? 1 : -1) < 0;

    /// <summary>All played matches of this season in league and cups, not in order.</summary>
    public static List<(DateTime Date, bool IsHome, Team Opponent, int Home, int Away, int Penalties)> GetMatches(Team team, WorldSeason world)
    {
        var matches = new List<(DateTime Date, bool IsHome, Team Opponent, int Home, int Away, int Penalties)>();
        if (world.Leagues.FirstOrDefault(l => l.League.Id == team.League.Id) is { } season)
            for (int i = 0; i < season.Fixtures.Count; i++)
                foreach (var (home, away) in season.Fixtures[i].Where(m => m.Home.Id == team.Id || m.Away.Id == team.Id))
                    if (season.Results.GetResult(home, away, i + 1) is { } result)
                        matches.Add((season.Dates[i], home.Id == team.Id, home.Id == team.Id ? away : home, result.HomeGoals, result.AwayGoals, 0));
        foreach (var fixture in world.GetCupFixtures(team).Where(f => f.Match.IsPlayed))
        {
            var match = fixture.Match;
            matches.Add((fixture.Date, match.HomeId == team.Id, world.GetTeam(match.HomeId == team.Id ? match.AwayId : match.HomeId),
                match.HomeGoals!.Value, match.AwayGoals!.Value, (match.HomePenalties ?? 0) - (match.AwayPenalties ?? 0)));
        }

        return matches;
    }

    /// <summary>The last matches in league and cups, the newest one at the end.</summary>
    public static List<FormRow> GetForm(Team team, WorldSeason world)
    {
        return GetMatches(team, world).OrderBy(m => m.Date).TakeLast(LastMatches).Select(m =>
        {
            // A match after penalties is won or lost
            int difference = m.Home != m.Away ? m.Home - m.Away : m.Penalties;
            if (!m.IsHome) difference = -difference;
            string color = difference > 0 ? StyleTheme.Good : difference < 0 ? StyleTheme.Bad : StyleTheme.Warn;
            string place = m.IsHome ? Tr.T("at home") : Tr.T("away");
            // Own goals first
            return new FormRow(m.IsHome ? $"{m.Home}:{m.Away}" : $"{m.Away}:{m.Home}", color, $"{m.Date:dd.MM.}  {m.Opponent.Name}, {place}", difference > 0, difference < 0);
        }).ToList();
    }
}
