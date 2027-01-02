using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

public class GroundsLevel
{
    // Only this step, everything else is the total of the level
    public long Cost { get; set; }
    public int Weeks { get; set; }
    public long Income { get; set; }
    public long Upkeep { get; set; }
    public int Spaces { get; set; }
    public double Value { get; set; }
    // For buildings that do more than one thing, by the name of the effect
    public Dictionary<string, double> Effects { get; set; } = new();
}

public class GroundsSales
{
    public double PerVisitor { get; set; }
    public int Guests { get; set; }
}

/// <summary>Kind of work on the club grounds.</summary>
public class GroundsJob
{
    // Per year at a top club
    public long Pay { get; set; }
    public Dictionary<string, string> Names { get; set; } = new();
    public string Name => Names.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var name) ? name : Names.GetValueOrDefault("en", "");
}

/// <summary>Kind of building on the club grounds.</summary>
public class GroundsType
{
    public string Id { get; set; } = "";
    public Dictionary<string, string> Names { get; set; } = new();
    // One or two sentences for the player
    public Dictionary<string, string> About { get; set; } = new();
    public string Symbol { get; set; } = "";
    // List in which it can be built: fans, club, leisure, landscape or sights
    public string Group { get; set; } = "";
    public string Color { get; set; } = "#9CA3AF";
    // Kind of drawing on the map, floors = height
    public string Look { get; set; } = "hall";
    public int Floors { get; set; } = 1;
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
    public int Max { get; set; }
    public bool Loud { get; set; }
    public bool Quiet { get; set; }
    public bool Improves { get; set; }
    public GroundsSales? Sales { get; set; }
    public string Effect { get; set; } = "";
    // Jobs, every one gets the same part of the wages
    public List<string> Staff { get; set; } = new();
    public List<GroundsLevel> Levels { get; set; } = new();

    public string Description => About.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text)
        ? text : About.GetValueOrDefault("en", "");
    public string Name => Names.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var name)
        ? name : Names.GetValueOrDefault("en", Id);
    public Dictionary<string, double> GetEffects(GroundsLevel level) =>
        Effect == "" ? level.Effects : new Dictionary<string, double>(level.Effects) { [Effect] = level.Value };
    /// <summary>Trees and flowers, nobody has to wait for them.</summary>
    public bool IsInstant => Levels.Count > 0 && Levels[0].Weeks == 0;
    /// <summary>Drawn tile by tile, see ClubGrounds.Roads.</summary>
    public bool IsRoad => Look is "road" or "path";
    public bool IsParking => Levels.Any(l => l.Spaces > 0);

    private GroundsType? _turned, _original;
    public bool CanTurn => Width != Height;
    public bool IsTurned => _original != null;
    /// <summary>The same kind turned by 90 degrees, and back again.</summary>
    [JsonIgnore]
    public GroundsType Turned
    {
        get
        {
            if (_original != null) return _original;
            if (!CanTurn) return this;
            if (_turned != null) return _turned;
            var turned = (GroundsType)MemberwiseClone();
            (turned.Width, turned.Height, turned._original) = (Height, Width, this);
            return _turned = turned;
        }
    }
    /// <summary>As it is in the file, to compare kinds.</summary>
    [JsonIgnore]
    public GroundsType Original => _original ?? this;
}

/// <summary>Something the fans ask for, more buildings of these kinds make them happy.</summary>
public class GroundsWish
{
    public string Id { get; set; } = "";
    public string Symbol { get; set; } = "";
    // Smaller crowds do not ask for it
    public int From { get; set; }
    // Part of the visitors who want it
    public double Share { get; set; }
    // Part of the visitors who get it inside the stadium, if there is catering
    public double Catering { get; set; }
    // Kind of building and the guests one of them serves
    public Dictionary<string, int> Buildings { get; set; } = new();
    public Dictionary<string, string> Missing { get; set; } = new();
    public Dictionary<string, string> Few { get; set; } = new();
    public Dictionary<string, string> Good { get; set; } = new();

    /// <summary>What a fan says about it, 1 = everybody is served.</summary>
    public string GetText(double served)
    {
        var texts = served >= 1 ? Good : served > 0 ? Few : Missing;
        return texts.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text) ? text : texts.GetValueOrDefault("en", "");
    }
}

/// <summary>All buildings, read from club_grounds.json. Made to be changed by hand.</summary>
public class GroundsCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public long LandPerTile { get; set; } = 6_700;
    // To cut down one tile of trees
    public long Clearing { get; set; } = 4_000;
    // City land compared to a meadow, with the demolition of the houses, and how long that takes
    public double CityFactor { get; set; } = 4;
    public int CityWeeks { get; set; } = 12;
    // Part of the upkeep that is paid to the staff
    public double WageShare { get; set; } = 0.6;
    public Dictionary<string, GroundsJob> Jobs { get; set; } = new();
    public List<GroundsType> Buildings { get; set; } = new();
    public List<GroundsWish> Wishes { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, nothing can be built then.</summary>
    public static GroundsCatalog Load(string path)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<GroundsCatalog>(File.ReadAllText(path), Options) ?? new();
            catalog.Buildings.RemoveAll(b => b.Id == "" || b.Levels.Count == 0 || b.Width < 1 || b.Height < 1);
            return catalog;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new GroundsCatalog { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }
}

public class GroundsBuilding
{
    public string Type { get; set; } = "";
    // Tile of the upper left corner
    public int X { get; set; }
    public int Y { get; set; }
    // Only if it was turned or built in another size than today, 0 = the size of its kind
    public int Width { get; set; }
    public int Height { get; set; }
    // 0 = the first level is still being built
    public int Level { get; set; }
    // The next level is ready on this day, the old one can be used meanwhile
    public DateTime? BuildUntil { get; set; }
}

/// <summary>Land around the stadium of the managed team, part of ClubStadium.</summary>
public class ClubGrounds
{
    // Tiles per side. 0 = from the time of the small map, see GroundsManager.MoveToNewMap
    public int Map { get; set; }
    // Land of the club in squares of 3 x 3 tiles, see GroundsManager.GetSquare
    public List<int> Land { get; set; } = new();
    // Whole parcels, row by row. Only in saves from before the squares, they become Land
    public List<int> Parcels { get; set; } = new();
    public List<GroundsBuilding> Buildings { get; set; } = new();
    // Tiles whose trees were cut down, y * tiles per side + x
    public List<int> Cleared { get; set; } = new();
    // Own roads and footpaths: tile as in Cleared, with the kind
    public Dictionary<int, string> Roads { get; set; } = new();
    // City squares whose old houses are being pulled down, with the last day of it
    public Dictionary<int, DateTime> Demolitions { get; set; } = new();
    // Euros per car
    public int ParkingFee { get; set; }
}

/// <summary>Budget of a season: what the player wants to spend and what he expected for every category.</summary>
public class FinancePlan
{
    public int Year { get; set; }
    public int LeagueId { get; set; }
    public int Place { get; set; }
    // Last planned round of the first national cup, -1 = none
    public int CupRound { get; set; } = -1;
    // For the whole season, always positive
    public long Purchases { get; set; }
    public long Sales { get; set; }
    public long Construction { get; set; }
    public Dictionary<FinanceCategory, long> Amounts { get; set; } = new();
}
