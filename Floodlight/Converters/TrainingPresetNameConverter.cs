using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Converters;

public class TrainingPresetNameConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is TrainingPreset preset)
        {
            // Try to get the string from resources
            string? translated = Strings.ResourceManager.GetString(preset.NameKey, Strings.Culture);
            
            // If found, return it. Otherwise, return the FallbackName.
            // If FallbackName is also empty, return the NameKey itself.
            if (!string.IsNullOrEmpty(translated))
            {
                return translated;
            }
            
            return !string.IsNullOrEmpty(preset.FallbackName) ? Tr.T(preset.FallbackName) : preset.NameKey;
        }
        return value;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
