using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Floodlight.Services;

public class SaveGameService
{
    // Marks a list that holds every skill as it is. Not a player
    private const int CompleteSkills = -1;

    private readonly JsonSerializerOptions _jsonOptions;
    // Everything that has to be written. It is collected first, so the game can go on while the database works
    private List<Action> _queue = new();

    /// <summary>The save that is being written in the background, it never fails.</summary>
    public static Task Running { get; private set; } = Task.CompletedTask;

    // One save after the other: each is copied from the one before
    private static readonly System.Threading.SemaphoreSlim Gate = new(1, 1);

    /// <summary>Runs the whole save as soon as no other one is running. Without another one it starts at once.</summary>
    public static async Task<string?> RunAlone(Func<Task<string?>> save)
    {
        await Gate.WaitAsync();
        try
        {
            return await save();
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Before a save is read or deleted and at the end of the program.</summary>
    public static void WaitForRunning() => Running.Wait();

    public SaveGameService()
    {
        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            MaxDepth = 64
        };
    }

    /// <summary>
    /// Saves the current game world to a save folder.
    /// sourceDb is the database of the running game, so existing data is kept.
    /// progress = null only saves players and teams.
    /// The game world is read before the first real wait, so the caller does not have to wait for the end.
    /// beforeWriting writes the other files. The save is complete even if the program ends after this.
    /// </summary>
    public async Task<bool> SaveGameAsync(string folderId, GameWorld gameWorld, string sourceDb, GameProgress? progress = null, Action? beforeWriting = null)
    {
        try
        {
            await Running;
            _queue = new();
            string saveFolder = PathService.GetSaveFolderPath(folderId);
            // Copy the current game database, unless we save into the running save
            string targetDb = Path.Combine(saveFolder, "floodlight.db");
            bool isRunningSave = string.Equals(Path.GetFullPath(sourceDb), Path.GetFullPath(targetDb), StringComparison.OrdinalIgnoreCase);
            // Deleted by the player while this save was waiting
            if (!File.Exists(sourceDb)) return false;
            Directory.CreateDirectory(saveFolder);
            if (!isRunningSave) CopyDatabase(sourceDb, targetDb);
        
            // Update the copied database with current in-memory data
            using var context = new GameDbContext(targetDb);
            // All or nothing: a failed save must not leave half a season behind
            using var transaction = await context.Database.BeginTransactionAsync();
        
            WritePlayers(context, gameWorld);
            WriteTeams(context, gameWorld);
        
            if (progress != null)
                await WriteProgress(context, gameWorld, progress);
        
            // The game can already be further when everything is written
            var (seasons, cups, start) = (gameWorld.FinishedSeasons.ToList(), gameWorld.FinishedCups.ToList(), gameWorld.PreSeasonStartDate);
            var queue = _queue;
            beforeWriting?.Invoke();
            var write = Task.Run(() =>
            {
                foreach (var step in queue) step();
                context.SaveChanges();
                transaction.Commit();
            });
            Running = write.ContinueWith(_ => { }, TaskScheduler.Default);
            await write;
            // Written, the next save only needs what comes after it
            if (progress != null)
            {
                gameWorld.FinishedSeasons.RemoveAll(seasons.Contains);
                gameWorld.FinishedCups.RemoveAll(cups.Contains);
                gameWorld.Transfers.RemoveAll(t => t.Date < start);
            }
        
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving game: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Runs one prepared statement per row. EF would track every object, which takes seconds
    /// with 15,000 players and 11,000 matches.
    /// </summary>
    private void WriteRows<T>(GameDbContext context, string sql, IEnumerable<T> rows, Func<T, object?[]> getValues)
    {
        var all = rows.Select(getValues).ToList();
        _queue.Add(() => WriteRows(context, sql, all));
    }

    private static void WriteRows(GameDbContext context, string sql, List<object?[]> rows)
    {
        using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;

        foreach (var values in rows)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (command.Parameters.Count == i)
                {
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = $"@p{i}";
                    command.Parameters.Add(parameter);
                }
                command.Parameters[i].Value = values[i] ?? DBNull.Value;
            }
            command.ExecuteNonQuery();
        }
    }

    private void WritePlayers(GameDbContext context, GameWorld gameWorld)
    {
        var saved = context.Players.Select(p => new { p.Id, p.TeamId }).ToDictionary(p => p.Id, p => p.TeamId);

        // Generated since the last save
        context.Players.AddRange(gameWorld.Players.Values.Where(p => !saved.ContainsKey(p.Id)));
        context.SaveChanges();
        context.ChangeTracker.Clear();

        WriteRows(context, """
            UPDATE Players SET Form = @p1, Motivation = @p2, Condition = @p3, Freshness = @p4, InjuryDaysRemaining = @p5,
                WageEur = @p6, ContractValidUntil = @p7, TeamId = @p8, MainSkill = @p9, ClubJerseyNumber = @p10,
                Position = @p11, SidePosition = @p12
            WHERE Id = @p0
            """, gameWorld.Players.Values, p =>
            [p.Id, p.Form, p.Motivation, p.Condition, p.Freshness, p.InjuryDaysRemaining,
             p.WageEur, p.ContractValidUntil, p.TeamId, p.MainSkill, p.ClubJerseyNumber, (int)p.Position, (int?)p.SidePosition]);

        // Retired or released. Teams that are not loaded keep their players
        var gone = saved.Where(p => p.Value.HasValue && gameWorld.Teams.ContainsKey(p.Value.Value)
                                    && !gameWorld.Players.ContainsKey(p.Key)).Select(p => p.Key);
        WriteRows(context, "UPDATE Players SET TeamId = NULL WHERE Id = @p0", gone, id => [id]);
    }

    private void WriteTeams(GameDbContext context, GameWorld gameWorld) =>
        WriteRows(context, "UPDATE Teams SET TransferBudgetEur = @p1, ClubWorthEur = @p2, LeagueId = @p3, Name = @p4 WHERE Id = @p0",
            gameWorld.Teams.Values, t => [t.Id, t.TransferBudgetEur, t.ClubWorthEur, t.LeagueId, t.Name]);

    /// <summary>
    /// Replaces the saved progress of the running season in all leagues and closes the seasons before it.
    /// </summary>
    private async Task WriteProgress(GameDbContext context, GameWorld gameWorld, GameProgress progress)
    {
        UpdateSchema(context);
        // EF migrations do not work in this project, so the table is created with raw SQL
        await context.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS GameStates (
                Id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                SeasonId            INTEGER NOT NULL,
                CurrentDate         TEXT NOT NULL,
                ScheduledEventsJson TEXT NOT NULL,
                EventUsageJson      TEXT NOT NULL,
                TrainingPlanJson    TEXT NOT NULL,
                PlayerSkillsJson    TEXT NOT NULL
            )");

        var state = await context.GameStates.FirstOrDefaultAsync();
        // The season of the player is known by its id, the season simulation may have made others for the same year
        var mySeason = state != null ? await context.Seasons.FindAsync(state.SeasonId) : null;
        if (state == null)
        {
            state = new GameState();
            context.GameStates.Add(state);
        }

        async Task<Season> GetSeason(int leagueId, int year)
        {
            if (mySeason?.LeagueId == leagueId && mySeason.Year == year) return mySeason;

            var season = leagueId == progress.League.Id
                ? null
                : await context.Seasons.FirstOrDefaultAsync(s => s.LeagueId == leagueId && s.Year == year);
            if (season == null)
            {
                season = new Season { LeagueId = leagueId, Year = year };
                context.Seasons.Add(season);
                // Fixtures and statistics need the real id
                await context.SaveChangesAsync();
            }
            return season;
        }

        void DeleteDetails(int seasonId)
        {
            _queue.Add(() => context.MatchRecords.Where(m => m.SeasonId == seasonId).ExecuteDelete());
            _queue.Add(() => context.SeasonPlayerStats.Where(s => s.SeasonId == seasonId).ExecuteDelete());
        }

        // Tables and player statistics stay, results only for the league of the player
        foreach (var finished in gameWorld.FinishedSeasons)
        {
            var closed = await GetSeason(finished.League.Id, finished.Year);
            DeleteDetails(closed.Id);
            _queue.Add(() => context.LeagueTableRecords.Where(t => t.SeasonId == closed.Id).ExecuteDelete());
            closed.IsFinished = true;
            WriteTable(context, closed.Id, finished.Table);
            WriteStats(context, closed.Id, finished.TopScorers);
            if (finished.League.Id == progress.League.Id || finished.Table.Any(e => e.Team.Id == progress.TeamId))
                WriteMatches(context, closed.Id, finished.Season);
        }

        foreach (var league in progress.World.Leagues)
        {
            var season = await GetSeason(league.League.Id, progress.World.Year);
            DeleteDetails(season.Id);
            season.CurrentMatchday = league.Results.LastMatchday + 1;
            WriteMatches(context, season.Id, league);
            WriteStats(context, season.Id, league.Results.AllScorers);
            if (league.League.Id == progress.League.Id) state.SeasonId = season.Id;
        }

        await WriteCups(context, gameWorld, progress.World);
        await WriteBans(context, gameWorld);
        await WriteAccounts(context, progress.World);
        WriteTransfers(context, gameWorld);
        WriteTerms(context, gameWorld);

        state.CurrentDate = gameWorld.CurrentDate;
        state.ScheduledEventsJson = JsonSerializer.Serialize(gameWorld.ScheduledEvents);
        state.EventUsageJson = JsonSerializer.Serialize(gameWorld.EventLog.UsageCounts);
        state.TrainingPlanJson = JsonSerializer.Serialize(progress.TrainingPlan);
        state.PlayerSkillsJson = JsonSerializer.Serialize(gameWorld.Players.Values.SelectMany(p => p.Skills)
            .Append(new PlayerSkill { PlayerId = CompleteSkills }));
    }

    /// <summary>Replaces the cups of the running season and closes those before it.</summary>
    private async Task WriteCups(GameDbContext context, GameWorld gameWorld, WorldSeason world)
    {
        await context.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS CupRecords (
                Id    INTEGER NOT NULL CONSTRAINT PK_CupRecords PRIMARY KEY AUTOINCREMENT,
                Year  INTEGER NOT NULL,
                CupId TEXT NOT NULL,
                Json  TEXT NOT NULL
            )");

        // All matches stay, but only the best scorers
        var finished = gameWorld.FinishedCups.Select(c => new Cup
        {
            Id = c.Id, Name = c.Name, Year = c.Year, CountryCode = c.CountryCode, IsMain = c.IsMain, IsSupercup = c.IsSupercup,
            WinnerId = c.WinnerId, Rounds = c.Rounds, Tiers = c.Tiers,
            PlayerStats = c.PlayerStats.Where(s => s.Goals > 0).OrderByDescending(s => s.Goals).Take(20).ToList()
        });
        var cups = finished.Concat(world.Cups).ToList();
        var years = cups.Select(c => c.Year).Distinct().ToList();
        _queue.Add(() => context.CupRecords.Where(c => years.Contains(c.Year)).ExecuteDelete());
        WriteRows(context, "INSERT INTO CupRecords (Year, CupId, Json) VALUES (@p0, @p1, @p2)",
            cups, c => [c.Year, c.Id, JsonSerializer.Serialize(c)]);
    }

    private async Task WriteBans(GameDbContext context, GameWorld gameWorld)
    {
        await context.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS PlayerBans (
                Id          INTEGER NOT NULL CONSTRAINT PK_PlayerBans PRIMARY KEY AUTOINCREMENT,
                PlayerId    INTEGER NOT NULL,
                Competition TEXT NOT NULL,
                YellowCards INTEGER NOT NULL,
                Matches     INTEGER NOT NULL
            )");
        _queue.Add(() => context.PlayerBans.ExecuteDelete());
        WriteRows(context, "INSERT INTO PlayerBans (PlayerId, Competition, YellowCards, Matches) VALUES (@p0, @p1, @p2, @p3)",
            gameWorld.Players.Values.SelectMany(p => p.Bans.Select(b => (p.Id, Ban: b))),
            b => [b.Id, b.Ban.Competition, b.Ban.YellowCards, b.Ban.Matches]);
    }

    private async Task WriteAccounts(GameDbContext context, WorldSeason world)
    {
        await context.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ClubAccounts (
                Id          INTEGER NOT NULL CONSTRAINT PK_ClubAccounts PRIMARY KEY AUTOINCREMENT,
                TeamId      INTEGER NOT NULL,
                Category    INTEGER NOT NULL,
                Amount      INTEGER NOT NULL,
                BookedUntil TEXT NOT NULL
            )");
        _queue.Add(() => context.ClubAccounts.ExecuteDelete());
        WriteRows(context, "INSERT INTO ClubAccounts (TeamId, Category, Amount, BookedUntil) VALUES (@p0, @p1, @p2, @p3)",
            world.Finances.Accounts, a => [a.TeamId, (int)a.Category, a.Amount, a.BookedUntil]);
    }

    private static void LoadAccounts(GameDbContext context, GameWorld gameWorld, WorldSeason world)
    {
        // Saves from before the finances: everybody gets a contract, the money starts today
        bool hasTable = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'ClubAccounts'")
            .Single() > 0;
        if (hasTable)
            foreach (var account in context.ClubAccounts.AsNoTracking()) world.Finances.Restore(account);
        else
            world.Finances.Start(gameWorld.CurrentDate);
        PlayerMarket.Initialize(gameWorld.Leagues.Values.Concat(gameWorld.SideLeagues.Values).SelectMany(l => l.Teams), gameWorld.CurrentDate, Random.Shared);
    }

    /// <summary>Adds everything that is newer than the save.</summary>
    private static void UpdateSchema(GameDbContext context)
    {
        bool hasCleanSheets = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_table_info('SeasonPlayerStats') WHERE name = 'CleanSheets'")
            .Single() > 0;
        if (!hasCleanSheets)
            context.Database.ExecuteSqlRaw("ALTER TABLE SeasonPlayerStats ADD COLUMN CleanSheets INTEGER NOT NULL DEFAULT 0");
        if (!MatchReports.HasColumn(context)) context.Database.ExecuteSqlRaw("ALTER TABLE MatchRecords ADD COLUMN Report TEXT NULL");
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS TransferRecords (
                Id         INTEGER NOT NULL CONSTRAINT PK_TransferRecords PRIMARY KEY AUTOINCREMENT,
                Date       TEXT NOT NULL,
                PlayerId   INTEGER NOT NULL,
                FromTeamId INTEGER NULL,
                ToTeamId   INTEGER NOT NULL,
                Fee        INTEGER NOT NULL,
                Kind       INTEGER NOT NULL
            )");
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS PlayerTerms (
                Id       INTEGER NOT NULL CONSTRAINT PK_PlayerTerms PRIMARY KEY AUTOINCREMENT,
                PlayerId INTEGER NOT NULL,
                Json     TEXT NOT NULL
            )");
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS TransferStates (
                Id   INTEGER NOT NULL CONSTRAINT PK_TransferStates PRIMARY KEY AUTOINCREMENT,
                Json TEXT NOT NULL
            )");
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS HumorStates (
                Id   INTEGER NOT NULL CONSTRAINT PK_HumorStates PRIMARY KEY AUTOINCREMENT,
                Json TEXT NOT NULL
            )");
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS YouthStates (
                Id   INTEGER NOT NULL CONSTRAINT PK_YouthStates PRIMARY KEY AUTOINCREMENT,
                Json TEXT NOT NULL
            )");
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS ClubStadiums (
                Id   INTEGER NOT NULL CONSTRAINT PK_ClubStadiums PRIMARY KEY AUTOINCREMENT,
                Json TEXT NOT NULL
            )");
    }

    private void WriteTransfers(GameDbContext context, GameWorld gameWorld)
    {
        if (gameWorld.Transfers.Count == 0) return;
        // The transfers of older seasons are already in the save
        var first = gameWorld.Transfers.Min(t => t.Date);
        _queue.Add(() => context.TransferRecords.Where(t => t.Date >= first).ExecuteDelete());
        WriteRows(context, "INSERT INTO TransferRecords (Date, PlayerId, FromTeamId, ToTeamId, Fee, Kind) VALUES (@p0, @p1, @p2, @p3, @p4, @p5)",
            gameWorld.Transfers, t => [t.Date, t.Player.Id, t.From?.Id, t.To.Id, t.Fee, (int)t.Kind]);
    }

    private void WriteTerms(GameDbContext context, GameWorld gameWorld)
    {
        _queue.Add(() => context.PlayerTerms.ExecuteDelete());
        WriteRows(context, "INSERT INTO PlayerTerms (PlayerId, Json) VALUES (@p0, @p1)",
            gameWorld.Players.Values.Where(p => !p.Terms.IsEmpty), p => [p.Id, JsonSerializer.Serialize(p.Terms)]);
        gameWorld.TransferState.Reputations = gameWorld.Teams.Values.Where(t => t.Reputation > 0).ToDictionary(t => t.Id, t => t.Reputation);
        gameWorld.TransferState.FanBases = gameWorld.Teams.Values.Where(t => t.FanBase > 0).ToDictionary(t => t.Id, t => t.FanBase);
        gameWorld.TransferState.SetPieces = gameWorld.Players.Values.Where(p => !p.SetPieces.IsEmpty).ToDictionary(p => p.Id, p => p.SetPieces);
        gameWorld.TransferState.LearnedPositions = gameWorld.Players.Values.Where(p => p.PositionProgress.Count > 0).ToDictionary(p => p.Id, p => p.PositionProgress);
        gameWorld.TransferState.PositionMatches = gameWorld.Players.Values.Where(p => p.PositionMatches.Count > 0).ToDictionary(p => p.Id, p => p.PositionMatches);
        _queue.Add(() => context.TransferStates.ExecuteDelete());
        WriteRows(context, "INSERT INTO TransferStates (Json) VALUES (@p0)", [gameWorld.TransferState], s => [JsonSerializer.Serialize(s)]);
        _queue.Add(() => context.HumorStates.ExecuteDelete());
        WriteRows(context, "INSERT INTO HumorStates (Json) VALUES (@p0)", [gameWorld.HumorState], s => [JsonSerializer.Serialize(s)]);
        _queue.Add(() => context.YouthStates.ExecuteDelete());
        if (gameWorld.Youth != null)
            WriteRows(context, "INSERT INTO YouthStates (Json) VALUES (@p0)", [gameWorld.Youth], s => [JsonSerializer.Serialize(s)]);
        _queue.Add(() => context.ClubStadiums.ExecuteDelete());
        if (gameWorld.HomeGround != null)
            WriteRows(context, "INSERT INTO ClubStadiums (Json) VALUES (@p0)", [gameWorld.HomeGround], s => [JsonSerializer.Serialize(s)]);
    }

    private static void LoadTerms(GameDbContext context, GameWorld gameWorld)
    {
        foreach (var record in context.PlayerTerms.AsNoTracking())
            if (gameWorld.Players.TryGetValue(record.PlayerId, out var player))
                player.Terms = JsonSerializer.Deserialize<PlayerTerms>(record.Json)!;
        if (context.TransferStates.AsNoTracking().FirstOrDefault() is { } state)
            gameWorld.TransferState = JsonSerializer.Deserialize<TransferState>(state.Json)!;
        LicenceService.ApplyDeductions(gameWorld);
        foreach (var (id, reputation) in gameWorld.TransferState.Reputations)
            if (gameWorld.Teams.TryGetValue(id, out var team)) team.Reputation = reputation;
        foreach (var (id, fans) in gameWorld.TransferState.FanBases)
            if (gameWorld.Teams.TryGetValue(id, out var team)) team.FanBase = fans;
        foreach (var (id, record) in gameWorld.TransferState.SetPieces)
            if (gameWorld.Players.TryGetValue(id, out var player)) player.SetPieces = record;
        foreach (var (id, positions) in gameWorld.TransferState.LearnedPositions)
            if (gameWorld.Players.TryGetValue(id, out var player)) player.PositionProgress = positions;
        foreach (var (id, matches) in gameWorld.TransferState.PositionMatches)
            if (gameWorld.Players.TryGetValue(id, out var player)) player.PositionMatches = matches;
        if (context.HumorStates.AsNoTracking().FirstOrDefault() is { } humor)
            gameWorld.HumorState = JsonSerializer.Deserialize<HumorState>(humor.Json)!;
        if (context.YouthStates.AsNoTracking().FirstOrDefault() is { } youth)
            gameWorld.Youth = JsonSerializer.Deserialize<YouthState>(youth.Json);
        if (context.ClubStadiums.AsNoTracking().FirstOrDefault() is { } stadium)
            gameWorld.HomeGround = JsonSerializer.Deserialize<ClubStadium>(stadium.Json);
    }

    private static void LoadTransfers(GameDbContext context, GameWorld gameWorld)
    {
        foreach (var record in context.TransferRecords.AsNoTracking().Where(t => t.Date >= gameWorld.PreSeasonStartDate).OrderBy(t => t.Id))
        {
            // Retired players are not in the game world any more
            if (!gameWorld.Players.TryGetValue(record.PlayerId, out var player)) continue;
            gameWorld.Transfers.Add(new Transfer(record.Date, player,
                record.FromTeamId is { } from ? gameWorld.Teams.GetValueOrDefault(from) : null,
                gameWorld.Teams[record.ToTeamId], record.Fee, record.Kind));
        }
    }

    private static void LoadBans(GameDbContext context, GameWorld gameWorld)
    {
        // Saves from before the cards do not have the table
        bool hasTable = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'PlayerBans'")
            .Single() > 0;
        if (!hasTable) return;
        foreach (var ban in context.PlayerBans.AsNoTracking().OrderBy(b => b.Id))
            if (gameWorld.Players.TryGetValue(ban.PlayerId, out var player)) player.Bans.Add(ban);
    }

    private static List<Cup> LoadCups(GameDbContext context, int year)
    {
        // Saves from before the cups do not have the table, their season goes on without cups
        bool hasTable = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'CupRecords'")
            .Single() > 0;
        return hasTable
            ? context.CupRecords.AsNoTracking().Where(c => c.Year == year).OrderBy(c => c.Id).ToList()
                .Select(c => JsonSerializer.Deserialize<Cup>(c.Json)!).ToList()
            : new();
    }

    private void WriteMatches(GameDbContext context, int seasonId, LeagueSeason season)
    {
        var rows = season.Fixtures.SelectMany((matches, index) => matches
            .Select(m => (m.Home, m.Away, Matchday: index + 1, Result: season.Results.GetResult(m.Home, m.Away, index + 1))));
        WriteRows(context, """
            INSERT INTO MatchRecords (SeasonId, Matchday, HomeTeamId, AwayTeamId, HomeGoals, AwayGoals, IsPlayed,
                HomeShots, AwayShots, HomeShotsOnTarget, AwayShotsOnTarget, HomePossession, AwayPossession, Report)
            VALUES (@p0, @p1, @p2, @p3, @p4, @p5, @p6, 0, 0, 0, 0, 0, 0, @p7)
            """, rows, m =>
            [seasonId, m.Matchday, m.Home.Id, m.Away.Id, m.Result?.HomeGoals ?? 0, m.Result?.AwayGoals ?? 0, m.Result != null, m.Result?.Report]);
    }

    private void WriteStats(GameDbContext context, int seasonId, IEnumerable<TopScorerEntry> stats) =>
        WriteRows(context, """
            INSERT INTO SeasonPlayerStats (SeasonId, PlayerId, TeamId, MatchesPlayed, MinutesPlayed, Goals, Assists,
                YellowCards, RedCards, MatchRatingSum, MatchRatingCount, CleanSheets)
            VALUES (@p0, @p1, @p2, @p3, 0, @p4, @p5, @p8, @p9, @p6, @p7, @p10)
            """, stats, s =>
            [seasonId, s.Player.Id, s.Team.Id, s.Matches, s.Goals, s.Assists, s.RatingSum, s.RatingCount,
             s.YellowCards, s.RedCards, s.CleanSheets]);

    private void WriteTable(GameDbContext context, int seasonId, IEnumerable<LeagueTableEntry> table) =>
        WriteRows(context, """
            INSERT INTO LeagueTableRecords (SeasonId, TeamId, Played, Won, Drawn, Lost, GoalsFor, GoalsAgainst, Points)
            VALUES (@p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8)
            """, table, e =>
            [seasonId, e.Team.Id, e.Played, e.Won, e.Drawn, e.Lost, e.GoalsFor, e.GoalsAgainst, e.Points]);

    /// <summary>
    /// Puts the saved progress into the freshly loaded game world and the league tables.
    /// Returns null if the save has no progress yet, i.e. the season starts from the beginning.
    /// </summary>
    public GameProgress? LoadProgress(string dbPath, GameWorld gameWorld, League league)
    {
        using var context = new GameDbContext(dbPath);

        // Saves from before this feature do not have the table
        bool hasTable = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'GameStates'")
            .Single() > 0;
        var state = hasTable ? context.GameStates.AsNoTracking().FirstOrDefault() : null;
        if (state == null) return null;
        UpdateSchema(context);

        gameWorld.CurrentDate = state.CurrentDate;
        gameWorld.ScheduledEvents =
            JsonSerializer.Deserialize<List<CalendarEventInstance>>(state.ScheduledEventsJson) ?? new();
        gameWorld.EventLog.UsageCounts =
            JsonSerializer.Deserialize<Dictionary<string, int>>(state.EventUsageJson) ?? new();

        var skills = JsonSerializer.Deserialize<List<PlayerSkill>>(state.PlayerSkillsJson) ?? new();
        bool isComplete = skills.Any(s => s.PlayerId == CompleteSkills);
        foreach (var saved in skills)
        {
            if (!gameWorld.Players.TryGetValue(saved.PlayerId, out var player)) continue;

            var skill = player.Skills.FirstOrDefault(s => s.Type == saved.Type);
            if (skill == null)
            {
                player.Skills.Add(saved);
                continue;
            }
            // Age and training can also take a level away. Older saves can hold a lower one by mistake,
            // because the skills from the database were not loaded back then
            skill.Level = isComplete ? saved.Level : Math.Max(skill.Level, saved.Level);
            skill.Progress = saved.Progress;
        }

        var mySeason = context.Seasons.AsNoTracking().Single(season => season.Id == state.SeasonId);
        gameWorld.SetSeason(mySeason.Year);
        LoadBans(context, gameWorld);

        var world = new WorldSeason(mySeason.Year, gameWorld.Teams, LoadCups(context, mySeason.Year)) { Ties = gameWorld.Ties };
        var seasonIds = context.Seasons.AsNoTracking().Where(season => season.Year == mySeason.Year).ToList()
            .GroupBy(season => season.LeagueId).ToDictionary(g => g.Key, g => g.First().Id);
        seasonIds[league.Id] = mySeason.Id;
        var ids = seasonIds.Values.ToList();

        var matches = context.MatchRecords.AsNoTracking().Where(m => ids.Contains(m.SeasonId))
            .OrderBy(m => m.Matchday).ThenBy(m => m.Id).ToList().ToLookup(m => m.SeasonId);
        var reports = MatchReports.Read(context, ids);
        var stats = context.SeasonPlayerStats.AsNoTracking().Where(stat => ids.Contains(stat.SeasonId))
            .ToList().ToLookup(stat => stat.SeasonId);

        foreach (var entry in gameWorld.Leagues.Values)
        {
            entry.InitializeTable();
            seasonIds.TryGetValue(entry.Id, out int seasonId);
            // No fixtures yet: Add draws new ones
            if (!matches[seasonId].Any())
            {
                world.Add(entry);
                continue;
            }

            var results = new SeasonResults();
            var fixtures = new List<(Team Home, Team Away)[]>();
            foreach (var round in matches[seasonId].GroupBy(m => m.Matchday))
            {
                fixtures.Add(round.Select(m => (gameWorld.Teams[m.HomeTeamId], gameWorld.Teams[m.AwayTeamId])).ToArray());
                foreach (var match in round.Where(m => m.IsPlayed))
                {
                    match.Report = reports.GetValueOrDefault(match.Id);
                    results.Restore(match);
                    // The table always follows from the results, so it is not stored twice
                    entry.Table.ProcessMatch(gameWorld.Teams[match.HomeTeamId], gameWorld.Teams[match.AwayTeamId],
                        match.HomeGoals, match.AwayGoals);
                }
            }
            foreach (var stat in stats[seasonId])
            {
                if (!gameWorld.Players.TryGetValue(stat.PlayerId, out var player)) continue;
                results.Restore(new TopScorerEntry
                {
                    Player = player, Team = gameWorld.Teams[stat.TeamId], Goals = stat.Goals, Assists = stat.Assists,
                    Matches = stat.MatchesPlayed, RatingSum = stat.MatchRatingSum, RatingCount = stat.MatchRatingCount,
                    YellowCards = stat.YellowCards, RedCards = stat.RedCards, CleanSheets = stat.CleanSheets
                });
            }
            world.Add(entry, fixtures, results);
        }
        LoadAccounts(context, gameWorld, world);
        LoadTransfers(context, gameWorld);
        foreach (var season in world.Leagues) season.RestoreSplit();
        LoadTerms(context, gameWorld);

        return new GameProgress
        {
            League = league,
            World = world,
            TrainingPlan = JsonSerializer.Deserialize<TrainingPlan?>(state.TrainingPlanJson)
        };
    }

    /// <summary>
    /// Copies a database via the SQLite backup API.
    /// The databases use WAL mode, so a plain file copy could miss recent changes.
    /// </summary>
    private static void CopyDatabase(string sourceDb, string targetDb)
    {
        var sourceBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = sourceDb,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        };
        var targetBuilder = new SqliteConnectionStringBuilder { DataSource = targetDb, Pooling = false };

        using var source = new SqliteConnection(sourceBuilder.ToString());
        using var target = new SqliteConnection(targetBuilder.ToString());
        source.Open();
        target.Open();
        source.BackupDatabase(target);
    }

    /// <summary>
    /// Loads a saved game from a folder
    /// </summary>
    public async Task<GameWorld> LoadGameAsync(string saveName)
    {
        string saveFolder = PathService.GetSaveFolderPath(saveName);
        string saveDb = Path.Combine(saveFolder, "floodlight.db");
    
        if (!File.Exists(saveDb)) return null;
    
        // Load directly from save database
        var dataProvider = new DbDataProvider(saveDb);
        return await dataProvider.LoadGameWorldAsync();
    }

    /// <summary>
    /// Gets list of all saved games
    /// </summary>
    public List<string> GetSavedGames()
    {
        if (!Directory.Exists(PathService.SavesRootPath))
            return new List<string>();
    
        return Directory.GetDirectories(PathService.SavesRootPath)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToList();  // ← .ToList() instead of .ToArray()
    }

    /// <summary>
    /// Deletes a saved game
    /// </summary>
    public bool DeleteSave(string saveName)
    {
        try
        {
            string saveFolder = PathService.GetSaveFolderPath(saveName);
            
            if (Directory.Exists(saveFolder))
                Directory.Delete(saveFolder, true);
            
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error deleting save: {ex.Message}");
            return false;
        }
    }
}