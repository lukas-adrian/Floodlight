using System.IO;

namespace Floodlight.Core.Services;

/// <summary>
/// Everything that belongs to the player is in the folder "User", so an update can replace all other files.
/// Files of the game that are changed in the editors are copied there first and go before the original.
/// </summary>
public static class UserData
{
    // Everything else in the folder of the styles was made by the player. New styles of the game have to be added here
    private static readonly string[] GameStyles = ["Default", "Classic", "Styles1", "Nineties"];

    /// <summary>
    /// Older versions had these folders between the files of the game. Nothing is overwritten,
    /// and what cannot be moved now stays where it is until the next start.
    /// </summary>
    public static void MoveOldFolders()
    {
        string root = PathService.DataRoot;
        Move(PathService.OldSavesPath, Path.Combine(PathService.UserRoot, "Saves"));
        Move(PathService.OldSettingsPath, Path.Combine(PathService.UserRoot, "Settings"));
        Move(PathService.OldClubFilesPath, Path.Combine(PathService.UserRoot, "Clubs"));
        Move(PathService.OldFormationsPath, Path.Combine(PathService.UserRoot, "Formations"));

        string databases = Path.Combine(PathService.UserRoot, "DataBase");
        // New pictures for the same database are added
        Move(PathService.OldWorldsPath, databases, isMixed: true);
        string game = Path.GetFileName(PathService.GameWorldPath);
        Try(() =>
        {
            // In the repository they belong to the game
            foreach (string file in PathService.IsDevelopment ? [] : GetFiles(PathService.DataBaseFolderPath))
                // Also the two files that SQLite puts next to it
                if (!Path.GetFileName(file).StartsWith(game + "-", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(file).Equals(game, StringComparison.OrdinalIgnoreCase))
                    Move(file, Path.Combine(databases, Path.GetFileName(file)));
            string styles = Path.Combine(root, "Styles");
            foreach (string style in Directory.Exists(styles) ? Directory.GetDirectories(styles) : [])
                if (!GameStyles.Contains(Path.GetFileName(style), StringComparer.OrdinalIgnoreCase) && Directory.EnumerateFiles(style, "*", SearchOption.AllDirectories).Any())
                    Move(style, Path.Combine(PathService.UserStylesPath, Path.GetFileName(style)));
        });
    }

    private static string[] GetFiles(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder) : [];

    /// <param name="isMixed">Also adds files to folders that are already there. Never for saves, two of them must not become one.</param>
    private static void Move(string source, string target, bool isMixed = false) => Try(() =>
    {
        if (File.Exists(source))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target)) File.Move(source, target);
            return;
        }
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (!Directory.Exists(target))
        {
            Directory.Move(source, target);
            return;
        }
        // Both are there, for example after copying an old folder: only what is missing
        foreach (string entry in Directory.GetFileSystemEntries(source))
        {
            string to = Path.Combine(target, Path.GetFileName(entry));
            if (isMixed || File.Exists(entry) || !Directory.Exists(to)) Move(entry, to, isMixed);
        }
        if (!Directory.EnumerateFileSystemEntries(source).Any()) Directory.Delete(source);
    });

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        // Another program can still use a file
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine(ex.Message);
        }
    }

    /// <summary>
    /// Path for writing. A file or folder of a style of the game: the style is copied to the player first.
    /// During the development the files of the game are changed directly.
    /// </summary>
    public static string MakeStyleOwn(string path)
    {
        string root = PathService.StylesRootPath + Path.DirectorySeparatorChar;
        if (PathService.IsDevelopment || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return path;
        string relative = path[root.Length..];
        string style = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        string source = Path.Combine(PathService.StylesRootPath, style), target = Path.Combine(PathService.UserStylesPath, style);
        if (!Directory.Exists(target) && Directory.Exists(source))
        {
            // Not visible as a style before it is complete
            string temp = Path.Combine(PathService.UserRoot, $"new_{Guid.NewGuid():N}");
            try
            {
                foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    string copy = Path.Combine(temp, Path.GetRelativePath(source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    File.Copy(file, copy);
                }
                Directory.CreateDirectory(PathService.UserStylesPath);
                Directory.Move(temp, target);
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
        }
        return Path.Combine(PathService.UserStylesPath, relative);
    }
}
