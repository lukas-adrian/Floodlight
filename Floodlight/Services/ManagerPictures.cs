using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using Floodlight.Core.Services;

namespace Floodlight.Services;

/// <summary>
/// Faces of the manager. Every picture in the folder can be chosen, also own ones. Two more may exist for each:
/// 01_angry.png after a defeat and 01_winter.png for December, for example with a cap.
/// </summary>
public static class ManagerPictures
{
    private const string AngryEnding = "_angry";
    private const string WinterEnding = "_winter";

    /// <summary>Set from the date of the game.</summary>
    public static bool IsDecember { get; set; }

    public static List<string> GetNames() => !Directory.Exists(PathService.ManagerImagesPath) ? []
        : Directory.GetFiles(PathService.ManagerImagesPath, "*.png").Select(f => Path.GetFileNameWithoutExtension(f))
            .Where(n => !n.EndsWith(AngryEnding, StringComparison.OrdinalIgnoreCase) && !n.EndsWith(WinterEnding, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The best picture there is, null without one.</summary>
    public static Bitmap? Get(string? name, bool isAngry = false)
    {
        if (string.IsNullOrEmpty(name)) return null;
        // The mood is more important than the cap
        string[] endings = isAngry ? [AngryEnding + WinterEnding, AngryEnding, WinterEnding, ""] : [WinterEnding, ""];
        return endings.Where(e => IsDecember || !e.EndsWith(WinterEnding)).Select(e => Load(name + e)).FirstOrDefault(b => b != null);
    }

    private static Bitmap? Load(string name) => StyleService.GetBitmap(Path.Combine(PathService.ManagerImagesPath, name + ".png"));
}
