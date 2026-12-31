using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Converters;

public class StrongFootConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is StrongFoot foot)
        {
            string keyPrefix = $"StrongFoot_{foot.ToString()}";
            string resourceKey = "";

            if (parameter is string paramString && paramString.Equals("Long", StringComparison.OrdinalIgnoreCase))
            {
                resourceKey = $"{keyPrefix}_Long";
            }
            else // Default to Short
            {
                resourceKey = $"{keyPrefix}_Short";
            }
            
            // Use the static Culture from Strings, not the one passed by the binding system
            string? translatedString = Strings.ResourceManager.GetString(resourceKey, Strings.Culture);
            
            return translatedString ?? foot.ToString();
        }
        return "???";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
