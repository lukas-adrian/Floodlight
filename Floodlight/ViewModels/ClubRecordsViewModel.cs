using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Place in the list of all players who ever played for the club.</summary>
public record ClubPlayerRow(int Position, string Name, string Value, string Hint, bool IsHere, Player? Player);

public record ClubRecordRow(string Name, string Value, string Hint);

public record ClubOpponentRow(Team Team, string Name, string Balance, string Goals);

/// <summary>Everything about the own club since the start of the game. Only league matches.</summary>
public class ClubRecordsViewModel
{
    private const int PlayerRows = 15;
    private const int OpponentRows = 5;
    // Fewer matches say nothing about an opponent
    private const int MinMatches = 3;

    public string Title { get; }
    public List<ClubPlayerRow> Scorers { get; }
    public List<ClubPlayerRow> Appearances { get; }
    public List<ClubRecordRow> Records { get; } = new();
    public List<ClubOpponentRow> Feared { get; }
    public List<ClubOpponentRow> Liked { get; }
    public bool HasNoScorers => Scorers.Count == 0;
    public bool HasNoAppearances => Appearances.Count == 0;
    public bool HasNoRecords => Records.Count == 0;
    public bool HasNoFeared => Feared.Count == 0;
    public bool HasNoLiked => Liked.Count == 0;

    public ClubRecordsViewModel(Team team, WorldSeason world, SeasonArchive archive)
    {
        Title = Tr.F($"All league matches of {team.Name} since the start of the game");
        var season = world.Get(team.League);

        // Players, the running season counts too
        var players = archive.GetClubPlayers(team);
        players.AddRange(season.Results.AllScorers.Where(s => s.Team.Id == team.Id && s.Matches > 0)
            .Select(s => new ClubPlayerSeason(world.Year, s.Player.Id, s.Player.ShortName, s.Player, s.Matches, s.Goals)));
        var sums = players.GroupBy(p => p.PlayerId).Select(g => (Last: g.OrderByDescending(p => p.Year).First(), Goals: g.Sum(p => p.Goals), Matches: g.Sum(p => p.Matches),
            From: g.Min(p => p.Year), To: g.Max(p => p.Year))).ToList();
        List<ClubPlayerRow> Rank(Func<(ClubPlayerSeason Last, int Goals, int Matches, int From, int To), int> value) => sums.Where(s => value(s) > 0)
            .OrderByDescending(value).ThenBy(s => s.Matches).ThenBy(s => s.Last.Name).Take(PlayerRows)
            .Select((s, i) => new ClubPlayerRow(i + 1, s.Last.Name, value(s).ToString(), $"{Tr.F($"{s.Matches} matches, {s.Goals} goals")}, {GetYears(s.From, s.To)}",
                s.Last.Player?.TeamId == team.Id, s.Last.Player)).ToList();
        Scorers = Rank(s => s.Goals);
        Appearances = Rank(s => s.Matches);

        // Matches in the order in which they were played
        var matches = archive.GetClubMatches(team);
        matches.AddRange(season.Fixtures.SelectMany((round, i) => round.Where(m => m.Home.Id == team.Id || m.Away.Id == team.Id)
            .Select(m => season.Results.GetResult(m.Home, m.Away, i + 1) is { } r ? new ClubMatch(world.Year, new TableMatch(m.Home, m.Away, i + 1, r.HomeGoals, r.AwayGoals, MatchReport.Read(r.Report))) : null))
            .OfType<ClubMatch>());
        matches = matches.OrderBy(m => m.Year).ThenBy(m => m.Match.Matchday).ToList();
        AddMatchRecords(team, matches);
        AddSeasonRecords(team, archive, players);
        AddTransferRecords(team, archive);

        var opponents = ClubStatistics.GetOpponents(team, matches.Select(m => m.Match)).Where(o => o.Played >= MinMatches).ToList();
        static ClubOpponentRow ToRow(OpponentRecord o) => new(o.Team, o.Team.Name, $"{o.Won} - {o.Drawn} - {o.Lost}", $"{o.GoalsFor} : {o.GoalsAgainst}");
        Feared = opponents.Where(o => o.Lost > o.Won).OrderBy(o => o.PointsPerMatch).ThenByDescending(o => o.Played).ThenBy(o => o.GoalsFor - o.GoalsAgainst)
            .Take(OpponentRows).Select(ToRow).ToList();
        Liked = opponents.Where(o => o.Won > o.Lost).OrderByDescending(o => o.PointsPerMatch).ThenByDescending(o => o.Played).ThenByDescending(o => o.GoalsFor - o.GoalsAgainst)
            .Take(OpponentRows).Select(ToRow).ToList();
    }

