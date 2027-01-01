using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Floodlight.Services;

/// <summary>Loads the font files of the styles. Avalonia cannot take them from a path, only from a collection.</summary>
public static class StyleFonts
{
    private class FileCollection(string name) : FontCollectionBase
    {
        public override Uri Key { get; } = new($"fonts:{name}");
    }

    private static readonly Dictionary<string, (DateTime Time, FontFamily? Font)> Cache = new();

    /// <summary>null = there is no such file or it is not a font, the usual one is used then.</summary>
    public static FontFamily? Get(string? path)
    {
        if (path == null || !File.Exists(path)) return null;
        var time = File.GetLastWriteTimeUtc(path);
        if (Cache.TryGetValue(path, out var known) && known.Time == time) return known.Font;
        // Every file has a collection of its own, two styles may use different versions of one font
        var font = Load(path, $"Style{Cache.Count}-{time.Ticks}");
        Cache[path] = (time, font);
        return font;
    }

    private static FontFamily? Load(string path, string name)
    {
        try
        {
            var fonts = new FileCollection(name);
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            if (!fonts.TryAddGlyphTypeface(stream, out var face)) return null;
            // Otherwise bold text is made by smearing the letters, which spoils the pixels
            foreach (var weight in new[] { FontWeight.Normal, FontWeight.Medium, FontWeight.SemiBold, FontWeight.Bold, FontWeight.Black })
                fonts.TryAddGlyphTypeface(face, new FontCollectionKey(FontStyle.Normal, weight, FontStretch.Normal));
            FontManager.Current.AddFontCollection(fonts);
            return new FontFamily($"fonts:{name}#{face.FamilyName}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{path}: {ex.Message}");
            return null;
        }
    }
}
