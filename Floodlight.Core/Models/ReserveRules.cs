using System.Text.Json;

namespace Floodlight.Core.Models;

public class ReservePair
{
    public string Second { get; set; } = "";
    public string First { get; set; } = "";
}

/// <summary>Rules for second teams, read from reserve_teams.json. Made to be changed by hand.</summary>
public class ReserveRules
{
    private const string Default = "default";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    // Country code and the best tier, 0 = no second teams
    public Dictionary<string, int> HighestTier { get; set; } = new();
    public int MaxAge { get; set; } = 23;
    public int MaxOlderPlayers { get; set; } = 3;
    public List<ReservePair> Teams { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, the default rule is used then.</summary>
    public static ReserveRules Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ReserveRules>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new ReserveRules { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    private const string SecondTeam = " II";

    public int GetHighestTier(string? countryCode) =>
        countryCode != null && HighestTier.TryGetValue(countryCode, out int tier) ? tier : HighestTier.GetValueOrDefault(Default, 2);

    /// <summary>Connects the second teams of the database with their first teams.</summary>
    public void Link(GameWorld gameWorld)
    {
        var byName = gameWorld.Teams.Values.GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var pair in Teams)
            if (byName.TryGetValue(pair.Second, out var second) && byName.TryGetValue(pair.First, out var first))
                second.FirstTeamId = first.Id;
        // Imported databases call them all the same way
        foreach (var second in gameWorld.Teams.Values.Where(t => t.FirstTeamId == null && t.Name.EndsWith(SecondTeam)))
            if (byName.TryGetValue(second.Name[..^SecondTeam.Length], out var first) && first != second)
                second.FirstTeamId = first.Id;
    }
}
