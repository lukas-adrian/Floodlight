using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Floodlight.Core.Models;
using Floodlight.Core.Models.Stadium;
using Floodlight.Core.Resources;

namespace Floodlight.Services;

/// <summary>The stadium in 3D is a program of its own, made with Godot, and can be missing. The game only hands over the places.</summary>
public static class StadiumViewer
{
    private const string Folder = "Stadium3D";
    private static string Program => OperatingSystem.IsWindows() ? "Floodlight.Stadium3D.exe" : "Floodlight.Stadium3D";
    private const string Project = "Floodlight.Godot";

    private static Process? _running;

    public static bool IsAvailable => Find(AppContext.BaseDirectory) != null;

    /// <summary>The finished program next to the game, or the Godot project during the development. null = not there.</summary>
    internal static (string Path, string[] Arguments)? Find(string gameFolder)
    {
        // The portable version has its libraries in a folder of their own, the 3D view lies beside that folder
        foreach (string? place in new[] { gameFolder, Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(gameFolder)) })
        {
            if (place == null) continue;
            string finished = Path.Combine(place, Folder, Program);
            if (File.Exists(finished)) return (finished, []);
        }
        for (var folder = new DirectoryInfo(gameFolder); folder != null; folder = folder.Parent)
        {
            string project = Path.Combine(folder.FullName, Project);
            if (!File.Exists(Path.Combine(project, "project.godot"))) continue;
            return Directory.GetFiles(project, "Godot*.exe").Where(f => !f.Contains("console")).Max() is { } godot ? (godot, ["--path", project]) : null;
        }
        return null;
    }

    /// <summary>False if it could not be started. While it is open, nothing is started again, see <see cref="BringToFront"/>.</summary>
    public static bool Show(ClubStadium stadium, Team team, double fill)
    {
        if (_running is { HasExited: false }) return true;
        if (Find(AppContext.BaseDirectory) is not { } program) return false;
        try
        {
            string file = Path.Combine(Path.GetTempPath(), "floodlight_stadium.json");
            File.WriteAllText(file, Write(stadium, team, fill));
            var start = new ProcessStartInfo(program.Path) { WorkingDirectory = Path.GetDirectoryName(program.Path) };
            // Over the whole screen and always in front, so it cannot get lost behind the game. Esc closes it
            foreach (string argument in program.Arguments.Concat(["--fullscreen", "--always-on-top", "--", "--data=" + file])) start.ArgumentList.Add(argument);
            _running?.Dispose();
            _running = Process.Start(start);
            return _running != null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Waits for the window and puts it before the game, also when it was already open behind it.</summary>
    public static async Task BringToFront()
    {
        if (!OperatingSystem.IsWindows() || _running is not { } program) return;
        var watch = Stopwatch.StartNew();
        try
        {
            while (!program.HasExited && watch.Elapsed < LongestStart)
            {
                program.Refresh();
                if (program.MainWindowHandle is var window && window != IntPtr.Zero)
                {
                    if (IsIconic(window)) ShowWindow(window, Restore);
                    // A new window does not always react to the first try
                    for (int i = 0; i < 10 && GetForegroundWindow() != window && !program.HasExited; i++)
                    {
                        SetForegroundWindow(window);
                        await Task.Delay(100);
                    }
                    return;
                }
                await Task.Delay(100);
            }
        }
        catch (InvalidOperationException)
        {
            // Closed in the same moment
        }
    }

    private static readonly TimeSpan LongestStart = TimeSpan.FromSeconds(20);
    private const int Restore = 9;
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

    /// <summary>Same format as club_stadiums.json, with colours and texts.</summary>
    internal static string Write(ClubStadium stadium, Team team, double fill)
    {
        var look = ClubLooks.Get(team);
        var data = new Dictionary<string, object>
        {
            ["club"] = team.Name,
            ["title"] = $"{stadium.Name} ({team.Name})",
            ["help"] = Tr.T("Drag: turn, wheel: zoom, V: next view, N: day or night, Esc: close"),
            ["primary"] = look.Primary,
            ["secondary"] = look.Secondary,
            ["fill"] = Math.Clamp(fill, 0, 1),
            ["roof"] = stadium.Stands.Where(s => s.IsCovered && s.Capacity > 0).Select(s => GetName(s.Location)).ToList(),
            ["features"] = stadium.Features.Select(f => f.ToString()).ToList()
        };
        // Empty corners too, otherwise the program would close them
        foreach (var stand in stadium.Stands) data[GetName(stand.Location)] = new[] { stand.Standing, stand.Seats, stand.Vip };
        return JsonSerializer.Serialize(new[] { data });
    }

    private static string GetName(SegmentLocation location) => JsonNamingPolicy.CamelCase.ConvertName(location.ToString());
}
