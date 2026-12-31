using System.Text.Json;
using Floodlight.Core.Resources;
using Microsoft.Data.Sqlite;

namespace Floodlight.Core.Services.World;

/// <summary>A start database, named like its file. New games copy it, so running games do not depend on it.</summary>
public record StartWorld(string Name, string Path, int Teams, int Players, DateTime Changed, int Year = WorldYear.Usual)
{
    public string Season => $"{Year}/{(Year + 1) % 100:00}";
}

/// <summary>Data that can be imported: the folder of Anstoss 3 or a file of We Are Football.</summary>
public record ImportSource(string Name, string Path, bool IsWaf);

/// <summary>What has been imported. The notes say what did not fit.</summary>
public record ImportResult(StartWorld World, int Teams, int Players, List<string> Notes);

/// <summary>All start databases. They are only files, nobody but the player knows what is in them.</summary>
public static class WorldLibrary
{
    private const string Extension = ".db";
    private const string Unfinished = ".new";

    public static List<StartWorld> GetWorlds()
    {
        return Folders.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, "*" + Extension))
            .Where(f => f.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            // The own copy hides the original
            .DistinctBy(f => Path.GetFileName(f).ToLowerInvariant())
            .Select(Read).OfType<StartWorld>().OrderBy(w => w.Name).ToList();
    }

    // The first one belongs to the player, new databases go there. The last one only if it could not be moved
    private static string[] Folders => new[] { PathService.ImportedWorldsPath, PathService.DataBaseFolderPath, PathService.OldWorldsPath }.Distinct().ToArray();

    // During the development the editor changes it directly
    private static bool IsOfTheGame(string path) => !PathService.IsDevelopment
        && Path.GetFullPath(Path.GetDirectoryName(path)!) == Path.GetFullPath(PathService.DataBaseFolderPath);

    /// <summary>For changing: the database of the game is copied to the player first, otherwise the next update would replace the changes.</summary>
    public static StartWorld MakeOwn(StartWorld world)
    {
        if (!IsOfTheGame(world.Path)) return world;
        Directory.CreateDirectory(PathService.ImportedWorldsPath);
        string target = Path.Combine(PathService.ImportedWorldsPath, Path.GetFileName(world.Path)), temp = target + Unfinished;
        File.Delete(temp);
        // Reading with SQLite would leave files next to the original
        if (new FileInfo(world.Path + "-wal") is { Exists: true, Length: > 0 }) Backup(world.Path, temp);
        else File.Copy(world.Path, temp);
        File.Move(temp, target);
        return world with { Path = target };
    }

    /// <summary>Nothing has been changed, so the database of the game can be used again.</summary>
    public static void RemoveCopy(StartWorld copy)
    {
        SqliteConnection.ClearAllPools();
        foreach (string ending in new[] { "", "-wal", "-shm" }) File.Delete(copy.Path + ending);
    }

    internal static SqliteConnection OpenReadOnly(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = new Uri(path).AbsoluteUri + "?immutable=1", Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>Copy that also has the changes that SQLite still keeps in a second file.</summary>
    internal static void Backup(string source, string target)
    {
        using var from = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        using var to = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString());
        from.Open();
        to.Open();
        from.BackupDatabase(to);
    }

    /// <summary>null = no database, or one from an old version that the game cannot start with.</summary>
    private static StartWorld? Read(string path)
    {
        try
        {
            // Immutable, see OpenReadOnly: only looking at a file must not create others next to it
            using var connection = OpenReadOnly(path);
            int Count(string sql)
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                return Convert.ToInt32(command.ExecuteScalar());
            }
            if (Count("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'LeaguePromotions'") == 0) return null;
            return new StartWorld(Path.GetFileNameWithoutExtension(path), path, Count("SELECT COUNT(*) FROM Teams"), Count("SELECT COUNT(*) FROM Players"), File.GetLastWriteTime(path), WorldYear.Read(connection));
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>The folder with the data, also if the folder of the game itself was chosen. null = no Anstoss 3.</summary>
    public static string? FindAnstossData(string folder)
    {
        folder = folder.Trim().Trim('"');
        if (folder == "") return null;
        return new[] { folder, Path.Combine(folder, "Data.a3") }.FirstOrDefault(f => Anstoss3Importer.FindCountryFile(f) != null);
    }

    /// <summary>Everything in this folder that can be imported. A single file of We Are Football is possible too.</summary>
    public static List<ImportSource> FindSources(string folder)
    {
        folder = folder.Trim().Trim('"');
        if (folder == "") return [];
        if (FindAnstossData(folder) is { } data) return [new ImportSource("Anstoss 3", data, false)];
        try
        {
            var files = File.Exists(folder) ? [folder]
                : !Directory.Exists(folder) ? []
                // The databases are one folder below the pictures
                : Directory.GetFiles(folder, "*.sqlite").Concat(Directory.GetDirectories(folder, "Database*").SelectMany(d => Directory.GetFiles(d, "*.sqlite"))).ToArray();
            return files.Where(WafWorldBuilder.IsDatabase).OrderByDescending(f => new FileInfo(f).Length)
                .Select(f => new ImportSource(Path.GetFileNameWithoutExtension(f), f, true)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>File name that every system accepts, empty if nothing is left of it.</summary>
    public static string GetFileName(string name) =>
        string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c is not ('/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|'))).Trim(' ', '.');

    public static bool Exists(string name) => File.Exists(GetPath(name));
    private static string GetPath(string name) => Folders.Select(f => Path.Combine(f, GetFileName(name) + Extension)).FirstOrDefault(File.Exists)
        ?? Path.Combine(PathService.ImportedWorldsPath, GetFileName(name) + Extension);

    public static ImportResult ImportAnstoss(string folder, string name) =>
        Import(new ImportSource("Anstoss 3", FindAnstossData(folder) ?? throw new InvalidDataException(Tr.T("There is no Anstoss 3 in this folder.")), false), name);

    /// <summary>Takes a few seconds. A world with the same name is only replaced when the new one is complete.</summary>
    public static ImportResult Import(ImportSource source, string name)
    {
        if (GetFileName(name) == "") throw new InvalidDataException(Tr.T("The database needs a name."));

        Directory.CreateDirectory(PathService.ImportedWorldsPath);
        string target = GetPath(name);
        if (IsOfTheGame(target)) target = Path.Combine(PathService.ImportedWorldsPath, Path.GetFileName(target));
        string temp = target + Unfinished;
        File.Delete(temp);
        try
        {
            var start = WorldYear.GetStart(WorldYear.Usual);
            if (source.IsWaf)
            {
                start = WorldYear.GetStart(WafWorldBuilder.FindYear(source.Path));
                var waf = new WafWorldBuilder(source.Path, WafSetup.LoadFile(PathService.WafImportPath), NameList.Load(PathService.WorldNamesPath),
                    InventedWorld.Load(PathService.InventedNamesPath).Countries, start) { ClubIds = LoadClubIds() };
                waf.Build(temp);
                return Finish(waf.TeamCount, waf.PlayerCount, waf.Notes, start.Year);
            }
            var builder = new WorldDatabaseBuilder(source.Path, WorldSetup.Load(PathService.WorldSetupPath),
                NameList.Load(PathService.WorldNamesPath), start) { ClubIds = LoadClubIds() };
            builder.Build(temp);
            return Finish(builder.TeamCount, builder.PlayerCount, builder.Notes, builder.StartYear);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(temp);
        }

        ImportResult Finish(int teams, int players, List<string> notes, int year)
        {
            // Otherwise the file is still in use
            SqliteConnection.ClearAllPools();
            WorldYear.Write(temp, year);
            notes.Insert(0, Tr.F($"The data are from {year}, so the game begins in July {year}. You can change that under Data set."));
            var check = WorldCheck.Repair(temp, true);
            if (check.Errors.Count > 0) throw new InvalidDataException(string.Join(" ", check.Errors));
            if (check.Repairs.Count > 0) notes.Add(Tr.F($"Put right: {string.Join(", ", check.Repairs)}"));
            File.Move(temp, target, overwrite: true);
            return new ImportResult(new StartWorld(GetFileName(name), target, teams, players, DateTime.Now, year), teams, players, notes);
        }
    }

    public static StartWorld Copy(StartWorld world, string name)
    {
        Directory.CreateDirectory(PathService.ImportedWorldsPath);
        if (GetFileName(name) == "") throw new IOException(Tr.T("The database needs a name."));
        if (Exists(name)) throw new IOException(Tr.F($"There already is a database \"{GetFileName(name)}\"."));
        string target = GetPath(name);
        SqliteConnection.ClearAllPools();
        File.Copy(world.Path, target);
        WorldPack.Link(name, world.Name);
        return world with { Name = GetFileName(name), Path = target, Changed = DateTime.Now };
    }

    /// <summary>Another ending, so it does not appear as a database. Returns the path.</summary>
    public static string KeepCopy(StartWorld world)
    {
        string copy = $"{world.Path}.{DateTime.Now:yyyyMMdd_HHmmss}.old";
        Backup(world.Path, copy);
        return copy;
    }

    public static void Delete(StartWorld world)
    {
        if (GetWorlds().All(w => w.Path == world.Path)) throw new IOException(Tr.T("This is the last database, the game needs at least one."));
        SqliteConnection.ClearAllPools();
        File.Delete(world.Path);
        // Rests of SQLite would belong to the next database with this name
        foreach (string rest in new[] { "-wal", "-shm" }) File.Delete(world.Path + rest);
    }

    private class KnownClub
    {
        public string Club { get; set; } = "";
    }

    /// <summary>Stadiums, crests and boards belong to the id of a club, so a known club has to get its own id again.</summary>
    private static Dictionary<string, int> LoadClubIds()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };
        var ids = new Dictionary<string, int>();
        foreach (string path in new[] { PathService.ClubStadiumsPath, PathService.ClubLooksPath, PathService.ClubBoardsPath })
        {
            try
            {
                var clubs = JsonSerializer.Deserialize<Dictionary<int, KnownClub>>(File.ReadAllText(path), options) ?? new();
                foreach (var (id, club) in clubs.OrderBy(c => c.Key)) if (!ids.ContainsValue(id)) ids.TryAdd(club.Club, id);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // Then these clubs get estimated values
            }
        }
        return ids;
    }
}
