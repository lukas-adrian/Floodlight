using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

public enum GroundsTerrain { Meadow, Forest, City, Stadium }

public enum GroundsHintKind { Construction, Tight, Bad }

/// <summary>Something the player should see on the map. Without a building it belongs to the stadium.</summary>
public record GroundsHint(GroundsBuilding? Building, GroundsHintKind Kind, string Symbol, string Text, string Reason);

/// <summary>Wish of the fans, Served = part of those who want it and get it, 1 = all.</summary>
public record FanWish(GroundsWish Wish, double Served)
{
    public bool IsDone => Served >= 1;
}

/// <summary>A straight piece of road before it is built. Removes = it is already there and would be taken away.</summary>
public record RoadPlan(List<(int X, int Y)> Tiles, long Cost, bool Removes, string Obstacle);

/// <summary>Club grounds of the managed team: land, buildings, rents, matchday sales and parking.</summary>
public class GroundsManager
{
    // The map is made of 5 x 5 parcels, the stadium stands on the one in the middle
    public const int ParcelSize = 20;
    public const int ParcelsPerRow = 5;
    public const int ParcelCount = ParcelsPerRow * ParcelsPerRow;
    public const int MapSize = ParcelSize * ParcelsPerRow;
    // The outer tiles of a parcel are half of a road
    private const int Inner = ParcelSize - 2;
    public const int StadiumParcel = 12;
    private const int SouthParcel = 17;
    private const int EastParcel = 13;
    private static readonly string[] DefaultMap = ["CCCCF", "FMMMF", "MMSMM", "FMMMC", "FFMCC"];
    private const int StartParcels = 3;

    // Visitors by car, fewer with a railway station
    private const double CarShare = 0.35;
    private const double CarShareWithStation = 0.25;
    private const double PeoplePerCar = 2.8;
    // Who finds no space: this part stays at home
    private const double LostWithoutSpace = 0.5;
    private const double StartReserve = 1.1;
    public const int MaxParkingFee = 20;

    // Neighbours are not further away than a road
    private const int NearTiles = 2;
    // So many tiles of trees around a house are a forest
    private const int ForestTiles = 12;
    private const double ForestPrice = 0.7;
    private const double NoiseLoss = 0.2;
    private const double ParkBonus = 0.1;
    // Percent
    private const double MaxVisitorBonus = 5;
    private const double DemolitionShare = 0.1;
    private const double GoodCondition = 85;
    // Percent
    private const double MaxTraining = 10;
    private const double MaxSafety = 25;

    private readonly StadiumManager _stadium;
    private readonly Team _team;
    private readonly WorldSeason _season;
    private readonly string[] _map;
    private readonly HashSet<int> _cleared;

    public GroundsCatalog Catalog { get; } = GroundsCatalog.Load(PathService.ClubGroundsPath);
    public ClubGrounds Data { get; }

