using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Data.Converters;
using Avalonia.Media;
using System.Diagnostics;

namespace Floodlight.Converters;

public class DraggedPlayerHighlightConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        // --- DEBUG OUTPUT ---
        //Console.WriteLine($"Converter: Received {values.Count} values.");
        //if (values.Count > 0) Console.WriteLine($"  - Value 0: {values[0]?.GetType().Name ?? "null"}");
        //if (values.Count > 1) Console.WriteLine($"  - Value 1: {values[1]?.GetType().Name ?? "null"}");

        if (values.Count == 2 && values[0] != null && values[1] != null)
        {
            if (values[0] == values[1])
            {
                //Console.WriteLine("  -> Match found! Returning Yellow.");
                return Brushes.Navy;
            }
        }
        
        //Console.WriteLine("  -> No match. Returning Transparent.");
        return Brushes.Transparent;
    }
}
