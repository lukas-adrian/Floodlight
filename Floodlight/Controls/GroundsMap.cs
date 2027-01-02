using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Floodlight.Core.Models;
using Floodlight.Core.Models.Stadium;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Controls;

/// <summary>What is marked on the map. Plan = kind of building that is about to be built.</summary>
public record GroundsSelection(GroundsBuilding? Building = null, LandPlan? Land = null, (int X, int Y)? Tile = null, GroundsType? Plan = null, bool Center = false, PlannedItem? Planned = null);

/// <summary>
/// The club grounds from above. The ground is flat, buildings rise to the upper left, so the front and the right side can be seen.
/// X goes to the right, Y down, Z up. One unit is one tile, about ten metres. Wheel = zoom, drag = move.
/// </summary>
public class GroundsMap : Control
{
    private const double LeanX = 0.25;
    private const double LeanY = 0.75;
    private const double MaxZoom = 44;
    private const double PriceZoom = 6;
    // Further away only the colours can be seen
    private const double FarZoom = 7;
    private const double StartZoom = 15;
    // From this zoom on windows, cars and other small things are drawn
    private const double DetailZoom = 11;
    private const double DragDistance = 5;
    private const double FloorHeight = 0.42;

    public static readonly StyledProperty<GroundsManager?> ManagerProperty = AvaloniaProperty.Register<GroundsMap, GroundsManager?>(nameof(Manager));
    public static readonly StyledProperty<ClubStadium?> StadiumProperty = AvaloniaProperty.Register<GroundsMap, ClubStadium?>(nameof(Stadium));
    public static readonly StyledProperty<Team?> TeamProperty = AvaloniaProperty.Register<GroundsMap, Team?>(nameof(Team));
    public static readonly StyledProperty<GroundsSelection?> SelectionProperty = AvaloniaProperty.Register<GroundsMap, GroundsSelection?>(nameof(Selection));
    // Changes after every construction, the grounds themselves stay the same object
    public static readonly StyledProperty<int> VersionProperty = AvaloniaProperty.Register<GroundsMap, int>(nameof(Version));
    // Part of the parking spaces with a car, in percent
    public static readonly StyledProperty<double> CarsProperty = AvaloniaProperty.Register<GroundsMap, double>(nameof(Cars));
    // Signs above the buildings, a click on one of them gets the hint
    public static readonly StyledProperty<IReadOnlyList<GroundsHint>?> HintsProperty = AvaloniaProperty.Register<GroundsMap, IReadOnlyList<GroundsHint>?>(nameof(Hints));
    public static readonly StyledProperty<ICommand?> HintCommandProperty = AvaloniaProperty.Register<GroundsMap, ICommand?>(nameof(HintCommand));
    // Gets the tile as (int X, int Y)
    public static readonly StyledProperty<ICommand?> TileCommandProperty = AvaloniaProperty.Register<GroundsMap, ICommand?>(nameof(TileCommand));

    // Right click on something that is only planned, gets it
    public static readonly StyledProperty<ICommand?> PlannedCommandProperty = AvaloniaProperty.Register<GroundsMap, ICommand?>(nameof(PlannedCommand));
    public ICommand? PlannedCommand { get => GetValue(PlannedCommandProperty); set => SetValue(PlannedCommandProperty, value); }

    // Dragging marks land instead of moving the map. AreaCommand gets the two corners as (int From, int To)
    public static readonly StyledProperty<bool> IsBuyingLandProperty = AvaloniaProperty.Register<GroundsMap, bool>(nameof(IsBuyingLand));
    public static readonly StyledProperty<ICommand?> AreaCommandProperty = AvaloniaProperty.Register<GroundsMap, ICommand?>(nameof(AreaCommand));

