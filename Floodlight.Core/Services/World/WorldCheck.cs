using System.Globalization;
using Floodlight.Core.Data;
using Floodlight.Services;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Services.World;

/// <summary>Repairs = what has been put right. With errors the game cannot start with this database.</summary>
public record WorldCheckResult(List<string> Repairs, List<string> Errors);

/// <summary>
/// Databases come from anybody. Everything that would stop the game is put right here before it starts, or explained if that is not possible.
/// </summary>
public static class WorldCheck
{
    private static readonly string[] NeededTables = ["Countries", "LeagueRules", "Leagues", "Teams", "Players", "PlayerSkill", "LeaguePromotions"];
    private const int SmallestLeague = 4;
    // Below that a few injuries are enough and there is no team
    private const int SmallestSquad = 16;
    private const int UsualSquad = 22;
    private const double MaxSkill = 13;
    private const int MaxTalent = 4;

    /// <summary>Looks at a copy, the database itself stays as it is.</summary>
    public static WorldCheckResult Check(string path)
    {
        string copy = Path.GetTempFileName();
        try
        {
            WorldLibrary.Backup(path, copy);
            return Repair(copy, true);
        }
        catch (SqliteException ex)
        {
            return new([], [Tr.F($"The file is damaged: {ex.Message}")]);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(copy);
        }
    }

    /// <summary>isThorough = also reads everything once like the game does, that takes a moment.</summary>
    public static WorldCheckResult Repair(string path, bool isThorough)
    {
        var result = new WorldCheckResult([], []);
        try
        {
            RepairTables(path, result);
            if (result.Errors.Count == 0) RepairSquads(path, result);
            if (result.Errors.Count == 0 && isThorough) new DbDataProvider(path).LoadGameWorldAsync().GetAwaiter().GetResult();
        }
        catch (SqliteException ex)
        {
            result.Errors.Add(Tr.F($"The file is damaged: {ex.Message}"));
        }
        // Whatever else can be wrong in a foreign file: better a message now than a crash in the game
        catch (Exception ex)
        {
            result.Errors.Add(Tr.F($"The database cannot be read: {ex.InnerException?.Message ?? ex.Message}"));
        }
        SqliteConnection.ClearAllPools();
        return result;
    }

