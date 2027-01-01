using System.ComponentModel;
using System.Diagnostics;

namespace Floodlight.Core.Services;

/// <summary>The help is a folder of web pages in "Data/Help", it opens in the browser and needs no internet.</summary>
public static class HelpPages
{
    /// <summary>
    /// Shows a chapter, for example "training". False if it could not be opened.
    /// Every chapter has a small file in the folder "open", because Windows cuts off the part behind "#" of a local address.
    /// </summary>
    public static bool Open(string chapter = "start")
    {
        if (Find(chapter) is not { } path) return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or PlatformNotSupportedException)
        {
            Console.WriteLine(ex.Message);
            return false;
        }
    }

    // So far only in German, another language only needs a folder of its own
    internal static string? Find(string chapter)
    {
        string language = (Resources.Strings.Culture ?? System.Globalization.CultureInfo.CurrentUICulture).TwoLetterISOLanguageName;
        return new[] { language, "de" }.SelectMany(l => new[]
            {
                Path.Combine(PathService.HelpFolderPath, l, "open", chapter + ".html"),
                Path.Combine(PathService.HelpFolderPath, l, "index.html")
            })
            .FirstOrDefault(File.Exists);
    }
}
