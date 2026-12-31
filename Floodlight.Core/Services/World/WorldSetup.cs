using System.Text.Json;

namespace Floodlight.Core.Services.World;

/// <summary>Countries and leagues of a new database, read from world_setup.json.</summary>
public class WorldSetup
{
    // The Anstoss data is from 2015, all birthdays move to the start of the game
    public int YearShift { get; set; }
    public List<CountrySetup> Countries { get; set; } = new();

    public static WorldSetup Load(string path) => WorldJson.Load<WorldSetup>(path);
}

public class CountrySetup
{
    public int CountryId { get; set; }
    public string Code { get; set; } = "";

    // Anstoss file with the teams, null = all teams are generated
    public string? File { get; set; }

    public int StartMonth { get; set; }
    public int StartWeek { get; set; }
    public int EndMonth { get; set; }
    public int EndWeek { get; set; }
    public int WinterBreakStartMonth { get; set; }
    public int WinterBreakStartWeek { get; set; }
    public int WinterBreakEndMonth { get; set; }
    public int WinterBreakEndWeek { get; set; }

    public List<LeagueSetup> Leagues { get; set; } = new();
}

public class LeagueSetup
{
    public string Name { get; set; } = "";
    public int Tier { get; set; }

    // Anstoss file with the team numbers, null = left over teams, filled up with generated ones
    public string? File { get; set; }
    // Number of the league in a We Are Football database
    public int Source { get; set; }
    public int Teams { get; set; }
    public int Rounds { get; set; } = 2;

    public int RelegationSpots { get; set; }
    public int RelegationPlayoffSpots { get; set; }
    public int PromotionSpots { get; set; }
    public int PromotionPlayoffSpots { get; set; }
    public bool PlayoffAgainstUpperLeague { get; set; }

    // Name of the parallel division above in the same region
    public string? Parent { get; set; }

    // Championship round and relegation round, null = none
    public SplitSetup? Split { get; set; }

    // Average strength of generated teams, null = like the left over teams
    public double? Strength { get; set; }
}

/// <summary>The best teams and the others play on among themselves after the usual rounds.</summary>
public class SplitSetup
{
    public int GroupSize { get; set; }
    public int Rounds { get; set; } = 1;
    public bool HalvePoints { get; set; }
}

/// <summary>Name parts of one country, read from names.json.</summary>
public class NameList
{
    public string[] FirstNames { get; set; } = [];
    public string[] LastNames { get; set; } = [];
    public string[] Cities { get; set; } = [];
    public string[] ClubPatterns { get; set; } = [];

    public static Dictionary<string, NameList> Load(string path) =>
        WorldJson.Load<Dictionary<string, NameList>>(path);
}

internal static class WorldJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public static T Load<T>(string path) =>
        JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(path), Options)
        ?? throw new InvalidDataException($"{path} is empty.");
}
