using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Services;

/// <summary>Scorer of an older season. Player is null if he is not in the game any more.</summary>
public record ArchivedPlayer(string Name, string TeamName, int TeamId, Player? Player, int Matches, int Goals, int Assists,
    int CleanSheets, int YellowCards, int RedCards, double? Rating);

public record ArchivedMatch(int Matchday, Team Home, Team Away, int HomeGoals, int AwayGoals, string? Report = null);

/// <summary>The column with the reports is not part of the EF model, because the start databases do not have it.</summary>
public static class MatchReports
{
    private record Row(int Id, string Report);

    public static bool HasColumn(GameDbContext context) => context.Database
        .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_table_info('MatchRecords') WHERE name = 'Report'").Single() > 0;

    /// <summary>Text of all reports by the id of the match.</summary>
    public static Dictionary<int, string> Read(GameDbContext context, IEnumerable<int> seasonIds, int? teamId = null) => !HasColumn(context) ? new()
        : context.Database.SqlQueryRaw<Row>($"SELECT Id, Report FROM MatchRecords WHERE Report IS NOT NULL AND SeasonId IN ({string.Join(",", seasonIds)})"
                + (teamId is { } id ? $" AND (HomeTeamId = {id} OR AwayTeamId = {id})" : ""))
            .ToList().ToDictionary(r => r.Id, r => r.Report);
}

/// <summary>Final place of a club.</summary>
public record ClubSeason(int Year, string LeagueName, int Place, League? League = null, int Points = 0);

/// <summary>League match of a club, also of older seasons.</summary>
public record ClubMatch(int Year, TableMatch Match);

/// <summary>League season of a player for a club. Player is null if he is not in the game any more.</summary>
public record ClubPlayerSeason(int Year, int PlayerId, string Name, Player? Player, int Matches, int Goals);

/// <summary>Transfer from or to a club.</summary>
public record ClubTransfer(DateTime Date, string PlayerName, Team? From, Team? To, long Fee);

/// <summary>One season of a player in one league.</summary>
public record CareerSeason(int Year, string TeamName, string LeagueName, int Matches, int Goals, int Assists, int CleanSheets,
    int YellowCards, int RedCards, double? Rating);

/// <summary>
/// Finished seasons: from the running save, and from memory for those that are not saved yet.
/// </summary>
public class SeasonArchive
{
    private readonly GameWorld _gameWorld;
    private readonly SaveFolderService _saveFolderService;

    public SeasonArchive(GameWorld gameWorld, SaveFolderService saveFolderService)
    {
        _gameWorld = gameWorld;
        _saveFolderService = saveFolderService;
    }

    /// <summary>Null without a save or before the first one.</summary>
    private GameDbContext? Open()
    {
        string? folder = _saveFolderService.GetCurrentSaveFolder();
        string path = folder != null ? Path.Combine(folder, "floodlight.db") : "";
        if (!File.Exists(path)) return null;

        var context = new GameDbContext(path);
        if (HasTable(context, "GameStates") && HasTable(context, "TransferRecords")) return context;
        context.Dispose();
        return null;
    }

    private static bool HasTable(GameDbContext context, string name) => context.Database
        .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = {0}", name).Single() > 0;

    private FinishedLeagueSeason? GetUnsaved(int year, League league) =>
        _gameWorld.FinishedSeasons.LastOrDefault(s => s.Year == year && s.League.Id == league.Id);

    // The season simulation of the main menu can have made more than one for the same year
    private static int GetSeasonId(GameDbContext context, int year, int leagueId) => context.LeagueTableRecords.AsNoTracking()
        .Where(t => t.Season.Year == year && t.Season.LeagueId == leagueId).Select(t => t.SeasonId)
        .OrderByDescending(id => id).FirstOrDefault();

    /// <summary>Years in which the finished seasons began, the last one first.</summary>
    public List<int> GetYears()
    {
        using var context = Open();
        var years = context?.Seasons.AsNoTracking().Where(s => s.IsFinished).Select(s => s.Year).Distinct().ToList() ?? [];
        return years.Concat(_gameWorld.FinishedSeasons.Select(s => s.Year)).Where(y => y < _gameWorld.PreSeasonStartDate.Year)
            .Distinct().OrderByDescending(y => y).ToList();
    }

