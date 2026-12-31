using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

/// <summary>An own player whose career has ended. Kept until the manager has seen it.</summary>
public class Farewell
{
    public string Name { get; set; } = "";
    public DateTime Born { get; set; }
    public Position Position { get; set; }
    // First year at the club and the last one
    public int Since { get; set; }
    public int Until { get; set; }
    // For the club, as far as the game knows them
    public int Seasons { get; set; }
    public int Matches { get; set; }
    public int Goals { get; set; }
    public string Text { get; set; } = "";
    // null = no wish to work here
    public StaffPost? Post { get; set; }
}

/// <summary>One text of farewells.json.</summary>
public class FarewellText
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public bool Stays { get; set; }
    public int MinYears { get; set; }
    public int MaxYears { get; set; } = 99;
    public string En { get; set; } = "";
    public string De { get; set; } = "";

    /// <summary>A mistake in the file must not stop the game, there is only a short sentence then.</summary>
    public static List<FarewellText> Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<List<FarewellText>>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
            return new();
        }
    }

    public string GetText(string name, string club, int years) => (Strings.Culture?.TwoLetterISOLanguageName == "de" && De != "" ? De : En)
        .Replace("{name}", name).Replace("{club}", club).Replace("{years}", years.ToString());
}
