using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Views;

namespace Floodlight.Controls;

/// <summary>Picture that is drawn on a field of 100 x 100 and scaled to the size of the control.</summary>
public abstract class DrawnPicture : Control
{
    public static readonly StyledProperty<Team?> TeamProperty = AvaloniaProperty.Register<DrawnPicture, Team?>(nameof(Team));
    public Team? Team { get => GetValue(TeamProperty); set => SetValue(TeamProperty, value); }

    static DrawnPicture()
    {
        AffectsRender<DrawnPicture>(TeamProperty);
        // Every crest and shirt leads to the club information
        TeamProperty.Changed.AddClassHandler<DrawnPicture>((picture, e) => PlayerMenu.SetClub(picture, e.NewValue as Team));
    }

    protected static SolidColorBrush Brush(string color) => new(Color.TryParse(color, out var c) ? c : Colors.Gray);

    protected static double GetLight(string color) => Color.TryParse(color, out var c) ? c.R * 0.3 + c.G * 0.59 + c.B * 0.11 : 0;
    protected static bool IsDark(string color) => GetLight(color) < 140;

    public sealed override void Render(DrawingContext context)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        using (context.PushTransform(Matrix.CreateScale(size / 100, size / 100) * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2)))
            Draw(context);
    }

    protected abstract void Draw(DrawingContext context);

    private static FormattedText Format(string text, double size, IBrush brush) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Black), size, brush);

    protected static double GetWidth(string text, double size) => Format(text, size, Brushes.Black).Width;

    protected static void DrawText(DrawingContext context, string text, double size, IBrush brush, Point center)
    {
        var formatted = Format(text, size, brush);
        context.DrawText(formatted, new Point(center.X - formatted.Width / 2, center.Y - formatted.Height / 2));
    }

    /// <summary>Pattern of a shirt on the whole field, the caller cuts it to the shape.</summary>
    protected static void DrawPattern(DrawingContext context, string pattern, IBrush first, IBrush second)
    {
        context.FillRectangle(first, new Rect(0, 0, 100, 100));
        switch (pattern)
        {
            case "stripes":
                for (int x = 33; x < 70; x += 14) context.FillRectangle(second, new Rect(x, 0, 7, 100));
                break;
            case "hoops":
                for (int y = 28; y < 95; y += 22) context.FillRectangle(second, new Rect(0, y, 100, 11));
                break;
            case "halves":
                context.FillRectangle(second, new Rect(50, 0, 50, 100));
                break;
            case "sash":
                context.DrawGeometry(second, null, Geometry.Parse("M20,8 L38,8 L82,82 L82,100 L70,100 Z"));
                break;
            case "sleeves":
                context.FillRectangle(second, new Rect(0, 0, 26, 100));
                context.FillRectangle(second, new Rect(74, 0, 26, 100));
                break;
        }
    }
}

/// <summary>Pictures of clubs from files. They stay in memory, a table shows them again and again.</summary>
public static class PictureFiles
{
    private const int PictureWidth = 256;
    private static readonly Dictionary<string, Bitmap?> Pictures = new();

    /// <summary>null = no picture, then it is drawn.</summary>
    public static Bitmap? Get(string? path, int width = PictureWidth)
    {
        if (path == null) return null;
        if (Pictures.TryGetValue(path, out var picture)) return picture;
        try
        {
            using var stream = File.OpenRead(path);
            picture = Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception)
        {
            // Not a picture. Every decoder has its own exception
        }
        return Pictures[path] = picture;
    }

    /// <summary>As big as the field of 100 x 100 allows.</summary>
    public static void Draw(DrawingContext context, Bitmap picture)
    {
        double scale = 100 / Math.Max(picture.Size.Width, picture.Size.Height);
        double width = picture.Size.Width * scale, height = picture.Size.Height * scale;
        context.DrawImage(picture, new Rect((100 - width) / 2, (100 - height) / 2, width, height));
    }
}

