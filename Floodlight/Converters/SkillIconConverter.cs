using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Floodlight.Core.Models;
using Floodlight.Services;

namespace Floodlight.Converters;

/// <summary>Picture of a skill from the current style. With the parameter "missing" it tells if there is none, then the letters are shown.</summary>
public class SkillIconConverter : IValueConverter
{
    // The lists show dozens of them, so every file is only read once
    private static readonly Dictionary<string, (DateTime Time, Bitmap? Picture)> Cache = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var picture = value is SkillType type ? Get(type) : null;
        return parameter as string == "missing" ? picture == null : picture;
    }

    private static Bitmap? Get(SkillType type)
    {
        if (StyleService.FindImage(StyleService.CurrentStyleName, StyleService.CurrentTier, "Skills", $"{type}.png") is not { } path) return null;
        var time = File.GetLastWriteTimeUtc(path);
        if (Cache.TryGetValue(path, out var known) && known.Time == time) return known.Picture;
        Bitmap? picture = null;
        try
        {
            picture = new Bitmap(path);
        }
        catch (Exception ex)
        {
            // A broken picture of the player, the letters are shown instead
            Console.WriteLine($"{path}: {ex.Message}");
        }
        Cache[path] = (time, picture);
        return picture;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
