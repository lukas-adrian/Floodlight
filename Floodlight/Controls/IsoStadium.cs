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

namespace Floodlight.Controls;

/// <summary>
/// The stadium seen from the south-east, drawn from the real stands. No pictures.
/// X goes along the pitch, Y across, Z up. One unit is about one metre. The goals are in the south and in the north like
/// in real stadiums, but the drawing calls the goals West and East: Turn gives the real side of a drawn one.
/// </summary>
public class IsoStadium : Control
{
    private const double Length = 105;
    private const double PitchWidth = 68;
    // Between the line and the first row
    private const double Gap = 7;
    private const double RowDepth = 1.9;
    private const double Slope = 0.44;
    // More places get an upper tier
    private const int TwoTiers = 12_000;
    private const double TierStep = 4;
    private const double RoofHeight = 6;

    private const double ScaleX = 0.866;
    private const double ScaleY = 0.52;
    private const double ScaleZ = 0.8;

    public static readonly StyledProperty<ClubStadium?> StadiumProperty = AvaloniaProperty.Register<IsoStadium, ClubStadium?>(nameof(Stadium));
    public static readonly StyledProperty<Team?> TeamProperty = AvaloniaProperty.Register<IsoStadium, Team?>(nameof(Team));
    public static readonly StyledProperty<SegmentLocation> SelectedProperty = AvaloniaProperty.Register<IsoStadium, SegmentLocation>(nameof(Selected));
    // Changes after every construction, the stadium itself stays the same object
    public static readonly StyledProperty<int> VersionProperty = AvaloniaProperty.Register<IsoStadium, int>(nameof(Version));
    public static readonly StyledProperty<ICommand?> SelectCommandProperty = AvaloniaProperty.Register<IsoStadium, ICommand?>(nameof(SelectCommand));

    public ClubStadium? Stadium { get => GetValue(StadiumProperty); set => SetValue(StadiumProperty, value); }
    public Team? Team { get => GetValue(TeamProperty); set => SetValue(TeamProperty, value); }
    public SegmentLocation Selected { get => GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }
    public int Version { get => GetValue(VersionProperty); set => SetValue(VersionProperty, value); }
    public ICommand? SelectCommand { get => GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }

    private readonly record struct Point3(double X, double Y, double Z);

    /// <summary>Real side for a side of a drawing whose pitch lies from left to right. The main stand is at the back.</summary>
    public static SegmentLocation Turn(SegmentLocation drawn) => drawn switch
    {
        SegmentLocation.West      => SegmentLocation.South,
        SegmentLocation.North     => SegmentLocation.West,
        SegmentLocation.East      => SegmentLocation.North,
        SegmentLocation.South     => SegmentLocation.East,
        SegmentLocation.NorthWest => SegmentLocation.SouthWest,
        SegmentLocation.NorthEast => SegmentLocation.NorthWest,
        SegmentLocation.SouthEast => SegmentLocation.NorthEast,
        _                         => SegmentLocation.SouthEast
    };

    private static SegmentLocation TurnBack(SegmentLocation location) => Enum.GetValues<SegmentLocation>().First(l => Turn(l) == location);

    /// <summary>The same stadium with the sides of the drawing.</summary>
    private static ClubStadium GetDrawn(ClubStadium stadium) => new()
    {
        Name = stadium.Name, Features = stadium.Features, Pitch = stadium.Pitch,
        Stands = stadium.Stands.Select(s => new Stand
        {
            Location = TurnBack(s.Location), Standing = s.Standing, Seats = s.Seats, Vip = s.Vip, IsCovered = s.IsCovered, HasHeaters = s.HasHeaters
        }).ToList(),
        Projects = stadium.Projects.Select(p => new StadiumProject
        {
            Kind = p.Kind, Location = p.Location is { } location ? TurnBack(location) : null, Feature = p.Feature, Standing = p.Standing,
            Seats = p.Seats, Vip = p.Vip, Cost = p.Cost, End = p.End
        }).ToList()
    };

    // Areas for the mouse, the ones in front last
    private readonly List<(SegmentLocation Location, Point[] Area)> _areas = new();
    private SegmentLocation? _hovered;
    // Drawn sides with places, and the height below a roof that goes all around, otherwise null
    private readonly HashSet<SegmentLocation> _filled = new();
    private double? _roofBase;
    private double _scale = 1;
    private Point _origin;

    static IsoStadium()
    {
        AffectsRender<IsoStadium>(StadiumProperty, TeamProperty, SelectedProperty, VersionProperty);
        ClipToBoundsProperty.OverrideDefaultValue<IsoStadium>(true);
    }