    private static void RepairTables(string path, WorldCheckResult result)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, ForeignKeys = false }.ToString());
        connection.Open();

        string? Read(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        List<string[]> ReadRows(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var rows = new List<string[]>();
            while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? "").ToArray());
            return rows;
        }

        if (Read("PRAGMA quick_check(1)") is { } state && state != "ok")
        {
            result.Errors.Add(Tr.F($"The file is damaged: {state}"));
            return;
        }
        var tables = ReadRows("SELECT name FROM sqlite_master WHERE type = 'table'").Select(r => r[0]).ToHashSet();
        if (NeededTables.Where(t => !tables.Contains(t)).ToList() is { Count: > 0 } missing)
        {
            result.Errors.Add(Tr.F($"Something is missing in the database: {string.Join(", ", missing)}"));
            return;
        }

        using var transaction = connection.BeginTransaction();
        int Change(string sql)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return command.ExecuteNonQuery();
        }
        int start = WorldYear.Read(connection);
        void Add(int count, Func<int, string> text)
        {
            if (count > 0) result.Repairs.Add(text(count));
        }

        // SQLite takes text in a column for numbers, reading it later is an error
        int types = 0;
        foreach (string table in NeededTables)
            foreach (string[] column in ReadRows($"PRAGMA table_info(\"{table}\")"))
            {
                string name = column[1], type = column[2].ToUpperInvariant();
                if (type is "INTEGER" or "REAL" or "TEXT")
                    types += Change($"UPDATE \"{table}\" SET \"{name}\" = CAST(\"{name}\" AS {type}) WHERE \"{name}\" IS NOT NULL AND typeof(\"{name}\") <> '{type.ToLowerInvariant()}'");
            }
        Add(types, n => Tr.F($"{n:N0} values of the wrong kind"));

        // --- What belongs to something that does not exist ---
        Add(Change("UPDATE Players SET TeamId = NULL WHERE TeamId IS NOT NULL AND TeamId NOT IN (SELECT Id FROM Teams)"), n => Tr.F($"{n:N0} players of a club that does not exist"));
        Add(Change("UPDATE Teams SET LeagueId = NULL WHERE LeagueId IS NOT NULL AND LeagueId NOT IN (SELECT Id FROM Leagues)"), n => Tr.F($"{n:N0} clubs in a league that does not exist"));
        Add(Change("DELETE FROM PlayerSkill WHERE PlayerId NOT IN (SELECT Id FROM Players)"), n => Tr.F($"{n:N0} skills without a player"));
        Add(Change("UPDATE Players SET NationalityId = NULL WHERE NationalityId IS NOT NULL AND NationalityId NOT IN (SELECT Id FROM Countries)") +
            Change("UPDATE Leagues SET CountryId = NULL WHERE CountryId IS NOT NULL AND CountryId NOT IN (SELECT Id FROM Countries)"), n => Tr.F($"{n:N0} unknown countries"));

        // --- Impossible values ---
        string In<T>() where T : struct, Enum => string.Join(",", Enum.GetValues<T>().Select(v => Convert.ToInt32(v)));
        int values = Change($"DELETE FROM PlayerSkill WHERE Type NOT IN ({In<SkillType>()}) OR Id NOT IN (SELECT MIN(Id) FROM PlayerSkill GROUP BY PlayerId, Type)");
        values += Change($"UPDATE Players SET Position = {(int)Position.CM} WHERE Position NOT IN ({In<Position>()})");
        foreach (var (column, allowed) in new[]
                 {
                     ("StrongFoot", In<StrongFoot>()), ("SkinColor", In<SkinColor>()), ("HairColor", In<HairColor>()), ("HairStyle", In<HairStyle>()),
                     ("Property1", In<PlayerProperty>()), ("Property2", In<PlayerProperty>()), ("Character1", In<PlayerCharacter>()), ("Character2", In<PlayerCharacter>()),
                     // 4 has no name, but Anstoss 3 uses it
                     ("NationalTeamStatus", "0,1,2,3,4,5")
                 })
            values += Change($"UPDATE Players SET {column} = {allowed.Split(',')[0]} WHERE {column} NOT IN ({allowed})");
        foreach (var (column, low, high) in new[]
                 {
                     ("MainSkill", 1, MaxSkill), ("Talent", 0, MaxTalent), ("Form", 0, PlayerFitness.MaxForm), ("Motivation", 0, 100), ("Condition", 0, 100), ("Freshness", 0, 100),
                     ("InjuryDaysRemaining", 0, 1000), ("ValueEur", 0, 1e10), ("WageEur", 0, 1e10), ("SidePosition", 0, 127)
                 })
        {
            string from = low.ToString(CultureInfo.InvariantCulture), to = high.ToString("0.###", CultureInfo.InvariantCulture);
            values += Change($"UPDATE Players SET {column} = MIN({to}, MAX({from}, {column})) WHERE {column} < {from} OR {column} > {to}");
        }
        Add(values, n => Tr.F($"{n:N0} impossible values of players"));
        Add(Change($"UPDATE Players SET DateOfBirth = '{start - 25}-07-01 00:00:00' WHERE DateOfBirth NOT GLOB '[12][0-9][0-9][0-9]-[01][0-9]-[0-3][0-9]*' " +
                   $"OR julianday(DateOfBirth) IS NULL OR DateOfBirth < '{start - 80}' OR DateOfBirth > '{start - 13}'"), n => Tr.F($"{n:N0} impossible dates of birth"));
        Add(Change("UPDATE Players SET ShortName = CASE WHEN trim(FullName) = '' THEN 'Player ' || Id ELSE FullName END WHERE trim(ShortName) = ''") +
            Change("UPDATE Players SET FullName = ShortName WHERE trim(FullName) = ''") +
            Change("UPDATE Teams SET Name = 'Club ' || Id WHERE trim(Name) = ''") +
            Change("UPDATE Leagues SET Name = 'League ' || Id WHERE trim(Name) = ''"), n => Tr.F($"{n:N0} missing names"));
        transaction.Commit();

        // --- Leagues ---
        string sides = tables.Contains(SideLeague.TableName) ? $"SELECT LeagueId FROM {SideLeague.TableName}" : "SELECT -1";
        const string hasRules = "RulesId IN (SELECT CAST(Id AS TEXT) FROM LeagueRules)";
        foreach (string[] league in ReadRows($"SELECT Name FROM Leagues WHERE (RulesId IS NULL OR NOT {hasRules}) AND Id NOT IN ({sides})"))
            result.Repairs.Add(Tr.F($"{league[0]}: The league has no rules and is left out."));
        var leagues = ReadRows($"SELECT Name, (SELECT COUNT(*) FROM Teams t WHERE t.LeagueId = l.Id) FROM Leagues l WHERE {hasRules}");
        if (leagues.Count == 0) result.Errors.Add(Tr.T("There are no leagues in the database."));
        foreach (string[] league in leagues.Where(l => int.Parse(l[1]) < SmallestLeague))
            result.Errors.Add($"{league[0]}: " + Tr.F($"A league needs at least {SmallestLeague} teams."));
    }

    /// <summary>Every club of a league gets a goalkeeper and enough players, and every number is only used once.</summary>
    private static void RepairSquads(string path, WorldCheckResult result)
    {
        using var context = new GameDbContext(path);
        var squads = context.Players.AsNoTracking().Where(p => p.TeamId != null).Select(p => new { Team = p.TeamId!.Value, p.Position, p.ClubJerseyNumber }).ToList()
            .GroupBy(p => p.Team).ToDictionary(g => g.Key, g => (Count: g.Count(), HasKeeper: g.Any(p => p.Position == Position.GK), AreNumbersFine: g.Select(p => p.ClubJerseyNumber).Distinct().Count() == g.Count()));
        var weak = context.Teams.AsNoTracking().Where(t => t.LeagueId != null).Select(t => t.Id).ToList()
            .Where(t => !squads.TryGetValue(t, out var squad) || squad.Count < SmallestSquad || !squad.HasKeeper || !squad.AreNumbersFine).ToList();
        if (weak.Count == 0) return;

        var names = NameList.Load(PathService.WorldNamesPath);
        var countries = context.Countries.AsNoTracking().ToDictionary(c => c.Id);
        var leagues = context.Leagues.AsNoTracking().ToDictionary(l => l.Id);
        var generator = new PlayerGenerator(names, new Random(1));
        int players = 0, clubs = 0, numbers = 0;
        foreach (int id in weak)
        {
            var team = context.Teams.Include(t => t.Players).Single(t => t.Id == id);
            var used = new HashSet<int>();
            foreach (var player in team.Players.OrderByDescending(p => p.MainSkill))
            {
                if (used.Add(player.ClubJerseyNumber)) continue;
                player.ClubJerseyNumber = Enumerable.Range(1, 1000).First(n => !used.Contains(n) && team.Players.All(p => p.ClubJerseyNumber != n));
                used.Add(player.ClubJerseyNumber);
                numbers++;
            }
            if (team.Players.Count >= SmallestSquad && team.Players.Any(p => p.Position == Position.GK)) continue;

            var league = leagues[team.LeagueId!.Value];
            int? countryId = team.NationalityId ?? league.CountryId;
            string code = countryId is { } country && countries.GetValueOrDefault(country)?.Code is { } known && names.ContainsKey(known) ? known : names.Keys.First();
            // As good as the players that are there, or as the others in the league
            double level = team.Players.Select(p => (double?)p.MainSkill).Average()
                           ?? context.Players.Where(p => context.Teams.Any(t => t.Id == p.TeamId && t.LeagueId == league.Id)).Select(p => (double?)p.MainSkill).Average() ?? 4;
            players += generator.FillSquad(team, code, countryId, level - 0.5, WorldYear.GetStart(WorldYear.Read(path)), UsualSquad).Count;
            clubs++;
        }
        context.SaveChanges();
        if (numbers > 0) result.Repairs.Add(Tr.F($"{numbers:N0} shirt numbers that were used twice"));
        if (clubs > 0) result.Repairs.Add(Tr.F($"{clubs:N0} clubs without a goalkeeper or with too few players, {players:N0} new players"));
    }
}