    public List<LeagueTableEntry> GetTable(int year, League league)
    {
        if (GetUnsaved(year, league) is { } unsaved) return unsaved.Table;
        using var context = Open();
        if (context == null) return [];
        int seasonId = GetSeasonId(context, year, league.Id);
        // Written in the order of the table
        return context.LeagueTableRecords.AsNoTracking().Where(t => t.SeasonId == seasonId).OrderBy(t => t.Id).ToList()
            .Where(t => _gameWorld.Teams.ContainsKey(t.TeamId))
            .Select((t, index) => new LeagueTableEntry(_gameWorld.Teams[t.TeamId])
            {
                IsInLowerGroup = league.Split is { } split && index >= split.GroupSize,
                Played = t.Played, Won = t.Won, Drawn = t.Drawn, Lost = t.Lost, GoalsFor = t.GoalsFor, GoalsAgainst = t.GoalsAgainst,
                // Halved points are no punishment
                SplitDeduction = league.Split?.HalvePoints == true ? t.Won * 3 + t.Drawn - t.Points : 0,
                Deduction = league.Split?.HalvePoints == true ? 0 : t.Won * 3 + t.Drawn - t.Points
            }).ToList();
    }

    /// <summary>Awards of the league a club played in, null if the season is not known.</summary>
    public (League League, List<SeasonAward> Awards)? GetAwards(int year, Team team)
    {
        if (_gameWorld.FinishedSeasons.LastOrDefault(s => s.Year == year && s.Table.Any(e => e.Team.Id == team.Id)) is { } unsaved)
            return (unsaved.League, SeasonAwards.Create(unsaved));

        using var context = Open();
        int leagueId = context?.LeagueTableRecords.AsNoTracking().Where(t => t.TeamId == team.Id && t.Season.Year == year && t.Season.IsFinished)
            .OrderByDescending(t => t.SeasonId).Select(t => t.Season.LeagueId).FirstOrDefault() ?? 0;
        if (context == null || !_gameWorld.Leagues.TryGetValue(leagueId, out var league)) return null;

        int seasonId = GetSeasonId(context, year, leagueId);
        var stats = context.SeasonPlayerStats.AsNoTracking().Where(s => s.SeasonId == seasonId).ToList()
            .Where(s => _gameWorld.Teams.ContainsKey(s.TeamId)).ToList();
        // Players who have left the game are still in the save
        var gone = stats.Select(s => s.PlayerId).Where(id => !_gameWorld.Players.ContainsKey(id)).ToList();
        var players = context.Players.AsNoTracking().Where(p => gone.Contains(p.Id)).ToDictionary(p => p.Id);
        var entries = stats.Select(s => (Stat: s, Player: _gameWorld.Players.GetValueOrDefault(s.PlayerId) ?? players.GetValueOrDefault(s.PlayerId)))
            .Where(s => s.Player != null).Select(s => new TopScorerEntry
            {
                Player = s.Player!, Team = _gameWorld.Teams[s.Stat.TeamId], Goals = s.Stat.Goals, Assists = s.Stat.Assists,
                Matches = s.Stat.MatchesPlayed, YellowCards = s.Stat.YellowCards, RedCards = s.Stat.RedCards,
                CleanSheets = s.Stat.CleanSheets, RatingSum = s.Stat.MatchRatingSum, RatingCount = s.Stat.MatchRatingCount
            }).ToList();
        var table = GetTable(year, league);
        return table.Count == 0 ? null : (league, SeasonAwards.Create(table, entries));
    }

    public List<ArchivedPlayer> GetPlayers(int year, League league)
    {
        if (GetUnsaved(year, league) is { } unsaved)
            return unsaved.TopScorers.Select(s => new ArchivedPlayer(s.Player.ShortName, s.Team.Name, s.Team.Id, s.Player, s.Matches,
                s.Goals, s.Assists, s.CleanSheets, s.YellowCards, s.RedCards, s.AverageRating)).ToList();

        using var context = Open();
        if (context == null) return [];
        int seasonId = GetSeasonId(context, year, league.Id);
        var stats = context.SeasonPlayerStats.AsNoTracking().Where(s => s.SeasonId == seasonId).ToList();
        var names = GetNames(context, stats.Select(s => s.PlayerId));
        return stats.Select(s => new ArchivedPlayer(names.GetValueOrDefault(s.PlayerId, "?"), GetTeamName(s.TeamId), s.TeamId,
            _gameWorld.Players.GetValueOrDefault(s.PlayerId), s.MatchesPlayed, s.Goals, s.Assists, s.CleanSheets, s.YellowCards,
            s.RedCards, s.MatchRatingCount > 0 ? s.AverageMatchRating : null)).ToList();
    }

