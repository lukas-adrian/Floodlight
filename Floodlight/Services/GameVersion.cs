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
        var version = assembly.GetName().Version;
        // The fourth number only for small repairs in between
        return $"{version?.ToString(version.Revision > 0 ? 4 : 3)} ({day})";
    }
}
