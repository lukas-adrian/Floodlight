using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace Floodlight.Converters;

public class BoolToIntConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool isMatchDay && parameter is string param)
        {
            var parts = param.Split('|');
            return isMatchDay ? int.Parse(parts[0]) : int.Parse(parts[1]);
        }
        return 4; // Default
    }
    
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
