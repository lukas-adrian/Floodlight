using Floodlight.Core.Models;
using System;

namespace Floodlight.ViewModels;

public static class EnumProvider
{
    public static Array PressingOptions => Enum.GetValues(typeof(PressingIntensity));
    public static Array PassingOptions => Enum.GetValues(typeof(PassingStyle));
}