/// <summary>Crest: the picture that somebody has chosen in the editor, the one of the database, or made of the colours and letters of the club.</summary>
public class ClubCrest : DrawnPicture
{
    public ClubCrest() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    private static readonly Geometry Round = new EllipseGeometry(new Rect(3, 3, 94, 94));
    private static readonly Geometry Shield = Geometry.Parse("M8,6 L92,6 L92,50 Q92,82 50,98 Q8,82 8,50 Z");
    private static readonly Geometry Diamond = Geometry.Parse("M50,1 L97,50 L50,99 L3,50 Z");

    protected override void Draw(DrawingContext context)
    {
        if (Team == null) return;
        var look = ClubLooks.Get(Team);
        if (PictureFiles.Get(ClubFiles.GetPath(look.CrestFile) ?? WorldPack.Find(Team, PackKind.Badges)) is { } picture)
        {
            PictureFiles.Draw(context, picture);
            return;
        }
        var shape = look.Crest switch { "shield" => Shield, "diamond" => Diamond, _ => Round };
        IBrush first = Brush(look.Primary), second = Brush(look.Secondary);
        using (context.PushGeometryClip(shape))
        {
            context.FillRectangle(first, new Rect(0, 0, 100, 100));
            // A band behind the letters keeps them readable
            if (look.Crest == "shield") context.FillRectangle(second, new Rect(0, 0, 100, 24));
        }
        context.DrawGeometry(null, new Pen(second, 9), shape);
        context.DrawGeometry(null, new Pen(Brush(IsDark(look.Primary) || IsDark(look.Secondary) ? "#111827" : "#374151"), 2.5), shape);
        // As big as the crest allows, and in white or black when the club colours are too similar
        double room = look.Crest switch { "diamond" => 54, "shield" => 66, _ => 68 };
        double size = Math.Min(44, 44 * room / Math.Max(1, GetWidth(look.Letters, 44)));
        bool isReadable = Math.Abs(GetLight(look.Primary) - GetLight(look.Secondary)) > 70;
        IBrush letters = isReadable ? second : IsDark(look.Primary) ? Brushes.White : Brushes.Black;
        DrawText(context, look.Letters, size, letters, new Point(50, look.Crest == "shield" ? 55 : 50));
    }
}

/// <summary>Shirt of a club, at home or away.</summary>
public class ClubShirt : DrawnPicture
{
    public static readonly StyledProperty<bool> IsAwayProperty = AvaloniaProperty.Register<ClubShirt, bool>(nameof(IsAway));
    public bool IsAway { get => GetValue(IsAwayProperty); set => SetValue(IsAwayProperty, value); }

    private static readonly Geometry Shape = Geometry.Parse("M32,8 L42,12 Q50,20 58,12 L68,8 L96,28 L85,46 L75,39 L75,94 L25,94 L25,39 L15,46 L4,28 Z");

    static ClubShirt() => AffectsRender<ClubShirt>(IsAwayProperty);

    public ClubShirt() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    protected override void Draw(DrawingContext context)
    {
        if (Team == null) return;
        if (PictureFiles.Get(WorldPack.Find(Team, PackKind.Shirts, IsAway)) is { } picture)
        {
            PictureFiles.Draw(context, picture);
            return;
        }
        var look = ClubLooks.Get(Team);
        var (first, second) = IsAway ? (Brush(look.Away), Brush(look.AwaySecondary)) : (Brush(look.Primary), Brush(look.Secondary));
        using (context.PushGeometryClip(Shape)) DrawPattern(context, IsAway ? "plain" : look.Shirt, first, second);
        context.DrawGeometry(null, new Pen(second, 4), Geometry.Parse("M41,11 Q50,22 59,11"));
        context.DrawGeometry(null, new Pen(Brush("#374151"), 2), Shape);
    }
}

