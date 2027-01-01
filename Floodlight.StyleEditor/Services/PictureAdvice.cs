using System;
using Avalonia;
using Floodlight.Core.Resources;

namespace Floodlight.StyleEditor.Services;

/// <summary>Which size a picture should have. Other sizes work too, but they look worse in the game.</summary>
public record PictureAdvice(int Width, int Height, PictureUse Use)
{
    // Small differences cannot be seen
    private const double Tolerance = 0.06;

    public static PictureAdvice Get(string type, string file) => (type, file) switch
    {
        ("Formation", "pitch.png") => new(1150, 1280, PictureUse.Pitch),
        ("Formation", _) => new(260, 124, PictureUse.Stretched),
        ("Menu", _) or ("Skills", _) => new(128, 128, PictureUse.Transparent),
        _ => new(1920, 1080, PictureUse.Cropped)
    };

    public string Text => Tr.F($"best {Width} x {Height}") + Use switch
    {
        PictureUse.Cropped => "",
        PictureUse.Transparent => ", " + Tr.T("transparent background"),
        _ => ""
    };

    /// <summary>What will look wrong, empty if the picture fits.</summary>
    public string GetWarning(PixelSize? size)
    {
        if (size is not { } s || s.Width == 0 || s.Height == 0) return "";
        double shape = (double)s.Width / s.Height / ((double)Width / Height);
        // Half of the size is still sharp enough
        if (s.Width < Width / 2 || s.Height < Height / 2) return Tr.T("Too small, it looks blurred.");
        if (Math.Abs(shape - 1) <= Tolerance) return "";
        return Use switch
        {
            PictureUse.Cropped => shape > 1 ? Tr.T("Too wide, the sides are cut off.") : Tr.T("Too high, top and bottom are cut off."),
            PictureUse.Stretched => Tr.T("Other proportions, it is distorted."),
            PictureUse.Transparent => Tr.T("Other proportions, it is shown smaller."),
            _ => ""
        };
    }
}

public enum PictureUse { Cropped, Stretched, Transparent, Pitch }
