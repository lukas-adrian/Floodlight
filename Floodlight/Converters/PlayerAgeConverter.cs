using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;
using Floodlight.Core.Models;

namespace Floodlight.Converters;

/// <summary>Age of a player on the game date. Values: player, date.</summary>
public class PlayerAgeConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [Player player, DateTime today] && today.Year > 1 ? player.GetAge(today).ToString() : "-";
}