    // -----------------------------------------------------------------------
    // Mouse
    // -----------------------------------------------------------------------

    public SegmentLocation? GetLocation(Point point)
    {
        for (int i = _areas.Count - 1; i >= 0; i--)
            if (Contains(_areas[i].Area, point)) return Turn(_areas[i].Location);
        return null;
    }

    private static bool Contains(Point[] area, Point p)
    {
        bool isInside = false;
        for (int i = 0, j = area.Length - 1; i < area.Length; j = i++)
            if (area[i].Y > p.Y != area[j].Y > p.Y
                && p.X < (area[j].X - area[i].X) * (p.Y - area[i].Y) / (area[j].Y - area[i].Y) + area[i].X) isInside = !isInside;
        return isInside;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SetHovered(GetLocation(e.GetPosition(this)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHovered(null);
    }

    private void SetHovered(SegmentLocation? location)
    {
        if (_hovered == location) return;
        _hovered = location;
        Cursor = location == null ? null : new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (GetLocation(e.GetPosition(this)) is { } location && SelectCommand?.CanExecute(location) == true) SelectCommand.Execute(location);
    }

    // -----------------------------------------------------------------------
    // Drawing helpers
    // -----------------------------------------------------------------------

    private Point Project(Point3 p) => new(_origin.X + (p.X - p.Y) * ScaleX * _scale, _origin.Y + ((p.X + p.Y) * ScaleY - p.Z * ScaleZ) * _scale);

    private static Color Shade(Color c, double factor)
    {
        byte Part(byte v) => (byte)Math.Clamp(factor <= 1 ? v * factor : v + (255 - v) * (factor - 1), 0, 255);
        return Color.FromArgb(c.A, Part(c.R), Part(c.G), Part(c.B));
    }

    private static Color Mix(Color a, Color b, double share) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * share), (byte)(a.G + (b.G - a.G) * share), (byte)(a.B + (b.B - a.B) * share));