    /// <summary>Only saved for the league of the player.</summary>
    public List<ArchivedMatch> GetMatches(int year, League league)
    {
        if (GetUnsaved(year, league)?.Season is { } season)
            return season.Fixtures.SelectMany((round, i) => round.Select(m => (m, Result: season.Results.GetResult(m.Home, m.Away, i + 1))))
                .Where(m => m.Result != null).Select(m => new ArchivedMatch(m.Result!.Matchday, m.m.Home, m.m.Away,
                    m.Result.HomeGoals, m.Result.AwayGoals, m.Result.Report)).ToList();

        using var context = Open();
        if (context == null) return [];
        int seasonId = GetSeasonId(context, year, league.Id);
        var reports = MatchReports.Read(context, [seasonId]);
        return context.MatchRecords.AsNoTracking().Where(m => m.SeasonId == seasonId && m.IsPlayed).OrderBy(m => m.Matchday).ThenBy(m => m.Id)
            .Select(m => new { m.Id, m.Matchday, m.HomeTeamId, m.AwayTeamId, m.HomeGoals, m.AwayGoals }).ToList()
            .Where(m => _gameWorld.Teams.ContainsKey(m.HomeTeamId) && _gameWorld.Teams.ContainsKey(m.AwayTeamId))
            .Select(m => new ArchivedMatch(m.Matchday, _gameWorld.Teams[m.HomeTeamId], _gameWorld.Teams[m.AwayTeamId], m.HomeGoals, m.AwayGoals, reports.GetValueOrDefault(m.Id)))
            .ToList();
    }

    /// <summary>Final places of a club in the finished seasons, the last one first.</summary>
    public List<ClubSeason> GetSeasons(Team team)
    {
        var seasons = _gameWorld.FinishedSeasons.Where(s => s.Table.Any(e => e.Team.Id == team.Id))
            .Select(s => new ClubSeason(s.Year, s.League.Name, s.Table.FindIndex(e => e.Team.Id == team.Id) + 1, s.League,
                s.Table.First(e => e.Team.Id == team.Id).Points)).ToList();
        using var context = Open();
        if (context != null)
        {
            int current = _gameWorld.PreSeasonStartDate.Year;
            var saved = (from table in context.LeagueTableRecords.AsNoTracking()
                join season in context.Seasons.AsNoTracking() on table.SeasonId equals season.Id
                where table.TeamId == team.Id && season.IsFinished && season.Year < current
                // Written in the order of the table
                select new { season.Year, season.LeagueId, table.Points, Place = context.LeagueTableRecords.Count(t => t.SeasonId == table.SeasonId && t.Id <= table.Id) }).ToList();
            seasons.AddRange(saved.Where(s => seasons.All(o => o.Year != s.Year))
                .Select(s => new ClubSeason(s.Year, _gameWorld.Leagues.GetValueOrDefault(s.LeagueId)?.Name ?? "", s.Place, _gameWorld.Leagues.GetValueOrDefault(s.LeagueId), s.Points)).ToList());
        }
        return seasons.OrderByDescending(s => s.Year).ToList();
    }

    /// <summary>Finished seasons of a club that are not saved yet.</summary>
    private List<FinishedLeagueSeason> GetUnsaved(Team team) => _gameWorld.FinishedSeasons
        .Where(s => s.Year < _gameWorld.PreSeasonStartDate.Year && s.Table.Any(e => e.Team.Id == team.Id)).ToList();

    /// <summary>Saved seasons of a club by their id, without those that are still in memory.</summary>
    private Dictionary<int, int> GetSavedYears(GameDbContext context, Team team, List<FinishedLeagueSeason> unsaved)
    {
        int current = _gameWorld.PreSeasonStartDate.Year;
        return context.LeagueTableRecords.AsNoTracking().Where(t => t.TeamId == team.Id && t.Season.IsFinished && t.Season.Year < current)
            .Select(t => new { t.SeasonId, t.Season.Year }).ToList()
            .Where(t => unsaved.All(s => s.Year != t.Year))
            // The season simulation of the main menu can have made more than one for the same year
            .GroupBy(t => t.Year).ToDictionary(g => g.Max(t => t.SeasonId), g => g.Key);
    }

