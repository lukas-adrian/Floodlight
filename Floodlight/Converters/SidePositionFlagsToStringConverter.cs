using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;
using Floodlight.Core.Models;

namespace Floodlight.Converters;

public class SidePositionFlagsToStringConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null) return string.Empty;
        
        if (value is SidePositionFlags flags)
        {
            if (flags == SidePositionFlags.None) return string.Empty;

            var parts = new List<string>();

            // 1. STRIKER ROLES
            if (flags.HasFlag(SidePositionFlags.STR))
            {
                if (flags.HasFlag(SidePositionFlags.Left)) parts.Add(Tr.T("LW"));
                else if (flags.HasFlag(SidePositionFlags.Right)) parts.Add(Tr.T("RW"));
                else parts.Add(Tr.T("ST"));
            }

            // 2. ATTACKING MIDFIELD ROLES
            if (flags.HasFlag(SidePositionFlags.CAM))
            {
                if (flags.HasFlag(SidePositionFlags.Left)) parts.Add(Tr.T("LAM"));
                else if (flags.HasFlag(SidePositionFlags.Right)) parts.Add(Tr.T("RAM"));
                else parts.Add(Tr.T("CAM"));
            }

            // 3. DEFENSIVE MIDFIELD ROLES
            if (flags.HasFlag(SidePositionFlags.DM))
            {
                if (flags.HasFlag(SidePositionFlags.Left)) parts.Add(Tr.T("LDM"));
                else if (flags.HasFlag(SidePositionFlags.Right)) parts.Add(Tr.T("RDM"));
                else parts.Add(Tr.T("DM"));
            }

            // 4. FALLBACK: IF NO ROLES, BUT SIDES (The Midfielders/Defenders)
            if (parts.Count == 0)
            {
                // Handle pure side specialists
                bool L = flags.HasFlag(SidePositionFlags.Left);
                bool R = flags.HasFlag(SidePositionFlags.Right);
                bool C = flags.HasFlag(SidePositionFlags.Center);

                if (L && R) return Tr.T("LRM"); 
                if (L) return Tr.T("LM");
                if (R) return Tr.T("RM");
                if (C) return Tr.T("CM");
            }

            // Return them joined by a slash like "ST / CAM"
            return string.Join(" ", parts);
        }
        return string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
