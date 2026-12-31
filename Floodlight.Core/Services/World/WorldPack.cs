using System.Globalization;
using System.IO.Compression;
using System.Text;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Microsoft.Data.Sqlite;

namespace Floodlight.Core.Services.World;

/// <summary>Kinds of files, named like the folders of We Are Football. So those can be copied as they are.</summary>
public enum PackKind { Badges, Shirts, Stadiums, GoalAnthems }

/// <summary>How many clubs have a file of one kind.</summary>
public record PackCount(PackKind Kind, int Clubs, int Teams);

/// <summary>
/// Pictures and sounds that belong to one database. They are in a folder next to the databases with the same name, every file is named like its club.
/// They are never delivered, everybody puts them there himself.
/// </summary>
public static class WorldPack
{
    // Files that were chosen for single clubs in the editor. In the game they are in Data/User/Clubs
    public const string ClubsFolder = "Clubs";
    // Text file with the name of another database, a copy uses its pictures
    private const string SameAsFile = "same_as.txt";
    private const string DatabaseExtension = ".db";
    // An archive can claim to be small and still fill the disk
    private const long BiggestPack = 6_000_000_000;
    private const int MostFiles = 60_000;

    private static readonly object Lock = new();
    private static string _folder = "";
    private static Dictionary<PackKind, Dictionary<string, string>> _files = new();

    /// <summary>Database of the running game, empty if it is not known.</summary>
    public static string World { get; private set; } = "";

    public static string GetFolderName(PackKind kind) => kind == PackKind.GoalAnthems ? "Goal anthems" : kind.ToString();
    private static string[] GetTypes(PackKind kind) => kind == PackKind.GoalAnthems ? ClubFiles.SoundTypes : ClubFiles.PictureTypes;

    /// <summary>The folder does not have to exist.</summary>
    public static string GetFolder(string world)
    {
        string folder = GetOwnFolder(world);
        try
        {
            string link = Path.Combine(folder, SameAsFile);
            if (File.Exists(link) && WorldLibrary.GetFileName(File.ReadAllText(link)) is { Length: > 0 } other) return GetOwnFolder(other);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Then the clubs have drawn crests
        }
        return folder;
    }

    private static string GetOwnFolder(string world) => Path.Combine(PathService.ImportedWorldsPath, WorldLibrary.GetFileName(world));

    /// <summary>From now on the pictures of this database are shown. Also after new files have been copied.</summary>
    public static void Use(string? world)
    {
        world = WorldLibrary.GetFileName(world ?? "");
        string folder = world == "" ? "" : GetFolder(world);
        var files = folder == "" ? new() : Enum.GetValues<PackKind>().ToDictionary(k => k, k => ReadNames(folder, k));
        lock (Lock) (World, _folder, _files) = (world, folder, files);
    }

    private static Dictionary<string, string> ReadNames(string root, PackKind kind)
    {
        var names = new Dictionary<string, string>();
        try
        {
            string folder = Path.Combine(root, GetFolderName(kind));
            if (!Directory.Exists(folder)) return names;
            foreach (string file in Directory.EnumerateFiles(folder).Where(f => GetTypes(kind).Contains(Path.GetExtension(f).ToLowerInvariant())).Order())
                names.TryAdd(GetKey(Path.GetFileNameWithoutExtension(file)), file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Then the clubs have drawn crests
        }
        return names;
    }

    /// <summary>Only small letters and digits: "Rot-Weiß Erfurt" and "RotWeisErfurt" are the same.</summary>
    public static string GetKey(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name.ToLowerInvariant().Replace("ß", "s").Replace("ø", "o").Replace("ł", "l").Replace("æ", "ae").Replace("đ", "d").Replace("ı", "i").Normalize(NormalizationForm.FormD))
            if (char.IsAsciiLetterOrDigit(c)) text.Append(c);
            // Other alphabets stay as they are, only the accents go
            else if (c > 127 && char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) text.Append(c);
        return text.ToString().Replace("ss", "s");
    }

    private const string SecondTeam = " II";

    // Shirts have a number at the end: 1 at home, 2 away. A second team looks like the first one
    private static IEnumerable<string> GetKeys(string team, PackKind kind, bool isAway)
    {
        foreach (string name in team.EndsWith(SecondTeam) ? new[] { team, team[..^SecondTeam.Length] } : [team])
        {
            string key = GetKey(name);
            if (key == "") continue;
            if (kind == PackKind.Shirts) yield return key + (isAway ? "2" : "1");
            if (kind != PackKind.Shirts || !isAway) yield return key;
        }
    }

    private static string? Find(Dictionary<string, string> files, string team, PackKind kind, bool isAway) =>
        files.Count == 0 ? null : GetKeys(team, kind, isAway).Select(files.GetValueOrDefault).FirstOrDefault(f => f != null);

