using System.Text.Json;

namespace Floodlight.Core.Models;

/// <summary>Picture and tips of the mascot for one page. Read from mascot.json, made to be changed by hand.</summary>
public class MascotPlace
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public string Place { get; set; } = "";
    public string Picture { get; set; } = "";
    // While the mouse is on it, empty = the same
    public string Hover { get; set; } = "";
    public List<Dictionary<string, string>> Tips { get; set; } = new();

    /// <summary>A mistake in the file must not stop the game, the mascot says nothing then.</summary>
    public static List<MascotPlace> Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<List<MascotPlace>>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
            return new();
        }
    }
}
