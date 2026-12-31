using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;

namespace Floodlight.Services;

/// <summary>The player has closed an editor, databases or styles may be different now.</summary>
public record EditorClosedMessage;

/// <summary>The two editors are programs of their own and can be missing. The game only starts them.</summary>
public static class EditorPrograms
{
    public const string Database = "Floodlight.Editor";
    public const string Style = "Floodlight.StyleEditor";

    private static readonly Dictionary<string, Process> Running = new();

    /// <summary>Next to the game, or in the folder of its project during the development. null = not there.</summary>
    public static string? Find(string name) => Find(name, AppContext.BaseDirectory);

    internal static string? Find(string name, string gameFolder)
    {
        string file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        string besides = Path.Combine(gameFolder, file);
        if (File.Exists(besides)) return besides;

        for (var folder = new DirectoryInfo(gameFolder); folder != null; folder = folder.Parent)
        {
            if (!File.Exists(Path.Combine(folder.FullName, name, name + ".csproj"))) continue;
            string output = Path.Combine(folder.FullName, name, "bin");
            return !Directory.Exists(output) ? null
                // The last build, no matter which one
                : Directory.GetFiles(output, file, SearchOption.AllDirectories).MaxBy(File.GetLastWriteTime);
        }
        return null;
    }

    /// <summary>False if it could not be started. A second click does nothing while it is open.</summary>
    public static bool Start(string name)
    {
        if (Running.ContainsKey(name)) return true;
        if (Find(name) is not { } path) return false;
        try
        {
            if (Process.Start(new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path) }) is not { } process) return false;
            Running[name] = process;
            process.Exited += (_, _) => Dispatcher.UIThread.Post(() => Close(name));
            process.EnableRaisingEvents = true;
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void Close(string name)
    {
        if (!Running.Remove(name, out var process)) return;
        process.Dispose();
        if (name == Style) StyleService.Refresh();
        WeakReferenceMessenger.Default.Send(new EditorClosedMessage());
    }
}
