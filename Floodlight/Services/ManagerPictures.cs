using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Media;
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

    // Pictures of the player are named by the time, so a deleted one never comes back as another face in an old save
    private const string OwnStart = "own_";
    private const int OwnSize = 400;

    public static bool IsOwn(string? name) => name != null && name.StartsWith(OwnStart, StringComparison.Ordinal);

    /// <summary>The own pictures first, the latest at the top.</summary>
    public static List<string> GetNames() => GetOwnNames().Concat(GetGameNames()).ToList();

    private static IEnumerable<string> GetOwnNames() => !Directory.Exists(PathService.OwnManagerImagesPath) ? []
        : Directory.GetFiles(PathService.OwnManagerImagesPath, OwnStart + "*.png").Select(f => Path.GetFileNameWithoutExtension(f)).OrderDescending(StringComparer.Ordinal);

    private static List<string> GetGameNames() => !Directory.Exists(PathService.ManagerImagesPath) ? []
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

    private static Bitmap? Load(string name) => StyleService.GetBitmap(GetPath(name));

    private static string GetPath(string name) => Path.Combine(IsOwn(name) ? PathService.OwnManagerImagesPath : PathService.ManagerImagesPath, name + ".png");

    /// <summary>Copies any picture as a small square to the files of the player. Returns its name, null if it cannot be read.</summary>
    public static string? Add(string file)
    {
        try
        {
            using var source = new Bitmap(file);
            // Cameras store an upright photo on its side and only note how to turn it
            int turns = PhotoRotation.GetQuarterTurns(file);
            double width = source.Size.Width, height = source.Size.Height;
            bool isLying = turns % 2 == 1;
            var (shownWidth, shownHeight) = isLying ? (height, width) : (width, height);
            double scale = OwnSize / Math.Min(shownWidth, shownHeight);
            // The head is in the upper part of an upright photo
            double left = (OwnSize - shownWidth * scale) / 2, top = (OwnSize - shownHeight * scale) * 0.25;
            using var target = new RenderTargetBitmap(new PixelSize(OwnSize, OwnSize));
            using (var context = target.CreateDrawingContext())
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            using (context.PushClip(new RoundedRect(new Rect(0, 0, OwnSize, OwnSize), OwnSize * 0.07)))
            using (context.PushTransform(Matrix.CreateTranslation(-width / 2, -height / 2) * Matrix.CreateRotation(turns * Math.PI / 2)
                       * Matrix.CreateTranslation(shownWidth / 2, shownHeight / 2) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(left, top)))
                context.DrawImage(source, new Rect(source.Size));

            Directory.CreateDirectory(PathService.OwnManagerImagesPath);
            string name = OwnStart + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture);
            target.Save(GetPath(name));
            return name;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{file}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Only the copy in the game, never the file the player has chosen.</summary>
    public static bool Remove(string name)
    {
        if (!IsOwn(name)) return false;
        try
        {
            File.Delete(GetPath(name));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{name}: {ex.Message}");
            return false;
        }
    }
}