/// <summary>Face from the appearance in the player data. The same player always looks the same.</summary>
public class PlayerFace : DrawnPicture
{
    public static readonly StyledProperty<Player?> PlayerProperty = AvaloniaProperty.Register<PlayerFace, Player?>(nameof(Player));
    public static readonly StyledProperty<int> AgeProperty = AvaloniaProperty.Register<PlayerFace, int>(nameof(Age), 25);
    public Player? Player { get => GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }
    public int Age { get => GetValue(AgeProperty); set => SetValue(AgeProperty, value); }

    static PlayerFace() => AffectsRender<PlayerFace>(PlayerProperty, AgeProperty);

    protected override void Draw(DrawingContext context)
    {
        if (Player is not { } player) return;
        // Fixed numbers from the id for everything the data does not say
        var random = new Random(player.Id * 7919);
        double wide = 21 + random.NextDouble() * 4, chin = 72 + random.NextDouble() * 5, eyes = 9 + random.NextDouble() * 2, nose = 3 + random.NextDouble() * 3;
        int cut = random.Next(4), beard = random.Next(10), mouth = random.Next(3), brow = random.Next(3);

        string skin = player.SkinColor switch { SkinColor.Dark => "#C68E63", SkinColor.Black => "#7A4A2E", SkinColor.Asian => "#EBC49A", _ => "#F2C9A8" };
        string shadow = player.SkinColor switch { SkinColor.Dark => "#A9744C", SkinColor.Black => "#5E3721", SkinColor.Asian => "#D2A77B", _ => "#DDAA86" };
        string hair = player.HairColor switch
        {
            HairColor.LightBlond => "#EBD28A", HairColor.Blond => "#CFA24A", HairColor.Brown => "#5B3A22", HairColor.Red => "#B4511E",
            HairColor.Grey => "#9CA3AF", _ => "#1F1A17"
        };
        bool isBald = player.HairColor == HairColor.Bald;
        if (Age >= 36 && !isBald && random.Next(2) == 0) hair = "#8B8F96";

        using var clip = context.PushClip(new RoundedRect(new Rect(0, 0, 100, 100), 12));
        context.FillRectangle(Brush("#DCE6F0"), new Rect(0, 0, 100, 100));
        IBrush skinBrush = Brush(skin), hairBrush = Brush(hair), shadowBrush = Brush(shadow), dark = Brush("#1F2937");

        // Long hair falls behind the head
        if (player.HairStyle == HairStyle.Long) context.DrawRectangle(hairBrush, null, new Rect(50 - wide - 5, 24, 2 * wide + 10, 54), 18, 18);

        // Shirt of the club, only its upper part is visible
        var body = Geometry.Parse("M6,100 Q8,84 34,80 L66,80 Q92,84 94,100 Z");
        using (context.PushGeometryClip(body))
        {
            if (Team == null) context.FillRectangle(Brush("#94A3B8"), new Rect(0, 0, 100, 100));
            else
            {
                var look = ClubLooks.Get(Team);
                DrawPattern(context, look.Shirt, Brush(look.Primary), Brush(look.Secondary));
            }
        }
        context.DrawRectangle(shadowBrush, null, new Rect(40, 64, 20, 22), 8, 8);

        // Ears and head
        context.DrawEllipse(shadowBrush, null, new Point(50 - wide, 48), 4, 6);
        context.DrawEllipse(shadowBrush, null, new Point(50 + wide, 48), 4, 6);
        string l = F(50 - wide), r = F(50 + wide), c = F(chin);
        var head = Geometry.Parse($"M{l},42 Q{l},17 50,17 Q{r},17 {r},42 Q{r},{F(chin - 9)} 50,{c} Q{l},{F(chin - 9)} {l},42 Z");
        context.DrawGeometry(skinBrush, null, head);

        // Beard: from the data, or for some grown men
        bool isOld = Age >= 22;
        bool full = player.HasBeard || isOld && beard == 0, stubble = player.IsUnshaven || isOld && beard is 1 or 2, goatee = player.HasGoatee || isOld && beard == 3;
        if (!isBald || player.HasBeard)
            using (context.PushGeometryClip(head))
            {
                var area = Geometry.Parse($"M{l},50 Q{F(52 - wide)},60 38,59 Q50,55 62,59 Q{F(48 + wide)},60 {r},50 L{r},90 L{l},90 Z");
                if (full) context.DrawGeometry(hairBrush, null, area);
                else if (stubble) using (context.PushOpacity(0.28)) context.DrawGeometry(hairBrush, null, area);
                else if (goatee) context.DrawEllipse(hairBrush, null, new Point(50, chin - 4), 7, 6);
            }
        if (player.HasMustache || goatee) context.DrawGeometry(null, new Pen(hairBrush, 3), Geometry.Parse("M42,60 Q50,56 58,60"));

        // Eyes, brows, nose and mouth
        foreach (double x in new[] { 50 - eyes, 50 + eyes })
        {
            context.DrawEllipse(Brushes.White, null, new Point(x, 45), 4.2, player.SkinColor == SkinColor.Asian ? 2.1 : 2.9);
            context.DrawEllipse(dark, null, new Point(x, 45), 1.9, 2);
            double tilt = (x < 50 ? 1 : -1) * (brow - 1);
            context.DrawLine(new Pen(isBald ? shadowBrush : hairBrush, 2.4), new Point(x - 5, 39 - tilt), new Point(x + 5, 39 + tilt));
        }
        context.DrawGeometry(null, new Pen(shadowBrush, 2), Geometry.Parse($"M50,46 L{F(50 - nose)},54 L51,55"));
        context.DrawGeometry(null, new Pen(Brush(player.SkinColor == SkinColor.Black ? "#3F2417" : "#9B4A3C"), 2.2),
            Geometry.Parse(mouth switch { 0 => "M43,63 Q50,68 57,63", 1 => "M43,64 L57,64", _ => "M44,64 Q51,67 57,62" }));
        if (Age >= 32) context.DrawLine(new Pen(shadowBrush, 1), new Point(42, 32), new Point(58, 32));

        if (isBald) return;
        string top = player.HairStyle switch
        {
            HairStyle.ExtremelyShort when cut == 0 => $"M{l},38 Q{F(48 - wide)},14 50,14 Q{F(52 + wide)},14 {r},38 Q{F(47 + wide)},27 50,26 Q{F(53 - wide)},27 {l},38 Z",
            HairStyle.ExtremelyShort when cut == 1 => $"M{l},40 Q{F(46 - wide)},10 54,11 Q{F(54 + wide)},13 {r},40 Q{F(48 + wide)},30 62,25 Q46,32 {F(52 - wide)},29 Z",
            HairStyle.ExtremelyShort when cut == 2 => $"M{l},38 L{F(51 - wide)},20 Q50,8 {F(49 + wide)},20 L{r},38 L{F(48 + wide)},28 L{F(52 - wide)},28 Z",
            HairStyle.ExtremelyShort               => $"M{l},36 Q{F(49 - wide)},15 50,15 Q{F(51 + wide)},15 {r},36 Q{F(46 + wide)},22 50,23 Q{F(54 - wide)},22 {l},36 Z",
            _                                      => $"M{F(48 - wide)},44 Q{F(43 - wide)},8 50,8 Q{F(57 + wide)},8 {F(52 + wide)},44 Q{F(47 + wide)},28 56,26 Q44,33 {F(54 - wide)},28 Z"
        };
        context.DrawGeometry(hairBrush, null, Geometry.Parse(top));
        if (player.HairStyle == HairStyle.Curly)
            for (int i = 0; i < 9; i++)
            {
                double angle = Math.PI * (1 + i / 8.0);
                context.DrawEllipse(hairBrush, null, new Point(50 + Math.Cos(angle) * (wide + 1), 32 + Math.Sin(angle) * 18), 7, 7);
            }
    }

    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
