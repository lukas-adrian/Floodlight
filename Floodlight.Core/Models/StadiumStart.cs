using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Models.Stadium;

namespace Floodlight.Core.Models;

/// <summary>Stadium of a club at the start of a new game. Places: standing, seats, VIP.</summary>
public class StadiumStart
{
    // Only to find the club in the file
    public string Club { get; set; } = "";
    public int[] West { get; set; } = [];
    public int[] East { get; set; } = [];
    public int[] South { get; set; } = [];
    public int[] North { get; set; } = [];
    public int[] NorthWest { get; set; } = [];
    public int[] NorthEast { get; set; } = [];
    public int[] SouthWest { get; set; } = [];
    public int[] SouthEast { get; set; } = [];
    // Fan base of the club, null = estimated, see fan_base.json
    public int? Fans { get; set; }
    public List<SegmentLocation> Roof { get; set; } = new();
    public List<SegmentLocation> Heaters { get; set; } = new();
    public List<StadiumFeature> Features { get; set; } = new();

    public int CountPlaces() => Enum.GetValues<SegmentLocation>().Select(GetPlaces).Sum(p => p.Standing + p.Seats + p.Vip);

    public void SetPlaces(SegmentLocation location, int standing, int seats, int vip)
    {
        int[] places = [standing, seats, vip];
        switch (location)
        {
            case SegmentLocation.West:      West = places; break;
            case SegmentLocation.East:      East = places; break;
            case SegmentLocation.South:     South = places; break;
            case SegmentLocation.North:     North = places; break;
            case SegmentLocation.NorthWest: NorthWest = places; break;
            case SegmentLocation.NorthEast: NorthEast = places; break;
            case SegmentLocation.SouthWest: SouthWest = places; break;
            default:                        SouthEast = places; break;
        }
    }

    public (int Standing, int Seats, int Vip) GetPlaces(SegmentLocation location)
    {
        var places = location switch
        {
            SegmentLocation.West      => West,
            SegmentLocation.East      => East,
            SegmentLocation.South     => South,
            SegmentLocation.North     => North,
            SegmentLocation.NorthWest => NorthWest,
            SegmentLocation.NorthEast => NorthEast,
            SegmentLocation.SouthWest => SouthWest,
            _                         => SouthEast
        };
        return (Math.Max(0, places.ElementAtOrDefault(0)), Math.Max(0, places.ElementAtOrDefault(1)), Math.Max(0, places.ElementAtOrDefault(2)));
    }
}

/// <summary>Stadiums of club_stadiums.json. Clubs without an entry get an estimated one.</summary>
public static class StadiumStarts
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly Lazy<Dictionary<int, StadiumStart>> Known = new(() => Load(Services.PathService.ClubStadiumsPath));

    // Reason why the file could not be read, otherwise empty
    public static string Error { get; private set; } = "";

    public static Dictionary<int, StadiumStart> Load(string path)
    {
        try
        {
            Error = "";
            return JsonSerializer.Deserialize<Dictionary<int, StadiumStart>>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Error = $"{Path.GetFileName(path)}: {ex.Message}";
            return new();
        }
    }

    public static StadiumStart? Get(Team team) => team.Setup?.Stadium ?? Known.Value.GetValueOrDefault(team.Id);
}
