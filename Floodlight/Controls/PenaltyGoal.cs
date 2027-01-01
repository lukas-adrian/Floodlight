using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Floodlight.Controls;

/// <summary>Where the ball and the goalkeeper end. 0 to 1 = between the posts and from the bar to the ground, outside is next to the goal.</summary>
public record PenaltyScene(double BallX, double BallY, double KeeperX);

/// <summary>Goal with a goalkeeper, the ball flies as soon as there is a scene.</summary>
public class PenaltyGoal : Control
{
    private const double FlightSeconds = 0.45;
    private const double PostWidth = 7;

    public static readonly StyledProperty<PenaltyScene?> SceneProperty = AvaloniaProperty.Register<PenaltyGoal, PenaltyScene?>(nameof(Scene));
    /// <summary>Null = the ball lies on the spot.</summary>
    public PenaltyScene? Scene { get => GetValue(SceneProperty); set => SetValue(SceneProperty, value); }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private DateTime _start;
    private double _progress;

    static PenaltyGoal() => AffectsRender<PenaltyGoal>(SceneProperty);

    public PenaltyGoal()
    {
        ClipToBounds = true;
        _timer.Tick += (_, _) =>
        {
            _progress = Math.Min(1, (DateTime.Now - _start).TotalSeconds / FlightSeconds);
            if (_progress >= 1) _timer.Stop();
            InvalidateVisual();
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != SceneProperty) return;
        _timer.Stop();
        _progress = 0;
        if (Scene == null) return;
        _start = DateTime.Now;
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    public override void Render(DrawingContext context)
    {
        double width = Bounds.Width, height = Bounds.Height, ground = height * 0.68;
        var goal = new Rect(width * 0.2, height * 0.12, width * 0.6, ground - height * 0.12);
        context.FillRectangle(new SolidColorBrush(Color.Parse("#16324A")), new Rect(0, 0, width, ground));
        context.FillRectangle(new SolidColorBrush(Color.Parse("#3E8E41")), new Rect(0, ground, width, height - ground));
        context.FillRectangle(new SolidColorBrush(Color.Parse("#4BA04E")), new Rect(0, ground + (height - ground) * 0.35, width, (height - ground) * 0.35));

        var net = new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1);
        for (double x = goal.X; x <= goal.Right; x += 14) context.DrawLine(net, new Point(x, goal.Y), new Point(x, goal.Bottom));
        for (double y = goal.Y; y <= goal.Bottom; y += 14) context.DrawLine(net, new Point(goal.X, y), new Point(goal.Right, y));
        var post = new Pen(Brushes.White, PostWidth, lineJoin: PenLineJoin.Round, lineCap: PenLineCap.Round);
        context.DrawLine(post, goal.BottomLeft, goal.TopLeft);
        context.DrawLine(post, goal.TopLeft, goal.TopRight);
        context.DrawLine(post, goal.TopRight, goal.BottomRight);

        DrawKeeper(context, goal);

        // The ball gets smaller on its way
        var spot = new Point(width / 2, height * 0.9);
        var target = Scene is { } scene ? new Point(goal.X + scene.BallX * goal.Width, goal.Y + scene.BallY * goal.Height) : spot;
        var ball = spot + (target - spot) * _progress;
        double radius = 13 - 4 * _progress;
        context.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Point(ball.X, Math.Max(ball.Y, ground + 4) + radius), radius, radius * 0.3);
        context.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(Color.Parse("#1C1C1E")), 1.5), ball, radius, radius);
        context.DrawEllipse(new SolidColorBrush(Color.Parse("#1C1C1E")), null, ball, radius * 0.35, radius * 0.35);
    }

    private void DrawKeeper(DrawingContext context, Rect goal)
    {
        double size = goal.Height * 0.62;
        // From 0 = standing in the middle to 1 = lying in the corner
        double way = Scene is { } scene ? (scene.KeeperX - 0.5) * 2 * _progress : 0;
        var feet = new Point(goal.Center.X + way * goal.Width * 0.12, goal.Bottom);
        var shirt = new SolidColorBrush(Color.Parse("#F4C20D"));
        var skin = new SolidColorBrush(Color.Parse("#E8B48A"));
        using (context.PushTransform(Matrix.CreateRotation(way * 1.15) * Matrix.CreateTranslation(feet.X, feet.Y - Math.Abs(way) * size * 0.25)))
        {
            var legs = new Pen(new SolidColorBrush(Color.Parse("#1C1C1E")), size * 0.11, lineCap: PenLineCap.Round);
            context.DrawLine(legs, new Point(-size * 0.08, -size * 0.42), new Point(-size * 0.16, 0));
            context.DrawLine(legs, new Point(size * 0.08, -size * 0.42), new Point(size * 0.16, 0));
            var arms = new Pen(shirt, size * 0.1, lineCap: PenLineCap.Round);
            // The arms go up in the jump
            double lift = size * (0.1 + 0.45 * Math.Abs(way));
            foreach (int side in new[] { -1, 1 })
            {
                var hand = new Point(side * size * (0.38 - 0.2 * Math.Abs(way)), -size * 0.7 - lift);
                context.DrawLine(arms, new Point(side * size * 0.14, -size * 0.74), hand);
                context.DrawEllipse(Brushes.White, null, hand, size * 0.075, size * 0.075);
            }
            context.DrawRectangle(shirt, null, new Rect(-size * 0.17, -size * 0.82, size * 0.34, size * 0.44), 5, 5);
            context.DrawEllipse(skin, null, new Point(0, -size * 0.93), size * 0.11, size * 0.12);
        }
    }
}
