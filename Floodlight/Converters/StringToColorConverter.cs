using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Floodlight.Converters;

public class StringToColorConverter: IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int currentUnit && parameter is string targetUnitStr && int.TryParse(targetUnitStr, out int targetUnit))
        {
            return currentUnit == targetUnit ? SolidColorBrush.Parse("#f1c40f") : SolidColorBrush.Parse("Transparent");
        }

        if (value is bool isHighlighted && isHighlighted)
        {
            return SolidColorBrush.Parse("#f1c40f");
        }
        else if (value is bool isHighlightedFalse && !isHighlightedFalse)
        {
            return SolidColorBrush.Parse("#95a5a6");
        }

        if (value is string colorString && !string.IsNullOrEmpty(colorString))
        {
            if (Color.TryParse(colorString, out var color))
            {
                return new SolidColorBrush(color); // Return the whole brush
            }
        }
        return Brushes.Transparent; // Return a transparent brush fallback
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}