    /// <summary>null = no file for this club.</summary>
    public static string? Find(Team team, PackKind kind, bool isAway = false)
    {
        Dictionary<string, string>? files;
        lock (Lock) files = _files.GetValueOrDefault(kind);
        return files == null ? null : Find(files, team.Name, kind, isAway);
    }

    /// <summary>File that was chosen for one club in the editor and came with the database.</summary>
    public static string? FindClubFile(string name)
    {
        string folder;
        lock (Lock) folder = _folder;
        if (folder == "") return null;
        string path = Path.Combine(folder, ClubsFolder, Path.GetFileName(name));
        return File.Exists(path) ? path : null;
    }

    /// <summary>For games from before the name of the database was stored: the database with the same clubs, if it has a folder.</summary>
    public static string Guess(IEnumerable<Team> teams)
    {
        const double sameShare = 0.9;
        var known = teams.Select(t => (t.Id, t.Name)).ToHashSet();
        if (known.Count == 0) return "";
        return WorldLibrary.GetWorlds().Where(w => Directory.Exists(GetFolder(w.Name)))
            .Select(w => (w.Name, Share: (double)GetTeams(w.Path).Count(known.Contains) / known.Count))
            .Where(w => w.Share >= sameShare).OrderByDescending(w => w.Share).Select(w => w.Name).FirstOrDefault() ?? "";
    }

    private static List<(int Id, string Name)> GetTeams(string path)
    {
        var teams = new List<(int, string)>();
        using var connection = WorldLibrary.OpenReadOnly(path);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name FROM Teams WHERE LeagueId IS NOT NULL";
        using var reader = command.ExecuteReader();
        while (reader.Read()) teams.Add((reader.GetInt32(0), reader.GetString(1)));
        return teams;
    }

    public static List<PackCount> Count(StartWorld world)
    {
        var teams = GetTeams(world.Path);
        string folder = GetFolder(world.Name);
        return Enum.GetValues<PackKind>().Select(k =>
        {
            var files = ReadNames(folder, k);
            return new PackCount(k, teams.Count(t => Find(files, t.Name, k, false) != null), teams.Count);
        }).ToList();
    }

    /// <summary>The copy of a database shows the same pictures.</summary>
    public static void Link(string copy, string original)
    {
        if (!Directory.Exists(GetFolder(original))) return;
        Directory.CreateDirectory(GetOwnFolder(copy));
        File.WriteAllText(Path.Combine(GetOwnFolder(copy), SameAsFile), Path.GetFileName(GetFolder(original)));
    }

    // --- Files of another game ---

    /// <summary>The folder with the pictures, also if the database below it was chosen. null = there are none.</summary>
    public static string? FindPictures(string folder)
    {
        folder = folder.Trim().Trim('"');
        for (int i = 0; i < 3 && !string.IsNullOrEmpty(folder); i++, folder = Path.GetDirectoryName(folder) ?? "")
            if (Directory.Exists(Path.Combine(folder, GetFolderName(PackKind.Badges)))) return folder;
        return null;
    }