    private void Fill(DrawingContext context, Color color, IPen? pen, params Point3[] points)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(Project(points[0]), true);
            foreach (var point in points.Skip(1)) g.LineTo(Project(point));
            g.EndFigure(true);
        }
        context.DrawGeometry(new SolidColorBrush(color), pen, geometry);
    }

    private void Line(DrawingContext context, IPen pen, Point3 a, Point3 b) => context.DrawLine(pen, Project(a), Project(b));

    /// <summary>Box with the three sides that can be seen.</summary>
    private void Box(DrawingContext context, double x, double y, double z, double width, double depth, double height, Color color, double topShade = 1.25)
    {
        double x2 = x + width, y2 = y + depth, z2 = z + height;
        Fill(context, Shade(color, 0.85), null, new(x, y2, z), new(x2, y2, z), new(x2, y2, z2), new(x, y2, z2));
        Fill(context, Shade(color, 0.65), null, new(x2, y, z), new(x2, y2, z), new(x2, y2, z2), new(x2, y, z2));
        Fill(context, Shade(color, topShade), null, new(x, y, z2), new(x2, y, z2), new(x2, y2, z2), new(x, y2, z2));
    }

    private static FormattedText Text(string text, double size, Color color) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), size, new SolidColorBrush(color));

    // -----------------------------------------------------------------------
    // Shape of the stands
    // -----------------------------------------------------------------------

    private static bool IsCorner(SegmentLocation l) => l is SegmentLocation.NorthEast or SegmentLocation.NorthWest or SegmentLocation.SouthEast or SegmentLocation.SouthWest;

    private static double GetDepth(Stand stand) => stand.Capacity == 0 ? 0
        : 9 + 32 * Math.Sqrt(Math.Min(1, stand.Capacity / (double)StadiumManager.GetMaxCapacity(stand.Location)));

    private static bool HasTwoTiers(Stand stand) => !IsCorner(stand.Location) ? stand.Capacity >= TwoTiers
        : stand.Capacity >= TwoTiers * StadiumManager.MaxCorner / StadiumManager.MaxMainStand;

    private static double GetHeight(Stand stand, double outward)
    {
        double depth = GetDepth(stand);
        return 1.2 + outward * Slope + (HasTwoTiers(stand) && outward > depth * 0.5 ? TierStep : 0);
    }

    /// <summary>
    /// Place in the stand: along goes from 0 to 1, outward is the distance from the first row.
    /// A corner is a quarter of a circle, along is the angle there.
    /// </summary>
    private Point3 GetPoint(SegmentLocation location, double along, double outward, double z)
    {
        double angle = along * Math.PI / 2, sin = Math.Sin(angle) * outward, cos = Math.Cos(angle) * outward;
        // A stand goes on to the corner when something stands there
        double Along(double length, SegmentLocation first, SegmentLocation last)
        {
            double from = _filled.Contains(first) ? -Gap : 0, to = _filled.Contains(last) ? length + Gap : length;
            return from + along * (to - from);
        }
        return location switch
        {
            SegmentLocation.North     => new(Along(Length, SegmentLocation.NorthWest, SegmentLocation.NorthEast), -Gap - outward, z),
            SegmentLocation.South     => new(Along(Length, SegmentLocation.SouthWest, SegmentLocation.SouthEast), PitchWidth + Gap + outward, z),
            SegmentLocation.West      => new(-Gap - outward, Along(PitchWidth, SegmentLocation.NorthWest, SegmentLocation.SouthWest), z),
            SegmentLocation.East      => new(Length + Gap + outward, Along(PitchWidth, SegmentLocation.NorthEast, SegmentLocation.SouthEast), z),
            SegmentLocation.NorthWest => new(-Gap - sin, -Gap - cos, z),
            SegmentLocation.NorthEast => new(Length + Gap + sin, -Gap - cos, z),
            SegmentLocation.SouthWest => new(-Gap - sin, PitchWidth + Gap + cos, z),
            _                         => new(Length + Gap + sin, PitchWidth + Gap + cos, z)
        };
    }

    // Steps along a stand
    private static double[] GetSteps(SegmentLocation location)
    {
        int count = IsCorner(location) ? 6 : location is SegmentLocation.North or SegmentLocation.South ? 9 : 6;
        return Enumerable.Range(0, count + 1).Select(i => i / (double)count).ToArray();
    }

    private static double Order(params Point3[] points) => points.Average(p => p.X + p.Y);

    private void DrawStand(DrawingContext context, Stand stand, ClubStadium stadium, Color primary, Color secondary)
    {
        var location = stand.Location;
        bool isSite = stadium.Projects.Any(p => p.Location == location);
        bool isActive = Turn(location) == Selected || Turn(location) == _hovered;
        var steps = GetSteps(location);
        double depth = GetDepth(stand);

        if (depth == 0)
        {
            // Free ground, can be clicked all the same
            var ground = steps.Select(s => GetPoint(location, s, 0, 0)).Concat(steps.Reverse().Select(s => GetPoint(location, s, 14, 0))).ToArray();
            Fill(context, isSite ? Color.Parse("#C98A2B") : Color.Parse("#B9B4A6"), new Pen(new SolidColorBrush(Color.Parse(isActive ? "#2563EB" : "#8D887B")), isActive ? 2.5 : 1,
                isActive ? null : DashStyle.Dash), ground);
            _areas.Add((location, ground.Select(Project).ToArray()));
            if (isSite) DrawCrane(context, location, 14);
            return;
        }

        // Rows from the lowest to the highest
        var rows = new List<double>();
        for (double o = 0; o < depth - RowDepth / 2; o += RowDepth) rows.Add(o);
        double standing = depth * stand.Standing / stand.Capacity;
        bool hasVip = stand.Vip > 0;
        double glass = HasTwoTiers(stand) ? depth * 0.5 : depth * 0.75;
        var concrete = Color.Parse("#A9ADB3");

        var faces = new List<(double Order, Color Color, Point3[] Points)>();
        void Add(Color color, params Point3[] points) => faces.Add((Order(points), color, points));
        for (int r = 0; r < rows.Count; r++)
        {
            double inner = rows[r], outer = Math.Min(depth, inner + RowDepth), middle = (inner + outer) / 2, z = GetHeight(stand, middle);
            bool isVip = hasVip && middle >= glass && middle < glass + RowDepth * 1.6;
            for (int i = 0; i + 1 < steps.Length; i++)
            {
                double from = steps[i], to = steps[i + 1];
                // Every third block in the second colour, the aisles stay grey
                var color = isVip ? Color.Parse("#7DD3FC") : middle < standing ? Color.Parse("#8B9098") : i % 3 == 1 ? secondary : primary;
                if (isSite && middle > depth * 0.55) color = Color.Parse("#D97706");
                color = Shade(color, r % 2 == 0 ? 0.92 : 1.0);
                double z1 = GetHeight(stand, inner + 0.01), z2 = GetHeight(stand, outer - 0.01);
                Add(Shade(concrete, 0.95), GetPoint(location, from, inner, z1), GetPoint(location, to, inner, z1), GetPoint(location, to, outer, z2), GetPoint(location, from, outer, z2));
                double aisle = (to - from) * 0.07;
                Add(color, GetPoint(location, from + aisle, inner, z1), GetPoint(location, to - aisle, inner, z1), GetPoint(location, to - aisle, outer, z2), GetPoint(location, from + aisle, outer, z2));
            }
        }
        // Front of the upper tier
        if (HasTwoTiers(stand))
            for (int i = 0; i + 1 < steps.Length; i++)
            {
                double o = depth * 0.5, low = 1.2 + o * Slope, high = low + TierStep;
                Add(hasVip ? Color.Parse("#38BDF8") : Color.Parse("#E5E7EB"), GetPoint(location, steps[i], o, low), GetPoint(location, steps[i + 1], o, low),
                    GetPoint(location, steps[i + 1], o, high), GetPoint(location, steps[i], o, high));
            }
        // OrderBy keeps the order of equal ones: first the concrete, then the seats
        foreach (var face in faces.OrderBy(f => Math.Round(f.Order, 3))) Fill(context, face.Color, null, face.Points);

        // Walls: only those that look to the front
        double top = GetHeight(stand, depth);
        var wall = isSite ? Color.Parse("#B45309") : Color.Parse("#D8DCE2");
        for (int i = 0; i + 1 < steps.Length; i++)
        {
            Point3 a = GetPoint(location, steps[i], depth, 0), b = GetPoint(location, steps[i + 1], depth, 0), inside = GetPoint(location, (steps[i] + steps[i + 1]) / 2, 0, 0);
            double nx = (a.X + b.X) / 2 - inside.X, ny = (a.Y + b.Y) / 2 - inside.Y;
            if (nx + ny <= 0.01) continue;
            var side = Shade(wall, ny > nx ? 0.95 : 0.72);
            Fill(context, side, new Pen(new SolidColorBrush(Shade(side, 0.88)), 0.8), a, b, b with { Z = top }, a with { Z = top });
            // Windows and a stripe in the club colour
            Fill(context, Shade(side, 0.6), null, a with { Z = top * 0.42 }, b with { Z = top * 0.42 }, b with { Z = top * 0.56 }, a with { Z = top * 0.56 });
            Fill(context, Shade(primary, ny > nx ? 0.95 : 0.75), null, a with { Z = top * 0.8 }, b with { Z = top * 0.8 }, b with { Z = top }, a with { Z = top });
        }
        void End(double along)
        {
            var points = new List<Point3> { GetPoint(location, along, 0, 0) };
            for (double o = 0; o <= depth; o += depth / 8) points.Add(GetPoint(location, along, o, GetHeight(stand, o)));
            points.Add(GetPoint(location, along, depth, 0));
            Fill(context, Shade(wall, IsCorner(location) || location is SegmentLocation.North or SegmentLocation.South ? 0.72 : 0.9), null, points.ToArray());
        }
        if (!IsCorner(location)) End(1);
        else if (location == SegmentLocation.NorthWest) { End(0); End(1); }
        else if (location is SegmentLocation.NorthEast) End(1);
        else if (location is SegmentLocation.SouthWest) End(0);

        // Area for the mouse: the seats and the wall behind
        var area = steps.Select(s => GetPoint(location, s, 0, GetHeight(stand, 0)))
            .Concat(steps.Reverse().Select(s => GetPoint(location, s, depth, top))).Select(Project).ToArray();
        _areas.Add((location, area));

        if (stand.IsCovered) DrawRoof(context, stand, steps, depth, top, primary);
        if (isSite) DrawCrane(context, location, depth);
        if (!isActive) return;
        var outline = new StreamGeometry();
        using (var g = outline.Open())
        {
            g.BeginFigure(area[0], true);
            foreach (var point in area.Skip(1)) g.LineTo(point);
            g.EndFigure(true);
        }
        context.DrawGeometry(new SolidColorBrush(Color.Parse("#2563EB"), Turn(location) == Selected ? 0.22 : 0.12), new Pen(Brushes.White, 4), outline);
        context.DrawGeometry(null, new Pen(new SolidColorBrush(Color.Parse("#2563EB")), 2), outline);
    }

    /// <summary>A roof in front of the pitch lets the seats shine through.</summary>
    private void DrawRoof(DrawingContext context, Stand stand, double[] steps, double depth, double top, Color primary)
    {
        var location = stand.Location;
        bool isFront = location is SegmentLocation.South or SegmentLocation.East or SegmentLocation.SouthEast;
        double inner = depth * (isFront ? 0.45 : 0.35), outer = depth + 1.5, low = (_roofBase ?? top) + RoofHeight - 1, high = low + 2.5;
        var pillar = new Pen(new SolidColorBrush(Color.Parse("#6B7280")), Math.Max(1, 0.8 * _scale));
        foreach (double s in steps) Line(context, pillar, GetPoint(location, s, depth, top), GetPoint(location, s, depth, low));

        byte alpha = isFront ? (byte)120 : (byte)235;
        for (int i = 0; i + 1 < steps.Length; i++)
        {
            Point3 a = GetPoint(location, steps[i], inner, high), b = GetPoint(location, steps[i + 1], inner, high),
                c = GetPoint(location, steps[i + 1], outer, low), d = GetPoint(location, steps[i], outer, low);
            var color = Shade(Color.Parse(stand.HasHeaters ? "#F3E3DC" : "#E8ECF1"), i % 2 == 0 ? 0.97 : 0.91);
            Fill(context, new Color(alpha, color.R, color.G, color.B), null, a, b, c, d);
            // Edge to the pitch, red below when it is heated
            Fill(context, Shade(primary, 0.95), null, a, b, b with { Z = high - 1.3 }, a with { Z = high - 1.3 });
            if (stand.HasHeaters) Line(context, new Pen(new SolidColorBrush(Color.Parse("#F97316")), Math.Max(1, 0.7 * _scale)), a with { Z = high - 1.8 }, b with { Z = high - 1.8 });
        }
    }

    private void DrawCrane(DrawingContext context, SegmentLocation location, double depth)
    {
        var foot = GetPoint(location, 0.5, depth + 5, 0);
        var pen = new Pen(new SolidColorBrush(Color.Parse("#F59E0B")), Math.Max(2, 1.3 * _scale));
        var rope = new Pen(new SolidColorBrush(Color.Parse("#374151")), 1);
        const double height = 46;
        Line(context, pen, foot, foot with { Z = height });
        Line(context, pen, foot with { X = foot.X - 10, Z = height - 4 }, foot with { X = foot.X + 28, Z = height - 4 });
        Line(context, rope, foot with { Z = height }, foot with { X = foot.X + 28, Z = height - 4 });
        Line(context, rope, foot with { X = foot.X + 20, Z = height - 4 }, foot with { X = foot.X + 20, Z = height - 20 });
        Box(context, foot.X + 18, foot.Y - 2, height - 23, 4, 4, 3, Color.Parse("#9CA3AF"));
    }

    // -----------------------------------------------------------------------
    // Pitch and surroundings
    // -----------------------------------------------------------------------

    private void DrawPitch(DrawingContext context, ClubStadium stadium, Color primary)
    {
        double quality = Math.Clamp(stadium.Pitch / 100, 0, 1);
        Color Grass(double shade) => Shade(Mix(Color.Parse("#9A7B45"), Color.Parse("#2F9A43"), 0.25 + 0.75 * quality), shade);
        Fill(context, Color.Parse(stadium.Has(StadiumFeature.RetractablePitch) ? "#6B7280" : "#3F7F4B"), null, new(-Gap + 1, -Gap + 1, 0), new(Length + Gap - 1, -Gap + 1, 0),
            new(Length + Gap - 1, PitchWidth + Gap - 1, 0), new(-Gap + 1, PitchWidth + Gap - 1, 0));
        const int stripes = 12;
        for (int i = 0; i < stripes; i++)
        {
            double x = -2 + i * (Length + 4) / stripes, x2 = x + (Length + 4) / stripes;
            Fill(context, Grass(i % 2 == 0 ? 1 : 0.88), null, new(x, -2, 0), new(x2, -2, 0), new(x2, PitchWidth + 2, 0), new(x, PitchWidth + 2, 0));
        }

        var pen = new Pen(new SolidColorBrush(Colors.White, 0.9), Math.Max(1, 0.45 * _scale));
        void Frame(double x, double y, double width, double height) => Fill(context, Colors.Transparent, pen, new(x, y, 0), new(x + width, y, 0), new(x + width, y + height, 0), new(x, y + height, 0));
        Frame(0, 0, Length, PitchWidth);
        Line(context, pen, new(Length / 2, 0, 0), new(Length / 2, PitchWidth, 0));
        Fill(context, Colors.Transparent, pen, Enumerable.Range(0, 32).Select(i => i * Math.PI / 16)
            .Select(a => new Point3(Length / 2 + 9.15 * Math.Cos(a), PitchWidth / 2 + 9.15 * Math.Sin(a), 0)).ToArray());
        foreach (double x in new[] { 0, Length - 16.5 }) Frame(x, PitchWidth / 2 - 20.15, 16.5, 40.3);
        foreach (double x in new[] { 0, Length - 5.5 }) Frame(x, PitchWidth / 2 - 9.15, 5.5, 18.3);

        // Boards on the two sides far away
        for (int i = 0; i < 10; i++)
            Fill(context, i % 2 == 0 ? primary : Colors.White, null, new(i * Length / 10, -4, 0), new((i + 1) * Length / 10, -4, 0), new((i + 1) * Length / 10, -4, 1.6), new(i * Length / 10, -4, 1.6));
        for (int i = 0; i < 6; i++)
            Fill(context, Shade(i % 2 == 0 ? primary : Colors.White, 0.85), null, new(-4, i * PitchWidth / 6, 0), new(-4, (i + 1) * PitchWidth / 6, 0), new(-4, (i + 1) * PitchWidth / 6, 1.6), new(-4, i * PitchWidth / 6, 1.6));

        var goal = new Pen(Brushes.White, Math.Max(1.2, 0.6 * _scale));
        foreach (double x in new[] { 0, Length })
        {
            double back = x == 0 ? -2.2 : Length + 2.2, y1 = PitchWidth / 2 - 3.66, y2 = PitchWidth / 2 + 3.66;
            Fill(context, new Color(90, 255, 255, 255), null, new(x, y1, 2.44), new(x, y2, 2.44), new(back, y2, 0), new(back, y1, 0));
            Line(context, goal, new(x, y1, 0), new(x, y1, 2.44));
            Line(context, goal, new(x, y1, 2.44), new(x, y2, 2.44));
            Line(context, goal, new(x, y2, 2.44), new(x, y2, 0));
        }
    }

    private void DrawMast(DrawingContext context, double x, double y, double height)
    {
        Line(context, new Pen(new SolidColorBrush(Color.Parse("#4B5563")), Math.Max(2, 1.2 * _scale)), new(x, y, 0), new(x, y, height));
        Fill(context, Color.Parse("#374151"), null, new(x - 5, y + 5, height), new(x + 5, y - 5, height), new(x + 5, y - 5, height + 8), new(x - 5, y + 5, height + 8));
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 4; i++)
            {
                var lamp = Project(new(x - 3.6 + i * 2.4, y + 3.6 - i * 2.4, height + 2.2 + row * 3.4));
                context.DrawEllipse(new SolidColorBrush(Color.Parse("#FEF9C3")), null, lamp, 1.1 * _scale, 1.1 * _scale);
            }
    }

    private void DrawHouse(DrawingContext context, StadiumFeature feature, double x, double y, double width, Color color)
    {
        if (Stadium is not { } stadium) return;
        bool isSite = stadium.Projects.Any(p => p.Feature == feature);
        if (!stadium.Has(feature) && !isSite) return;
        Box(context, x, y, 0, width, 9, isSite ? 3 : 8, isSite ? Color.Parse("#D97706") : color);
        if (!isSite) Fill(context, Color.Parse("#BAE6FD"), null, new(x + 1.5, y + 9.05, 1.5), new(x + width - 1.5, y + 9.05, 1.5), new(x + width - 1.5, y + 9.05, 5), new(x + 1.5, y + 9.05, 5));
        var text = Text(StadiumManager.GetName(feature), 11, Color.Parse("#1C1C1E"));
        var place = Project(new(x + width / 2, y + 9, 0));
        DrawPill(context, text, new Point(place.X, place.Y + 14), Color.Parse("#E6FFFFFF"));
    }

    private static void DrawPill(DrawingContext context, FormattedText text, Point center, Color color)
    {
        var rect = new Rect(center.X - text.Width / 2 - 6, center.Y - text.Height / 2 - 2, text.Width + 12, text.Height + 4);
        context.DrawRectangle(new SolidColorBrush(color), null, rect, 6, 6);
        context.DrawText(text, new Point(rect.X + 6, rect.Y + 2));
    }

    private void DrawLabel(DrawingContext context, Stand stand, ClubStadium stadium)
    {
        bool isActive = Turn(stand.Location) == Selected || Turn(stand.Location) == _hovered;
        // The small corners only on demand
        if (IsCorner(stand.Location) && !isActive) return;
        double depth = Math.Max(14, GetDepth(stand));
        bool isBack = stand.Location is SegmentLocation.North or SegmentLocation.West or SegmentLocation.NorthWest;
        double z = stand.Capacity == 0 ? 0 : isBack ? (stand.IsCovered && _roofBase is { } roof ? roof : GetHeight(stand, depth)) + (stand.IsCovered ? RoofHeight + 6 : 4) : GetHeight(stand, depth / 2);
        var place = Project(GetPoint(stand.Location, 0.5, isBack && stand.Capacity > 0 ? depth : depth / 2, z));
        bool isSite = stadium.Projects.Any(p => p.Location == stand.Location);
        string text = $"{Tr.Name(Turn(stand.Location))}  {(stand.Capacity == 0 ? Tr.T("empty") : stand.Capacity.ToString("N0"))}";
        DrawPill(context, Text(text, 13, isActive || isSite ? Colors.White : Color.Parse("#1C1C1E")), place, Color.Parse(isActive ? "#2563EB" : isSite ? "#C2610C" : "#F2FFFFFF"));
    }

    public override void Render(DrawingContext context)
    {
        _areas.Clear();
        // Without this the mouse is only noticed on the drawn parts
        context.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#BFDDF2"), 0), new GradientStop(Color.Parse("#EAF3E6"), 1) }
        }, null, new Rect(Bounds.Size));
        if (Stadium is not { } real || real.Stands.Count == 0 || Bounds.Width < 10) return;
        var stadium = GetDrawn(real);
        _filled.Clear();
        _filled.UnionWith(stadium.Stands.Where(t => t.Capacity > 0).Select(t => t.Location));
        bool isClosed = stadium.Stands.Count(t => t.Capacity > 0 && t.IsCovered) == Enum.GetValues<SegmentLocation>().Length;
        _roofBase = isClosed ? stadium.Stands.Max(t => GetHeight(t, GetDepth(t))) : null;

        var look = Team == null ? new ClubLook() : ClubLooks.Get(Team);
        Color Parse(string color, string other) => Color.TryParse(color, out var c) ? c : Color.Parse(other);
        Color primary = Parse(look.Primary, "#3B82F6"), secondary = Parse(look.Secondary, "#FFFFFF");
        Stand Get(SegmentLocation location) => stadium.Stands.First(s => s.Location == location);

        double depth = Math.Max(16, stadium.Stands.Max(GetDepth)), height = stadium.Stands.Max(s => GetHeight(s, GetDepth(s)));
        // Everything around the stands: small grounds are drawn bigger
        bool hasLights = stadium.Has(StadiumFeature.Floodlights);
        bool hasHouses = stadium.Features.Concat(stadium.Projects.Where(p => p.Feature != null).Select(p => p.Feature!.Value))
            .Any(f => f is StadiumFeature.FanShop or StadiumFeature.Catering or StadiumFeature.Museum or StadiumFeature.Parking);
        double around = Gap + depth + (hasHouses ? 18 : 11), mast = Gap + depth * 0.8 + 6, mastHeight = height + 14;
        double wide = (Length + PitchWidth + 4 * around) * ScaleX, high = (Length + PitchWidth + 4 * around) * ScaleY;
        // How far something in the corner at the back is higher than the ground there
        double above = Math.Max(0, (hasLights ? (mastHeight + 9) * ScaleZ + 2 * mast * ScaleY : (height + 26) * ScaleZ + around * ScaleY) - 2 * around * ScaleY);
        _scale = Math.Min(Bounds.Width / wide, (Bounds.Height - 12) / (high + above));
        _origin = new Point(Bounds.Width / 2 - (Length - PitchWidth) / 2 * ScaleX * _scale,
            6 + (above + 2 * around * ScaleY) * _scale + (Bounds.Height - 12 - (high + above) * _scale) / 2);

        double left = -around, right = Length + around, front = PitchWidth + around;
        Fill(context, Color.Parse("#9DBF8B"), null, new(left, left, 0), new(right, left, 0), new(right, front, 0), new(left, front, 0));
        double edge = around - 5;
        Fill(context, Color.Parse("#C9C6BD"), null, new(-edge, -edge, 0), new(Length + edge, -edge, 0), new(Length + edge, PitchWidth + edge, 0), new(-edge, PitchWidth + edge, 0));
        DrawPitch(context, stadium, primary);

        if (hasLights) DrawMast(context, -mast, -mast, mastHeight);
        // From the back to the front
        foreach (var location in new[] { SegmentLocation.NorthWest, SegmentLocation.North, SegmentLocation.West })
            DrawStand(context, Get(location), stadium, primary, secondary);
        if (stadium.Has(StadiumFeature.VideoWall)) DrawVideoWall(context, Get(SegmentLocation.NorthWest), look, primary, height);
        foreach (var location in new[] { SegmentLocation.NorthEast, SegmentLocation.SouthWest })
            DrawStand(context, Get(location), stadium, primary, secondary);
        if (hasLights)
        {
            DrawMast(context, Length + mast, -mast, mastHeight);
            DrawMast(context, -mast, PitchWidth + mast, mastHeight);
        }
        foreach (var location in new[] { SegmentLocation.East, SegmentLocation.South, SegmentLocation.SouthEast })
            DrawStand(context, Get(location), stadium, primary, secondary);
        if (stadium.Has(StadiumFeature.RetractableRoof)) DrawRetractableRoof(context, depth, height);
        if (hasLights) DrawMast(context, Length + mast, PitchWidth + mast, mastHeight);

        double street = PitchWidth + around - 14;
        DrawHouse(context, StadiumFeature.FanShop, 0, street, 18, primary);
        DrawHouse(context, StadiumFeature.Catering, 34, street, 14, Color.Parse("#F59E0B"));
        DrawHouse(context, StadiumFeature.Museum, 66, street, 20, Color.Parse("#D6C7A1"));
        DrawStation(context, stadium, Length + around - 12);

        foreach (var stand in stadium.Stands) DrawLabel(context, stand, stadium);
    }

    private void DrawVideoWall(DrawingContext context, Stand corner, ClubLook look, Color primary, double height)
    {
        double o = Gap + Math.Max(6, GetDepth(corner) * 0.75), z = Math.Max(14, height * 0.75);
        Point3 a = new(-o - 9, -o + 9, z), b = new(-o + 9, -o - 9, z);
        var pen = new Pen(new SolidColorBrush(Color.Parse("#4B5563")), Math.Max(1.5, _scale));
        Line(context, pen, a with { Z = 0 }, a);
        Line(context, pen, b with { Z = 0 }, b);
        Fill(context, Color.Parse("#111827"), new Pen(new SolidColorBrush(Color.Parse("#6B7280")), 2), a, b, b with { Z = z + 13 }, a with { Z = z + 13 });
        var middle = Project(new(-o, -o, z + 6.5));
        var text = Text(look.Letters, Math.Max(8, 7.5 * _scale), Shade(primary, 1.35));
        context.DrawText(text, new Point(middle.X - text.Width / 2, middle.Y - text.Height / 2));
    }

    /// <summary>Open: the two halves rest above the ends.</summary>
    private void DrawRetractableRoof(DrawingContext context, double depth, double height)
    {
        double z = height + RoofHeight + 6, y1 = -Gap - depth * 0.4, y2 = PitchWidth + Gap + depth * 0.4;
        var beam = new Pen(new SolidColorBrush(Color.Parse("#64748B")), Math.Max(1.5, 1.2 * _scale));
        foreach (var (x1, x2) in new[] { (-Gap - 4, 18.0), (Length - 18, Length + Gap + 4) })
        {
            Fill(context, new Color(105, 186, 230, 253), beam, new(x1, y1, z), new(x2, y1, z), new(x2, y2, z), new(x1, y2, z));
            for (double y = y1 + 14; y < y2; y += 14) Line(context, new Pen(new SolidColorBrush(Colors.White, 0.7), 1), new(x1, y, z), new(x2, y, z));
        }
        foreach (double y in new[] { y1, y2 }) Line(context, beam, new(-Gap - 4, y, z), new(Length + Gap + 4, y, z));
    }

    private void DrawStation(DrawingContext context, ClubStadium stadium, double x)
    {
        bool isSite = stadium.Projects.Any(p => p.Feature == StadiumFeature.Parking);
        if (!stadium.Has(StadiumFeature.Parking) && !isSite) return;
        var rail = new Pen(new SolidColorBrush(Color.Parse("#57534E")), Math.Max(1, 0.7 * _scale));
        foreach (double offset in new[] { 0.0, 3.0 }) Line(context, rail, new(x + offset, -10, 0), new(x + offset, PitchWidth + 6, 0));
        if (!isSite)
            for (int i = 0; i < 3; i++) Box(context, x - 0.5, 2 + i * 15, 0.5, 4, 14, 5, Color.Parse("#DC2626"));
        var text = Text(StadiumManager.GetName(StadiumFeature.Parking), 11, Color.Parse("#1C1C1E"));
        var place = Project(new(x + 5, 26, 0));
        DrawPill(context, text, new Point(place.X + 14, place.Y + 14), Color.Parse("#E6FFFFFF"));
    }
}
