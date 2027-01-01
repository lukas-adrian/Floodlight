namespace Floodlight.Core.Services.World;

/// <summary>House or garden of the town. Size = squares on every side, Kind = look from 0 to 99.</summary>
public record GroundsHouse(int Square, int Size, int Kind);

/// <summary>
/// Everything around the stadium that was there before the club: forests, towns, farms and public roads.
/// Made from the id of the club, so it is always the same one and does not have to be saved.
/// </summary>
public class GroundsLandscape
{
    public const int SquaresPerRow = 102;
    public const int StadiumFirst = 48;
    public const int StadiumSquares = 6;
    // Old saves have land and buildings here, so the roads are straight
    private const int QuietFirst = 34;
    private const int QuietLast = 67;
    // No houses and no forest right next to the stadium
    private const int StartFirst = 45;
    private const int StartLast = 63;
    private const double ForestLimit = 0.56;
    private const int LongRoad = 1000;

    private readonly int _seed;
    private readonly Random _random;
    private readonly bool[] _roads = new bool[SquaresPerRow * SquaresPerRow];
    private readonly GroundsTerrain[] _terrain = new GroundsTerrain[SquaresPerRow * SquaresPerRow];
    private readonly GroundsHouse?[] _houseOf = new GroundsHouse?[SquaresPerRow * SquaresPerRow];
    private readonly List<(double X, double Y, double Radius)> _towns = new();

    public List<GroundsHouse> Houses { get; } = new();

    public GroundsLandscape(int seed)
    {
        _seed = seed;
        _random = new Random(seed * 7919 + 17);
        AddTowns();
        for (int row = 0; row < SquaresPerRow; row++)
            for (int column = 0; column < SquaresPerRow; column++)
                _terrain[row * SquaresPerRow + column] = IsStadium(column, row) ? GroundsTerrain.Stadium
                    : IsTown(column, row) ? GroundsTerrain.City : IsForestAt(column + 0.5, row + 0.5) ? GroundsTerrain.Forest : GroundsTerrain.Meadow;
        AddRoads();
        AddHouses();
    }

    public GroundsTerrain GetTerrain(int square) => _terrain[square];
    public bool IsRoad(int square) => _roads[square];
    public bool IsRoad(int column, int row) => IsInside(column, row) && _roads[row * SquaresPerRow + column];
    public GroundsHouse? GetHouse(int square) => _houseOf[square];

    public static IEnumerable<int> GetSquares(GroundsHouse house) =>
        from row in Enumerable.Range(0, house.Size)
        from column in Enumerable.Range(0, house.Size)
        select house.Square + row * SquaresPerRow + column;

    private static bool IsInside(int column, int row) => column >= 0 && row >= 0 && column < SquaresPerRow && row < SquaresPerRow;
    private static bool IsBetween(int value, int first, int last) => value >= first && value <= last;
    private static bool IsStadium(int column, int row) =>
        IsBetween(column, StadiumFirst, StadiumFirst + StadiumSquares - 1) && IsBetween(row, StadiumFirst, StadiumFirst + StadiumSquares - 1);
    private static bool IsQuiet(int column, int row) => IsBetween(column, QuietFirst, QuietLast) && IsBetween(row, QuietFirst, QuietLast);
    private static bool IsStart(double column, double row) => column >= StartFirst && column < StartLast && row >= StartFirst && row < StartLast;

    // --- Forests and towns ---

    private double GetHash(int x, int y, int salt)
    {
        uint n = unchecked((uint)(x * 73856093 ^ y * 19349663 ^ (_seed * 31 + salt) * 83492791));
        n = unchecked((n ^ n >> 13) * 1274126177u);
        return ((n ^ n >> 16) & 0xFFFF) / 65536.0;
    }

    /// <summary>Soft hills from 0 to 1, size = squares from one to the next.</summary>
    private double GetWave(double x, double y, double size, int salt)
    {
        x /= size;
        y /= size;
        int left = (int)Math.Floor(x), top = (int)Math.Floor(y);
        static double Smooth(double t) => t * t * (3 - 2 * t);
        double fx = Smooth(x - left), fy = Smooth(y - top);
        double upper = GetHash(left, top, salt) * (1 - fx) + GetHash(left + 1, top, salt) * fx;
        double lower = GetHash(left, top + 1, salt) * (1 - fx) + GetHash(left + 1, top + 1, salt) * fx;
        return upper * (1 - fy) + lower * fy;
    }

