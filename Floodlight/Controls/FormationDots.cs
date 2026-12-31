using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Floodlight.Core.Models;

namespace Floodlight.Controls;

/// <summary>Small pitch with a dot for every place of a formation.</summary>
public class FormationDots : Control
{
    public static readonly StyledProperty<IReadOnlyList<FormationSlot>?> SlotsProperty =
        AvaloniaProperty.Register<FormationDots, IReadOnlyList<FormationSlot>?>(nameof(Slots));

    public IReadOnlyList<FormationSlot>? Slots
    {
        get => GetValue(SlotsProperty);
        set => SetValue(SlotsProperty, value);
    }

    static FormationDots() => AffectsRender<FormationDots>(SlotsProperty);

    public override void Render(DrawingContext context)
    {
        const double radius = 4;
        var line = new Pen(new SolidColorBrush(Color.Parse("#90FFFFFF")));
        var field = new Rect(Bounds.Size);
        context.DrawRectangle(new SolidColorBrush(Color.Parse("#2E7D32")), line, field.Deflate(0.5), 3, 3);
        context.DrawLine(line, new Point(0, field.Height / 2), new Point(field.Width, field.Height / 2));
        context.DrawEllipse(null, line, field.Center, field.Width / 7, field.Width / 7);

        var area = field.Deflate(radius + 2);
        foreach (var slot in Slots ?? [])
            context.DrawEllipse(slot.Zone == TacticalZone.Goalkeeper ? Brushes.Gold : Brushes.White, null,
                new Point(area.X + slot.Position.X * area.Width, area.Y + slot.Position.Y * area.Height), radius, radius);
    }
}
