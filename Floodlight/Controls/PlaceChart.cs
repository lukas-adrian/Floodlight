using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Floodlight.Controls;

/// <summary>Place in the table after every matchday, the first place is on top.</summary>
public class PlaceChart : Control
{
    private const double Left = 30, Bottom = 22, Edge = 10;

    public static readonly StyledProperty<IReadOnlyList<int>?> PlacesProperty = AvaloniaProperty.Register<PlaceChart, IReadOnlyList<int>?>(nameof(Places));
    public static readonly StyledProperty<int> TeamCountProperty = AvaloniaProperty.Register<PlaceChart, int>(nameof(TeamCount));
    public static readonly StyledProperty<int> MatchdayCountProperty = AvaloniaProperty.Register<PlaceChart, int>(nameof(MatchdayCount));
    public static readonly StyledProperty<int> RelegationSpotsProperty = AvaloniaProperty.Register<PlaceChart, int>(nameof(RelegationSpots));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<PlaceChart, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<PlaceChart, IBrush?>(nameof(GridBrush));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<PlaceChart, IBrush?>(nameof(TextBrush));

    public IReadOnlyList<int>? Places { get => GetValue(PlacesProperty); set => SetValue(PlacesProperty, value); }
    public int TeamCount { get => GetValue(TeamCountProperty); set => SetValue(TeamCountProperty, value); }
    public int MatchdayCount { get => GetValue(MatchdayCountProperty); set => SetValue(MatchdayCountProperty, value); }
    public int RelegationSpots { get => GetValue(RelegationSpotsProperty); set => SetValue(RelegationSpotsProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    static PlaceChart() => AffectsRender<PlaceChart>(PlacesProperty, TeamCountProperty, MatchdayCountProperty, RelegationSpotsProperty, LineBrushProperty, GridBrushProperty, TextBrushProperty);

    public override void Render(DrawingContext context)
    {
        if (Places is not { Count: > 0 } places || TeamCount < 2) return;
        int days = Math.Max(Math.Max(MatchdayCount, places.Count), 2);
        double width = Bounds.Width - Left - Edge, height = Bounds.Height - Bottom - Edge;
        double GetX(int day) => Left + width * (day - 1) / (days - 1);
        double GetY(double place) => Edge + height * (place - 1) / (TeamCount - 1);
        void Write(string text, Point middle)
        {
            var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, TextBrush ?? Brushes.Gray);
            context.DrawText(label, middle - new Point(label.Width / 2, label.Height / 2));
        }

        if (RelegationSpots > 0 && RelegationSpots < TeamCount)
            using (context.PushOpacity(0.15))
                context.DrawRectangle(Brushes.Red, null, new Rect(new Point(Left, GetY(TeamCount - RelegationSpots + 0.5)), new Point(Left + width, GetY(TeamCount) + 4)));
        var grid = new Pen(GridBrush ?? Brushes.LightGray, 1);
        foreach (int place in Enumerable.Range(1, TeamCount).Where(p => p == 1 || p == TeamCount || p % 5 == 0 && TeamCount - p > 1))
        {
            context.DrawLine(grid, new Point(Left, GetY(place)), new Point(Left + width, GetY(place)));
            Write(place.ToString(), new Point(Left - 14, GetY(place)));
        }
        foreach (int day in Enumerable.Range(1, days).Where(d => d == 1 || d == days || d % 5 == 0 && days - d > 1))
            Write(day.ToString(), new Point(GetX(day), Bounds.Height - Bottom / 2));

        var brush = LineBrush ?? Brushes.Blue;
        var line = new Pen(brush, 2.5, lineJoin: PenLineJoin.Round);
        for (int i = 1; i < places.Count; i++) context.DrawLine(line, new Point(GetX(i), GetY(places[i - 1])), new Point(GetX(i + 1), GetY(places[i])));
        for (int i = 0; i < places.Count; i++) context.DrawEllipse(brush, null, new Point(GetX(i + 1), GetY(places[i])), 3, 3);
    }
}