    public GroundsManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _stadium = stadium;
        _team = team;
        _season = season;
        _map = Catalog.Map.Count == ParcelsPerRow && Catalog.Map.All(r => r.Length == ParcelsPerRow) ? Catalog.Map.ToArray() : DefaultMap;
        // Also for saves from before the grounds. Without the file there is nothing to start with
        Data = stadium.Stadium.Grounds ?? Create();
        _cleared = Data.Cleared.ToHashSet();
        if (Catalog.Error == "")
        {
            stadium.Stadium.Grounds = Data;
            if (Data.Map != MapSize) MoveToNewMap();
            // The first car parks and those of the old map
            foreach (var building in Data.Buildings) Clear(building.X, building.Y, GetSize(building).Width, GetSize(building).Height);
        }
        UpdateTeam();
    }

    /// <summary>Every club starts with enough parking for its stadium, so nothing changes until it grows.</summary>
    private ClubGrounds Create()
    {
        var grounds = new ClubGrounds { Map = MapSize, Parcels = [StadiumParcel, EastParcel, SouthParcel] };
        if (Catalog.Buildings.FirstOrDefault(b => b.IsParking) is not { } parking) return grounds;

        double cars = _stadium.GetUsedCapacity() * StartReserve * CarShare / PeoplePerCar;
        int left = SouthParcel % ParcelsPerRow * ParcelSize + 1, top = SouthParcel / ParcelsPerRow * ParcelSize + 1;
        for (int y = top; y + parking.Height <= top + Inner && cars > 0; y += parking.Height)
            for (int x = left; x + parking.Width <= left + Inner && cars > 0; x += parking.Width)
            {
                int index = parking.Levels.FindIndex(l => l.Spaces >= cars);
                int level = index < 0 ? parking.Levels.Count : index + 1;
                grounds.Buildings.Add(new GroundsBuilding { Type = parking.Id, X = x, Y = y, Level = level });
                cars -= parking.Levels[level - 1].Spaces;
            }
        return grounds;
    }

    /// <summary>Saves from the small map of 3 x 3 parcels with 6 x 4 tiles: one old tile has become 3 x 3 new ones.</summary>
    private void MoveToNewMap()
    {
        const int oldWidth = 6, oldHeight = 4, oldRow = 3, factor = 3;
        Data.Parcels = Data.Parcels.Select(p => (p / oldRow + 1) * ParcelsPerRow + p % oldRow + 1).ToList();
        var old = Data.Buildings;
        Data.Buildings = new();
        var homeless = new List<GroundsBuilding>();
        foreach (var building in old)
        {
            var (width, height) = GetSize(building);
            (building.X, building.Y) = ((building.X / oldWidth + 1) * ParcelSize + 1 + building.X % oldWidth * factor,
                (building.Y / oldHeight + 1) * ParcelSize + 1 + building.Y % oldHeight * factor);
            if (IsFree(building.X, building.Y, width, height)) Data.Buildings.Add(building);
            else homeless.Add(building);
        }
        // Those that stood on two parcels, there are roads in between now. The big ones first
        foreach (var building in homeless.OrderByDescending(b => GetSize(b).Width * GetSize(b).Height))
        {
            var (width, height) = GetSize(building);
            var place = FindPlace(width, height);
            if (place == null && Enumerable.Range(0, ParcelCount).Where(p => IsForSale(p) && GetTerrain(p) != GroundsTerrain.City).OrderBy(GetDistance).Cast<int?>().FirstOrDefault() is { } gift)
            {
                Data.Parcels.Add(gift);
                place = FindPlace(width, height);
            }
            if (place is { } free) (building.X, building.Y) = free;
            Data.Buildings.Add(building);
        }
        Data.Map = MapSize;
    }

    private static int GetDistance(int parcel) => Math.Abs(parcel % ParcelsPerRow - StadiumParcel % ParcelsPerRow) + Math.Abs(parcel / ParcelsPerRow - StadiumParcel / ParcelsPerRow);

    private (int X, int Y)? FindPlace(int width, int height)
    {
        foreach (int parcel in Data.Parcels.OrderBy(GetDistance))
            for (int y = 1; y + height <= ParcelSize - 1; y++)
                for (int x = 1; x + width <= ParcelSize - 1; x++)
                    if ((parcel % ParcelsPerRow * ParcelSize + x, parcel / ParcelsPerRow * ParcelSize + y) is var place && IsFree(place.Item1, place.Item2, width, height))
                        return place;
        return null;
    }

    private bool IsFree(int x, int y, int width, int height) => GetPlaceObstacle(x, y, width, height) == "";

    // --- Landscape ---

    public GroundsTerrain GetTerrain(int parcel)
    {
        int column = parcel % ParcelsPerRow;
        // Not every club has the same surroundings
        if (_team.Id % 2 == 1) column = ParcelsPerRow - 1 - column;
        return parcel == StadiumParcel ? GroundsTerrain.Stadium : _map[parcel / ParcelsPerRow][column] switch
        {
            'F' => GroundsTerrain.Forest,
            'C' => GroundsTerrain.City,
            _   => GroundsTerrain.Meadow
        };
    }

    /// <summary>The same number for the same place at every start. 0 to 99.</summary>
    public int GetNoise(int x, int y, int salt = 0)
    {
        uint n = unchecked((uint)(x * 73856093 ^ y * 19349663 ^ (_team.Id * 31 + salt) * 83492791));
        n = unchecked((n ^ n >> 13) * 1274126177u);
        return (int)((n ^ n >> 16) % 100);
    }

    /// <summary>Roads run around the parcels of the club and the city. A country road passes the stadium.</summary>
    private bool HasRoad(int parcel) => parcel >= 0 && (GetTerrain(parcel) is GroundsTerrain.City or GroundsTerrain.Stadium || Data.Parcels.Contains(parcel));

    /// <summary>Road on the left side of a parcel, column = ParcelsPerRow: right side of the map.</summary>
    public bool HasVerticalRoad(int column, int row) => column is > 0 and < ParcelsPerRow
        && (column == StadiumParcel % ParcelsPerRow || HasRoad(row * ParcelsPerRow + column) || HasRoad(row * ParcelsPerRow + column - 1));

    /// <summary>Road on the upper side of a parcel.</summary>
    public bool HasHorizontalRoad(int column, int row) => row is > 0 and < ParcelsPerRow
        && (row == StadiumParcel / ParcelsPerRow + 1 || HasRoad(row * ParcelsPerRow + column) || HasRoad((row - 1) * ParcelsPerRow + column));

    private static bool IsBorder(int x, int y) => x % ParcelSize is 0 or ParcelSize - 1 || y % ParcelSize is 0 or ParcelSize - 1;

    public bool HasTree(int x, int y)
    {
        if (x < 0 || y < 0 || x >= MapSize || y >= MapSize || _cleared.Contains(y * MapSize + x)) return false;
        int parcel = GetParcel(x, y), column = parcel % ParcelsPerRow, row = parcel / ParcelsPerRow;
        if (IsBorder(x, y))
        {
            // No trees on the roads, and none at the crossings
            int left = (x + 1) / ParcelSize, top = (y + 1) / ParcelSize;
            if ((x + 1) % ParcelSize < 2 && (HasVerticalRoad(left, row) || HasVerticalRoad(left, Math.Max(0, row - 1)) || HasVerticalRoad(left, Math.Min(ParcelsPerRow - 1, row + 1)))) return false;
            if ((y + 1) % ParcelSize < 2 && (HasHorizontalRoad(column, top) || HasHorizontalRoad(Math.Max(0, column - 1), top) || HasHorizontalRoad(Math.Min(ParcelsPerRow - 1, column + 1), top))) return false;
        }
        return GetTerrain(parcel) switch
        {
            GroundsTerrain.Forest => GetNoise(x / 5, y / 5, 1) >= 12 && GetNoise(x, y) < 78,
            // Groups of trees
            GroundsTerrain.Meadow => GetNoise(x / 4, y / 4, 2) < 9 && GetNoise(x, y) < 50,
            _                     => false
        };
    }

    private int CountTrees(int x, int y, int width, int height)
    {
        int count = 0;
        for (int i = x; i < x + width; i++)
            for (int j = y; j < y + height; j++)
                if (HasTree(i, j)) count++;
        return count;
    }

    private void Clear(int x, int y, int width, int height)
    {
        for (int j = y; j < y + height; j++)
            for (int i = x; i < x + width; i++)
                if (HasTree(i, j) && _cleared.Add(j * MapSize + i)) Data.Cleared.Add(j * MapSize + i);
    }

    // --- Values of the buildings ---

    public GroundsType? GetType(GroundsBuilding building) => Catalog.Buildings.FirstOrDefault(b => b.Id == building.Type);

    private IEnumerable<(GroundsBuilding Building, GroundsType Type, GroundsLevel Level)> GetFinished() =>
        from building in Data.Buildings
        let type = GetType(building)
        where type != null && building.Level > 0
        select (building, type, type.Levels[Math.Min(building.Level, type.Levels.Count) - 1]);

    /// <summary>Sum of all buildings with this effect.</summary>
    public double GetEffect(string effect) => GetFinished().Sum(b => b.Type.GetEffects(b.Level).GetValueOrDefault(effect));

    public double GetVisitorFactor() => 1 + Math.Clamp(GetEffect("visitors"), 0, MaxVisitorBonus) / 100;

    /// <summary>Smaller clubs build cheaper and get lower rents.</summary>
    public long Scale(long amount) => amount == 0 ? 0 : PlayerMarket.Round(amount * _stadium.GetCostLevel());

    private static bool IsNextTo(int x, int y, int width, int height, int x2, int y2, int width2, int height2) =>
        x <= x2 + width2 + NearTiles && x2 <= x + width + NearTiles && y <= y2 + height2 + NearTiles && y2 <= y + height + NearTiles;

    /// <summary>Rent of a house: noise next door is bad, a park or a forest is good.</summary>
    public double GetRentFactor(GroundsType type, int x, int y)
    {
        if (!type.Quiet) return 1;
        bool IsNear(GroundsBuilding b, GroundsType t) => IsNextTo(x, y, type.Width, type.Height, b.X, b.Y, t.Width, t.Height);
        var near = GetFinished().Where(b => (b.Building.X, b.Building.Y) != (x, y) && IsNear(b.Building, b.Type)).ToList();
        // The trees on the place itself have to go
        bool isGreen = near.Any(b => b.Type.Improves) || CountTrees(x - NearTiles, y - NearTiles, type.Width + 2 * NearTiles, type.Height + 2 * NearTiles)
            - CountTrees(x, y, type.Width, type.Height) >= ForestTiles;
        return 1 - (IsLoud(type, x, y) ? NoiseLoss : 0) + (isGreen ? ParkBonus : 0);
    }

    /// <summary>Is a loud building or the stadium next to a house that needs quiet?</summary>
    private bool IsLoud(GroundsType type, int x, int y) => type.Quiet
        && (GetFinished().Any(b => b.Type.Loud && (b.Building.X, b.Building.Y) != (x, y) && IsNextTo(x, y, type.Width, type.Height, b.Building.X, b.Building.Y, b.Type.Width, b.Type.Height))
            || IsNextTo(x, y, type.Width, type.Height, StadiumParcel % ParcelsPerRow * ParcelSize + 1, StadiumParcel / ParcelsPerRow * ParcelSize + 1, Inner, Inner));

    /// <summary>Income and upkeep per season without the matches.</summary>
    public (long Income, long Upkeep) GetYear(GroundsType type, GroundsLevel level, int x, int y) =>
        ((long)(Scale(level.Income) * GetRentFactor(type, x, y)), Scale(level.Upkeep));

    /// <summary>All buildings together per season, without the matches.</summary>
    public long GetResult() => GetFinished().Sum(b => GetYear(b.Type, b.Level, b.Building.X, b.Building.Y) is var y ? y.Income - y.Upkeep : 0);

    // --- Matches ---

    public int GetSpaces() => GetFinished().Sum(b => b.Level.Spaces);

    private double GetCarShare() => _stadium.Stadium.Has(StadiumFeature.Parking) ? CarShareWithStation : CarShare;

    /// <summary>Part of the fans that still comes, with the present spaces and the fee.</summary>
    public double GetParkingFactor(double fans)
    {
        if (fans <= 0 || Catalog.Buildings.All(b => !b.IsParking)) return 1;
        double byCar = fans * GetCarShare();
        double lost = Math.Max(0, byCar - GetSpaces() * PeoplePerCar) * LostWithoutSpace;
        // A small fee keeps few away, half a ticket almost every third car
        double fee = Data.ParkingFee / Math.Max(1, _stadium.GetUsualPrice() * 0.5);
        lost += (byCar - lost) * Math.Min(1, fee * fee * 0.3);
        return Math.Clamp(1 - lost / fans, 0, 1);
    }

    public int GetCars(int visitors) => (int)Math.Min(GetSpaces(), visitors * GetCarShare() / PeoplePerCar);

    /// <summary>Spaces a full stadium needs.</summary>
    public int GetNeededSpaces() => (int)Math.Ceiling(_stadium.GetUsedCapacity() * GetCarShare() / PeoplePerCar);

    /// <summary>Stands and parking at one home match. More stands than guests bring nothing.</summary>
    public double GetMatchIncome(MatchVisitors match)
    {
        double sales = 0;
        foreach (var kind in GetFinished().Where(b => b.Type.Sales != null).GroupBy(b => b.Type))
            sales += Math.Min(match.Visitors, (double)kind.Key.Sales!.Guests * kind.Count()) * kind.Key.Sales.PerVisitor;
        return sales * _stadium.GetUsualPrice() + match.Cars * Data.ParkingFee;
    }

    // --- Wishes of the fans ---

    // Mood after a home match if all wishes are fulfilled. Nothing is taken away if they are not
    private const double WishMood = 1.5;
    private const double ComplaintChance = 0.35;

    /// <summary>What the crowd of the last home match asks for, the worst first.</summary>
    public List<FanWish> GetWishes()
    {
        double visitors = _stadium.Stadium.History.FirstOrDefault()?.Visitors is > 0 and var last ? last : Math.Min(_stadium.GetUsedCapacity(), _stadium.GetUsualVisitors());
        var finished = GetFinished().ToList();
        var wishes = new List<FanWish>();
        foreach (var wish in Catalog.Wishes.Where(w => visitors >= w.From && Catalog.Buildings.Any(b => w.Buildings.ContainsKey(b.Id))))
        {
            bool isParking = Catalog.Buildings.Any(b => b.IsParking && wish.Buildings.ContainsKey(b.Id));
            double wanted = visitors * (isParking ? GetCarShare() : wish.Share);
            double served = finished.Where(b => wish.Buildings.ContainsKey(b.Type.Id))
                .Sum(b => b.Type.IsParking ? b.Level.Spaces * PeoplePerCar : wish.Buildings[b.Type.Id]);
            served += Data.Roads.Values.Sum(r => wish.Buildings.GetValueOrDefault(r));
            if (_stadium.Stadium.Has(StadiumFeature.Catering)) served += visitors * wish.Catering;
            wishes.Add(new FanWish(wish, wanted <= 0 ? 1 : Math.Min(1, served / wanted)));
        }
        return wishes.OrderBy(w => w.Served).ToList();
    }

    /// <summary>Percent more mood after every home match.</summary>
    public double GetWishMood(List<FanWish> wishes) => wishes.Count == 0 ? 0 : WishMood * wishes.Average(w => w.Served);

    public static double MaxWishMood => WishMood;

    /// <summary>After a home match: good service makes happy, and now and then somebody complains.</summary>
    public void CloseMatch(DateTime day, Random random)
    {
        var wishes = GetWishes();
        _stadium.ChangeFanMood(GetWishMood(wishes));
        var open = wishes.Where(w => !w.IsDone).ToList();
        if (open.Count > 0 && random.NextDouble() < ComplaintChance && open[random.Next(open.Count)] is var wish)
            _stadium.Stadium.AddNews(day, Tr.F($"A fan says: \"{wish.Wish.GetText(wish.Served)}\""));
    }

    // --- Hints for the map ---

    // From this share on a car park is called almost full
    private const double TightShare = 0.9;

    /// <summary>Where something goes wrong or is being built. Only shows what the other methods calculate.</summary>
    public List<GroundsHint> GetHints()
    {
        var hints = new List<GroundsHint>();
        var finished = GetFinished().ToList();
        int spaces = GetSpaces(), needed = GetNeededSpaces();

        if (spaces < needed && Catalog.Buildings.Any(b => b.IsParking))
            hints.Add(new GroundsHint(null, GroundsHintKind.Tight, "🅿", Tr.F($"{needed - spaces:N0} spaces missing"),
                Tr.F($"A sold out stadium needs {needed:N0} spaces, there are {spaces:N0}.")));

        // After an extension the last match says nothing about a full car park any more
        if (_stadium.Stadium.History.FirstOrDefault(m => m.Spaces > 0) is { } last && spaces > 0)
        {
            bool isFull = last.Cars >= last.Spaces && spaces <= last.Spaces;
            double share = (double)last.Cars / spaces;
            if (isFull || share > TightShare)
                foreach (var (building, _, _) in finished.Where(b => b.Level.Spaces > 0))
                    hints.Add(isFull
                        ? new GroundsHint(building, GroundsHintKind.Bad, "🚗", Tr.T("Car park full"),
                            Tr.T("Too many cars: all spaces were taken at the last home match and fans stayed at home. Extend a car park or build another one."))
                        : new GroundsHint(building, GroundsHintKind.Tight, "🚗", Tr.T("Car park almost full"),
                            Tr.F($"The cars of the last home match need {share * 100:0} % of all spaces. With more visitors it gets tight.")));
        }

        foreach (var (building, type, level) in finished.Where(b => b.Level.Income > 0 && IsLoud(b.Type, b.Building.X, b.Building.Y)))
            hints.Add(new GroundsHint(building, GroundsHintKind.Tight, "🔊", Tr.F($"Noise: {-NoiseLoss * 100:0} % rent"),
                Tr.T("The stadium or a loud building is next door, so people pay less rent. A park or many trees next to it make up for a part of it.")));

        // The stands that were built last are too many
        if (_stadium.Stadium.History.FirstOrDefault() is { Visitors: > 0 } match)
            foreach (var kind in finished.Where(b => b.Type.Sales is { Guests: > 0 }).GroupBy(b => b.Type))
            {
                int guests = kind.Key.Sales!.Guests, useful = (match.Visitors + guests - 1) / guests;
                foreach (var (building, _, _) in kind.Skip(useful))
                    hints.Add(new GroundsHint(building, GroundsHintKind.Tight, "👥", Tr.T("Too few guests"),
                        Tr.F($"The last home match had {match.Visitors:N0} visitors. The other stands of this kind are enough for them, this one sells nothing.")));
            }

        foreach (var building in Data.Buildings)
            if (building.BuildUntil is { } ready)
                hints.Add(new GroundsHint(building, GroundsHintKind.Construction, "🚧", Tr.F($"Ready on {ready:dd.MM.yyyy}"), ""));
        return hints;
    }

    // --- Booking ---

    /// <summary>One day: finished buildings, rents, and the clinic helps the injured. Returns the money.</summary>
    public double RunDay(DateTime day, Random random)
    {
        foreach (var building in Data.Buildings.Where(b => b.BuildUntil <= day).ToList())
        {
            building.BuildUntil = null;
            building.Level++;
            _stadium.Stadium.AddNews(day, Tr.F($"Finished: {GetName(building)}"));
            UpdateTeam();
        }
        foreach (int parcel in Data.Demolitions.Where(d => d.Value <= day).Select(d => d.Key).ToList())
        {
            Data.Demolitions.Remove(parcel);
            _stadium.Stadium.AddNews(day, Tr.T("The old houses are gone, the club can build on the city land."));
        }
        double healing = GetEffect("healing");
        if (healing > 0)
            foreach (var player in _team.Players.Where(p => p.InjuryDaysRemaining > 1 && random.NextDouble() < healing))
                player.InjuryDaysRemaining--;
        // Only up to a good level, the training does the rest
        double condition = GetEffect("condition"), freshness = GetEffect("freshness"), motivation = GetEffect("motivation");
        foreach (var player in _team.Players.Where(p => p.InjuryDaysRemaining == 0))
        {
            if (player.Condition < GoodCondition) player.Condition = Math.Min(GoodCondition, player.Condition + condition);
            if (player.Freshness < 100) player.Freshness = Math.Min(100, player.Freshness + freshness);
            if (player.Motivation < GoodCondition) player.Motivation = Math.Min(GoodCondition, player.Motivation + motivation);
        }
        return GetResult() / 365.0;
    }

    /// <summary>Rents and upkeep for these days, buildings under construction count from the day they are ready.</summary>
    public double Forecast(DateTime from, DateTime until)
    {
        double sum = 0;
        foreach (var building in Data.Buildings)
        {
            if (GetType(building) is not { } type) continue;
            double Year(int level) => level == 0 ? 0
                : GetYear(type, type.Levels[Math.Min(level, type.Levels.Count) - 1], building.X, building.Y) is var y ? y.Income - y.Upkeep : 0;
            double days = Math.Max(0, (until.Date - from.Date).Days);
            double later = building.BuildUntil is { } ready ? Math.Clamp((until.Date - ready.Date).Days, 0, days) : 0;
            sum += (Year(building.Level) * (days - later) + (later > 0 ? Year(building.Level + 1) * later : 0)) / 365.0;
        }
        return sum;
    }

    private void UpdateTeam()
    {
        _team.GroundsAttraction = GetEffect("attraction");
        _team.GroundsTraining = Math.Min(MaxTraining, GetEffect("training"));
        _team.GroundsSafety = Math.Min(MaxSafety, GetEffect("injuries"));
        _team.GroundsTrust = GetEffect("trust");
    }

    public string GetName(GroundsBuilding building) => GetType(building) is not { } type ? building.Type
        : type.Levels.Count > 1 ? Tr.F($"{type.Name}, level {Math.Max(1, building.Level)}") : type.Name;

    // --- Land and construction. Empty text = done ---

    public static int GetParcel(int x, int y) => y / ParcelSize * ParcelsPerRow + x / ParcelSize;

    public bool IsForSale(int parcel) => !Data.Parcels.Contains(parcel) && parcel != StadiumParcel;

    /// <summary>Day on which the old houses of a city parcel are gone, null if nothing is being pulled down.</summary>
    public DateTime? GetDemolitionEnd(int parcel) => Data.Demolitions.TryGetValue(parcel, out var end) ? end : null;

    /// <summary>Parcels that belong to the club or can belong to it.</summary>
    public int GetParcelLimit() => Enumerable.Range(0, ParcelCount).Count(p => Data.Parcels.Contains(p) || IsForSale(p));

    public bool IsOwned(int x, int y) => Data.Parcels.Contains(GetParcel(x, y));

    /// <summary>Every further parcel is more expensive, the neighbours know what the club wants.</summary>
    public long GetLandCost(int parcel) => PlayerMarket.Round(Catalog.LandPerTile * ParcelSize * ParcelSize * _stadium.GetCostLevel()
        * GetTerrain(parcel) switch { GroundsTerrain.Forest => ForestPrice, GroundsTerrain.City => Catalog.CityFactor, _ => 1 } * (1 + 0.25 * Math.Max(0, Data.Parcels.Count - StartParcels)));

    public string BuyLand(int parcel, DateTime today)
    {
        if (Data.Parcels.Contains(parcel)) return Tr.T("This land already belongs to the club.");
        if (!IsForSale(parcel)) return Tr.T("Nobody sells this land.");
        long cost = GetLandCost(parcel);
        if (cost > _team.TransferBudgetEur) return Tr.T("You do not have that much money.");
        _season.Finances.Book(_team, FinanceCategory.Construction, -cost);
        Data.Parcels.Add(parcel);
        if (GetTerrain(parcel) == GroundsTerrain.City) Data.Demolitions[parcel] = today.Date.AddDays(Catalog.CityWeeks * 7);
        return "";
    }

    public GroundsBuilding? GetBuilding(int x, int y) => Data.Buildings.FirstOrDefault(b =>
        x >= b.X && y >= b.Y && x < b.X + GetSize(b).Width && y < b.Y + GetSize(b).Height);

    /// <summary>Kinds that are no longer in the file still take room.</summary>
    public (int Width, int Height) GetSize(GroundsBuilding building) => GetType(building) is { } type ? (type.Width, type.Height) : (3, 3);

    /// <summary>Upper left corner for a building whose middle should be here, moved away from the roads.</summary>
    public static (int X, int Y) GetPlace(GroundsType type, int x, int y)
    {
        int Move(int middle, int size)
        {
            int start = middle / ParcelSize * ParcelSize + 1;
            return Math.Clamp(middle - size / 2, start, Math.Max(start, start + Inner - size));
        }
        return (Move(x, type.Width), Move(y, type.Height));
    }

    public string GetObstacle(GroundsType type, int x, int y)
    {
        if (type.Max > 0 && Data.Buildings.Count(b => b.Type == type.Id) >= type.Max) return Tr.F($"{type.Name}: not more than {type.Max}.");
        if (GetPlaceObstacle(x, y, type.Width, type.Height, type.IsRoad) is { Length: > 0 } obstacle) return obstacle;
        return GetBuildCost(type, x, y) > _team.TransferBudgetEur ? Tr.T("You do not have that much money.") : "";
    }

    /// <summary>First step together with the trees that have to go.</summary>
    public long GetBuildCost(GroundsType type, int x, int y) => Scale(type.Levels[0].Cost) + GetClearingCost(type, x, y);

    public long GetClearingCost(GroundsType type, int x, int y) => Scale(CountTrees(x, y, type.Width, type.Height) * Catalog.Clearing);

    private string GetPlaceObstacle(int x, int y, int width, int height, bool isRoad = false)
    {
        if (x < 0 || y < 0 || x + width > MapSize || y + height > MapSize) return Tr.T("There is not enough room here.");
        for (int i = x; i < x + width; i++)
            for (int j = y; j < y + height; j++)
            {
                if (!IsOwned(i, j)) return Tr.T("This land does not belong to the club.");
                if (GetDemolitionEnd(GetParcel(i, j)) is { } end) return Tr.F($"The old houses are still being pulled down, until {end:dd.MM.yyyy}.");
                if (GetParcel(i, j) == StadiumParcel) return Tr.T("The stadium is in the way.");
                if (IsBorder(i, j)) return Tr.T("The road is in the way.");
                if (GetBuilding(i, j) != null) return Tr.T("There is already a building here.");
                if (!isRoad && GetRoad(i, j) != null) return Tr.T("The road is in the way.");
            }
        return "";
    }

    public string Build(GroundsType type, int x, int y, DateTime today)
    {
        if (GetObstacle(type, x, y) is { Length: > 0 } obstacle) return obstacle;
        _season.Finances.Book(_team, FinanceCategory.Construction, -GetBuildCost(type, x, y));
        Clear(x, y, type.Width, type.Height);
        Data.Buildings.Add(new GroundsBuilding { Type = type.Id, X = x, Y = y, BuildUntil = today.Date.AddDays(type.Levels[0].Weeks * 7) });
        return "";
    }

    // --- Own roads ---

    /// <summary>Kind of the road or footpath on this tile, null = none.</summary>
    public string? GetRoad(int x, int y) => Data.Roads.GetValueOrDefault(y * MapSize + x);

    /// <summary>Straight line from one tile to another, along the longer side. The big roads in between are crossed.</summary>
    public RoadPlan PlanRoad(GroundsType type, (int X, int Y) from, (int X, int Y) to)
    {
        int dx = to.X - from.X, dy = to.Y - from.Y, length = Math.Max(Math.Abs(dx), Math.Abs(dy));
        bool isWide = Math.Abs(dx) >= Math.Abs(dy);
        var line = Enumerable.Range(0, length + 1).Select(i => isWide ? (X: from.X + i * Math.Sign(dx), from.Y) : (from.X, Y: from.Y + i * Math.Sign(dy)))
            .Where(t => !IsBorder(t.X, t.Y)).ToList();
        var missing = line.Where(t => GetRoad(t.X, t.Y) != type.Id).ToList();
        if (missing.Count == 0) return new RoadPlan(line, 0, true, "");
        string obstacle = missing.Select(t => GetPlaceObstacle(t.X, t.Y, 1, 1, true)).FirstOrDefault(o => o != "") ?? "";
        // Rounded once, otherwise small clubs would pay nothing for a tile
        long cost = Scale(missing.Count * type.Levels[0].Cost + missing.Count(t => HasTree(t.X, t.Y)) * Catalog.Clearing);
        if (obstacle == "" && cost > _team.TransferBudgetEur) obstacle = Tr.T("You do not have that much money.");
        return new RoadPlan(missing, cost, false, obstacle);
    }

    public string BuildRoad(GroundsType type, RoadPlan plan)
    {
        if (plan.Obstacle != "") return plan.Obstacle;
        if (!plan.Removes) _season.Finances.Book(_team, FinanceCategory.Construction, -plan.Cost);
        foreach (var (x, y) in plan.Tiles)
        {
            if (plan.Removes)
            {
                Data.Roads.Remove(y * MapSize + x);
                continue;
            }
            Clear(x, y, 1, 1);
            Data.Roads[y * MapSize + x] = type.Id;
        }
        return "";
    }

    /// <summary>Null at the highest level or while the builders are there.</summary>
    public GroundsLevel? GetNextLevel(GroundsBuilding building) =>
        building.BuildUntil == null && GetType(building) is { } type && building.Level < type.Levels.Count ? type.Levels[building.Level] : null;

    public string Upgrade(GroundsBuilding building, DateTime today)
    {
        if (GetNextLevel(building) is not { } next) return Tr.T("This building cannot be extended now.");
        if (Scale(next.Cost) > _team.TransferBudgetEur) return Tr.T("You do not have that much money.");
        _season.Finances.Book(_team, FinanceCategory.Construction, -Scale(next.Cost));
        building.BuildUntil = today.Date.AddDays(next.Weeks * 7);
        return "";
    }

    public long GetDemolitionCost(GroundsBuilding building) => GetType(building) is { } type
        ? Scale((long)(type.Levels.Take(Math.Max(1, building.Level)).Sum(l => l.Cost) * DemolitionShare)) : 0;

    public string Demolish(GroundsBuilding building)
    {
        long cost = GetDemolitionCost(building);
        if (cost > _team.TransferBudgetEur) return Tr.T("You do not have that much money.");
        _season.Finances.Book(_team, FinanceCategory.Construction, -cost);
        Data.Buildings.Remove(building);
        UpdateTeam();
        return "";
    }
}