    /// <summary>League matches of a club in all finished seasons.</summary>
    public List<ClubMatch> GetClubMatches(Team team)
    {
        var unsaved = GetUnsaved(team);
        var matches = unsaved.SelectMany(s => GetMatches(s.Year, s.League).Where(m => m.Home.Id == team.Id || m.Away.Id == team.Id)
            .Select(m => new ClubMatch(s.Year, new TableMatch(m.Home, m.Away, m.Matchday, m.HomeGoals, m.AwayGoals, MatchReport.Read(m.Report))))).ToList();
        using var context = Open();
        if (context == null || GetSavedYears(context, team, unsaved) is not { Count: > 0 } years) return matches;
        var ids = years.Keys.ToList();
        var reports = MatchReports.Read(context, ids, team.Id);
        matches.AddRange(context.MatchRecords.AsNoTracking().Where(m => ids.Contains(m.SeasonId) && m.IsPlayed && (m.HomeTeamId == team.Id || m.AwayTeamId == team.Id))
            .Select(m => new { m.Id, m.SeasonId, m.Matchday, m.HomeTeamId, m.AwayTeamId, m.HomeGoals, m.AwayGoals }).ToList()
            .Where(m => _gameWorld.Teams.ContainsKey(m.HomeTeamId) && _gameWorld.Teams.ContainsKey(m.AwayTeamId))
            .Select(m => new ClubMatch(years[m.SeasonId], new TableMatch(_gameWorld.Teams[m.HomeTeamId], _gameWorld.Teams[m.AwayTeamId], m.Matchday, m.HomeGoals, m.AwayGoals,
                MatchReport.Read(reports.GetValueOrDefault(m.Id))))));
        return matches;
    }

    /// <summary>Everybody who played for a club in the finished seasons, one entry for every season.</summary>
    public List<ClubPlayerSeason> GetClubPlayers(Team team)
    {
        var unsaved = GetUnsaved(team);
        var players = unsaved.SelectMany(s => s.TopScorers.Where(p => p.Team.Id == team.Id && p.Matches > 0)
            .Select(p => new ClubPlayerSeason(s.Year, p.Player.Id, p.Player.ShortName, _gameWorld.Players.GetValueOrDefault(p.Player.Id), p.Matches, p.Goals))).ToList();
        using var context = Open();
        if (context == null || GetSavedYears(context, team, unsaved) is not { Count: > 0 } years) return players;
        var ids = years.Keys.ToList();
        var stats = context.SeasonPlayerStats.AsNoTracking().Where(s => s.TeamId == team.Id && s.MatchesPlayed > 0 && ids.Contains(s.SeasonId))
            .Select(s => new { s.SeasonId, s.PlayerId, s.MatchesPlayed, s.Goals }).ToList();
        var names = GetNames(context, stats.Select(s => s.PlayerId));
        players.AddRange(stats.Select(s => new ClubPlayerSeason(years[s.SeasonId], s.PlayerId, names.GetValueOrDefault(s.PlayerId, "?"),
            _gameWorld.Players.GetValueOrDefault(s.PlayerId), s.MatchesPlayed, s.Goals)));
        return players;
    }

    /// <summary>Sales from and to a club. Those since the last start of the program can be in the list twice.</summary>
    public List<ClubTransfer> GetClubTransfers(Team team)
    {
        var transfers = _gameWorld.Transfers.Where(t => t.Kind == TransferKind.Sale && (t.To.Id == team.Id || t.From?.Id == team.Id))
            .Select(t => new ClubTransfer(t.Date, t.Player.ShortName, t.From, t.To, t.Fee)).ToList();
        using var context = Open();
        if (context == null) return transfers;
        var saved = context.TransferRecords.AsNoTracking().Where(t => t.Kind == TransferKind.Sale && t.Fee > 0 && (t.ToTeamId == team.Id || t.FromTeamId == team.Id)).ToList();
        var names = GetNames(context, saved.Select(t => t.PlayerId));
        transfers.AddRange(saved.Select(t => new ClubTransfer(t.Date, names.GetValueOrDefault(t.PlayerId, "?"),
            t.FromTeamId is { } from ? _gameWorld.Teams.GetValueOrDefault(from) : null, _gameWorld.Teams.GetValueOrDefault(t.ToTeamId), t.Fee)));
        return transfers;
    }

    /// <summary>Cups a club has won in the finished seasons, the last one first.</summary>
    public List<(int Year, string Name)> GetCupWins(Team team)
    {
        var wins = _gameWorld.FinishedCups.Where(c => c.WinnerId == team.Id).Select(c => (c.Year, c.Name)).ToList();
        using var context = Open();
        if (context != null && HasTable(context, "CupRecords"))
        {
            // Only reads the big texts of the cups that were won
            string winner = $"\"WinnerId\":{team.Id},";
            int current = _gameWorld.PreSeasonStartDate.Year;
            wins.AddRange(context.CupRecords.AsNoTracking().Where(c => c.Year < current && c.Json.Contains(winner)).ToList()
                .Select(c => JsonSerializer.Deserialize<Cup>(c.Json)!).Where(c => c.WinnerId == team.Id)
                .Select(c => (c.Year, c.Name)).Where(c => !wins.Contains(c)).ToList());
        }
        return wins.OrderByDescending(w => w.Year).ToList();
    }

