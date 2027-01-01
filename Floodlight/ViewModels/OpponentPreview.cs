using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>One of the last matches of the opponent.</summary>
public record OpponentMatchRow(string Date, string Place, Team Club, string ResultText, string Color);

/// <summary>Part of the table around the opponent.</summary>
public record OpponentTableRow(string Place, Team Club, string Played, string Difference, string Points, string Background, bool IsOpponent);

/// <summary>Everything worth knowing about the next opponent.</summary>
public class OpponentPreview
{
    private const int LastMatches = 6;
    private const int TableRows = 5;
    // Shorter series are not worth a line
    private const int MinSeries = 3;
    private const int MaxMissing = 5;

    public string Title { get; }
    public List<DetailRow> Facts { get; } = [];
    public List<OpponentMatchRow> Matches { get; }
    public bool HasMatches => Matches.Count > 0;
    public string TableTitle { get; }
    public List<OpponentTableRow> Table { get; } = [];
    public bool HasTable => Table.Count > 0;

    /// <summary>isHome = null on neutral ground. Both are from the view of the opponent.</summary>
    public OpponentPreview(Team opponent, Team own, bool? isHome, Competition competition, WorldSeason world, SeasonArchive archive)
    {
        Title = Tr.F($"The opponent: {opponent.Name}");
        TableTitle = opponent.League.Name;
        var matches = TeamComparison.GetMatches(opponent, world).OrderBy(m => m.Date).ToList();
        Matches = matches.TakeLast(LastMatches).Reverse().Select(m =>
        {
            int difference = GetDifference(m);
            // Goals of the opponent first, like in the comparison
            return new OpponentMatchRow(m.Date.ToString("dd.MM."), m.IsHome ? Tr.T("at home") : Tr.T("away"), m.Opponent, m.IsHome ? $"{m.Home}:{m.Away}" : $"{m.Away}:{m.Home}",
                difference > 0 ? StyleTheme.Good : difference < 0 ? StyleTheme.Bad : StyleTheme.Warn);
        }).ToList();

        if (archive.GetSeasons(opponent).FirstOrDefault() is { } last) Facts.Add(new(Tr.T("Last season"), $"{last.Place}., {last.LeagueName}"));
        Facts.Add(new(Tr.T("This season"), matches.Count > 0 ? GetRecord(matches) : Tr.T("no match yet")));
        if (isHome is { } home && matches.Where(m => m.IsHome == home).ToList() is { Count: > 0 } there)
            Facts.Add(new(home ? Tr.T("At home") : Tr.T("Away from home"), GetRecord(there)));
        if (GetSeries(matches) is { } series) Facts.Add(new(Tr.T("Current series"), series));
        AddMeetings(opponent, own, world, archive);

        var missing = opponent.Players.Where(p => !PlayerAvailability.IsAvailable(p, competition)).OrderByDescending(p => p.MainSkill).ToList();
        if (missing.Count > 0)
            Facts.Add(new(Tr.T("Missing"), string.Join(", ", missing.Take(MaxMissing).Select(p => p.ShortName)) + (missing.Count > MaxMissing ? $" +{missing.Count - MaxMissing}" : "")));

        var table = opponent.League.Table.GetSortedEntries();
        int index = table.FindIndex(e => e.Team.Id == opponent.Id);
        if (index < 0 || table.All(e => e.Played == 0)) return;
        int first = Math.Clamp(index - TableRows / 2, 0, Math.Max(0, table.Count - TableRows));
        for (int i = first; i < Math.Min(table.Count, first + TableRows); i++)
        {
            var entry = table[i];
            Table.Add(new OpponentTableRow($"{i + 1}.", entry.Team, entry.Played.ToString(), entry.GoalDifference.ToString("+0;-0;0"), entry.Points.ToString(),
                entry.Team.Id == own.Id ? StyleTheme.OwnRow : "Transparent", entry.Team.Id == opponent.Id));
        }
    }

    /// <summary>All meetings in the league of the finished seasons, and everything of this season.</summary>
    private void AddMeetings(Team opponent, Team own, WorldSeason world, SeasonArchive archive)
    {
        var meetings = archive.GetClubMatches(own).Where(m => m.Match.Home.Id == opponent.Id || m.Match.Away.Id == opponent.Id)
            .OrderBy(m => m.Year).ThenBy(m => m.Match.Matchday)
            .Select(m => (Date: $"{m.Year}/{(m.Year + 1) % 100:00}", Match: (Date: default(DateTime), IsHome: m.Match.Home.Id == own.Id, Opponent: opponent, Home: m.Match.HomeGoals, Away: m.Match.AwayGoals, Penalties: 0)))
            .Concat(TeamComparison.GetMatches(own, world).Where(m => m.Opponent.Id == opponent.Id).OrderBy(m => m.Date).Select(m => (Date: m.Date.ToString("dd.MM."), Match: m))).ToList();
        if (meetings.Count == 0) return;

        Facts.Add(new(Tr.T("Our record against them"), GetRecord(meetings.Select(m => m.Match).ToList())));
        var (date, match) = meetings[^1];
        // Our goals first
        string result = match.IsHome ? $"{match.Home}:{match.Away}" : $"{match.Away}:{match.Home}";
        Facts.Add(new(Tr.T("Last meeting"), $"{result} {(match.IsHome ? Tr.T("at home") : Tr.T("away"))} ({date})"));
    }

    // A match after penalties is won or lost
    private static int GetDifference((DateTime Date, bool IsHome, Team Opponent, int Home, int Away, int Penalties) m) =>
        (m.Home != m.Away ? m.Home - m.Away : m.Penalties) * (m.IsHome ? 1 : -1);

    private static string GetRecord(List<(DateTime Date, bool IsHome, Team Opponent, int Home, int Away, int Penalties)> matches) =>
        Tr.F($"{matches.Count(m => GetDifference(m) > 0)} W  {matches.Count(m => GetDifference(m) == 0)} D  {matches.Count(m => GetDifference(m) < 0)} L")
        + $"  ({matches.Sum(m => m.IsHome ? m.Home : m.Away)}:{matches.Sum(m => m.IsHome ? m.Away : m.Home)})";

    private static string? GetSeries(List<(DateTime Date, bool IsHome, Team Opponent, int Home, int Away, int Penalties)> matches)
    {
        int Count(Func<int, bool> counts) => Enumerable.Reverse(matches).TakeWhile(m => counts(GetDifference(m))).Count();
        if (Count(d => d > 0) is >= MinSeries and var wins) return Tr.F($"{wins} wins in a row");
        if (Count(d => d < 0) is >= MinSeries and var defeats) return Tr.F($"{defeats} defeats in a row");
        if (Count(d => d >= 0) is >= MinSeries and var unbeaten) return Tr.F($"{unbeaten} matches without a defeat");
        if (Count(d => d <= 0) is >= MinSeries and var winless) return Tr.F($"{winless} matches without a win");
        return null;
    }
}