    /// <summary>In squares, also between them, so the edge of the forest is not made of corners.</summary>
    public bool IsForestAt(double x, double y) => !IsStart(x, y) && GetWave(x, y, 15, 11) * 0.7 + GetWave(x, y, 5, 12) * 0.3 > ForestLimit;

    private void AddTowns()
    {
        double angle = _random.NextDouble() * 2 * Math.PI;
        int count = 2 + _random.Next(2);
        for (int i = 0; i < count; i++)
        {
            // The first one is the town of the club, the others are villages
            double distance = i == 0 ? 27 : 32 + _random.Next(12), radius = i == 0 ? 20 : 9 + _random.Next(6);
            _towns.Add((51 + Math.Cos(angle) * distance, 51 + Math.Sin(angle) * distance, radius));
            angle += 2 * Math.PI / count + (_random.NextDouble() - 0.5) * 0.8;
        }
    }

    private bool IsTown(int column, int row) => !IsStart(column, row) && _towns.Any(t =>
    {
        double x = column - t.X, y = row - t.Y;
        return Math.Sqrt(x * x + y * y) < t.Radius * (0.6 + 0.65 * GetWave(column, row, 7, 21));
    });

    // --- Roads ---

    private readonly record struct RoadStep(int Column, int Row, int Dx, int Dy);

    private void AddRoads()
    {
        const int first = StadiumFirst - 1, last = StadiumFirst + StadiumSquares;
        for (int i = first; i <= last; i++)
        {
            SetRoad(i, first);
            SetRoad(i, last);
            SetRoad(first, i);
            SetRoad(last, i);
        }
        // Four country roads from the stadium to the edge of the map
        var country = new List<RoadStep>();
        foreach (var (column, row, dx, dy) in new[] { (first, last, -1, 0), (last, last, 1, 0), (first, first, 0, -1), (first, last, 0, 1) })
        {
            int x = column + dx, y = row + dy;
            for (; IsQuiet(x, y); x += dx, y += dy) SetRoad(x, y);
            country.AddRange(Walk(x, y, dx, dy, LongRoad));
        }
        AddBranches(country, 3);
        foreach (var town in _towns) ConnectTown((int)town.X, (int)town.Y);
    }

    /// <summary>A road into the middle of a town that has none, and the streets there.</summary>
    private void ConnectTown(int column, int row)
    {
        const int near = 4;
        if (!IsInside(column, row) || IsQuiet(column, row)) return;
        if (Enumerable.Range(-near, 2 * near + 1).Any(x => Enumerable.Range(-near, 2 * near + 1).Any(y => IsRoad(column + x, row + y)))) return;
        var starts = Enumerable.Range(0, _roads.Length).Where(s => _roads[s]).Select(s => (Column: s % SquaresPerRow, Row: s / SquaresPerRow))
            .Where(s => !IsQuiet(s.Column, s.Row)).OrderBy(s => Math.Abs(s.Column - column) + Math.Abs(s.Row - row)).Take(200);
        foreach (var start in starts)
            foreach (bool isColumnFirst in new[] { true, false })
            {
                var steps = new List<RoadStep>();
                var (x, y) = start;
                while ((x, y) != (column, row))
                {
                    var (dx, dy) = x != column && (isColumnFirst || y == row) ? (Math.Sign(column - x), 0) : (0, Math.Sign(row - y));
                    (x, y) = (x + dx, y + dy);
                    steps.Add(new RoadStep(x, y, dx, dy));
                }
                if (steps.Any(s => IsQuiet(s.Column, s.Row) || IsRoad(s.Column, s.Row))) continue;
                foreach (var step in steps) SetRoad(step.Column, step.Row);
                // And out on the other side
                var last = steps[^1];
                steps.AddRange(Walk(column + last.Dx, row + last.Dy, last.Dx, last.Dy, 8 + _random.Next(12)));
                AddBranches(steps, 3);
                return;
            }
    }

    private void SetRoad(int column, int row) => _roads[row * SquaresPerRow + column] = true;

