using System;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.StyleEditor.Services;

/// <summary>Creates and deletes styles, league tiers and pictures in the folder of the styles.</summary>
public static class StyleLibrary
{
    // The last fallback of all styles
    public const string DefaultStyle = "Default";
    private const string BackgroundType = "Main";

    public static string GetFolder(string style, int? tier) => tier is { } number
        ? Path.Combine(PathService.GetStyleFolderPath(style), $"Tier{number}") : PathService.GetStyleFolderPath(style);

    public static string GetImagePath(string folder, string type, string file) => Path.Combine(folder, "Images", type, file);

    public static string GetBackgroundPath(string folder, int index) => GetImagePath(folder, BackgroundType, $"background{index}.png");

    public static int CountBackgrounds(string folder)
    {
        int count = 0;
        while (File.Exists(GetBackgroundPath(folder, count))) count++;
        return count;
    }

    /// <summary>A new style only has a name, everything else comes from Default. null = the name cannot be used.</summary>
    public static string? Create(string name)
    {
        string folder = WorldLibrary.GetFileName(name);
        if (folder == "" || Directory.Exists(PathService.GetStyleFolderPath(folder))) return null;
        new StyleFile { Name = name.Trim() }.Save(PathService.GetStyleFolderPath(folder));
        StyleService.RefreshAvailableStyles();
        return folder;
    }

    public static string? Copy(string style, string name)
    {
        string source = PathService.GetStyleFolderPath(style);
        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
        if (Create(name) is not { } folder) return null;
        string target = PathService.GetStyleFolderPath(folder);
        foreach (string file in files)
        {
            string path = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(file, path, true);
        }
        var values = StyleFile.Load(target);
        values.Name = name.Trim();
        values.Save(target);
        return folder;
    }

    /// <summary>Only the shown name. The folder stays, because the settings of the game remember it.</summary>
    public static void Rename(string style, string name)
    {
        string folder = UserData.MakeStyleOwn(PathService.GetStyleFolderPath(style));
        var values = StyleFile.Load(folder);
        values.Name = name.Trim();
        values.Save(folder);
    }

    public static void Delete(string style)
    {
        if (style == DefaultStyle) return;
        Directory.Delete(PathService.GetStyleFolderPath(style), true);
        StyleService.RefreshAvailableStyles();
    }

    public static void AddTier(string style, int tier)
    {
        string folder = UserData.MakeStyleOwn(GetFolder(style, tier));
        if (!Directory.Exists(folder)) new StyleFile().Save(folder);
    }

    public static void DeleteTier(string style, int tier) => Directory.Delete(UserData.MakeStyleOwn(GetFolder(style, tier)), true);

    /// <summary>Takes any picture and saves it as PNG, because the game looks for that name. A broken one throws before anything is replaced.</summary>
    public static void SetImage(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temporary = target + ".new";
        using (var picture = new Bitmap(source))
        {
            if (Path.GetExtension(source).Equals(".png", StringComparison.OrdinalIgnoreCase)) File.Copy(source, temporary, true);
            else picture.Save(temporary);
        }
        File.Move(temporary, target, true);
    }

    public static string SetFont(string source, string folder)
    {
        string target = StyleFile.GetFontPath(folder, source);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (Path.GetFullPath(source) != Path.GetFullPath(target)) File.Copy(source, target, true);
        return target;
    }

    /// <summary>The following backgrounds move up, the numbers must not have a gap.</summary>
    public static void RemoveBackground(string folder, int index)
    {
        int count = CountBackgrounds(folder);
        if (index < 0 || index >= count) return;
        File.Delete(GetBackgroundPath(folder, index));
        for (int i = index + 1; i < count; i++) File.Move(GetBackgroundPath(folder, i), GetBackgroundPath(folder, i - 1));
    }
}
