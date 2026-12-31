using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Converters;

public class ZoneAbbreviationConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is TacticalZone zone)
        {
            Position pos = TacticalZoneMapper.ToPosition(zone);
            string resourceKey = $"Position_{pos.ToString()}_Short";
            
            // Use the static Culture from the new Strings class
            string? translatedString = Strings.ResourceManager.GetString(resourceKey, Strings.Culture);
            
            return translatedString ?? zone.ToString().Substring(0, Math.Min(zone.ToString().Length, 3)).ToUpper();
        }
        return value;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