    /// <summary>A road that winds its way through the country, until it is long enough or meets another one.</summary>
    private List<RoadStep> Walk(int column, int row, int dx, int dy, int length)
    {
        var steps = new List<RoadStep>();
        int straight = _random.Next(4, 13), aside = 0, side = 1;
        while (length-- > 0)
        {
            if (!IsInside(column, row) || IsQuiet(column, row) || IsRoad(column, row)) break;
            var (stepX, stepY) = aside > 0 ? (dy * side, dx * side) : (dx, dy);
            SetRoad(column, row);
            steps.Add(new RoadStep(column, row, stepX, stepY));
            // Another road next to it: they are connected now
            var (last, secondLast) = (steps[^1], steps.Count > 1 ? steps[^2] : default);
            if (steps.Count > 2 && GetNeighbours(last.Column, last.Row).Any(n => IsRoad(n.Column, n.Row) && (n.Column, n.Row) != (secondLast.Column, secondLast.Row))) break;
            if (aside > 0) aside--;
            else if (--straight == 0)
            {
                straight = _random.Next(4, 13);
                aside = _random.Next(1, 6);
                side = _random.Next(2) * 2 - 1;
                (stepX, stepY) = (dy * side, dx * side);
            }
            column += stepX;
            row += stepY;
        }
        return steps;
    }

    private static IEnumerable<(int Column, int Row)> GetNeighbours(int column, int row) => [(column - 1, row), (column + 1, row), (column, row - 1), (column, row + 1)];

    /// <summary>Few side roads in the country, many in a town.</summary>
    private void AddBranches(List<RoadStep> road, int depth)
    {
        if (depth == 0) return;
        int next = _random.Next(3, 9);
        foreach (var step in road)
        {
            if (--next > 0) continue;
            bool isTown = IsTown(step.Column, step.Row);
            next = isTown ? _random.Next(4, 8) : _random.Next(11, 24);
            foreach (int side in _random.Next(2) == 0 ? new[] { 1, -1 } : [-1, 1])
            {
                int dx = step.Dy * side, dy = step.Dx * side;
                int column = step.Column + dx, row = step.Row + dy;
                // Not right next to another side road
                bool isFree = Enumerable.Range(-3, 7).All(i => !IsRoad(column + step.Dx * i + dx, row + step.Dy * i + dy)) && !IsRoad(column, row);
                if (isFree) AddBranches(Walk(column, row, dx, dy, isTown ? _random.Next(6, 20) : _random.Next(10, 40)), depth - 1);
                if (!isTown) break;
            }
        }
    }

    // --- Houses ---

    private void AddHouses()
    {
        for (int row = 0; row < SquaresPerRow; row++)
            for (int column = 0; column < SquaresPerRow; column++)
            {
                if (!CanBuild(column, row) || !IsTown(column, row)) continue;
                int kind = (int)(GetHash(column, row, 31) * 100);
                bool isBig = GetHash(column, row, 32) < 0.6 && new[] { (1, 0), (0, 1), (1, 1) }.All(o => CanBuild(column + o.Item1, row + o.Item2) && IsTown(column + o.Item1, row + o.Item2));
                AddHouse(new GroundsHouse(row * SquaresPerRow + column, isBig ? 2 : 1, kind));
            }
        // Farms at the country roads
        for (int row = 0; row < SquaresPerRow; row++)
            for (int column = 0; column < SquaresPerRow; column++)
            {
                if (!IsRoad(column, row) || IsQuiet(column, row) || GetHash(column, row, 33) > 0.09) continue;
                foreach (var (x, y) in GetNeighbours(column, row))
                {
                    if (!CanBuild(x, y) || IsQuiet(x, y)) continue;
                    AddHouse(new GroundsHouse(y * SquaresPerRow + x, 1, 30 + (int)(GetHash(x, y, 34) * 45)));
                    break;
                }
            }
    }

    private bool CanBuild(int column, int row) => IsInside(column, row) && !IsRoad(column, row) && !IsStadium(column, row) && !IsStart(column, row) && _houseOf[row * SquaresPerRow + column] == null;

    private void AddHouse(GroundsHouse house)
    {
        Houses.Add(house);
        foreach (int square in GetSquares(house))
        {
            _houseOf[square] = house;
            _terrain[square] = GroundsTerrain.City;
        }
    }
}