    /// <summary>Copies only what the clubs of this database need. Files that are already there stay. Returns the number of new files.</summary>
    public static int CopyFrom(string pictures, StartWorld world, IEnumerable<PackKind> kinds)
    {
        string target = GetFolder(world.Name);
        var teams = GetTeams(world.Path);
        int count = 0;
        foreach (var kind in kinds)
        {
            var files = ReadNames(pictures, kind);
            string folder = Path.Combine(target, GetFolderName(kind));
            foreach (string file in GetNeeded(files, teams, kind))
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, Path.GetFileName(file));
                if (File.Exists(path)) continue;
                File.Copy(file, path);
                count++;
            }
        }
        if (world.Name == World) Use(World);
        return count;
    }

    private static List<string> GetNeeded(Dictionary<string, string> files, List<(int Id, string Name)> teams, PackKind kind) =>
        teams.SelectMany(t => new[] { Find(files, t.Name, kind, false), kind == PackKind.Shirts ? Find(files, t.Name, kind, true) : null }).OfType<string>().Distinct().ToList();

    // --- One file to pass on ---

    /// <summary>Database and pictures in one archive. Only files that a club of the database uses.</summary>
    public static void Export(StartWorld world, string target)
    {
        string temp = target + ".new", database = Path.GetTempFileName();
        try
        {
            WorldLibrary.Backup(world.Path, database);
            File.Delete(temp);
            using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                archive.CreateEntryFromFile(database, world.Name + DatabaseExtension, CompressionLevel.Optimal);
                var teams = GetTeams(world.Path);
                string folder = GetFolder(world.Name);
                foreach (var kind in Enum.GetValues<PackKind>())
                    foreach (string file in GetNeeded(ReadNames(folder, kind), teams, kind))
                        // Pictures are already packed, trying it again only takes time
                        archive.CreateEntryFromFile(file, $"{world.Name}/{GetFolderName(kind)}/{Path.GetFileName(file)}", CompressionLevel.NoCompression);
                foreach (string name in GetClubFiles(world.Path))
                    if (GetClubFile(folder, name) is { } file)
                        archive.CreateEntryFromFile(file, $"{world.Name}/{ClubsFolder}/{name}", CompressionLevel.NoCompression);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
            File.Delete(database);
        }
    }

    private static string? GetClubFile(string folder, string name) =>
        new[] { Path.Combine(PathService.ClubFilesDirectory, name), Path.Combine(folder, ClubsFolder, name) }.FirstOrDefault(File.Exists);

    /// <summary>Names of the crests and sounds that were chosen for single clubs.</summary>
    private static List<string> GetClubFiles(string path)
    {
        var names = new HashSet<string>();
        using var connection = WorldLibrary.OpenReadOnly(path);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM sqlite_master WHERE name = '{ClubSetup.TableName}'";
        if (Convert.ToInt32(command.ExecuteScalar()) == 0) return [];
        command.CommandText = $"SELECT LookJson FROM {ClubSetup.TableName} WHERE LookJson IS NOT NULL";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (new ClubSetup { LookJson = reader.GetString(0) }.Look is not { } look) continue;
            foreach (string name in look.Sounds.Values.SelectMany(s => s).Append(look.CrestFile))
                if (name != "") names.Add(Path.GetFileName(name));
        }
        return names.ToList();
    }

    /// <summary>Takes over an archive of <see cref="Export"/>. Nothing is there before everything has been checked.</summary>
    public static (StartWorld World, List<string> Notes) Import(string file)
    {
        Directory.CreateDirectory(PathService.ImportedWorldsPath);
        string temp = Path.Combine(PathService.ImportedWorldsPath, $"new_{Guid.NewGuid():N}");
        try
        {
            string name = Unpack(file, temp);
            if (WorldLibrary.Exists(name)) throw new IOException(Tr.F($"There already is a database \"{name}\"."));
            string folder = GetOwnFolder(name);
            if (Directory.Exists(folder)) throw new IOException(Tr.F($"There already is a folder \"{name}\" with pictures."));

            string database = Path.Combine(temp, name + DatabaseExtension);
            var check = WorldCheck.Repair(database, true);
            if (check.Errors.Count > 0) throw new InvalidDataException(string.Join(" ", check.Errors));
            string target = Path.Combine(PathService.ImportedWorldsPath, name + DatabaseExtension);
            File.Move(database, target);
            if (Directory.Exists(Path.Combine(temp, name))) Directory.Move(Path.Combine(temp, name), folder);
            var world = WorldLibrary.GetWorlds().FirstOrDefault(w => w.Name == name) ?? throw new InvalidDataException(Tr.T("There is no database in this file that the game can use."));
            return (world, check.Repairs);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    /// <summary>Returns the name of the database. The file can come from anybody: only known folders and kinds of files are unpacked.</summary>
    private static string Unpack(string file, string temp)
    {
        using var archive = ZipFile.OpenRead(file);
        var databases = archive.Entries.Where(e => !e.FullName.Contains('/') && !e.FullName.Contains('\\') && e.Name.EndsWith(DatabaseExtension, StringComparison.OrdinalIgnoreCase)).ToList();
        string name = databases.Count == 1 ? Path.GetFileNameWithoutExtension(databases[0].Name) : "";
        if (name == "" || name != WorldLibrary.GetFileName(name)) throw new InvalidDataException(Tr.T("There is no database in this file that the game can use."));
        if (archive.Entries.Count > MostFiles || archive.Entries.Sum(e => e.Length) > BiggestPack) throw new InvalidDataException(Tr.T("The file is too big."));

        Directory.CreateDirectory(temp);
        databases[0].ExtractToFile(Path.Combine(temp, name + DatabaseExtension));
        var folders = Enum.GetValues<PackKind>().ToDictionary(GetFolderName, GetTypes);
        folders[ClubsFolder] = [.. ClubFiles.PictureTypes, .. ClubFiles.SoundTypes];
        foreach (var entry in archive.Entries)
        {
            string[] parts = entry.FullName.Split('/');
            if (parts.Length != 3 || parts[0] != name || !folders.TryGetValue(parts[1], out var types)) continue;
            if (parts[2] == "" || parts[2] != WorldLibrary.GetFileName(parts[2]) || !types.Contains(Path.GetExtension(parts[2]).ToLowerInvariant())) continue;
            string folder = Path.Combine(temp, name, parts[1]);
            Directory.CreateDirectory(folder);
            entry.ExtractToFile(Path.Combine(folder, parts[2]), overwrite: true);
        }
        return name;
    }
}
