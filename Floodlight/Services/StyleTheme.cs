using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Floodlight.Services;

/// <summary>The colors of the current style as resources for the views. Everything that is not set follows from the panel.</summary>
public static class StyleTheme
{
    // Used by view models that color single texts and rows
    public static string Text { get; private set; } = "#1C1C1E";
    public static string SoftText { get; private set; } = "#6B7280";
    public static string Accent { get; private set; } = "#007AFF";
    public static string Good { get; private set; } = "#1E8449";
    public static string Bad { get; private set; } = "#C0392B";
    public static string Warn { get; private set; } = "#B45309";
    public static string Info { get; private set; } = "#1D4ED8";
    public static string OwnRow { get; private set; } = "#CFE6FF";
    public static string Field { get; private set; } = "#F3F4F6";
    public static string GoodRow { get; private set; } = "#D1FAE5";
    public static string BadRow { get; private set; } = "#FEE2E2";
    public static string StarRow { get; private set; } = "#FFF3C4";

    public static void Apply(StyleFile style)
    {
        var panel = Parse(style.Panel, Colors.White);
        var accent = Parse(style.Accent, Color.Parse("#007AFF"));
        bool isDark = IsDark(panel);
        var text = Parse(style.Text, isDark ? Color.Parse("#F5F5F7") : Color.Parse("#1C1C1E"));
        var soft = Parse(style.SoftText, Mix(text, panel, 0.36));
        var good = Color.Parse(isDark ? "#4ADE80" : "#1E8449");
        var bad = Color.Parse(isDark ? "#F87171" : "#C0392B");
        var warn = Color.Parse(isDark ? "#FBBF24" : "#B45309");

        Text = Name(text);
        SoftText = Name(soft);
        Accent = Name(accent);
        Good = Name(good);
        Bad = Name(bad);
        Warn = Name(warn);
        Info = isDark ? "#93C5FD" : "#1D4ED8";
        OwnRow = Name(Mix(panel, accent, 0.19));
        Field = Name(Mix(panel, text, 0.05));
        GoodRow = Name(Mix(panel, good, 0.2));
        BadRow = Name(Mix(panel, bad, 0.16));
        StarRow = Name(Mix(panel, Color.Parse("#FFC800"), 0.25));

        if (Application.Current is not { } app) return;
        // Lists, boxes and input fields of the theme follow the panels
        app.RequestedThemeVariant = GetVariant(style);
        Fill(app.Resources, style);
    }

    public const double UsualHoverOpacity = 0.8;

    public static ThemeVariant GetVariant(StyleFile style) => IsDark(Parse(style.Panel, Colors.White)) ? ThemeVariant.Dark : ThemeVariant.Light;

    /// <summary>Also for the preview of the style editor, which keeps its own colors around it.</summary>
    public static void Fill(IResourceDictionary target, StyleFile style)
    {
        var panel = Parse(style.Panel, Colors.White);
        var accent = Parse(style.Accent, Color.Parse("#007AFF"));
        bool isDark = IsDark(panel);
        var text = Parse(style.Text, isDark ? Color.Parse("#F5F5F7") : Color.Parse("#1C1C1E"));
        var soft = Parse(style.SoftText, Mix(text, panel, 0.36));
        var menu = Parse(style.Menu, Color.Parse("#1A252F"));
        var menuText = Parse(style.MenuText, IsDark(menu) ? Colors.White : Color.Parse("#1C1C1E"));
        var glass = Parse(style.Glass, panel);
        var good = Color.Parse(isDark ? "#4ADE80" : "#1E8449");
        var bad = Color.Parse(isDark ? "#F87171" : "#C0392B");
        var warn = Color.Parse(isDark ? "#FBBF24" : "#B45309");

        // Selected rows, sliders and check boxes of the theme
        target["SystemAccentColor"] = accent;
        for (int i = 1; i <= 3; i++)
        {
            target[$"SystemAccentColorDark{i}"] = Mix(accent, Colors.Black, 0.12 * i);
            target[$"SystemAccentColorLight{i}"] = Mix(accent, Colors.White, 0.15 * i);
        }

        void Set(string key, Color color) => target[key] = new SolidColorBrush(color);
        Set("StylePanel", WithOpacity(panel, style.PanelOpacity ?? 1));
        Set("StyleSolidPanel", panel);
        Set("StyleTitle", Parse(style.PanelTitle, Mix(panel, accent, 0.1)));
        Set("StyleBorder", Parse(style.PanelBorder, Mix(panel, text, 0.2)));
        Set("StyleGlass", WithOpacity(glass, style.GlassOpacity ?? 0.7));
        Set("StyleText", text);
        Set("StyleBadRow", Mix(panel, bad, 0.22));
        // Row under the mouse, fainter than a selected one
        Set("StyleRowHover", WithOpacity(accent, 0.16));
        Set("StyleSoftText", soft);
        Set("StyleLine", Mix(panel, text, 0.11));
        Set("StyleField", Mix(panel, text, 0.05));
        Set("StyleSelection", Mix(panel, accent, 0.19));
        Set("StyleAccent", accent);
        Set("StyleAccentText", IsDark(accent) ? Colors.White : Color.Parse("#1C1C1E"));
        Set("StyleGood", good);
        Set("StyleBad", bad);
        Set("StyleWarn", warn);
        Set("StyleBadField", Mix(panel, bad, 0.12));
        Set("StyleStar", Mix(panel, Color.Parse("#FFC800"), 0.25));
        Set("StyleMenu", menu);
        Set("StyleMenuText", menuText);
        Set("StyleMenuLine", Mix(menu, menuText, 0.14));
        double hover = Math.Clamp(style.ButtonHoverOpacity ?? UsualHoverOpacity, 0.3, 1);
        target["StyleHoverOpacity"] = hover;
        // A click must be seen, even if nothing changes under the mouse
        target["StylePressedOpacity"] = hover * 0.75;
        target["StyleBorderThickness"] = new Thickness(Math.Clamp(style.PanelBorderThickness ?? 0, 0, 6));
        var titleFont = StyleFonts.Get(style.TitleFontPath);
        target["StyleTitleFont"] = titleFont ?? FontFamily.Default;
        // Small text only shows the usual font, see the style file. The menu is worth a bit more space
        target["StyleMenuFontSize"] = titleFont == null ? 12.0 : 14.0;
        target["StyleCorners"] = new CornerRadius(Math.Clamp(style.PanelCorners ?? 12, 0, 30));
    }

    // The accent with white text counts as dark, although it is a bit brighter than the middle
    public static bool IsDark(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 < 0.6;

    private static Color Parse(string? text, Color fallback) => text != null && Color.TryParse(text, out var color) ? color : fallback;

    private static Color WithOpacity(Color c, double opacity) => new((byte)(255 * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B);

    private static Color Mix(Color from, Color to, double share)
    {
        byte Part(byte a, byte b) => (byte)Math.Round(a + (b - a) * share);
        return Color.FromRgb(Part(from.R, to.R), Part(from.G, to.G), Part(from.B, to.B));
    }

    private static string Name(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
