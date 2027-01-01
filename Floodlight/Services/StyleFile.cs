using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Media;

namespace Floodlight.Services;

/// <summary>Where the pitch lies in its picture, as shares of the width and the height.</summary>
public class PitchArea
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Right { get; set; }
    public double Bottom { get; set; }

    // A pitch without any size would divide by zero
    [JsonIgnore] public bool IsValid => Left >= 0 && Top >= 0 && Right >= 0 && Bottom >= 0 && Left + Right <= 0.9 && Top + Bottom <= 0.9;
}

/// <summary>Values of style.json in the folder of a style or of one of its tiers. What is missing comes from the next folder.</summary>
public class StyleFile
{
    public const string FileName = "style.json";

    // Only in the folder of the style itself
    public string? Name { get; set; }
    // Belongs to the pitch.png in the same folder
    public PitchArea? Pitch { get; set; }

    public double? BackgroundSeconds { get; set; }

    public string? Panel { get; set; }
    public double? PanelOpacity { get; set; }
    public string? PanelTitle { get; set; }
    public string? PanelBorder { get; set; }
    public double? PanelBorderThickness { get; set; }
    public double? PanelCorners { get; set; }
    // Big areas on the lineup and in the match with the picture behind
    public string? Glass { get; set; }
    public double? GlassOpacity { get; set; }
    public string? Accent { get; set; }
    // How solid a button is under the mouse, with its text
    public double? ButtonHoverOpacity { get; set; }
    public string? Menu { get; set; }

    // Without a value black or white, whatever is easier to read
    public string? Text { get; set; }
    public string? SoftText { get; set; }
    public string? MenuText { get; set; }

    // File in the folder Fonts next to the style.json, for titles, buttons and the menu. The tables keep the usual font, they have to be easy to read
    public string? TitleFont { get; set; }
    // The fonts of other folders stay where they are
    [JsonIgnore] public string? TitleFontPath { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true, AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>A missing or broken file counts as empty, the values then come from the next folder.</summary>
    public static StyleFile Load(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var style = File.Exists(path) ? JsonSerializer.Deserialize<StyleFile>(File.ReadAllText(path), Options) ?? new StyleFile() : new StyleFile();
            if (!string.IsNullOrWhiteSpace(style.TitleFont)) style.TitleFontPath = GetFontPath(folder, style.TitleFont);
            return style;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{folder}: {ex.Message}");
            return new StyleFile();
        }
    }

    public static string GetFontPath(string folder, string file) => Path.Combine(folder, "Fonts", Path.GetFileName(file));

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(this, Options));
    }

    /// <summary>Takes over what is missing here. The name and the pitch belong to their own folder.</summary>
    public void FillFrom(StyleFile other)
    {
        // These were chosen for another panel or menu color and may be unreadable on this one. Without them they follow from the own color
        if (Panel == null)
        {
            PanelTitle ??= Valid(other.PanelTitle);
            PanelBorder ??= Valid(other.PanelBorder);
            Glass ??= Valid(other.Glass);
            Text ??= Valid(other.Text);
            SoftText ??= Valid(other.SoftText);
        }
        if (Menu == null) MenuText ??= Valid(other.MenuText);

        TitleFontPath ??= other.TitleFontPath;
        BackgroundSeconds ??= other.BackgroundSeconds;
        Panel ??= Valid(other.Panel);
        PanelOpacity ??= other.PanelOpacity;
        PanelBorderThickness ??= other.PanelBorderThickness;
        PanelCorners ??= other.PanelCorners;
        GlassOpacity ??= other.GlassOpacity;
        Accent ??= Valid(other.Accent);
        ButtonHoverOpacity ??= other.ButtonHoverOpacity;
        Menu ??= Valid(other.Menu);
    }

    private static string? Valid(string? color) => color != null && Color.TryParse(color, out _) ? color : null;
}