    public bool IsBuyingLand { get => GetValue(IsBuyingLandProperty); set => SetValue(IsBuyingLandProperty, value); }
    public ICommand? AreaCommand { get => GetValue(AreaCommandProperty); set => SetValue(AreaCommandProperty, value); }
    public GroundsManager? Manager { get => GetValue(ManagerProperty); set => SetValue(ManagerProperty, value); }
    public ClubStadium? Stadium { get => GetValue(StadiumProperty); set => SetValue(StadiumProperty, value); }
    public Team? Team { get => GetValue(TeamProperty); set => SetValue(TeamProperty, value); }
    public GroundsSelection? Selection { get => GetValue(SelectionProperty); set => SetValue(SelectionProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }
    public double Cars { get => GetValue(CarsProperty); set => SetValue(CarsProperty, value); }
    public IReadOnlyList<GroundsHint>? Hints { get => GetValue(HintsProperty); set => SetValue(HintsProperty, value); }
    public ICommand? HintCommand { get => GetValue(HintCommandProperty); set => SetValue(HintCommandProperty, value); }
    public ICommand? TileCommand { get => GetValue(TileCommandProperty); set => SetValue(TileCommandProperty, value); }

    // Pixels per tile, and the place of the upper left corner of the map
    private double _zoom;
    private Point _offset;
    private Point? _pressed;
    private Point _lastDrag;
    private bool _isDragging;
    // Corners of the land that is being marked
    private (int From, int To)? _area;
    private bool _isOnMiniMap;
    private (int X, int Y)? _hovered;
    // Where the signs were drawn, for the mouse
    private readonly List<(Rect Place, GroundsHint Hint)> _hintPlaces = new();

    private static readonly Dictionary<Color, IBrush> BrushCache = new();

    static GroundsMap()
    {
        AffectsRender<GroundsMap>(ManagerProperty, StadiumProperty, TeamProperty, SelectionProperty, VersionProperty, CarsProperty, HintsProperty, IsBuyingLandProperty);
        ClipToBoundsProperty.OverrideDefaultValue<GroundsMap>(true);
    }

    // -----------------------------------------------------------------------
    // Zoom and mouse
    // -----------------------------------------------------------------------

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != SelectionProperty || Selection is not { Center: true, Building: { } building } || Manager is not { } manager || _zoom == 0) return;
        var (width, height) = manager.GetSize(building);
        SetView(_zoom, new Point(Bounds.Width / 2 - (building.X + width / 2.0) * _zoom, Bounds.Height / 2 - (building.Y + height / 2.0) * _zoom));
    }

    private double MinZoom => Math.Min(Bounds.Width, Bounds.Height) / GroundsManager.MapSize;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Bounds.Width < 10 || Bounds.Height < 10) return;
        if (_zoom == 0) ShowStadium();
        else SetView(_zoom, _offset);
    }

    /// <summary>The stadium in the middle.</summary>
    public void ShowStadium()
    {
        const double middle = GroundsManager.MapSize / 2.0;
        SetView(StartZoom, new Point(Bounds.Width / 2 - (middle + 4) * StartZoom, Bounds.Height / 2 - (middle + 5) * StartZoom));
    }

    public void ShowAll() => SetView(MinZoom, default);

    public void ZoomBy(double factor) => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), factor);

    private void ZoomAt(Point point, double factor)
    {
        double zoom = Math.Clamp(_zoom * factor, MinZoom, MaxZoom);
        // The tile under the mouse stays there
        SetView(zoom, point - (point - _offset) * (zoom / _zoom));
    }

    private void SetView(double zoom, Point offset)
    {
        _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        double size = _zoom * GroundsManager.MapSize;
        double Keep(double value, double room) => size <= room ? (room - size) / 2 : Math.Clamp(value, room - size, 0);
        _offset = new Point(Keep(offset.X, Bounds.Width), Keep(offset.Y, Bounds.Height));
        InvalidateVisual();
    }

    /// <summary>Something planned at this point, its walls and its roof count too.</summary>
    public PlannedItem? GetPlanned(Point point)
    {
        double x = (point.X - _offset.X) / _zoom, y = (point.Y - _offset.Y) / _zoom;
        return Manager?.Planned.OrderByDescending(p => p.Y + p.Type.Height).FirstOrDefault(p =>
        {
            for (double h = 0; h <= (p.Type.IsRoad ? 0 : GetHeight(p.Type, 1)); h += 0.4)
                if (p.IsAt((int)Math.Floor(x + LeanX * h), (int)Math.Floor(y + LeanY * h))) return true;
            return false;
        });
    }

    /// <summary>Tile under this point, null outside of the map. A click on a wall or a roof means the building.</summary>
    public (int X, int Y)? GetTile(Point point)
    {
        double x = (point.X - _offset.X) / _zoom, y = (point.Y - _offset.Y) / _zoom;
        if (Selection?.Plan == null && GetPlanned(point) is { } planned) return (planned.X, planned.Y);
        if (Selection?.Plan == null && Manager is { } manager)
            foreach (var building in manager.Data.Buildings.OrderByDescending(b => b.Y + manager.GetSize(b).Height))
            {
                var (width, height) = manager.GetSize(building);
                double z = manager.GetType(building) is { } type ? GetHeight(type, building.Level) : 0;
                for (double h = 0; h <= z; h += 0.4)
                    if (x + LeanX * h >= building.X && x + LeanX * h < building.X + width && y + LeanY * h >= building.Y && y + LeanY * h < building.Y + height)
                        return (building.X, building.Y);
            }
        var tile = ((int)Math.Floor(x), (int)Math.Floor(y));
        return tile.Item1 is >= 0 and < GroundsManager.MapSize && tile.Item2 is >= 0 and < GroundsManager.MapSize ? tile : null;
    }

    /// <summary>Square of land under this point, at the edge of the map the nearest one.</summary>
    private int GetSquare(Point point)
    {
        int Get(double value, double offset) => (int)Math.Clamp((value - offset) / _zoom, 0, GroundsManager.MapSize - 1);
        return GroundsManager.GetSquare(Get(point.X, _offset.X), Get(point.Y, _offset.Y));
    }

    /// <summary>Hint whose sign is at this point.</summary>
    public GroundsHint? GetHint(Point point) => _hintPlaces.LastOrDefault(h => h.Place.Contains(point)).Hint;

    /// <summary>Middle of the sign of a hint, null if it is not drawn.</summary>
    public Point? GetPoint(GroundsHint hint) => _hintPlaces.Where(h => h.Hint == hint).Select(h => (Point?)h.Place.Center).FirstOrDefault();

    /// <summary>Middle of a tile in the control.</summary>
    public Point GetPoint(int x, int y) => new(_offset.X + (x + 0.5) * _zoom, _offset.Y + (y + 0.5) * _zoom);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomAt(e.GetPosition(this), Math.Pow(1.2, e.Delta.Y));
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (GetMiniMap() is { } mini && mini.Contains(e.GetPosition(this)))
        {
            _isOnMiniMap = true;
            e.Pointer.Capture(this);
            MoveTo(e.GetPosition(this));
            return;
        }
        int square = GetSquare(e.GetPosition(this));
        // Also without the button: pull the marked land bigger
        bool isOnMarked = Selection is { Plan: null, Land: { } land } && land.Squares.Contains(square);
        if ((IsBuyingLand || isOnMarked) && !e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            _area = (square, square);
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }
        _pressed = _lastDrag = e.GetPosition(this);
        _isDragging = false;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_isOnMiniMap)
        {
            MoveTo(point);
            return;
        }
        if (_area is { } area)
        {
            if (GetSquare(point) is var corner && corner == area.To) return;
            _area = (area.From, corner);
            InvalidateVisual();
            return;
        }
        if (_pressed is { } pressed)
        {
            if (!_isDragging && Math.Abs(point.X - pressed.X) + Math.Abs(point.Y - pressed.Y) < DragDistance) return;
            _isDragging = true;
            SetView(_zoom, _offset + (point - _lastDrag));
            _lastDrag = point;
            return;
        }
        if (Selection?.Plan == null) return;
        var tile = GetTile(point);
        if (tile == _hovered) return;
        _hovered = tile;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hovered = null;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isOnMiniMap)
        {
            _isOnMiniMap = false;
            e.Pointer.Capture(null);
            return;
        }
        if (_area is { } area)
        {
            _area = null;
            e.Pointer.Capture(null);
            if (AreaCommand?.CanExecute(area) == true) AreaCommand.Execute(area);
            InvalidateVisual();
            return;
        }
        bool isClick = _pressed != null && !_isDragging;
        _pressed = null;
        e.Pointer.Capture(null);
        if (!isClick) return;
        if (e.InitialPressMouseButton == MouseButton.Right)
        {
            if (GetPlanned(e.GetPosition(this)) is { } planned && PlannedCommand?.CanExecute(planned) == true) PlannedCommand.Execute(planned);
            return;
        }
        if (GetHint(e.GetPosition(this)) is { } hint)
        {
            if (HintCommand?.CanExecute(hint) == true) HintCommand.Execute(hint);
            return;
        }
        if (GetTile(e.GetPosition(this)) is { } tile && TileCommand?.CanExecute(tile) == true) TileCommand.Execute(tile);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = null;
        _area = null;
        _isOnMiniMap = false;
    }

    // -----------------------------------------------------------------------
    // Drawing helpers
    // -----------------------------------------------------------------------

    private Point P(double x, double y, double z = 0) => new(_offset.X + (x - LeanX * z) * _zoom, _offset.Y + (y - LeanY * z) * _zoom);

    private static IBrush Brush(Color color)
    {
        if (!BrushCache.TryGetValue(color, out var brush)) BrushCache[color] = brush = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(color);
        return brush;
    }

    private static Color Hex(string color) => Color.TryParse(color, out var c) ? c : Colors.Gray;

    private static Color Shade(Color c, double factor)
    {
        byte Part(byte v) => (byte)Math.Clamp(factor <= 1 ? v * factor : v + (255 - v) * (factor - 1), 0, 255);
        return Color.FromArgb(c.A, Part(c.R), Part(c.G), Part(c.B));
    }

    private static void AddFigure(StreamGeometryContext g, params Point[] points)
    {
        g.BeginFigure(points[0], true);
        for (int i = 1; i < points.Length; i++) g.LineTo(points[i]);
        g.EndFigure(true);
    }

    private static void Fill(DrawingContext context, Color color, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open()) AddFigure(g, points);
        context.DrawGeometry(Brush(color), null, geometry);
    }

    /// <summary>Many shapes of one colour at once.</summary>
    private static void FillAll(DrawingContext context, Color color, List<Point[]> shapes)
    {
        if (shapes.Count == 0) return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.SetFillRule(FillRule.NonZero);
            foreach (var shape in shapes) AddFigure(g, shape);
        }
        context.DrawGeometry(Brush(color), null, geometry);
    }

    private void Flat(DrawingContext context, Color color, double x, double y, double width, double height, double z = 0) =>
        context.DrawRectangle(Brush(color), null, new Rect(P(x, y, z), P(x + width, y + height, z)));

    private void Shadow(DrawingContext context, double x, double y, double width, double depth, double height)
    {
        double sx = Math.Min(2.5, height * 0.35), sy = Math.Min(1, height * 0.12), x2 = x + width, y2 = y + depth;
        Fill(context, Color.FromArgb(60, 0, 0, 0), P(x, y), P(x2, y), P(x2 + sx, y + sy), P(x2 + sx, y2 + sy), P(x + sx, y2 + sy), P(x, y2));
    }

    /// <summary>Box with front, right side and top.</summary>
    private void Box(DrawingContext context, double x, double y, double width, double depth, double height, Color wall, Color top, double z = 0)
    {
        double x2 = x + width, y2 = y + depth, z2 = z + height;
        Fill(context, wall, P(x, y2, z), P(x2, y2, z), P(x2, y2, z2), P(x, y2, z2));
        Fill(context, Shade(wall, 0.72), P(x2, y, z), P(x2, y2, z), P(x2, y2, z2), P(x2, y, z2));
        Flat(context, top, x, y, width, depth, z2);
    }

    private void Windows(DrawingContext context, double x, double y, double width, double depth, int floors, Color color, double floorHeight = FloorHeight, double z = 0)
    {
        if (_zoom < DetailZoom) return;
        var front = new List<Point[]>();
        var side = new List<Point[]>();
        double x2 = x + width, y2 = y + depth;
        int columns = Math.Max(1, (int)(width / 0.6)), rows = Math.Max(1, (int)(depth / 0.8));
        for (int f = 0; f < floors; f++)
        {
            double low = z + (f + 0.3) * floorHeight, high = z + (f + 0.8) * floorHeight;
            for (int c = 0; c < columns; c++)
            {
                double a = x + width * (c + 0.25) / columns, b = x + width * (c + 0.75) / columns;
                front.Add([P(a, y2, low), P(b, y2, low), P(b, y2, high), P(a, y2, high)]);
            }
            for (int r = 0; r < rows; r++)
            {
                double a = y + depth * (r + 0.25) / rows, b = y + depth * (r + 0.75) / rows;
                side.Add([P(x2, a, low), P(x2, b, low), P(x2, b, high), P(x2, a, high)]);
            }
        }
        FillAll(context, color, front);
        FillAll(context, Shade(color, 0.75), side);
    }

    /// <summary>House with a pointed roof, the ridge goes from left to right.</summary>
    private void House(DrawingContext context, double x, double y, double width, double depth, double height, double roof, Color wall, Color tiles)
    {
        double x2 = x + width, y2 = y + depth, middle = y + depth / 2;
        Shadow(context, x, y, width, depth, height + roof / 2);
        Fill(context, wall, P(x, y2), P(x2, y2), P(x2, y2, height), P(x, y2, height));
        Fill(context, Shade(wall, 0.72), P(x2, y), P(x2, y2), P(x2, y2, height), P(x2, middle, height + roof), P(x2, y, height));
        Fill(context, Shade(tiles, 0.8), P(x, y, height), P(x2, y, height), P(x2, middle, height + roof), P(x, middle, height + roof));
        Fill(context, tiles, P(x, y2, height), P(x2, y2, height), P(x2, middle, height + roof), P(x, middle, height + roof));
        if (_zoom < DetailZoom) return;
        int units = Math.Max(1, (int)Math.Round(width / 1.6));
        var windows = new List<Point[]>();
        var doors = new List<Point[]>();
        for (int i = 0; i < units; i++)
        {
            double left = x + width * i / units, step = width / units;
            windows.Add([P(left + step * 0.15, y2, height * 0.4), P(left + step * 0.4, y2, height * 0.4), P(left + step * 0.4, y2, height * 0.8), P(left + step * 0.15, y2, height * 0.8)]);
            doors.Add([P(left + step * 0.6, y2), P(left + step * 0.8, y2), P(left + step * 0.8, y2, height * 0.65), P(left + step * 0.6, y2, height * 0.65)]);
        }
        FillAll(context, Hex("#BFE3F5"), windows);
        FillAll(context, Hex("#7C4A2D"), doors);
    }

    private readonly record struct TreeSpot(double X, double Y, double Size, int Kind);

    // All trees of the landscape, one list for every row of tiles. Only changes when something was built
    private List<TreeSpot>[] _trees = [];
    private (GroundsManager? Manager, int Version) _treesFrom;

    private List<TreeSpot>[] GetTrees(GroundsManager manager)
    {
        if (_treesFrom == (manager, Version)) return _trees;
        _treesFrom = (manager, Version);
        return _trees = Enumerable.Range(0, GroundsManager.MapSize).Select(y => Enumerable.Range(0, GroundsManager.MapSize).Where(x => manager.HasTree(x, y) && manager.GetPlanned(x, y) == null).Select(x =>
        {
            int kind = manager.GetNoise(x, y, 3);
            return new TreeSpot(x + 0.3 + kind % 10 * 0.04, y + 0.35 + kind / 10 * 0.05, 0.85 + kind % 7 * 0.07, kind);
        }).ToList()).ToArray();
    }

    private void Tree(DrawingContext context, double x, double y, double size, int kind) => Trees(context, [new TreeSpot(x, y, size, kind)]);

    /// <summary>Trees of one row, all of one colour are drawn at once.</summary>
    private void Trees(DrawingContext context, IEnumerable<TreeSpot> spots)
    {
        int corners = _zoom < FarZoom ? 4 : _zoom < DetailZoom ? 7 : _zoom < 25 ? 10 : 18;
        Point[] Round(Point middle, double width, double height)
        {
            var points = new Point[corners];
            for (int i = 0; i < corners; i++) points[i] = middle + new Point(Math.Cos(i * 2 * Math.PI / corners) * width, Math.Sin(i * 2 * Math.PI / corners) * height);
            return points;
        }
        var shadows = new List<Point[]>();
        List<Point[]>[] crowns = [new(), new(), new()], lights = [new(), new(), new()];
        foreach (var tree in spots)
        {
            double r = tree.Size * (_zoom < FarZoom ? 0.85 : 0.55) * _zoom;
            var top = P(tree.X, tree.Y, tree.Size * 0.7);
            if (_zoom >= FarZoom) shadows.Add(Round(P(tree.X + 0.25, tree.Y + 0.1), r, r * 0.7));
            crowns[(_zoom < FarZoom ? tree.Kind / 3 : tree.Kind) % 3].Add(Round(top, r, r));
            if (_zoom >= DetailZoom) lights[tree.Kind % 3].Add(Round(top - new Point(r * 0.25, r * 0.3), r * 0.55, r * 0.5));
        }
        FillAll(context, Color.FromArgb(50, 0, 0, 0), shadows);
        string[] greens = ["#2F6B36", "#3C7F3F", "#4C8F46"];
        for (int i = 0; i < 3; i++)
        {
            FillAll(context, Hex(greens[i]), crowns[i]);
            FillAll(context, Shade(Hex(greens[i]), 1.18), lights[i]);
        }
    }

    private static FormattedText Text(string text, double size, Color color) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), size, Brush(color));

    private static void Sign(DrawingContext context, Point middle, string text, double size, Color color, Color? back = null)
    {
        if (text == "") return;
        var label = Text(text, size, color);
        var corner = middle - new Point(label.Width / 2, label.Height / 2);
        if (back is { } c) context.DrawRectangle(Brush(c), null, new Rect(corner, new Size(label.Width, label.Height)).Inflate(new Thickness(5, 2)), 4, 4);
        context.DrawText(label, corner);
    }

    // -----------------------------------------------------------------------
    // Map
    // -----------------------------------------------------------------------

    private bool IsInView(double x, double y, double width, double height, double z = 12)
    {
        Point a = P(x, y, z), b = P(x + width + 2, y + height + 1);
        return b.X >= 0 && b.Y >= 0 && a.X <= Bounds.Width && a.Y <= Bounds.Height;
    }

    public override void Render(DrawingContext context)
    {
        // Without this the mouse is only noticed on the drawn parts
        context.DrawRectangle(Brush(Hex("#7FA36B")), null, new Rect(Bounds.Size));
        if (Manager is not { } manager || _zoom <= 0) return;

        DrawGround(context, manager);
        DrawRoads(context, manager);
        DrawOwnRoads(context, manager);

        // Everything that stands on the ground, from the back to the front
        var things = new List<(double Front, double X, Action Draw)>();
        foreach (var building in manager.Data.Buildings)
        {
            var (width, height) = manager.GetSize(building);
            if (IsInView(building.X, building.Y, width, height))
                things.Add((building.Y + height, building.X, () => DrawBuilding(context, manager, building)));
        }
        foreach (var item in manager.Planned.Where(p => !p.Type.IsRoad && IsInView(p.X, p.Y, p.Type.Width, p.Type.Height)))
            things.Add((item.Y + item.Type.Height, item.X, () => DrawPlanned(context, manager, item)));
        Point first = new(-_offset.X / _zoom, -_offset.Y / _zoom), last = new((Bounds.Width - _offset.X) / _zoom, (Bounds.Height - _offset.Y) / _zoom);
        var trees = GetTrees(manager);
        for (int y = Math.Max(0, (int)first.Y - 1); y < Math.Min(GroundsManager.MapSize, last.Y + 2); y++)
        {
            // Far away a third of them is enough, but bigger
            var row = trees[y].Where(t => t.X > first.X - 2 && t.X < last.X + 2 && (_zoom >= FarZoom || t.Kind % 3 == 0)).ToList();
            // In front of a building that ends in this row
            if (row.Count > 0) things.Add((y + 0.5, 0, () => Trees(context, row)));
        }
        foreach (var house in manager.Landscape.Houses) AddHouse(context, manager, house, things);
        const double middle = GroundsManager.MapSize / 2.0;
        things.Add((GroundsManager.StadiumPlace + GroundsManager.StadiumSize, GroundsManager.StadiumPlace, () => DrawStadium(context, middle + 0.6, middle + 0.5)));
        foreach (var thing in things.OrderBy(t => t.Front).ThenBy(t => t.X)) thing.Draw();

        DrawDemolitions(context, manager);
        DrawSelection(context, manager);
        DrawHints(context, manager);
        DrawMiniMap(context, manager);
    }

    private const double MiniSize = 190;

    /// <summary>Place of the small map, null while the whole map can be seen anyway.</summary>
    private Rect? GetMiniMap() => _zoom * GroundsManager.MapSize <= Math.Max(Bounds.Width, Bounds.Height) ? null
        : new Rect(Bounds.Width - MiniSize - 10, Bounds.Height - MiniSize - 10, MiniSize, MiniSize);

    /// <summary>A click on the small map shows this place.</summary>
    private void MoveTo(Point point)
    {
        if (GetMiniMap() is not { } mini) return;
        double scale = _zoom * GroundsManager.MapSize / MiniSize;
        SetView(_zoom, new Point(Bounds.Width / 2 - (point.X - mini.X) * scale, Bounds.Height / 2 - (point.Y - mini.Y) * scale));
    }

    /// <summary>Everything at a glance: buildings of the club red, all others yellow, the frame is what can be seen.</summary>
    private void DrawMiniMap(DrawingContext context, GroundsManager manager)
    {
        if (GetMiniMap() is not { } mini) return;
        const double scale = MiniSize / GroundsManager.MapSize;
        void Part(Color color, double x, double y, double width, double height) =>
            context.DrawRectangle(Brush(color), null, new Rect(mini.X + x * scale, mini.Y + y * scale, width * scale, height * scale));
        const int square = GroundsManager.SquareSize;
        context.DrawRectangle(Brush(Hex("#A9BC7A")), new Pen(Brush(Colors.White), 2), mini.Inflate(1));
        for (int row = 0; row < GroundsManager.SquaresPerRow; row++)
            foreach (var (from, count, color) in GetRuns(row, 0, GroundsManager.SquaresPerRow - 1, s => manager.Landscape.IsRoad(s) ? "#6B7078" : manager.OwnsSquare(s) ? "#86D36A"
                : manager.GetTerrain(s) switch { GroundsTerrain.City => "#B5B1A4", GroundsTerrain.Forest => "#4F7D43", GroundsTerrain.Stadium => "#D6D3CB", _ => "" }))
                if (color != "") Part(Hex(color), from * square, row * square, count * square, square);
        foreach (var building in manager.Data.Buildings)
        {
            var (width, height) = manager.GetSize(building);
            Part(Hex(manager.GetType(building)?.Group == "club" ? "#DC2626" : "#FACC15"), building.X + 0.2, building.Y + 0.2, width - 0.4, height - 0.4);
        }
        Part(Hex("#DC2626"), GroundsManager.MapSize / 2.0 - 6, GroundsManager.MapSize / 2.0 - 7, 12, 14);
        var view = new Rect(mini.X - _offset.X / _zoom * scale, mini.Y - _offset.Y / _zoom * scale, Bounds.Width / _zoom * scale, Bounds.Height / _zoom * scale).Intersect(mini);
        context.DrawRectangle(null, new Pen(Brush(Hex("#1D4ED8")), 2), view);
    }

    /// <summary>Signs above the buildings. From far away, or if there is no room, only the symbol.</summary>
    private void DrawHints(DrawingContext context, GroundsManager manager)
    {
        const double middle = GroundsManager.MapSize / 2.0, stadiumTop = middle - 5;
        _hintPlaces.Clear();
        // They would be in the way of a new building
        if (Hints == null || Selection?.Plan != null) return;
        foreach (var group in Hints.GroupBy(h => h.Building))
        {
            Point foot = P(middle, stadiumTop);
            if (group.Key is { } building)
            {
                var (width, height) = manager.GetSize(building);
                double top = manager.GetType(building) is { } type ? GetHeight(type, building.Level) : 0;
                foot = P(building.X + width / 2.0, building.Y + height / 2.0, top);
            }
            // The most important one is at the bottom, right above the building
            foreach (var hint in group.OrderByDescending(h => h.Kind))
            {
                var color = Hex(hint.Kind switch { GroundsHintKind.Bad => "#DC2626", GroundsHintKind.Tight => "#FBBF24", _ => "#475569" });
                var ink = hint.Kind == GroundsHintKind.Tight ? Hex("#1C1C1E") : Colors.White;
                var label = Text(_zoom < DetailZoom ? hint.Symbol : $"{hint.Symbol} {hint.Text}", 12, ink);
                Rect GetPlace() => new(foot.X - label.Width / 2 - 6, foot.Y - label.Height - 10, label.Width + 12, label.Height + 6);
                if (_hintPlaces.Any(h => h.Place.Intersects(GetPlace()))) label = Text(hint.Symbol, 12, ink);
                var place = GetPlace();
                foot = new Point(foot.X, place.Y + 2);
                if (!place.Intersects(new Rect(Bounds.Size))) continue;
                context.DrawRectangle(Brush(color), new Pen(Brush(Colors.White), 1.5), place, 5, 5);
                context.DrawText(label, place.TopLeft + new Point(6, 3));
                _hintPlaces.Add((place, hint));
            }
        }
    }

    /// <summary>Neighbours in a row that look the same are drawn at once.</summary>
    private static IEnumerable<(int From, int Count, string Color)> GetRuns(int row, int first, int last, Func<int, string> getColor)
    {
        int from = first;
        string color = getColor(row * GroundsManager.SquaresPerRow + first);
        for (int column = first + 1; column <= last; column++)
        {
            string next = getColor(row * GroundsManager.SquaresPerRow + column);
            if (next == color) continue;
            yield return (from, column - from, color);
            (from, color) = (column, next);
        }
        yield return (from, last - from + 1, color);
    }

    /// <summary>First and last squares that can be seen.</summary>
    private (int Left, int Top, int Right, int Bottom) GetView()
    {
        int Get(double value) => (int)Math.Clamp(value / _zoom / GroundsManager.SquareSize, 0, GroundsManager.SquaresPerRow - 1);
        return (Get(-_offset.X), Get(-_offset.Y), Get(Bounds.Width - _offset.X), Get(Bounds.Height - _offset.Y));
    }

    private void DrawGround(DrawingContext context, GroundsManager manager)
    {
        const int square = GroundsManager.SquareSize;
        var (left, top, right, bottom) = GetView();
        string GetColor(int s)
        {
            if (manager.GetDemolitionEnd(s) != null) return "#CDBB94";
            var terrain = manager.GetTerrain(s);
            if (manager.OwnsSquare(s)) return terrain == GroundsTerrain.Forest ? "#7FBF68" : "#8CCB72";
            if (terrain == GroundsTerrain.Stadium) return "#B9B6AE";
            if (terrain == GroundsTerrain.Forest) return "#7C9F62";
            if (terrain == GroundsTerrain.City) return "#BFC2A4";
            // Fields of the farmers, no two of them have the same size
            int column = s % GroundsManager.SquaresPerRow, row = s / GroundsManager.SquaresPerRow, strip = (row + manager.GetNoise(column / 17, 3, 6) % 4) / 4;
            return (manager.GetNoise((column + manager.GetNoise(strip, 1, 6) % 9) / (5 + manager.GetNoise(strip, 2, 6) % 5), strip, 5) % 4) switch { 0 => "#AABB7C", 1 => "#BACB90", 2 => "#B3C583", _ => "#AFC07E" };
        }
        // A little bigger, otherwise there are gaps
        double more = 0.6 / _zoom;
        for (int row = top; row <= bottom; row++)
            foreach (var (from, count, color) in GetRuns(row, left, right, GetColor))
                Flat(context, Hex(color), from * square, row * square, count * square + more, square + more);

        // Tiles help to place a building, squares to buy land
        var pen = new Pen(Brush(Color.FromArgb(70, 60, 110, 60)), 1);
        var border = new Pen(Brush(Hex("#3F7D32")), Math.Max(1.5, _zoom * 0.12));
        bool hasTiles = Selection?.Plan != null && _zoom >= 9;
        foreach (int owned in manager.Land)
        {
            int column = owned % GroundsManager.SquaresPerRow, row = owned / GroundsManager.SquaresPerRow;
            if (column < left || column > right || row < top || row > bottom) continue;
            int x = column * square, y = row * square;
            for (int i = 0; i < square && hasTiles; i++)
            {
                context.DrawLine(pen, P(x + i, y), P(x + i, y + square));
                context.DrawLine(pen, P(x, y + i), P(x + square, y + i));
            }
            // Where the land of the club ends
            if (!manager.OwnsSquare(owned - 1)) context.DrawLine(border, P(x, y), P(x, y + square));
            if (!manager.OwnsSquare(owned + 1)) context.DrawLine(border, P(x + square, y), P(x + square, y + square));
            if (!manager.OwnsSquare(owned - GroundsManager.SquaresPerRow)) context.DrawLine(border, P(x, y), P(x + square, y));
            if (!manager.OwnsSquare(owned + GroundsManager.SquaresPerRow)) context.DrawLine(border, P(x, y + square), P(x + square, y + square));
        }
        if (!IsBuyingLand || _zoom < FarZoom) return;
        for (int column = left; column <= right + 1; column++) context.DrawLine(pen, P(column * square, top * square), P(column * square, (bottom + 1) * square));
        for (int row = top; row <= bottom + 1; row++) context.DrawLine(pen, P(left * square, row * square), P((right + 1) * square, row * square));
    }

    /// <summary>Public roads go from the middle of a square to the middle of the next one.</summary>
    private void DrawRoads(DrawingContext context, GroundsManager manager)
    {
        const double square = GroundsManager.SquareSize, half = square / 2;
        const int last = GroundsManager.SquaresPerRow - 1;
        var (left, top, right, bottom) = GetView();
        var land = manager.Landscape;
        var parts = new List<(double X, double Y, double Right, double Bottom)>();
        var lines = new List<(Point From, Point To)>();
        var ends = new List<Point>();
        for (int row = Math.Max(0, top - 1); row <= Math.Min(last, bottom + 1); row++)
            for (int column = Math.Max(0, left - 1); column <= Math.Min(last, right + 1); column++)
            {
                if (!land.IsRoad(column, row)) continue;
                double x = column * square + half, y = row * square + half;
                bool isLeft = land.IsRoad(column - 1, row), isRight = land.IsRoad(column + 1, row), isUp = land.IsRoad(column, row - 1), isDown = land.IsRoad(column, row + 1);
                ends.Add(new Point(x, y));
                if (isRight) parts.Add((x, y, x + square, y));
                if (isDown) parts.Add((x, y, x, y + square));
                // At the edge of the map the road goes on
                if (column == 0 && isRight && !isUp && !isDown) parts.Add((0, y, x, y));
                if (column == last && isLeft && !isUp && !isDown) parts.Add((x, y, x + half, y));
                if (row == 0 && isDown && !isLeft && !isRight) parts.Add((x, 0, x, y));
                if (row == last && isUp && !isLeft && !isRight) parts.Add((x, y, x, y + half));
                // No line in the bends and at the crossings
                if (isLeft && isRight && !isUp && !isDown) lines.Add((P(x - half, y), P(x + half, y)));
                if (isUp && isDown && !isLeft && !isRight) lines.Add((P(x, y - half), P(x, y + half)));
            }
        foreach (var (color, width) in new[] { ("#CFCBC0", 1.0), ("#6B7078", 0.7) })
        {
            foreach (var p in parts) Flat(context, Hex(color), p.X - (p.X == p.Right ? width : 0), p.Y - (p.Y == p.Bottom ? width : 0),
                p.Right - p.X + (p.X == p.Right ? 2 * width : 0), p.Bottom - p.Y + (p.Y == p.Bottom ? 2 * width : 0));
            foreach (var end in ends) context.DrawEllipse(Brush(Hex(color)), null, P(end.X, end.Y), width * _zoom, width * _zoom);
        }
        if (_zoom < FarZoom) return;
        var pen = new Pen(Brush(Colors.White), Math.Max(0.6, _zoom * 0.07), new DashStyle([6, 6], 0));
        foreach (var (from, to) in lines) context.DrawLine(pen, from, to);
    }

    /// <summary>Roads and footpaths of the player, every tile reaches to its neighbours and to the big roads.</summary>
    private void DrawOwnRoads(DrawingContext context, GroundsManager manager)
    {
        var planned = new Dictionary<int, string>();
        foreach (var item in manager.Planned.Where(p => p.Type.IsRoad))
            foreach (var (x, y) in item.Tiles) planned[y * GroundsManager.MapSize + x] = item.Type.Id;
        bool IsRoad(int x, int y) => manager.GetRoad(x, y) != null || planned.ContainsKey(y * GroundsManager.MapSize + x);
        foreach (var (tile, id) in manager.Data.Roads.Concat(planned))
        {
            int x = tile % GroundsManager.MapSize, y = tile / GroundsManager.MapSize;
            if (!IsInView(x, y, 1, 1, 0) || manager.Catalog.Buildings.Find(b => b.Id == id) is not { } type) continue;
            bool isRoad = type.Look == "road";
            double gap = isRoad ? 0.15 : 0.25;
            // How far it goes over the edge of the tile
            double Reach(int dx, int dy)
            {
                int i = x + dx, j = y + dy;
                if (IsRoad(i, j)) return 0;
                // Only an end meets the big road, not every tile next to it
                bool isEnd = IsRoad(x - dx, y - dy) || !IsRoad(x + dy, y + dx) && !IsRoad(x - dy, y - dx);
                return isEnd && manager.IsPublicRoad(i, j) ? 0.85 : -gap;
            }
            double left = Reach(-1, 0), right = Reach(1, 0), top = Reach(0, -1), bottom = Reach(0, 1);
            if (isRoad) Flat(context, Hex("#CFCBC0"), x, y, 1, 1);
            var color = Hex(type.Color);
            Flat(context, color, x - left, y + gap, 1 + left + right, 1 - 2 * gap);
            Flat(context, color, x + gap, y - top, 1 - 2 * gap, 1 + top + bottom);
            if (planned.ContainsKey(tile)) Flat(context, Color.FromArgb(120, PlanColor.R, PlanColor.G, PlanColor.B), x, y, 1, 1);
        }
    }

    private void AddHouse(DrawingContext context, GroundsManager manager, GroundsHouse house, List<(double, double, Action)> things)
    {
        double x = house.Square % GroundsManager.SquaresPerRow * GroundsManager.SquareSize, y = house.Square / GroundsManager.SquaresPerRow * GroundsManager.SquareSize;
        int block = house.Size * GroundsManager.SquareSize, n = house.Kind;
        if (!IsInView(x, y, block, block)) return;
        bool isDemolition = manager.GetDemolitionEnd(house.Square) != null;
        if (!isDemolition && GroundsLandscape.GetSquares(house).Any(manager.OwnsSquare)) return;
        // Some of the houses are still there
        if (isDemolition && n % 2 == 0)
        {
            things.Add((y + block, x, () => DrawSite(context, x + 0.3, y + 0.3, block - 0.6, block - 0.6, true, 0)));
            return;
        }
        string[] roofs = ["#B4533C", "#8F4A3A", "#6B6F78", "#A9683F"], walls = ["#F1E6CF", "#E7D3B1", "#DDE3E8", "#F3EFE6"];
        Color roof = Hex(roofs[n % 4]), wall = Hex(walls[n / 4 % 4]);
        if (house.Size == 1)
        {
            things.Add((y, x, () => Flat(context, Hex(n > 90 ? "#8DBB74" : "#A9C78B"), x + 0.2, y + 0.2, 2.6, 2.6)));
            if (_zoom < FarZoom)
            {
                if (n <= 90) things.Add((y + 2.4, x, () => Flat(context, roof, x + 0.4, y + 0.5, 2.1, 1.7)));
                return;
            }
            if (n <= 90) things.Add((y + 2.5, x, () => House(context, x + 0.5, y + 0.9, n % 3 == 0 ? 1.7 : 2.1, 1.5, n < 20 ? 1.3 : 0.7, 0.6, wall, roof)));
            if (n > 90 || n % 3 == 0) things.Add((y + 2.6, x + 2.4, () => Tree(context, x + 2.5, y + 2.2, 1, n)));
            if (n > 90) things.Add((y + 1.2, x + 0.9, () => Tree(context, x + 0.9, y + 1.1, 1.2, n + 1)));
            return;
        }
        if (_zoom < FarZoom)
        {
            things.Add((y + 5, x, () =>
            {
                Flat(context, Hex(n > 90 ? "#8DBB74" : "#A9C78B"), x + 0.3, y + 0.3, 5.4, 5.4);
                if (n < 28) Flat(context, Hex("#A8A6A0"), x + 0.5, y + 0.3, 4, 4);
                if (n is < 28 or > 90) return;
                Flat(context, roof, x + 0.5, y + 0.6, 2.1, 1.8);
                Flat(context, Shade(roof, 1.1), x + 3.2, y + 0.6, 2.1, 1.8);
                Flat(context, Shade(roof, 0.9), x + 0.5, y + 3.2, n % 2 == 0 ? 4.8 : 2.1, 1.8);
            }));
            return;
        }
        if (n < 28)
        {
            int floors = 4 + n % 5;
            things.Add((y + 5, x, () =>
            {
                Shadow(context, x + 0.8, y + 1, 4, 4, floors * FloorHeight);
                Box(context, x + 0.8, y + 1, 4, 4, floors * FloorHeight, wall, Hex("#A8A6A0"));
                Windows(context, x + 0.8, y + 1, 4, 4, floors, Hex("#6F8FA6"));
            }));
        }
        else if (n > 90)
        {
            things.Add((y, x, () => Flat(context, Hex("#8DBB74"), x + 0.4, y + 0.4, 5.2, 5.2)));
            for (int t = 0; t < 6; t++)
            {
                double tx = x + 1 + t % 3 * 1.8, ty = y + 1.4 + t / 3 * 2.4;
                int kind = n + t;
                things.Add((ty, tx, () => Tree(context, tx, ty, 1.1, kind)));
            }
        }
        else
        {
            // Gardens with two rows of houses
            things.Add((y, x, () => Flat(context, Hex("#A9C78B"), x + 0.3, y + 0.3, 5.4, 5.4)));
            things.Add((y + 2.4, x, () => House(context, x + 0.6, y + 0.8, 2.1, 1.6, 0.7, 0.6, wall, roof)));
            things.Add((y + 2.4, x + 3, () => House(context, x + 3.3, y + 0.8, 2.1, 1.6, 0.7, 0.6, Shade(wall, 0.95), Shade(roof, 1.1))));
            things.Add((y + 5.2, x, () => House(context, x + 0.6, y + 3.6, n % 2 == 0 ? 4.8 : 2.1, 1.6, 0.7, 0.6, Shade(wall, 1.05), Shade(roof, 0.9))));
            if (n % 2 == 1) things.Add((y + 5, x + 4.4, () => Tree(context, x + 4.4, y + 4.6, 1.2, n)));
        }
    }

    /// <summary>When the old houses on the new land are gone.</summary>
    private void DrawDemolitions(DrawingContext context, GroundsManager manager)
    {
        // No room for so many signs
        if (_zoom < PriceZoom) return;
        foreach (var group in manager.Data.Demolitions.GroupBy(d => d.Value))
        {
            var places = group.Select(d => GroundsManager.GetSquarePlace(d.Key)).ToList();
            Sign(context, P(places.Average(p => p.X) + GroundsManager.SquareSize / 2.0, places.Average(p => p.Y) + GroundsManager.SquareSize / 2.0),
                $"{Tr.T("Demolition")}\n{group.Key:dd.MM.yyyy}", Math.Clamp(_zoom * 0.9, 10, 14), Hex("#3F3F46"), Color.FromArgb(215, 255, 251, 235));
        }
    }

    /// <summary>Land that could be bought, with the price in the middle.</summary>
    private void DrawLand(DrawingContext context, LandPlan plan)
    {
        if (plan.Squares.Count == 0) return;
        var color = Hex(plan.IsSale ? "#B45309" : plan.Obstacle == "" ? "#1D4ED8" : "#DC2626");
        var places = plan.Squares.Select(GroundsManager.GetSquarePlace).ToList();
        foreach (var (x, y) in places)
            context.DrawRectangle(Brush(Color.FromArgb(90, color.R, color.G, color.B)), new Pen(Brush(color), 1), new Rect(P(x, y), P(x + GroundsManager.SquareSize, y + GroundsManager.SquareSize)));
        var middle = P((places.Min(p => p.X) + places.Max(p => p.X) + GroundsManager.SquareSize) / 2.0, (places.Min(p => p.Y) + places.Max(p => p.Y) + GroundsManager.SquareSize) / 2.0);
        Sign(context, middle, $"{Tr.F($"{plan.Squares.Count} squares")}\n{FinanceViewModel.FormatMoney(plan.Cost)}", 14, Colors.White, color);
    }

    private void DrawSelection(DrawingContext context, GroundsManager manager)
    {
        if (Selection is not { } selection) return;
        if (_area is { } area)
        {
            DrawLand(context, manager.PlanLand(area.From, area.To));
            return;
        }
        var blue = Hex("#1D4ED8");
        void Mark(double x, double y, double width, double height, Color color, double strength = 0.18) =>
            context.DrawRectangle(Brush(Color.FromArgb((byte)(255 * strength), color.R, color.G, color.B)), new Pen(Brush(color), 3), new Rect(P(x, y), P(x + width, y + height)), 3, 3);

        if (selection.Plan is { } plan)
        {
            // Follows the mouse until a place is chosen
            var place = selection.Tile ?? (_hovered is { } h ? GroundsManager.GetPlace(plan, h.X, h.Y) : null);
            if (place is not { } p) return;
            if (plan.IsRoad && selection.Tile is { } start && _hovered is { } end)
            {
                var road = manager.PlanRoad(plan, start, GroundsManager.GetPlace(plan, end.X, end.Y));
                foreach (var (x, y) in road.Tiles) Mark(x, y, 1, 1, Hex(road.Removes ? "#F97316" : road.Obstacle == "" ? "#16A34A" : "#DC2626"), 0.5);
                return;
            }
            var color = Hex(manager.GetObstacle(plan, p.X, p.Y) == "" ? "#16A34A" : "#DC2626");
            Mark(p.X, p.Y, plan.Width, plan.Height, color, 0.4);
            Sign(context, P(p.X + plan.Width / 2.0, p.Y + plan.Height / 2.0), plan.Symbol, Math.Clamp(_zoom * 1.4, 14, 40), Colors.White);
        }
        else if (selection.Planned is { } planned)
        {
            foreach (var (x, y) in planned.Tiles) Mark(x, y, planned.Type.Width, planned.Type.Height, blue);
        }
        else if (selection.Building is { } building)
        {
            var (width, height) = manager.GetSize(building);
            Mark(building.X, building.Y, width, height, blue);
            // What it is, right at the building
            if (manager.GetType(building) is { } kind)
                Sign(context, P(building.X + width / 2.0, building.Y + height) + new Point(0, 14), manager.GetName(building), 14, Colors.White, blue);
        }
        else if (selection.Land is { } land) DrawLand(context, land);
        else if (selection.Tile is { } tile) Mark(tile.X, tile.Y, 1, 1, blue);
    }

    // -----------------------------------------------------------------------
    // Buildings
    // -----------------------------------------------------------------------

    private static int GetFloors(GroundsType type, int level) => Math.Max(1, type.Floors) + (type.Look == "block" ? 4 : 1) * Math.Max(0, level - 1);

    /// <summary>Levels of a car park: the third one is the first with a second deck.</summary>
    private static int GetDecks(int level) => Math.Max(1, level - 1);

    private static double GetHeight(GroundsType type, int level) => level == 0 ? 0 : type.Look switch
    {
        "parking"                          => (GetDecks(level) - 1) * 0.6,
        "park" or "enclosure" or "pitch" or "pool" or "lake" or "trees" or "flowers" or "runway" or "orchard" or "conifers" or "palms" or "bushes" or "lawn" or "hill" or "fountain" or "rocks" => 0,
        "pagoda"                           => Math.Max(1, type.Floors) * 0.9,
        "tv_tower"                         => 7,
        "castle"                           => 2.2,
        "arch"                             => 1.8,
        "tent" or "carousel" or "kiosk" or "monument" or "screen" or "statue" => 1.4,
        "canopy"                           => 0.9,
        "house"                            => 0.9 + GetFloors(type, level) * FloorHeight,
        _                                  => GetFloors(type, level) * FloorHeight
    };

    private static readonly Color PlanColor = Hex("#16A34A");

    /// <summary>Half transparent with a green frame: not built yet.</summary>
    private void DrawPlanned(DrawingContext context, GroundsManager manager, PlannedItem item)
    {
        double x = item.X, y = item.Y, w = item.Type.Width, d = item.Type.Height;
        Flat(context, Color.FromArgb(90, PlanColor.R, PlanColor.G, PlanColor.B), x, y, w, d);
        using (context.PushOpacity(0.6))
            DrawFinished(context, manager, item.Type, new GroundsBuilding { Type = item.Type.Id, X = item.X, Y = item.Y, Level = 1 }, x, y, w, d);
        context.DrawRectangle(null, new Pen(Brush(PlanColor), Math.Max(2, _zoom * 0.14), new DashStyle([3, 1.5], 0)), new Rect(P(x + 0.1, y + 0.1), P(x + w - 0.1, y + d - 0.1)));
    }

    private void DrawBuilding(DrawingContext context, GroundsManager manager, GroundsBuilding building)
    {
        var (w, d) = manager.GetSize(building);
        double x = building.X, y = building.Y;
        if (manager.GetType(building) is not { } type)
        {
            Flat(context, Hex("#9CA3AF"), x, y, w, d);
            return;
        }
        if (building.Level > 0) DrawFinished(context, manager, type, building, x, y, w, d);
        if (building.BuildUntil != null) DrawSite(context, x, y, w, d, building.Level == 0, GetHeight(type, Math.Max(1, building.Level)));
        if (type.Levels.Count > 1 && building.Level > 0 && _zoom >= DetailZoom)
            Sign(context, P(x + w / 2.0, y + d - 0.5), Tr.F($"Lv. {building.Level}"), Math.Clamp(_zoom * 0.7, 9, 14), Colors.White, Color.FromArgb(170, 31, 41, 55));
    }

    /// <summary>Turned by 90 degrees. False = the usual picture also fits to the other shape.</summary>
    private bool DrawUpright(DrawingContext context, GroundsType type, double x, double y, double w, double d, int floors, double sign)
    {
        var color = Hex(type.Color);
        switch (type.Look)
        {
            case "pitch":
            {
                Flat(context, Shade(color, 0.85), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                for (int i = 0; i < 6; i += 2) Flat(context, color, x + 0.3, y + 0.3 + (d - 0.6) * i / 6, w - 0.6, (d - 0.6) / 6);
                var line = new Pen(Brush(Color.FromArgb(220, 255, 255, 255)), Math.Max(1, _zoom * 0.08));
                context.DrawRectangle(null, line, new Rect(P(x + 0.5, y + 0.5), P(x + w - 0.5, y + d - 0.5)));
                context.DrawLine(line, P(x + 0.5, y + d / 2), P(x + w - 0.5, y + d / 2));
                context.DrawEllipse(null, line, P(x + w / 2, y + d / 2), w * 0.14 * _zoom, w * 0.14 * _zoom);
                foreach (double top in new[] { y + 0.5, y + d - 0.5 - d * 0.13 })
                    context.DrawRectangle(null, line, new Rect(P(x + w * 0.28, top), P(x + w * 0.72, top + d * 0.13)));
                return true;
            }
            case "pool":
                Flat(context, Hex("#9FD08A"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Flat(context, Hex("#E7E2D5"), x + 0.5, y + 1.6, w - 1, d - 2.1);
                Flat(context, color, x + 0.9, y + 2, w - 1.8, d * 0.5);
                for (int i = 1; i < 5; i++)
                    context.DrawLine(new Pen(Brush(Colors.White), Math.Max(1, _zoom * 0.06)), P(x + 0.9 + (w - 1.8) * i / 5, y + 2), P(x + 0.9 + (w - 1.8) * i / 5, y + 2 + d * 0.5));
                Flat(context, Shade(color, 1.2), x + 1.3, y + d * 0.78, w - 2.6, d * 0.12);
                Shadow(context, x + 0.5, y + 0.4, w * 0.5, 0.9, 0.6);
                Box(context, x + 0.5, y + 0.4, w * 0.5, 0.9, 0.6, Hex("#F8FAFC"), Hex("#F87171"));
                Tree(context, x + w - 0.9, y + 0.9, 1.1, 20);
                Tree(context, x + w - 2, y + 0.8, 1, 60);
                return true;
            case "runway":
                Flat(context, Hex("#9CCB7E"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Flat(context, color, x + w * 0.58, y + 0.4, w * 0.32, d - 0.8);
                context.DrawLine(new Pen(Brush(Colors.White), Math.Max(1, _zoom * 0.12), new DashStyle([5, 4], 0)), P(x + w * 0.74, y + 1.2), P(x + w * 0.74, y + d - 1.2));
                Flat(context, Shade(color, 1.2), x + 0.5, y + d * 0.35, w * 0.58 - 0.5, d * 0.55);
                Shadow(context, x + 0.5, y + 0.9, 2.3, d * 0.24, 1.1);
                Box(context, x + 0.5, y + 0.9, 2.3, d * 0.24, 1.1, Hex("#CBD5E1"), Hex("#64748B"));
                Sign(context, P(x + w * 0.32, y + d * 0.5), type.Symbol, sign, Colors.White);
                Sign(context, P(x + w * 0.32, y + d * 0.74), type.Symbol, sign, Colors.White);
                return true;
            case "tent":
            {
                Shadow(context, x + 0.3, y + 0.3, w - 0.6, d - 0.6, 1.2);
                double x1 = x + 0.3, x2 = x + w - 0.3, y1 = y + 0.3, y2 = y + d - 0.3, middle = (x1 + x2) / 2;
                Fill(context, Hex("#C9B897"), P(x2, y1), P(x2, y2), P(x2, y2, 0.7), P(x2, y1, 0.7));
                const int stripes = 8;
                for (int i = 0; i < stripes; i++)
                {
                    double a = y1 + (y2 - y1) * i / stripes, b = y1 + (y2 - y1) * (i + 1) / stripes;
                    var stripe = i % 2 == 0 ? color : Colors.White;
                    Fill(context, stripe, P(x1, a, 0.7), P(x1, b, 0.7), P(middle, b, 1.8), P(middle, a, 1.8));
                    Fill(context, Shade(stripe, 0.85), P(x2, a, 0.7), P(x2, b, 0.7), P(middle, b, 1.8), P(middle, a, 1.8));
                }
                // The entrance in the gable
                Fill(context, Hex("#EADBC0"), P(x1, y2), P(x2, y2), P(x2, y2, 0.7), P(middle, y2, 1.8), P(x1, y2, 0.7));
                Fill(context, Hex("#7C5A3A"), P(middle - 0.35, y2), P(middle + 0.35, y2), P(middle + 0.25, y2, 0.9), P(middle - 0.25, y2, 0.9));
                return true;
            }
            case "canopy":
                Flat(context, Hex("#8A8F98"), x + 0.2, y + 0.2, w - 0.4, d - 0.4);
                Shadow(context, x + 0.4, y + 0.4, w - 0.9, 1.5, 0.8);
                Box(context, x + 0.4, y + 0.4, w - 0.9, 1.5, 0.8, Hex("#E5E7EB"), Hex("#9CA3AF"));
                Shadow(context, x + 0.5, y + 2.9, w - 1.1, d - 3.5, 0.9);
                Box(context, x + 0.5, y + 2.9, w - 1.1, d - 3.5, 0.2, color, Shade(color, 1.4), 0.9);
                Sign(context, P(x + w / 2, y + 1.1, 0.8), type.Symbol, sign * 0.7, Colors.Black);
                return true;
            case "house":
            {
                double body = floors * FloorHeight + 0.25;
                Flat(context, Hex("#9FD08A"), x + 0.15, y + 0.15, w - 0.3, d - 0.3);
                GableHouse(context, x + 0.4, y + 0.9, w - 0.9, d - 1.6, body, Math.Min(1.4, w * 0.3), Hex("#FAF3E3"), Shade(color, 0.8));
                if (type.Levels.Count > 1) Sign(context, P(x + w / 2, y + d / 2, body + 0.6), type.Symbol, sign * 0.8, Colors.Black);
                return true;
            }
            case "screen":
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Shadow(context, x + 0.9, y + 0.6, 0.4, d - 1.2, 1.8);
                Box(context, x + 0.9, y + 0.6, 0.4, d - 1.2, 1.8, color, Shade(color, 1.4));
                Fill(context, Hex("#3F9B4B"), P(x + 1.3, y + 0.9, 1.65), P(x + 1.3, y + d - 0.9, 1.65), P(x + 1.3, y + d - 0.9, 0.3), P(x + 1.3, y + 0.9, 0.3));
                for (int i = 0; i < 14; i++)
                    context.DrawEllipse(Brush(Hex(new[] { "#DC2626", "#F8FAFC", "#2563EB", "#FBBF24" }[i % 4])), null, P(x + 1.9 + i / 7 * 0.5, y + 0.9 + i % 7 * (d - 1.8) / 6), 0.14 * _zoom, 0.14 * _zoom);
                return true;
            case "arch":
            {
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                double left = x + w / 2 - 0.5, right = left + 1;
                Shadow(context, left, y + 0.9, 1, d - 1.8, 2);
                Box(context, left, y + 0.9, 1, d - 1.8, 2, color, Shade(color, 1.3));
                foreach (var (middle, half, top) in new[] { (0.5, 0.6, 0.9), (0.24, 0.3, 0.7), (0.76, 0.3, 0.7) })
                {
                    var points = new List<Point> { P(right, y + d * middle - half), P(right, y + d * middle + half) };
                    for (int i = 0; i <= 8; i++) points.Add(P(right, y + d * middle + Math.Cos(i * Math.PI / 8) * half, top + Math.Sin(i * Math.PI / 8) * half));
                    Fill(context, Hex("#6B6254"), points.ToArray());
                }
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>House with the gable in front.</summary>
    private void GableHouse(DrawingContext context, double x, double y, double width, double depth, double height, double roof, Color wall, Color tiles)
    {
        double x2 = x + width, y2 = y + depth, middle = x + width / 2;
        Shadow(context, x, y, width, depth, height + roof / 2);
        Fill(context, Shade(wall, 0.72), P(x2, y), P(x2, y2), P(x2, y2, height), P(x2, y, height));
        Fill(context, tiles, P(x, y, height), P(x, y2, height), P(middle, y2, height + roof), P(middle, y, height + roof));
        Fill(context, Shade(tiles, 0.8), P(x2, y, height), P(x2, y2, height), P(middle, y2, height + roof), P(middle, y, height + roof));
        Fill(context, wall, P(x, y2), P(x2, y2), P(x2, y2, height), P(middle, y2, height + roof), P(x, y2, height));
        if (_zoom < DetailZoom) return;
        FillAll(context, Hex("#BFE3F5"), [[P(x + width * 0.12, y2, height * 0.4), P(x + width * 0.38, y2, height * 0.4), P(x + width * 0.38, y2, height * 0.8), P(x + width * 0.12, y2, height * 0.8)]]);
        FillAll(context, Hex("#7C4A2D"), [[P(x + width * 0.56, y2), P(x + width * 0.8, y2), P(x + width * 0.8, y2, height * 0.65), P(x + width * 0.56, y2, height * 0.65)]]);
    }

    private void DrawFinished(DrawingContext context, GroundsManager manager, GroundsType type, GroundsBuilding building, double x, double y, double w, double d)
    {
        var color = Hex(type.Color);
        int floors = GetFloors(type, building.Level);
        double height = GetHeight(type, building.Level), sign = Math.Clamp(_zoom * 1.5, 8, 44);
        if (d > w && DrawUpright(context, type, x, y, w, d, floors, sign)) return;
        switch (type.Look)
        {
            case "parking":
                DrawParking(context, manager, x, y, w, d, GetDecks(building.Level));
                return;
            case "park":
                DrawPark(context, manager, x, y, w, d);
                return;
            case "pitch":
            {
                Flat(context, Shade(color, 0.85), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                for (int i = 0; i < 6; i += 2) Flat(context, color, x + 0.3 + (w - 0.6) * i / 6, y + 0.3, (w - 0.6) / 6, d - 0.6);
                var line = new Pen(Brush(Color.FromArgb(220, 255, 255, 255)), Math.Max(1, _zoom * 0.08));
                context.DrawRectangle(null, line, new Rect(P(x + 0.5, y + 0.5), P(x + w - 0.5, y + d - 0.5)));
                context.DrawLine(line, P(x + w / 2, y + 0.5), P(x + w / 2, y + d - 0.5));
                context.DrawEllipse(null, line, P(x + w / 2, y + d / 2), d * 0.14 * _zoom, d * 0.14 * _zoom);
                foreach (double left in new[] { x + 0.5, x + w - 0.5 - w * 0.13 })
                    context.DrawRectangle(null, line, new Rect(P(left, y + d * 0.28), P(left + w * 0.13, y + d * 0.72)));
                return;
            }
            case "pool":
                Flat(context, Hex("#9FD08A"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Flat(context, Hex("#E7E2D5"), x + 0.5, y + 1.6, w - 1, d - 2.1);
                Flat(context, color, x + 0.9, y + 2, w * 0.62, d - 2.9);
                for (int i = 1; i < 5; i++)
                    context.DrawLine(new Pen(Brush(Colors.White), Math.Max(1, _zoom * 0.06)), P(x + 0.9, y + 2 + (d - 2.9) * i / 5), P(x + 0.9 + w * 0.62, y + 2 + (d - 2.9) * i / 5));
                Flat(context, Shade(color, 1.2), x + w * 0.76, y + 2.3, w * 0.15, d - 3.6);
                Shadow(context, x + 0.5, y + 0.4, w * 0.5, 0.9, 0.6);
                Box(context, x + 0.5, y + 0.4, w * 0.5, 0.9, 0.6, Hex("#F8FAFC"), Hex("#F87171"));
                Tree(context, x + w - 0.9, y + 0.9, 1.1, 20);
                Tree(context, x + w - 2, y + 0.8, 1, 60);
                return;
            case "lake":
                Flat(context, Hex("#7CC464"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                context.DrawEllipse(Brush(Hex("#D9CFAE")), null, P(x + w * 0.5, y + d * 0.5), w * 0.42 * _zoom, d * 0.37 * _zoom);
                context.DrawEllipse(Brush(color), null, P(x + w * 0.5, y + d * 0.5), w * 0.39 * _zoom, d * 0.33 * _zoom);
                context.DrawEllipse(Brush(Shade(color, 1.2)), null, P(x + w * 0.43, y + d * 0.44), w * 0.2 * _zoom, d * 0.13 * _zoom);
                foreach (var (tx, ty) in new[] { (0.06, 0.12), (0.93, 0.14), (0.05, 0.9), (0.94, 0.88), (0.8, 0.95) })
                    Tree(context, x + w * tx, y + d * ty, 1.1, manager.GetNoise((int)(x + tx * 10), (int)(y + ty * 10), 4));
                Sign(context, P(x + w * 0.58, y + d * 0.55), type.Symbol, sign * 0.7, Colors.Black);
                return;
            case "trees":
                Flat(context, Hex("#7CC464"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                // A forest has more of them
                foreach (var (tx, ty) in GetSpots(w, d))
                    Tree(context, x + w * tx, y + d * ty, 1.3, manager.GetNoise((int)(x + tx * 10), (int)(y + ty * 10), 4));
                return;
            case "flowers":
            {
                Flat(context, Hex("#8FD17A"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                context.DrawEllipse(Brush(Hex("#7A5636")), null, P(x + w / 2, y + d / 2), w * 0.4 * _zoom, d * 0.4 * _zoom);
                // Three rings in different colors
                var petals = new[] { color, Hex("#FDE047"), Hex("#FFFFFF") };
                for (int ring = 0; ring < 3; ring++)
                    for (int i = 0; i < 14 - ring * 4; i++)
                    {
                        double a = i * 2 * Math.PI / (14 - ring * 4), r = (0.34 - ring * 0.12) * w;
                        context.DrawEllipse(Brush(petals[ring]), null, P(x + w / 2 + Math.Cos(a) * r, y + d / 2 + Math.Sin(a) * r), 0.16 * _zoom, 0.16 * _zoom);
                    }
                return;
            }
            case "monument":
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Shadow(context, x + 0.9, y + 0.9, w - 1.8, d - 1.8, 1.4);
                Box(context, x + 0.7, y + 0.7, w - 1.4, d - 1.4, 0.3, Hex("#A8A29E"), Hex("#E7E5E4"));
                Box(context, x + 1.1, y + 1.1, w - 2.2, d - 2.2, 0.8, Hex("#8B8680"), color, 0.3);
                Sign(context, P(x + w / 2, y + d / 2, 1.5), type.Symbol, sign, Colors.Black);
                return;
            case "runway":
            {
                Flat(context, Hex("#9CCB7E"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Flat(context, color, x + 0.4, y + d * 0.55, w - 0.8, d * 0.32);
                context.DrawLine(new Pen(Brush(Colors.White), Math.Max(1, _zoom * 0.12), new DashStyle([5, 4], 0)), P(x + 1.2, y + d * 0.71), P(x + w - 1.2, y + d * 0.71));
                Flat(context, Shade(color, 1.2), x + w * 0.35, y + 0.6, w * 0.55, d * 0.55 - 0.6);
                Shadow(context, x + 0.8, y + 0.5, w * 0.24, 1.9, 1.1);
                Box(context, x + 0.8, y + 0.5, w * 0.24, 1.9, 1.1, Hex("#CBD5E1"), Hex("#64748B"));
                Sign(context, P(x + w * 0.5, y + d * 0.32), type.Symbol, sign, Colors.White);
                Sign(context, P(x + w * 0.72, y + d * 0.32), type.Symbol, sign, Colors.White);
                return;
            }
            case "screen":
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Shadow(context, x + 0.6, y + 0.5, w - 1.2, 0.5, 1.8);
                Box(context, x + 0.6, y + 0.5, w - 1.2, 0.5, 1.8, color, Shade(color, 1.4));
                Fill(context, Hex("#3F9B4B"), P(x + 0.9, y + 1, 1.65), P(x + w - 0.9, y + 1, 1.65), P(x + w - 0.9, y + 1, 0.3), P(x + 0.9, y + 1, 0.3));
                context.DrawLine(new Pen(Brush(Colors.White), Math.Max(1, _zoom * 0.06)), P(x + w / 2, y + 1, 1.65), P(x + w / 2, y + 1, 0.3));
                // People in front of it
                for (int i = 0; i < 14; i++)
                    context.DrawEllipse(Brush(Hex(new[] { "#DC2626", "#F8FAFC", "#2563EB", "#FBBF24" }[i % 4])), null, P(x + 0.9 + i % 7 * (w - 1.8) / 6, y + 1.7 + i / 7 * 0.6), 0.14 * _zoom, 0.14 * _zoom);
                return;
            case "orchard":
                Flat(context, Hex("#7CC464"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                foreach (var (tx, ty) in GetSpots(w, d))
                {
                    Tree(context, x + w * tx, y + d * ty, 1.2, 10);
                    for (int i = 0; i < 5; i++)
                        context.DrawEllipse(Brush(color), null, P(x + w * tx + Math.Cos(i * 1.3) * 0.25, y + d * ty + Math.Sin(i * 1.3) * 0.22, 0.5), 0.07 * _zoom, 0.07 * _zoom);
                }
                return;
            case "conifers":
                Flat(context, Hex("#74B85E"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                foreach (var (tx, ty) in GetSpots(w, d))
                {
                    double cx = x + w * tx, cy = y + d * ty + 0.3;
                    Shadow(context, cx - 0.25, cy - 0.25, 0.5, 0.4, 0.9);
                    for (int i = 0; i < 3; i++)
                        Fill(context, Shade(color, 1 + i * 0.12), P(cx - 0.5 + i * 0.12, cy, i * 0.45), P(cx + 0.5 - i * 0.12, cy, i * 0.45), P(cx, cy, 0.8 + i * 0.45));
                }
                return;
            case "palms":
                Flat(context, Hex("#E9D8A6"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                foreach (var (tx, ty) in new[] { (0.3, 0.35), (0.75, 0.4), (0.5, 0.8) })
                {
                    double cx = x + w * tx, cy = y + d * ty;
                    Shadow(context, cx - 0.3, cy - 0.2, 0.6, 0.4, 0.8);
                    context.DrawLine(new Pen(Brush(Hex("#8B5E34")), Math.Max(1, _zoom * 0.12)), P(cx, cy), P(cx + 0.1, cy, 1.1));
                    for (int i = 0; i < 7; i++)
                    {
                        double a = i * 2 * Math.PI / 7;
                        context.DrawLine(new Pen(Brush(Shade(color, i % 2 == 0 ? 1 : 0.8)), Math.Max(1, _zoom * 0.16), lineCap: PenLineCap.Round), P(cx + 0.1, cy, 1.1), P(cx + 0.1, cy, 1.1) + new Point(Math.Cos(a) * 0.6 * _zoom, (Math.Sin(a) * 0.35 + 0.12) * _zoom));
                    }
                }
                return;
            case "bushes":
                Flat(context, Hex("#8FD17A"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                foreach (var (tx, ty) in new[] { (0.2, 0.25), (0.5, 0.2), (0.8, 0.28), (0.3, 0.55), (0.68, 0.55), (0.2, 0.82), (0.52, 0.85), (0.82, 0.8) })
                {
                    var at = P(x + w * tx, y + d * ty);
                    context.DrawEllipse(Brush(Shade(color, 0.7)), null, at + new Point(0.06 * _zoom, 0.08 * _zoom), 0.38 * _zoom, 0.28 * _zoom);
                    context.DrawEllipse(Brush(Shade(color, 1.1)), null, at, 0.36 * _zoom, 0.27 * _zoom);
                }
                return;
            case "lawn":
                for (int i = 0; i < 6; i++) Flat(context, Shade(color, i % 2 == 0 ? 1 : 1.12), x + 0.1 + (w - 0.2) * i / 6, y + 0.1, (w - 0.2) / 6, d - 0.2);
                // Blankets
                Flat(context, Hex("#EF4444"), x + w * 0.2, y + d * 0.3, 0.6, 0.45);
                Flat(context, Hex("#3B82F6"), x + w * 0.62, y + d * 0.6, 0.6, 0.45);
                if (w > 3) Sign(context, P(x + w * 0.55, y + d * 0.35), type.Symbol, sign * 0.7, Colors.Black);
                return;
            case "hill":
                Flat(context, Hex("#8CCB72"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                for (int i = 0; i < 6; i++)
                    context.DrawEllipse(Brush(Shade(i < 4 ? color : Hex("#B8B2A6"), 0.8 + i * 0.09)), null, P(x + w / 2, y + d / 2 + 0.6, i * 0.5), w * (0.46 - i * 0.07) * _zoom, d * (0.4 - i * 0.06) * _zoom);
                // The way up
                context.DrawLine(new Pen(Brush(Hex("#E2D3AC")), Math.Max(1, _zoom * 0.2)), P(x + w * 0.35, y + d - 0.6), P(x + w * 0.58, y + d * 0.72, 0.8));
                context.DrawLine(new Pen(Brush(Hex("#E2D3AC")), Math.Max(1, _zoom * 0.2)), P(x + w * 0.58, y + d * 0.72, 0.8), P(x + w * 0.5, y + d / 2 + 0.6, 2.5));
                return;
            case "fountain":
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                context.DrawEllipse(Brush(Hex("#A8A29E")), null, P(x + w / 2, y + d / 2), 1.1 * _zoom, 0.95 * _zoom);
                context.DrawEllipse(Brush(color), null, P(x + w / 2, y + d / 2, 0.1), 0.95 * _zoom, 0.8 * _zoom);
                context.DrawEllipse(Brush(Hex("#D6D3D1")), null, P(x + w / 2, y + d / 2, 0.3), 0.4 * _zoom, 0.32 * _zoom);
                for (int i = 0; i < 5; i++)
                    context.DrawLine(new Pen(Brush(Colors.White), Math.Max(1, _zoom * 0.07)), P(x + w / 2, y + d / 2, 0.9), P(x + w / 2 + (i - 2) * 0.3, y + d / 2 + 0.1, 0.25));
                return;
            case "rocks":
                Flat(context, Hex("#8FD17A"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                if (type.Floors > 1)
                {
                    // One big stone
                    Shadow(context, x + w / 2 - 0.4, y + d / 2 - 0.2, 0.9, 0.7, 1.4);
                    Fill(context, color, P(x + w / 2 - 0.65, y + d / 2 + 0.5), P(x + w / 2 + 0.65, y + d / 2 + 0.5), P(x + w / 2 + 0.5, y + d / 2 + 0.5, 1.2), P(x + w / 2, y + d / 2 + 0.5, 1.9), P(x + w / 2 - 0.5, y + d / 2 + 0.5, 1.1));
                    Fill(context, Shade(color, 0.75), P(x + w / 2 + 0.15, y + d / 2 + 0.5), P(x + w / 2 + 0.65, y + d / 2 + 0.5), P(x + w / 2 + 0.5, y + d / 2 + 0.5, 1.2), P(x + w / 2, y + d / 2 + 0.5, 1.9));
                    return;
                }
                foreach (var (tx, ty, r) in new[] { (0.35, 0.4, 0.6), (0.7, 0.55, 0.45), (0.4, 0.78, 0.35) })
                {
                    double cx = x + w * tx, cy = y + d * ty;
                    Shadow(context, cx - r * 0.7, cy - r * 0.5, r * 1.4, r, 0.4);
                    Fill(context, color, P(cx - r, cy + r * 0.5), P(cx + r, cy + r * 0.5), P(cx + r * 0.8, cy, r * 0.7), P(cx + r * 0.1, cy, r * 1.2), P(cx - r * 0.7, cy, r * 0.8));
                    Fill(context, Shade(color, 0.75), P(cx + r * 0.2, cy + r * 0.5), P(cx + r, cy + r * 0.5), P(cx + r * 0.8, cy, r * 0.7), P(cx + r * 0.1, cy, r * 1.2));
                }
                return;
            case "pagoda":
            {
                Flat(context, Hex("#D9D2C0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Shadow(context, x + 0.7, y + 0.7, w - 1.4, d - 1.4, height);
                // Every floor is smaller and has its own sloping roof
                double step = Math.Min(w, d) * 0.3 / floors;
                for (int i = 0; i < floors; i++)
                {
                    double inset = 0.75 + i * step, z = i * 0.9, low = z + 0.45, high = z + 0.9;
                    Box(context, x + inset, y + inset, w - 2 * inset, d - 2 * inset, 0.55, Hex("#F5E6C8"), Shade(color, 0.9), z);
                    double l = x + inset - 0.45, r = x + w - inset + 0.45, t = y + inset - 0.45, f = y + d - inset + 0.45;
                    // The last roof ends in a ridge
                    double run = i == floors - 1 ? (Math.Min(r - l, f - t) - 0.3) / 2 : 0.45 + step;
                    Fill(context, Shade(color, 1.05), P(l, t, low), P(r, t, low), P(r - run, t + run, high), P(l + run, t + run, high));
                    Fill(context, Shade(color, 1.2), P(l, t, low), P(l, f, low), P(l + run, f - run, high), P(l + run, t + run, high));
                    Fill(context, Shade(color, 0.7), P(r, t, low), P(r, f, low), P(r - run, f - run, high), P(r - run, t + run, high));
                    Fill(context, color, P(l, f, low), P(r, f, low), P(r - run, f - run, high), P(l + run, f - run, high));
                    Flat(context, Shade(color, 0.85), l + run, t + run, r - l - 2 * run, f - t - 2 * run, high);
                    context.DrawLine(new Pen(Brush(Hex("#FCD34D")), Math.Max(1, _zoom * 0.07)), P(l, f, low), P(r, f, low));
                }
                return;
            }
            case "tv_tower":
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Box(context, x + 1.5, y + 2.2, w - 3, d - 3.4, 0.7, Hex("#E5E7EB"), Hex("#94A3B8"));
                Shadow(context, x + w / 2 - 0.3, y + d / 2, 0.6, 0.6, 4);
                Box(context, x + w / 2 - 0.3, y + d / 2, 0.6, 0.6, 4.6, Hex("#E2E8F0"), color, 0.7);
                Box(context, x + w / 2 - 1, y + d / 2 - 0.6, 2, 1.8, 0.7, Hex("#64748B"), Hex("#E2E8F0"), 4.3);
                Box(context, x + w / 2 - 0.12, y + d / 2 + 0.2, 0.24, 0.24, 1.8, Hex("#EF4444"), Hex("#EF4444"), 5);
                return;
            case "castle":
            {
                Flat(context, Hex("#9CCB7E"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Flat(context, Hex("#D9D2C0"), x + 1.2, y + 1.2, w - 2.4, d - 2.4);
                var roof = Hex(type.Id == "castle" ? "#57534E" : "#1E5FA8");
                void Tower(double tx, double ty)
                {
                    Shadow(context, tx, ty, 1.5, 1.5, 2.2);
                    Box(context, tx, ty, 1.5, 1.5, 2, color, Shade(color, 1.2));
                    Point tip = P(tx + 0.75, ty + 0.75, 3.4);
                    Fill(context, Shade(roof, 0.8), P(tx + 1.6, ty - 0.1, 2), P(tx + 1.6, ty + 1.6, 2), tip);
                    Fill(context, roof, P(tx - 0.1, ty + 1.6, 2), P(tx + 1.6, ty + 1.6, 2), tip);
                }
                Box(context, x + 1.3, y + 1, w - 2.6, 0.6, 1.2, Shade(color, 0.95), Shade(color, 1.2));
                Tower(x + 0.6, y + 0.6);
                Tower(x + w - 2.1, y + 0.6);
                // The main house in the yard
                Shadow(context, x + w * 0.3, y + d * 0.32, w * 0.4, d * 0.26, 1.6);
                House(context, x + w * 0.3, y + d * 0.32, w * 0.4, d * 0.26, 1.5, 0.8, Shade(color, 1.25), roof);
                Box(context, x + 0.9, y + 1.6, 0.6, d - 3.2, 1.2, Shade(color, 0.9), Shade(color, 1.2));
                Box(context, x + w - 1.5, y + 1.6, 0.6, d - 3.2, 1.2, Shade(color, 0.9), Shade(color, 1.2));
                Box(context, x + 1.3, y + d - 1.9, w - 2.6, 0.6, 1.2, color, Shade(color, 1.2));
                Fill(context, Hex("#5B3A1E"), P(x + w / 2 - 0.6, y + d - 1.3), P(x + w / 2 + 0.6, y + d - 1.3), P(x + w / 2 + 0.6, y + d - 1.3, 0.7), P(x + w / 2, y + d - 1.3, 1), P(x + w / 2 - 0.6, y + d - 1.3, 0.7));
                Tower(x + 0.6, y + d - 2.3);
                Tower(x + w - 2.1, y + d - 2.3);
                return;
            }
            case "statue":
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                Shadow(context, x + 1, y + 1, w - 2, d - 2, 1.6);
                Box(context, x + 0.9, y + 0.9, w - 1.8, d - 1.8, 0.7, Hex("#A8A29E"), Hex("#E7E5E4"));
                // A small person of stone: body, shoulders, head
                Box(context, x + w / 2 - 0.2, y + d / 2 - 0.1, 0.4, 0.3, 0.9, color, color, 0.7);
                Box(context, x + w / 2 - 0.35, y + d / 2 - 0.1, 0.7, 0.3, 0.2, Shade(color, 0.95), color, 1.3);
                context.DrawEllipse(Brush(color), new Pen(Brush(Hex("#A8A29E")), 1), P(x + w / 2, y + d / 2, 1.85), 0.2 * _zoom, 0.22 * _zoom);
                return;
            case "arch":
            {
                Flat(context, Hex("#CFCBC0"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
                double front = y + d / 2 + 0.5;
                Shadow(context, x + 0.9, y + d / 2 - 0.5, w - 1.8, 1, 2);
                Box(context, x + 0.9, y + d / 2 - 0.5, w - 1.8, 1, 2, color, Shade(color, 1.3));
                // One big way through and two small ones
                foreach (var (middle, half, top) in new[] { (0.5, 0.6, 0.9), (0.24, 0.3, 0.7), (0.76, 0.3, 0.7) })
                {
                    var points = new List<Point> { P(x + w * middle - half, front), P(x + w * middle + half, front) };
                    for (int i = 0; i <= 8; i++) points.Add(P(x + w * middle + Math.Cos(i * Math.PI / 8) * half, front, top + Math.Sin(i * Math.PI / 8) * half));
                    Fill(context, Hex("#6B6254"), points.ToArray());
                }
                Fill(context, Shade(color, 0.8), P(x + 0.9, front, 1.65), P(x + w - 0.9, front, 1.65), P(x + w - 0.9, front, 1.75), P(x + 0.9, front, 1.75));
                return;
            }
            case "enclosure":
                Flat(context, Hex("#A8D07A"), x + 0.2, y + 0.2, w - 0.4, d - 0.4);
                context.DrawRectangle(null, new Pen(Brush(Hex("#8B5E34")), Math.Max(1, _zoom * 0.14)), new Rect(P(x + 0.2, y + 0.2), P(x + w - 0.2, y + d - 0.2)));
                Shadow(context, x + 0.5, y + 0.5, 1.6, 1.1, 0.7);
                Box(context, x + 0.5, y + 0.5, 1.6, 1.1, 0.7, Hex("#B07A45"), Hex("#8B5E34"));
                Sign(context, P(x + w * 0.65, y + d * 0.55), type.Symbol, sign, Colors.Black);
                return;
            case "kiosk":
            {
                Flat(context, Hex("#CFCBC0"), x + 0.2, y + 0.2, w - 0.4, d - 0.4);
                double left = x + 0.6, back = y + 0.6, width = w - 1.2, depth = d - 1.5;
                Shadow(context, left, back, width, depth, 1);
                Box(context, left, back, width, depth, 1, Hex("#FFF7E6"), color);
                // Striped awning
                for (int i = 0; i < 6; i++)
                    Fill(context, i % 2 == 0 ? color : Colors.White, P(left + width * i / 6, back + depth, 1), P(left + width * (i + 1) / 6, back + depth, 1),
                        P(left + width * (i + 1) / 6, back + depth + 0.5, 0.7), P(left + width * i / 6, back + depth + 0.5, 0.7));
                Sign(context, P(left + width / 2, back + depth / 2, 1.1), type.Symbol, sign * 0.8, Colors.Black);
                return;
            }
            case "tent":
            {
                Shadow(context, x + 0.3, y + 0.3, w - 0.6, d - 0.6, 1.2);
                double x1 = x + 0.3, x2 = x + w - 0.3, y1 = y + 0.3, y2 = y + d - 0.3, middle = (y1 + y2) / 2;
                Fill(context, Hex("#EADBC0"), P(x1, y2), P(x2, y2), P(x2, y2, 0.7), P(x1, y2, 0.7));
                Fill(context, Hex("#C9B897"), P(x2, y1), P(x2, y2), P(x2, y2, 0.7), P(x2, middle, 1.8), P(x2, y1, 0.7));
                const int stripes = 8;
                for (int i = 0; i < stripes; i++)
                {
                    double a = x1 + (x2 - x1) * i / stripes, b = x1 + (x2 - x1) * (i + 1) / stripes;
                    var stripe = i % 2 == 0 ? color : Colors.White;
                    Fill(context, Shade(stripe, 0.85), P(a, y1, 0.7), P(b, y1, 0.7), P(b, middle, 1.8), P(a, middle, 1.8));
                    Fill(context, stripe, P(a, y2, 0.7), P(b, y2, 0.7), P(b, middle, 1.8), P(a, middle, 1.8));
                }
                return;
            }
            case "carousel":
            {
                Point ground = P(x + w / 2, y + d / 2), top = P(x + w / 2, y + d / 2, 1.2);
                double r = Math.Min(w, d) * 0.42 * _zoom;
                context.DrawEllipse(Brush(Hex("#D6CFC0")), null, ground, r * 1.1, r * 1.1);
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6, b = (i + 1) * Math.PI / 6;
                    Fill(context, i % 2 == 0 ? color : Colors.White, top - new Point(0, r * 0.35), top + new Point(Math.Cos(a) * r, Math.Sin(a) * r * 0.8), top + new Point(Math.Cos(b) * r, Math.Sin(b) * r * 0.8));
                }
                return;
            }
            case "canopy":
                Flat(context, Hex("#8A8F98"), x + 0.2, y + 0.2, w - 0.4, d - 0.4);
                Box(context, x + 0.4, y + 0.4, 1.7, d - 1, 0.8, Hex("#E5E7EB"), Hex("#9CA3AF"));
                Shadow(context, x + 2.7, y + 0.5, w - 3.3, d - 1.2, 0.9);
                Box(context, x + 2.7, y + 0.5, w - 3.3, d - 1.2, 0.2, color, Shade(color, 1.4), 0.9);
                Sign(context, P(x + 1.3, y + d / 2, 0.8), type.Symbol, sign * 0.7, Colors.Black);
                return;
            case "house":
            {
                double body = floors * FloorHeight + 0.25;
                Flat(context, Hex("#9FD08A"), x + 0.15, y + 0.15, w - 0.3, d - 0.3);
                House(context, x + 0.4, y + 0.5, w - 0.9, d - 1.2, body, Math.Min(1.4, d * 0.3), Hex("#FAF3E3"), Shade(color, 0.8));
                if (type.Levels.Count > 1) Sign(context, P(x + w / 2, y + d / 2, body + 0.6), type.Symbol, sign * 0.8, Colors.Black);
                return;
            }
            case "block":
            {
                double depth = d - 1.6;
                Flat(context, Hex("#B7D8A0"), x + 0.15, y + 0.15, w - 0.3, d - 0.3);
                Shadow(context, x + 0.6, y + 0.6, w - 1.3, depth, height);
                Box(context, x + 0.6, y + 0.6, w - 1.3, depth, height, Shade(color, 1.45), Hex("#C9CCD2"));
                Windows(context, x + 0.6, y + 0.6, w - 1.3, depth, floors, Hex("#4B6B88"));
                Box(context, x + 0.9, y + 0.9, 0.9, 0.8, 0.35, Hex("#9CA3AF"), Hex("#E5E7EB"), height);
                Sign(context, P(x + w / 2 + 0.3, y + 0.6 + depth / 2, height), type.Symbol, sign, Colors.Black);
                return;
            }
            default:
            {
                double depth = d - 1.5;
                Flat(context, Hex("#C8C5BC"), x + 0.15, y + 0.15, w - 0.3, d - 0.3);
                Shadow(context, x + 0.5, y + 0.4, w - 1, depth, height);
                Box(context, x + 0.5, y + 0.4, w - 1, depth, height, Shade(color, 1.1), Shade(color, 1.55));
                // Shop windows below, a band above
                Windows(context, x + 0.5, y + 0.4, w - 1, depth, 1, Hex("#E0F2FE"), Math.Min(0.7, height));
                Fill(context, Shade(color, 0.7), P(x + 0.5, y + 0.4 + depth, height * 0.8), P(x + w - 0.5, y + 0.4 + depth, height * 0.8), P(x + w - 0.5, y + 0.4 + depth, height), P(x + 0.5, y + 0.4 + depth, height));
                Sign(context, P(x + w / 2, y + 0.4 + depth / 2, height), type.Symbol, sign * (Math.Max(w, d) > 8 ? 1.6 : 1), Colors.Black);
                return;
            }
        }
    }

    private void DrawParking(DrawingContext context, GroundsManager manager, double x, double y, double w, double d, int decks)
    {
        double left = x + 0.15, back = y + 0.15, width = w - 0.3, depth = d - 0.3, top = (decks - 1) * 0.6;
        if (decks > 1)
        {
            Shadow(context, left, back, width, depth, top);
            Box(context, left, back, width, depth, top, Hex("#D1D5DB"), Hex("#8B9098"));
            // Open decks
            for (int i = 0; i < decks - 1; i++)
            {
                double low = i * 0.6 + 0.2, high = low + 0.25, front = back + depth, right = left + width;
                Fill(context, Hex("#4B5563"), P(left + 0.15, front, low), P(right - 0.15, front, low), P(right - 0.15, front, high), P(left + 0.15, front, high));
                Fill(context, Hex("#374151"), P(right, back + 0.15, low), P(right, front - 0.15, low), P(right, front - 0.15, high), P(right, back + 0.15, high));
            }
        }
        else Flat(context, Hex("#7B8088"), left, back, width, depth);

        // Rows with space between them
        int rows = Math.Max(1, (int)(depth / 1.1)), places = Math.Max(1, (int)(width / 0.38));
        var lines = new List<Point[]>();
        var cars = new[] { new List<Point[]>(), new List<Point[]>(), new List<Point[]>(), new List<Point[]>() };
        for (int r = 0; r < rows; r++)
        {
            double ry = back + (r + 0.2) * depth / rows;
            if (_zoom < DetailZoom)
            {
                Flat(context, Hex("#A3A8B0"), left + 0.2, ry, width - 0.4, 0.5, top);
                continue;
            }
            for (int p = 0; p <= places; p++)
            {
                double px = left + 0.1 + (width - 0.2) * p / places;
                lines.Add([P(px, ry, top), P(px + 0.03, ry, top), P(px + 0.03, ry + 0.62, top), P(px, ry + 0.62, top)]);
                if (p == places) break;
                int n = manager.GetNoise((int)(x * 3) + p, (int)(y * 3) + r, 11);
                if (n >= Cars) continue;
                cars[n % 4].Add([P(px + 0.08, ry + 0.06, top), P(px + 0.31, ry + 0.06, top), P(px + 0.31, ry + 0.56, top), P(px + 0.08, ry + 0.56, top)]);
            }
        }
        FillAll(context, Hex("#E5E7EB"), lines);
        string[] colors = ["#DC2626", "#F8FAFC", "#1E3A8A", "#1F2937"];
        for (int i = 0; i < 4; i++) FillAll(context, Hex(colors[i]), cars[i]);
        Sign(context, P(x + 0.8, y + 0.8, top), "P", Math.Clamp(_zoom * 0.9, 8, 26), Colors.White, Hex("#1D4ED8"));
    }

    /// <summary>Places for the trees of a small piece of land, five on every square.</summary>
    private static IEnumerable<(double X, double Y)> GetSpots(double width, double depth)
    {
        int columns = Math.Max(1, (int)(width / 3)), rows = Math.Max(1, (int)(depth / 3));
        for (int row = 0; row < rows; row++)
            foreach (var (x, y) in new[] { (0.7, 0.2), (0.25, 0.25), (0.48, 0.5), (0.78, 0.72), (0.2, 0.75) })
                for (int column = 0; column < columns; column++)
                    yield return ((column + x) / columns, (row + y) / rows);
    }

    private void DrawPark(DrawingContext context, GroundsManager manager, double x, double y, double w, double d)
    {
        Flat(context, Hex("#7CC464"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
        var path = new Pen(Brush(Hex("#E2D3AC")), Math.Max(1, _zoom * 0.35));
        context.DrawLine(path, P(x + 0.1, y + d * 0.75), P(x + w - 0.1, y + d * 0.35));
        context.DrawLine(path, P(x + w * 0.5, y + d - 0.1), P(x + w * 0.45, y + d * 0.58));
        context.DrawEllipse(Brush(Hex("#6DB7E0")), new Pen(Brush(Hex("#D9CFAE")), Math.Max(1, _zoom * 0.12)), P(x + w * 0.35, y + d * 0.35), w * 0.18 * _zoom, d * 0.13 * _zoom);
        foreach (var (tx, ty) in new[] { (0.12, 0.15), (0.65, 0.13), (0.88, 0.2), (0.12, 0.55), (0.75, 0.62), (0.9, 0.85), (0.2, 0.92), (0.68, 0.9) })
            Tree(context, x + w * tx, y + d * ty, 1.15, manager.GetNoise((int)(x + tx * 10), (int)(y + ty * 10), 4));
    }

    private void DrawSite(DrawingContext context, double x, double y, double w, double d, bool isNew, double height)
    {
        if (isNew)
        {
            Flat(context, Hex("#CFAE6D"), x + 0.1, y + 0.1, w - 0.2, d - 0.2);
            Box(context, x + w * 0.2, y + d * 0.2, w * 0.5, d * 0.45, 0.35, Hex("#A8A29E"), Hex("#D6D3D1"));
            height = 0.35;
        }
        // Fence
        context.DrawRectangle(null, new Pen(Brush(Hex("#EA580C")), Math.Max(1.5, _zoom * 0.14), new DashStyle([3, 1.5], 0)), new Rect(P(x + 0.1, y + 0.1), P(x + w - 0.1, y + d - 0.1)));
        // Crane
        double cx = x + w * 0.8, cy = y + d * 0.85, top = height + 2.6;
        var pen = new Pen(Brush(Hex("#F59E0B")), Math.Max(1.5, _zoom * 0.16));
        context.DrawLine(pen, P(cx, cy), P(cx, cy, top));
        context.DrawLine(pen, P(cx + 0.8, cy, top), P(cx - Math.Max(1.8, w * 0.55), cy, top));
        context.DrawLine(new Pen(Brush(Hex("#374151")), 1), P(cx - Math.Max(1.4, w * 0.45), cy, top), P(cx - Math.Max(1.4, w * 0.45), cy, height + 0.8));
    }

    // -----------------------------------------------------------------------
    // Stadium
    // -----------------------------------------------------------------------

    /// <summary>Made of the real stands: more places make a stand deeper and higher. cx, cy = middle of the pitch.</summary>
    private void DrawStadium(DrawingContext context, double cx, double cy)
    {
        if (Stadium is not { } stadium || stadium.Stands.Count == 0 || !IsInView(cx - 10, cy - 10, 20, 20)) return;
        const double length = 10.5, across = 6.8, gap = 0.5;
        double x1 = cx - length / 2, x2 = cx + length / 2, y1 = cy - across / 2, y2 = cy + across / 2;
        var look = Team == null ? new ClubLook() : ClubLooks.Get(Team);
        Color primary = Hex(look.Primary), secondary = Hex(look.Secondary);

        Stand Get(SegmentLocation location) => stadium.Stands.First(s => s.Location == IsoStadium.Turn(location));
        bool IsSite(SegmentLocation location) => stadium.Projects.Any(p => p.Location == IsoStadium.Turn(location));
        double Depth(SegmentLocation location) => Get(location).Capacity == 0 ? 0
            : 0.9 + 2.5 * Math.Sqrt(Math.Min(1.0, Get(location).Capacity / (double)StadiumManager.GetMaxCapacity(Get(location).Location)));
        static double Height(double depth) => 0.4 + depth * 0.5;

        // Pitch with stripes
        Flat(context, Hex("#4C9A4A"), x1 - gap, y1 - gap, length + 2 * gap, across + 2 * gap);
        for (int i = 0; i < 10; i++) Flat(context, Hex(i % 2 == 0 ? "#3E9142" : "#48A04B"), x1 + i * length / 10, y1, length / 10, across);
        var white = new Pen(Brush(Colors.White), Math.Max(0.7, _zoom * 0.05));
        context.DrawRectangle(null, white, new Rect(P(x1, y1), P(x2, y2)));
        context.DrawLine(white, P(cx, y1), P(cx, y2));
        context.DrawEllipse(null, white, P(cx, cy), 0.915 * _zoom, 0.915 * _zoom);
        context.DrawRectangle(null, white, new Rect(P(x1, cy - 2), P(x1 + 1.65, cy + 2)));
        context.DrawRectangle(null, white, new Rect(P(x2 - 1.65, cy - 2), P(x2, cy + 2)));

        // out = direction away from the pitch
        void Straight(SegmentLocation location, Point from, Point to, Vector outward)
        {
            double depth = Depth(location);
            if (depth == 0)
            {
                if (IsSite(location)) Fill(context, Hex("#CFAE6D"), P(from.X, from.Y), P(to.X, to.Y), P(to.X + outward.X * 1.5, to.Y + outward.Y * 1.5), P(from.X + outward.X * 1.5, from.Y + outward.Y * 1.5));
                return;
            }
            double height = Height(depth);
            Point A(double share, double o, double z) => P(from.X + (to.X - from.X) * share + outward.X * o, from.Y + (to.Y - from.Y) * share + outward.Y * o, z);
            var seats = IsSite(location) ? Hex("#D97706") : primary;
            // Right or front end of the stand
            Fill(context, Hex("#9AA0A8"), A(1, 0, 0), A(1, depth, 0), A(1, depth, height), A(1, 0, 0.15));
            const int blocks = 7;
            for (int i = 0; i < blocks; i++)
                Fill(context, i % 3 == 1 ? secondary : seats, A(i / (double)blocks, 0, 0.15), A((i + 0.93) / blocks, 0, 0.15), A((i + 0.93) / blocks, depth, height), A(i / (double)blocks, depth, height));
            if (_zoom >= DetailZoom)
            {
                var row = new Pen(Brush(Color.FromArgb(60, 0, 0, 0)), 1);
                for (double o = 0.4; o < depth; o += 0.4) context.DrawLine(row, A(0, o, 0.15 + (height - 0.15) * o / depth), A(1, o, 0.15 + (height - 0.15) * o / depth));
            }
            // Only these two walls can be seen
            if (outward.X > 0 || outward.Y > 0)
            {
                Fill(context, outward.Y > 0 ? Hex("#D8DCE2") : Hex("#A6ACB5"), A(0, depth, 0), A(1, depth, 0), A(1, depth, height), A(0, depth, height));
                Fill(context, Shade(primary, outward.Y > 0 ? 0.95 : 0.75), A(0, depth, height * 0.7), A(1, depth, height * 0.7), A(1, depth, height), A(0, depth, height));
            }
            if (!Get(location).IsCovered) return;
            double roof = height + 0.35;
            Fill(context, Color.Parse("#E6646E7A"), A(0, depth * 0.35, roof), A(1, depth * 0.35, roof), A(1, depth, roof), A(0, depth, roof));
            context.DrawLine(new Pen(Brush(Hex("#E5E7EB")), Math.Max(1, _zoom * 0.1)), A(0, depth * 0.35, roof), A(1, depth * 0.35, roof));
        }

        void Corner(SegmentLocation location, double x, double y, int right, int down)
        {
            double depth = Depth(location);
            if (depth == 0) return;
            double height = Height(depth);
            const int steps = 5;
            Point[] arc = Enumerable.Range(0, steps + 1).Select(i => i * Math.PI / 2 / steps).Select(a => new Point(x + right * Math.Cos(a) * depth, y + down * Math.Sin(a) * depth)).ToArray();
            var seats = IsSite(location) ? Hex("#D97706") : Shade(primary, 0.92);
            Fill(context, seats, arc.Select(p => P(p.X, p.Y, height)).Prepend(P(x, y, 0.15)).ToArray());
            for (int i = 0; i < steps; i++)
            {
                double nx = (arc[i].X + arc[i + 1].X) / 2 - x, ny = (arc[i].Y + arc[i + 1].Y) / 2 - y;
                // Seen from the lower right
                if (nx * LeanX + ny * LeanY <= 0) continue;
                Fill(context, Shade(Hex("#D8DCE2"), ny > nx ? 0.95 : 0.76), P(arc[i].X, arc[i].Y), P(arc[i + 1].X, arc[i + 1].Y), P(arc[i + 1].X, arc[i + 1].Y, height), P(arc[i].X, arc[i].Y, height));
            }
            if (!Get(location).IsCovered) return;
            Fill(context, Color.Parse("#E6646E7A"), arc.Select(p => P(p.X, p.Y, height + 0.35))
                .Concat(arc.Reverse().Select(p => P(x + (p.X - x) * 0.35, y + (p.Y - y) * 0.35, height + 0.35))).ToArray());
        }

        void Mast(double x, double y)
        {
            if (!stadium.Has(StadiumFeature.Floodlights)) return;
            context.DrawLine(new Pen(Brush(Hex("#6B7280")), Math.Max(1.5, _zoom * 0.2)), P(x, y), P(x, y, 3));
            Fill(context, Hex("#FEF3C7"), P(x - 0.6, y, 2.9), P(x + 0.6, y, 2.9), P(x + 0.6, y, 3.8), P(x - 0.6, y, 3.8));
        }

        double l = x1 - gap, r = x2 + gap, t = y1 - gap, b = y2 + gap;
        Mast(cx - 8.2, cy - 6.5);
        Mast(cx + 8.2, cy - 6.5);
        Corner(SegmentLocation.NorthWest, l, t, -1, -1);
        Straight(SegmentLocation.North, new(l, t), new(r, t), new(0, -1));
        Corner(SegmentLocation.NorthEast, r, t, 1, -1);
        Straight(SegmentLocation.West, new(l, t), new(l, b), new(-1, 0));
        Straight(SegmentLocation.East, new(r, t), new(r, b), new(1, 0));
        Corner(SegmentLocation.SouthWest, l, b, -1, 1);
        Straight(SegmentLocation.South, new(l, b), new(r, b), new(0, 1));
        Corner(SegmentLocation.SouthEast, r, b, 1, 1);
        Mast(cx - 8, cy + 7.8);
        Mast(cx + 8, cy + 7.8);
    }
}
