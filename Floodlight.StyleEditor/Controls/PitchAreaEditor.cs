using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Floodlight.Services;

namespace Floodlight.StyleEditor.Controls;

/// <summary>A picture with a frame that is dragged onto the outer lines of the pitch.</summary>
public class PitchAreaEditor : Control
{
    // Distance to an edge in which it is grabbed
    private const double Grip = 12;
    private const double SmallestShare = 0.1;

    public static readonly StyledProperty<Bitmap?> PictureProperty = AvaloniaProperty.Register<PitchAreaEditor, Bitmap?>(nameof(Picture));
    public static readonly StyledProperty<PitchArea?> AreaProperty =
        AvaloniaProperty.Register<PitchAreaEditor, PitchArea?>(nameof(Area), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<bool> CanEditProperty = AvaloniaProperty.Register<PitchAreaEditor, bool>(nameof(CanEdit));

    public Bitmap? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }
    public PitchArea? Area { get => GetValue(AreaProperty); set => SetValue(AreaProperty, value); }
    public bool CanEdit { get => GetValue(CanEditProperty); set => SetValue(CanEditProperty, value); }

    // Which edges follow the mouse, all four = the frame is moved
    private bool _left, _top, _right, _bottom, _isDragging;
    private Point _start;
    private PitchArea _startArea = new();

    static PitchAreaEditor() => AffectsRender<PitchAreaEditor>(PictureProperty, AreaProperty, CanEditProperty);

    private Rect GetPictureRect()
    {
        if (Picture is not { } picture || picture.Size.Width <= 0 || picture.Size.Height <= 0) return default;
        double scale = Math.Min(Bounds.Width / picture.Size.Width, Bounds.Height / picture.Size.Height);
        double width = picture.Size.Width * scale, height = picture.Size.Height * scale;
        return new Rect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);
    }

    private static Rect GetFrame(Rect picture, PitchArea a) => new(picture.X + picture.Width * a.Left, picture.Y + picture.Height * a.Top,
        picture.Width * (1 - a.Left - a.Right), picture.Height * (1 - a.Top - a.Bottom));

    public override void Render(DrawingContext context)
    {
        // Also catches the mouse next to the picture
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var picture = GetPictureRect();
        if (picture.Width <= 0 || Area is not { } area) return;
        context.DrawImage(Picture!, picture);

        var frame = GetFrame(picture, area);
        var shade = new SolidColorBrush(Colors.Black, 0.35);
        context.FillRectangle(shade, new Rect(picture.TopLeft, new Point(picture.Right, frame.Y)));
        context.FillRectangle(shade, new Rect(new Point(picture.X, frame.Bottom), picture.BottomRight));
        context.FillRectangle(shade, new Rect(picture.X, frame.Y, frame.X - picture.X, frame.Height));
        context.FillRectangle(shade, new Rect(frame.Right, frame.Y, picture.Right - frame.Right, frame.Height));

        var pen = new Pen(new SolidColorBrush(Color.Parse(CanEdit ? "#FF2D9B" : "#9CA3AF")), 2);
        context.DrawRectangle(pen, frame);
        // The middle helps to see whether the frame fits
        context.DrawLine(pen, new Point(frame.X, frame.Center.Y), new Point(frame.Right, frame.Center.Y));
        context.DrawLine(pen, new Point(frame.Center.X, frame.Center.Y - 10), new Point(frame.Center.X, frame.Center.Y + 10));
        if (!CanEdit) return;
        foreach (double x in new[] { frame.X, frame.Center.X, frame.Right })
            foreach (double y in new[] { frame.Y, frame.Center.Y, frame.Bottom })
                if (x != frame.Center.X || y != frame.Center.Y) context.DrawRectangle(Brushes.White, pen, new Rect(x - 5, y - 5, 10, 10));
    }

    private (bool Left, bool Top, bool Right, bool Bottom) GetEdges(Point p)
    {
        if (Area is not { } area) return default;
        var frame = GetFrame(GetPictureRect(), area);
        if (!frame.Inflate(Grip).Contains(p)) return default;
        bool left = Math.Abs(p.X - frame.X) <= Grip, right = !left && Math.Abs(p.X - frame.Right) <= Grip;
        bool top = Math.Abs(p.Y - frame.Y) <= Grip, bottom = !top && Math.Abs(p.Y - frame.Bottom) <= Grip;
        return left || right || top || bottom ? (left, top, right, bottom) : (true, true, true, true);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!CanEdit || Area == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _start = e.GetPosition(this);
        (_left, _top, _right, _bottom) = GetEdges(_start);
        if (!_left && !_top && !_right && !_bottom) return;
        _startArea = Area;
        _isDragging = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (!_isDragging)
        {
            ShowCursor(p);
            return;
        }
        var picture = GetPictureRect();
        if (picture.Width <= 0) return;
        double x = (p.X - _start.X) / picture.Width, y = (p.Y - _start.Y) / picture.Height;
        var a = _startArea;
        if (_left && _right)
        {
            // Moved as a whole, the size stays
            x = Math.Clamp(x, -a.Left, a.Right);
            y = Math.Clamp(y, -a.Top, a.Bottom);
        }
        Area = new PitchArea
        {
            Left = _left ? Limit(a.Left + x, _right ? 0 : a.Right) : a.Left,
            Right = _right ? Limit(a.Right - x, _left ? 0 : a.Left) : a.Right,
            Top = _top ? Limit(a.Top + y, _bottom ? 0 : a.Bottom) : a.Top,
            Bottom = _bottom ? Limit(a.Bottom - y, _top ? 0 : a.Top) : a.Bottom
        };
    }

    // Inside the picture and never smaller than the opposite edge allows
    private static double Limit(double share, double opposite) => Math.Round(Math.Clamp(share, 0, Math.Max(0, 1 - SmallestShare - opposite)), 4);

    private void ShowCursor(Point p)
    {
        var (left, top, right, bottom) = CanEdit ? GetEdges(p) : default;
        Cursor = new Cursor(!left && !top && !right && !bottom ? StandardCursorType.Arrow
            : left && right ? StandardCursorType.SizeAll
            : left && top || right && bottom ? StandardCursorType.TopLeftCorner
            : right && top || left && bottom ? StandardCursorType.TopRightCorner
            : left || right ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _isDragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _isDragging = false;
    }
}
