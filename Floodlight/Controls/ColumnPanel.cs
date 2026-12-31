using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;

namespace Floodlight.Controls;

/// <summary>Cell or head of a table whose columns can be chosen.</summary>
public interface IColumnCell
{
    double Width { get; }
}

/// <summary>
/// One line of a table. The columns share the whole width in proportion to their own widths,
/// so all lines fit to each other and nobody has to scroll.
/// </summary>
public class ColumnPanel : Panel
{
    // With only a few columns they would be far apart
    private const double MaxStretch = 1.6;

    private static double GetWidth(Control child) =>
        ((child as ContentPresenter)?.Content as IColumnCell ?? child.DataContext as IColumnCell)?.Width ?? 0;

    private double GetStretch(double available)
    {
        double sum = Children.Sum(GetWidth);
        return sum <= 0 || double.IsInfinity(available) ? 1 : Math.Min(available / sum, MaxStretch);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double stretch = GetStretch(availableSize.Width);
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            double own = GetWidth(child) * stretch;
            child.Measure(new Size(own, availableSize.Height));
            width += own;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double stretch = GetStretch(finalSize.Width), x = 0;
        foreach (var child in Children)
        {
            double own = GetWidth(child) * stretch;
            child.Arrange(new Rect(x, 0, own, finalSize.Height));
            x += own;
        }
        return finalSize;
    }
}
