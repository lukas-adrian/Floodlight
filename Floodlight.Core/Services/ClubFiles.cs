using System.Security.Cryptography;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.Core.Services;

/// <summary>
/// Pictures and sounds that belong to one club. The databases only keep the names, so copies and saved games use the same files.
/// </summary>
public static class ClubFiles
{
    public static readonly string[] PictureTypes = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];
    public static readonly string[] SoundTypes = [".mp3", ".wav", ".m4a"];
    private const long BiggestFile = 30_000_000;

    /// <summary>Takes a copy and returns its name. The same file is never stored twice.</summary>
    public static string Import(string source, string club, string[] types)
    {
        Check(source, types);
        Directory.CreateDirectory(PathService.ClubFilesDirectory);
        string code = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)))[..6].ToLowerInvariant();
        string original = Path.GetFileNameWithoutExtension(source);
        if (original.Length > 60) original = original[..60].Trim();
        string name = WorldLibrary.GetFileName($"{club} - {original} {code}") + Path.GetExtension(source).ToLowerInvariant();
        string target = Path.Combine(PathService.ClubFilesDirectory, name);
        if (!File.Exists(target)) File.Copy(source, target);
        return name;
    }

    /// <summary>Name of the original file: without the club and the code at the end.</summary>
    public static string GetTitle(string name)
    {
        string title = Path.GetFileNameWithoutExtension(name);
        int start = title.IndexOf(" - ", StringComparison.Ordinal), end = title.LastIndexOf(' ');
        return start >= 0 && end > start + 3 ? title[(start + 3)..end] : title;
    }

    public static void Check(string source, string[] types)
    {
        if (!types.Contains(Path.GetExtension(source).ToLowerInvariant())) throw new InvalidDataException(Tr.F($"Only these files are possible: {string.Join(", ", types)}"));
        if (new FileInfo(source).Length > BiggestFile) throw new InvalidDataException(Tr.F($"The file is too big, at most {BiggestFile / 1_000_000} MB."));
    }

    /// <summary>null = no such file. The name comes from a database that anybody can change, so only this folder counts.</summary>
    public static string? GetPath(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        string path = Path.Combine(PathService.ClubFilesDirectory, Path.GetFileName(name));
        // Files that came with a database are in its own folder
        return File.Exists(path) ? path : WorldPack.FindClubFile(name);
    }
}

/// <summary>Finds the sounds: first those of the club, otherwise those for everybody.</summary>
public static class SoundLibrary
{
    /// <summary>Clubs can have their own ones of these.</summary>
    public static readonly SoundKind[] ClubKinds =
        [SoundKind.Entrance, SoundKind.Chant, SoundKind.Goal, SoundKind.Chance, SoundKind.Anger, SoundKind.Victory, SoundKind.Defeat, SoundKind.Stadium];

    public static string GetFolder(SoundKind kind) => Path.Combine(PathService.SoundsDirectory, kind.ToString());

    private static string GetUserFolder(SoundKind kind) => Path.Combine(PathService.UserSoundsDirectory, kind.ToString());

    /// <summary>Those of the game and those the player has added.</summary>
    public static List<string> GetStandard(SoundKind kind) => new[] { GetFolder(kind), GetUserFolder(kind) }.Distinct().Where(Directory.Exists).SelectMany(Directory.GetFiles)
        .Where(f => ClubFiles.SoundTypes.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(Path.GetFileName).ToList();

    public static List<string> GetOwn(Team team, SoundKind kind) =>
        ClubLooks.Get(team).Sounds.GetValueOrDefault(kind)?.Select(ClubFiles.GetPath).OfType<string>().ToList() is { Count: > 0 } own ? own
        : kind == SoundKind.Goal && WorldPack.Find(team, PackKind.GoalAnthems) is { } anthem ? [anthem] : [];

    public static List<string> Get(Team team, SoundKind kind) => GetOwn(team, kind) is { Count: > 0 } own ? own : GetStandard(kind);

    /// <summary>For everybody and all databases, at once.</summary>
    public static void AddStandard(SoundKind kind, string source)
    {
        ClubFiles.Check(source, ClubFiles.SoundTypes);
        Directory.CreateDirectory(GetUserFolder(kind));
        string target = Path.Combine(GetUserFolder(kind), Path.GetFileName(source));
        if (Path.GetFullPath(target) != Path.GetFullPath(source)) File.Copy(source, target, overwrite: true);
    }
}