    public List<Cup> GetCups(int year)
    {
        var unsaved = _gameWorld.FinishedCups.Where(c => c.Year == year).ToList();
        if (unsaved.Count > 0) return unsaved;
        using var context = Open();
        if (context == null || !HasTable(context, "CupRecords")) return [];
        return context.CupRecords.AsNoTracking().Where(c => c.Year == year).OrderBy(c => c.Id).ToList()
            .Select(c => JsonSerializer.Deserialize<Cup>(c.Json)!).ToList();
    }

    /// <summary>Null if the player has left the game.</summary>
    public Player? FindPlayer(int playerId) => _gameWorld.Players.GetValueOrDefault(playerId);

    /// <summary>Names for the statistics of a cup, also of players who have left the game.</summary>
    public Dictionary<int, string> GetPlayerNames(IEnumerable<int> playerIds)
    {
        var ids = playerIds.ToList();
        if (ids.All(_gameWorld.Players.ContainsKey)) return ids.Distinct().ToDictionary(id => id, id => _gameWorld.Players[id].ShortName);
        using var context = Open();
        return context != null ? GetNames(context, ids) : [];
    }

    private Dictionary<int, string> GetNames(GameDbContext context, IEnumerable<int> playerIds)
    {
        var ids = playerIds.Distinct().ToList();
        var gone = ids.Where(id => !_gameWorld.Players.ContainsKey(id)).ToList();
        var names = context.Players.AsNoTracking().Where(p => gone.Contains(p.Id)).ToList().ToDictionary(p => p.Id, p => p.ShortName);
        foreach (int id in ids)
            if (_gameWorld.Players.TryGetValue(id, out var player)) names[id] = player.ShortName;
        return names;
    }

    private string GetTeamName(int teamId) => _gameWorld.Teams.GetValueOrDefault(teamId)?.Name ?? "?";

    /// <summary>Finished league seasons of a player, the last one first.</summary>
    public List<CareerSeason> GetCareer(Player player)
    {
        var career = new List<CareerSeason>();
        foreach (var season in _gameWorld.FinishedSeasons)
            foreach (var s in season.TopScorers.Where(s => s.Player.Id == player.Id))
                career.Add(new CareerSeason(season.Year, s.Team.Name, season.League.Name, s.Matches, s.Goals, s.Assists, s.CleanSheets,
                    s.YellowCards, s.RedCards, s.AverageRating));

        using var context = Open();
        if (context != null)
        {
            int current = _gameWorld.PreSeasonStartDate.Year;
            var saved = context.SeasonPlayerStats.AsNoTracking().Where(s => s.PlayerId == player.Id && s.Season!.IsFinished && s.Season.Year < current)
                .Select(s => new { Stat = s, s.Season!.Year, s.Season.LeagueId }).ToList();
            career.AddRange(saved.Where(s => career.All(c => c.Year != s.Year)).Select(s => new CareerSeason(s.Year, GetTeamName(s.Stat.TeamId),
                _gameWorld.Leagues.GetValueOrDefault(s.LeagueId)?.Name ?? "", s.Stat.MatchesPlayed, s.Stat.Goals, s.Stat.Assists,
                s.Stat.CleanSheets, s.Stat.YellowCards, s.Stat.RedCards, s.Stat.MatchRatingCount > 0 ? s.Stat.AverageMatchRating : null)).ToList());
        }
        return career.OrderByDescending(c => c.Year).ToList();
    }

    /// <summary>All transfers of a player, the last one first.</summary>
    public List<Transfer> GetTransfers(Player player)
    {
        var transfers = _gameWorld.Transfers.Where(t => t.Player.Id == player.Id).ToList();
        using var context = Open();
        if (context != null)
        {
            var first = transfers.Select(t => t.Date).DefaultIfEmpty(_gameWorld.PreSeasonStartDate).Min();
            transfers.AddRange(context.TransferRecords.AsNoTracking().Where(t => t.PlayerId == player.Id && t.Date < first).ToList()
                .Where(t => _gameWorld.Teams.ContainsKey(t.ToTeamId))
                .Select(t => new Transfer(t.Date, player, t.FromTeamId is { } from ? _gameWorld.Teams.GetValueOrDefault(from) : null,
                    _gameWorld.Teams[t.ToTeamId], t.Fee, t.Kind)));
        }
        return transfers.OrderByDescending(t => t.Date).ToList();
    }
}
