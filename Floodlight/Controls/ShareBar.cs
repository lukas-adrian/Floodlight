using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Floodlight.Controls;

/// <summary>Bar that shows how much of something each of the two teams has.</summary>
public class ShareBar : Control
{
    public static readonly StyledProperty<double> ShareProperty = AvaloniaProperty.Register<ShareBar, double>(nameof(Share), 0.5);
    public static readonly StyledProperty<IBrush?> HomeBrushProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(HomeBrush));
    public static readonly StyledProperty<IBrush?> AwayBrushProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(AwayBrush));

    /// <summary>Part of the home team, 0 to 1.</summary>
    public double Share { get => GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public IBrush? HomeBrush { get => GetValue(HomeBrushProperty); set => SetValue(HomeBrushProperty, value); }
    public IBrush? AwayBrush { get => GetValue(AwayBrushProperty); set => SetValue(AwayBrushProperty, value); }

    static ShareBar() => AffectsRender<ShareBar>(ShareProperty, HomeBrushProperty, AwayBrushProperty);

    public override void Render(DrawingContext context)
    {
        const double gap = 2;
        double middle = Bounds.Width * System.Math.Clamp(Share, 0, 1);
        if (middle > gap) context.FillRectangle(HomeBrush ?? Brushes.Gray, new Rect(0, 0, middle - gap / 2, Bounds.Height), 2);
        if (Bounds.Width - middle > gap) context.FillRectangle(AwayBrush ?? Brushes.Gray, new Rect(middle + gap / 2, 0, Bounds.Width - middle - gap / 2, Bounds.Height), 2);
    }
}