    private static string GetSeason(int year) => $"{year}/{(year + 1) % 100:00}";
    private static string GetYears(int from, int to) => from == to ? GetSeason(from) : $"{GetSeason(from)} - {GetSeason(to)}";

    private void AddMatchRecords(Team team, List<ClubMatch> matches)
    {
        if (matches.Count == 0) return;
        int GetDifference(ClubMatch m) => m.Match.Home.Id == team.Id ? m.Match.HomeGoals - m.Match.AwayGoals : m.Match.AwayGoals - m.Match.HomeGoals;
        int GetGoals(ClubMatch m) => m.Match.HomeGoals + m.Match.AwayGoals;
        void Add(string name, ClubMatch m) => Records.Add(new ClubRecordRow(name, $"{m.Match.HomeGoals} : {m.Match.AwayGoals}",
            $"{m.Match.Home.Name} - {m.Match.Away.Name}, {GetSeason(m.Year)}"));
        if (matches.OrderByDescending(GetDifference).ThenByDescending(GetGoals).First() is var best && GetDifference(best) > 0) Add(Tr.T("Highest win"), best);
        if (matches.OrderBy(GetDifference).ThenByDescending(GetGoals).First() is var worst && GetDifference(worst) < 0) Add(Tr.T("Highest defeat"), worst);
        if (matches.OrderByDescending(GetGoals).First() is var wild && GetGoals(wild) > 0) Add(Tr.T("Most goals in a match"), wild);
        void AddSeries(string name, SeriesKind kind)
        {
            var series = ClubStatistics.GetSeries(team, matches.Select(m => m.Match), kind);
            if (series.Longest > 1) Records.Add(new ClubRecordRow(name, Tr.F($"{series.Longest} matches"), series.Current == series.Longest ? Tr.T("still going on") : ""));
        }
        AddSeries(Tr.T("Longest time without defeat"), SeriesKind.Unbeaten);
        AddSeries(Tr.T("Most wins in a row"), SeriesKind.Wins);
        // Only known for the matches of the manager
        if (matches.Where(m => m.Match.Home.Id == team.Id && m.Match.Report is { Visitors: > 0, IsGuess: false }).MaxBy(m => m.Match.Report!.Visitors) is { } full)
            Records.Add(new ClubRecordRow(Tr.T("Most visitors"), full.Match.Report!.Visitors.ToString("N0"), $"{full.Match.Home.Name} - {full.Match.Away.Name}, {GetSeason(full.Year)}"));
    }

    private void AddSeasonRecords(Team team, SeasonArchive archive, List<ClubPlayerSeason> players)
    {
        var seasons = archive.GetSeasons(team);
        if (seasons.Where(s => s.League != null).OrderBy(s => s.League!.Tier).ThenBy(s => s.Place).ThenByDescending(s => s.Points).FirstOrDefault() is { } best)
            Records.Add(new ClubRecordRow(Tr.T("Best season"), Tr.F($"Place {best.Place}"), $"{best.LeagueName}, {GetSeason(best.Year)}"));
        if (seasons.MaxBy(s => s.Points) is { Points: > 0 } most)
            Records.Add(new ClubRecordRow(Tr.T("Most points in a season"), most.Points.ToString(), $"{most.LeagueName}, {GetSeason(most.Year)}"));
        if (players.OrderByDescending(p => p.Goals).ThenBy(p => p.Matches).FirstOrDefault() is { Goals: > 0 } scorer)
            Records.Add(new ClubRecordRow(Tr.T("Most goals in a season"), Tr.F($"{scorer.Goals} goals"), $"{scorer.Name}, {GetSeason(scorer.Year)}"));
    }

    private void AddTransferRecords(Team team, SeasonArchive archive)
    {
        var transfers = archive.GetClubTransfers(team);
        void Add(string name, IEnumerable<ClubTransfer> list, Func<ClubTransfer, Team?> getOther)
        {
            if (list.Where(t => t.Fee > 0).MaxBy(t => t.Fee) is { } t)
                Records.Add(new ClubRecordRow(name, FinanceViewModel.FormatMoney(t.Fee), string.Join(", ", new[] { t.PlayerName, getOther(t)?.Name, t.Date.Year.ToString() }.Where(x => !string.IsNullOrEmpty(x)))));
        }
        Add(Tr.T("Most expensive purchase"), transfers.Where(t => t.To?.Id == team.Id), t => t.From);
        Add(Tr.T("Most expensive sale"), transfers.Where(t => t.From?.Id == team.Id), t => t.To);
    }
}
