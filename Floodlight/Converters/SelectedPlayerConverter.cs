using Avalonia.Data.Converters;
using Avalonia.Media;
using Floodlight.Core.Models;
using System;
using System.Collections.Generic; // Added this line
using System.Globalization;

namespace Floodlight.Converters;

public class SelectedPlayerConverter : IMultiValueConverter
{
    public object Convert(IList<object>? values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values != null && values.Count == 2 && values[0] is Player currentPlayer && values[1] is Player selectedPlayer)
        {
            return currentPlayer == selectedPlayer ? Brushes.Gold : Brushes.Gray;
        }
        return Brushes.Gray;
    }
}
