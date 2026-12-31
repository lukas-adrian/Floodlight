using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Floodlight.Converters;

public class ObjectEqualityConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        // 1. Check if we have two values (Current Item and Drop Target)
        if (values.Count == 2 && values[0] != null && values[1] != null)
        {
            // 2. If they match, return a highlight color
            if (values[0] == values[1])
            {
                return Brushes.Yellow; 
            }
        }

        // 3. IMPORTANT: Return Transparent, NOT Gray and NOT a Boolean
        // This satisfies the 'IBrush' requirement and kills the gray background
        return Brushes.Transparent; 
    }
}
