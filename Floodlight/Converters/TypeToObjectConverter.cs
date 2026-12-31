using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace Floodlight.Converters;

public class TypeToObjectConverter : IValueConverter
{
    public Type? TargetType { get; set; }
    public object? TrueValue { get; set; }
    public object? FalseValue { get; set; }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null || TargetType == null)
        {
            return FalseValue;
        }
        return TargetType.IsInstanceOfType(value) ? TrueValue : FalseValue;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
