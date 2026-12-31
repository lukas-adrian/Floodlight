using System.Linq;
using System.Reflection;

namespace Floodlight.Services;

/// <summary>Number and day of the build, both come from Floodlight.csproj.</summary>
public static class GameVersion
{
    public static string Text { get; } = Read();

    private static string Read()
    {
        var assembly = typeof(GameVersion).Assembly;
        string day = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildDate")?.Value ?? "";
        return $"{assembly.GetName().Version?.ToString(3)} ({day})";
    }
}
