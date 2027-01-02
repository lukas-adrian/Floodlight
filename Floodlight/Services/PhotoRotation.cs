using System;
using System.IO;

namespace Floodlight.Services;

/// <summary>Reads from a JPEG how the camera was held. Avalonia shows such photos on their side.</summary>
public static class PhotoRotation
{
    private const int OrientationTag = 0x0112;

    /// <summary>Quarter turns to the right until the photo is upright, 0 for every other file.</summary>
    public static int GetQuarterTurns(string file)
    {
        // The note is always at the start of the file
        var data = new byte[128 * 1024];
        using (var stream = File.OpenRead(file)) data = data[..stream.ReadAtLeast(data, data.Length, false)];
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return 0;

        for (int i = 2; i + 10 < data.Length && data[i] == 0xFF; i += 2 + (data[i + 2] << 8 | data[i + 3]))
            if (data[i + 1] == 0xE1 && data.AsSpan(i + 4, 6).SequenceEqual("Exif\0\0"u8)) return GetTurns(data.AsSpan(i + 10));
        return 0;
    }

    private static int GetTurns(ReadOnlySpan<byte> exif)
    {
        if (exif.Length < 8) return 0;
        bool isLittle = exif[0] == 'I';
        int Read(ReadOnlySpan<byte> part, int start, int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++) value |= part[start + i] << 8 * (isLittle ? i : count - 1 - i);
            return value;
        }
        int list = Read(exif, 4, 4);
        if (list < 8 || list > exif.Length - 2) return 0;
        int entries = Read(exif, list, 2);
        for (int i = 0, at = list + 2; i < entries && at <= exif.Length - 12; i++, at += 12)
            if (Read(exif, at, 2) == OrientationTag)
                return Read(exif, at + 8, 2) switch { 3 or 4 => 2, 5 or 6 => 1, 7 or 8 => 3, _ => 0 };
        return 0;
    }
}
