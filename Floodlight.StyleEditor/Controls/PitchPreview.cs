using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Floodlight.Core.Models;
using Floodlight.Services;

namespace Floodlight.StyleEditor.Controls;

/// <summary>The lineup as the game would show it: the picture is laid under the fixed positions.</summary>
public class PitchPreview : Control
{
    // Picture the positions were made for, like PitchCanvas
    private const double Ratio = 1150.0 / 1280.0;

    // Shares of the pitch, only an example
    private static readonly (string Name, string Position, double X, double Y)[] Players =
    [
        ("Weber", "ST", 0.35, 0.16), ("Lorenz", "ST", 0.65, 0.16), ("Heinrich", "LM", 0.13, 0.42), ("Bach", "ZM", 0.38, 0.45), ("Vogel", "ZM", 0.62, 0.45),
        ("Klein", "RM", 0.87, 0.42), ("Pichler", "LV", 0.13, 0.73), ("Innes", "IV", 0.38, 0.76), ("Lucero", "IV", 0.62, 0.76), ("Stevens", "RV", 0.87, 0.73), ("Otto", "TW", 0.5, 0.94)
    ];

    public static readonly StyledProperty<Bitmap?> PictureProperty = AvaloniaProperty.Register<PitchPreview, Bitmap?>(nameof(Picture));
    public static readonly StyledProperty<Bitmap?> CardProperty = AvaloniaProperty.Register<PitchPreview, Bitmap?>(nameof(Card));
    public static readonly StyledProperty<PitchArea?> AreaProperty = AvaloniaProperty.Register<PitchPreview, PitchArea?>(nameof(Area));

    public Bitmap? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }
    public Bitmap? Card { get => GetValue(CardProperty); set => SetValue(CardProperty, value); }
    public PitchArea? Area { get => GetValue(AreaProperty); set => SetValue(AreaProperty, value); }

    static PitchPreview()
    {
        AffectsRender<PitchPreview>(PictureProperty, CardProperty, AreaProperty);
        ClipToBoundsProperty.OverrideDefaultValue<PitchPreview>(true);
    }

    public override void Render(DrawingContext context)
    {
        double width = Math.Min(Bounds.Width, Bounds.Height * Ratio), height = width / Ratio;
        if (width <= 0) return;
        double x = (Bounds.Width - width) / 2, y = (Bounds.Height - height) / 2;
        var pitch = new Rect(x + width * PitchConstants.LeftOffset, y + height * PitchConstants.TopOffset,
            width * (1 - PitchConstants.LeftOffset - PitchConstants.RightOffset), height * (1 - PitchConstants.TopOffset - PitchConstants.BottomOffset));

        if (Picture is { } picture && Area is { IsValid: true } area)
        {
            double w = pitch.Width / (1 - area.Left - area.Right), h = pitch.Height / (1 - area.Top - area.Bottom);
            context.DrawImage(picture, new Rect(pitch.X - w * area.Left, pitch.Y - h * area.Top, w, h));
        }

        double cardWidth = width * 0.155, cardHeight = cardWidth * PitchConstants.CardHeight / PitchConstants.CardWidth;
        foreach (var (name, position, px, py) in Players)
        {
            var card = new Rect(pitch.X + pitch.Width * px - cardWidth / 2, pitch.Y + pitch.Height * py - cardHeight / 2, cardWidth, cardHeight);
            if (Card is { } picture2) context.DrawImage(picture2, card);
            Write(context, name, card.TopLeft + new Point(cardWidth * 0.06, cardHeight * 0.06), cardHeight * 0.3);
            Write(context, position, card.TopLeft + new Point(cardWidth * 0.6, cardHeight * 0.55), cardHeight * 0.28);
        }
    }

    private static void Write(DrawingContext context, string text, Point at, double size) => context.DrawText(
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), size, Brushes.Black), at);
}
