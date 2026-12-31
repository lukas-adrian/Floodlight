using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Floodlight.Converters;

public class ObjectToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // If the value (Player) is null, return a different color for an empty slot.
        if (value == null)
        {
            return new SolidColorBrush(Colors.DarkGray);
        }
        
        // Otherwise, return the default color.
        return new SolidColorBrush(Colors.LightGray);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
