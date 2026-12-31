using System;
using Avalonia;
using Avalonia.Controls;

namespace Floodlight.Controls;

/// <summary>Children one below the other, only as many as fit completely.</summary>
public class FittingPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0;
        foreach (var child in Children)
        {
            child.Measure(availableSize.WithHeight(double.PositiveInfinity));
            if (height + child.DesiredSize.Height > availableSize.Height) break;
            height += child.DesiredSize.Height;
        }
        return new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        bool isFull = false;
        foreach (var child in Children)
        {
            isFull |= y + child.DesiredSize.Height > finalSize.Height + 0.5;
            // Outside of the panel, which cuts it off
            child.Arrange(isFull ? new Rect(0, finalSize.Height + 10000, finalSize.Width, child.DesiredSize.Height)
                : new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
            if (!isFull) y += child.DesiredSize.Height;
        }
        return finalSize;
    }
}
