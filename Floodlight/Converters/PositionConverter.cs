using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Floodlight.Core.Models;
using Floodlight.Core.Resources; // Import the Resources namespace

namespace Floodlight.Converters;

public class PositionConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is Position position)
        {
            string keyPrefix = $"Position_{position.ToString()}";
            string resourceKey = "";

            if (parameter is string paramString && paramString.Equals("Long", StringComparison.OrdinalIgnoreCase))
            {
                resourceKey = $"{keyPrefix}_Long";
            }
            else // Default to Short
            {
                resourceKey = $"{keyPrefix}_Short";
            }

            // --- FIX: Use the static Culture from Strings, not the one passed by the binding system ---
            string? translatedString = Strings.ResourceManager.GetString(resourceKey, Strings.Culture);
            
            // Fallback to enum name if translation not found
            return translatedString ?? position.ToString();
        }
        return "???";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
