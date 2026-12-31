using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Floodlight.Converters;

public class CurrentWeekBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool isCurrent && isCurrent)
        {
            return SolidColorBrush.Parse(Services.StyleTheme.OwnRow); // Highlight color for current week
        }
        return Brushes.Transparent;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
