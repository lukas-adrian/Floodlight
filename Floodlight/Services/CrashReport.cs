using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Floodlight.Core.Services;

namespace Floodlight.Services;

/// <summary>Writes a text file when the program crashes. Nothing is sent, the player can pass the file on.</summary>
public static class CrashReport
{
    private const int MaxReports = 10;
    // The main menu tells about it for so long
    private static readonly TimeSpan NewTime = TimeSpan.FromHours(12);

    private static string _program = "Floodlight";

    /// <summary>Last page of the game, helps to find the place.</summary>
    public static string Page { get; set; } = "";

    public static string Folder => Path.Combine(PathService.UserRoot, "Reports");

    public static void Start(string program)
    {
        _program = program;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject as Exception);
    }

    /// <summary>The newest report if the crash was not long ago, otherwise null.</summary>
    public static string? FindNew()
    {
        try
        {
            return Directory.Exists(Folder) ? new DirectoryInfo(Folder).GetFiles("crash_*.txt").Where(f => DateTime.UtcNow - f.LastWriteTimeUtc < NewTime)
                .MaxBy(f => f.LastWriteTimeUtc)?.FullName : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string? Write(Exception? exception)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, $"crash_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");
            string text = $"{_program} {GameVersion.Text}\n{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}\n"
                + $"Style: {StyleService.CurrentStyleName}\nPage: {(Page == "" ? "-" : Page)}\n\n{exception?.ToString() ?? "Unknown error"}\n";
            // The name of the user is a part of the path
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (home.Length > 3) text = text.Replace(home, "~", StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(path, text.ReplaceLineEndings());
            foreach (var old in new DirectoryInfo(Folder).GetFiles("crash_*.txt").OrderByDescending(f => f.LastWriteTimeUtc).Skip(MaxReports)) old.Delete();
            return path;
        }
        catch (Exception)
        {
            // The program ends anyway, the first error is the important one
            return null;
        }
    }

    public static bool OpenFolder()
    {
        try
        {
            return Process.Start(new ProcessStartInfo(Folder) { UseShellExecute = true }) != null || OperatingSystem.IsWindows();
        }
        catch (Exception)
        {
            return false;
        }
    }
}
