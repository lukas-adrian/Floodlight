using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Services;

namespace Floodlight.Services;

/// <summary>Only the background picture has changed.</summary>
public record BackgroundChangedMessage;

/// <summary>Another style or another league tier: pictures and colors are new.</summary>
public record StyleChangedMessage;

public class StyleService
{
    private static string _currentStyleName = "Default";
    private static readonly List<string> _availableStyles = new();
    private static int _backgroundIndex = 0;
    private static int _backgroundCount = 0;
    private static DispatcherTimer? _rotationTimer;
    private static string? _backgroundFolder;
    private static int _currentTier = 1;
    private static readonly Dictionary<string, Bitmap> _bitmaps = new();
    // Where the pitch lies in the picture the positions were made for
    private static readonly PitchArea DefaultPitch = new()
    {
        Left = Core.Models.PitchConstants.LeftOffset, Right = Core.Models.PitchConstants.RightOffset,
        Top = Core.Models.PitchConstants.TopOffset, Bottom = Core.Models.PitchConstants.BottomOffset
    };
    
    /// <summary>
    /// Gets the pitch grass path with style fallback
    /// </summary>
    public static string PitchGrassPath => GetImagePath("Formation", "pitch.png");

    /// <summary>
    /// Gets the card background path with style fallback
    /// </summary>
    public static string CardBackgroundPath => GetImagePath("Formation", "playercard.png");
    
    /// <summary>
    /// Formation menu icon
    /// </summary>
    public static string FormationIconPath => GetImagePath("Menu", "formation.png");

    /// <summary>
    /// Tactics menu icon
    /// </summary>
    public static string TacticsIconPath => GetImagePath("Menu", "tactics.png");

    /// <summary>
    /// Training menu icon
    /// </summary>
    public static string TrainingIconPath => GetImagePath("Menu", "training.png");

    /// <summary>
    /// Stadium menu icon
    /// </summary>
    public static string StadiumIconPath => GetImagePath("Menu", "stadium.png");

    /// <summary>
    /// Finance menu icon
    /// </summary>
    public static string FinanceIconPath => GetImagePath("Menu", "finance.png");

    /// <summary>
    /// SaveLoad menu icon
    /// </summary>
    public static string SaveLoadIconPath => GetImagePath("Menu", "saveload.png");
    
    /// <summary>
    /// Settings menu icon
    /// </summary>
    public static string SettingsIconPath => GetImagePath("Menu", "settings.png");

    /// <summary>
    /// Next game menu icon
    /// </summary>
    public static string NextGameIconPath => GetImagePath("Menu", "nextgame.png");

    /// <summary>
    /// Simulate menu icon
    /// </summary>
    public static string SimulateIconPath => GetImagePath("Menu", "simulate.png");

    /// <summary>
    /// Calendar menu icon
    /// </summary>
    public static string CalendarIconPath => GetImagePath("Menu", "calendar.png");
    
    static StyleService()
    {
        RefreshAvailableStyles();
    }
    
    /// <summary>
    /// The league tier of the own club. There is no limit: without pictures for a tier the next higher one with pictures counts
    /// </summary>
    public static int CurrentTier
    {
        get => _currentTier;
        set
        {
            value = Math.Max(1, value);
            if (_currentTier == value) return;
            _currentTier = value;
            Refresh();
        }
    }

    /// <summary>Folders to look into, the first one wins: tiers of the style upwards, the style, then the same in Default.</summary>
    public static IEnumerable<string> GetFolders(string styleName, int tier)
    {
        foreach (string name in styleName == "Default" ? new[] { "Default" } : new[] { styleName, "Default" })
        {
            string folder = PathService.GetStyleFolderPath(name);
            foreach (int number in GetTiers(name).Where(t => t <= tier).OrderDescending()) yield return Path.Combine(folder, $"Tier{number}");
            yield return folder;
        }
        // An own copy of Default can be older than the game
        if (PathService.DefaultStylePath != PathService.GameDefaultStylePath) yield return PathService.GameDefaultStylePath;
    }

    /// <summary>All league tiers a style has own pictures or colors for.</summary>
    public static List<int> GetTiers(string styleName)
    {
        string folder = PathService.GetStyleFolderPath(styleName);
        if (!Directory.Exists(folder)) return [];
        return Directory.GetDirectories(folder, "Tier*").Select(d => int.TryParse(Path.GetFileName(d)[4..], out int number) ? number : 0)
            .Where(n => n > 0).Order().ToList();
    }

    public static string? FindImage(string styleName, int tier, string imageType, string imageFileName) => GetFolders(styleName, tier)
        .Select(folder => Path.Combine(folder, "Images", imageType, imageFileName)).FirstOrDefault(File.Exists);

    /// <summary>The values of all folders together.</summary>
    public static StyleFile GetStyleFile(string styleName, int tier)
    {
        var result = new StyleFile();
        foreach (string folder in GetFolders(styleName, tier)) result.FillFrom(StyleFile.Load(folder));
        return result;
    }

    public static string GetDisplayName(string styleName) => StyleFile.Load(PathService.GetStyleFolderPath(styleName)).Name ?? styleName;

    /// <summary>Where the pitch lies in the picture of the current style.</summary>
    public static PitchArea PitchArea => GetPitchArea(PitchGrassPath);

    public static PitchArea GetPitchArea(string pitchPath)
    {
        // Up from Images/Formation to the folder with the style.json
        string? folder = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(pitchPath)));
        return folder != null && StyleFile.Load(folder).Pitch is { IsValid: true } area ? area : DefaultPitch;
    }

    /// <summary>Every picture is only loaded once.</summary>
    public static Bitmap? GetBitmap(string path)
    {
        if (_bitmaps.TryGetValue(path, out var bitmap)) return bitmap;
        try
        {
            return File.Exists(path) ? _bitmaps[path] = new Bitmap(path) : null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>The file has changed, it is read again the next time.</summary>
    public static void Forget(string path) => _bitmaps.Remove(path);

    /// <summary>Reads everything again, also after changes in the style editor.</summary>
    public static void Refresh()
    {
        // Views may still show the old pictures, so they are not disposed here
        _bitmaps.Clear();
        _backgroundIndex = 0;
        var style = GetStyleFile(CurrentStyleName, CurrentTier);
        StyleTheme.Apply(style);
        InitializeBackgrounds(style);
        StyleChanged?.Invoke(null, EventArgs.Empty);
        WeakReferenceMessenger.Default.Send(new StyleChangedMessage());
    }

    private static void InitializeBackgrounds(StyleFile style)
    {
        // All pictures of a rotation come from one folder, never mixed with those of Default
        _backgroundFolder = Path.GetDirectoryName(FindImage(CurrentStyleName, CurrentTier, "Main", "background0.png"));
        _backgroundCount = 0;
        while (_backgroundFolder != null && File.Exists(GetBackgroundPath(_backgroundCount))) _backgroundCount++;

        _rotationTimer?.Stop();
        _rotationTimer = null;
        if (_backgroundCount > 1) StartRotationTimer(Math.Max(0.1, style.BackgroundSeconds ?? 1));
    }

    private static string GetBackgroundPath(int index) => Path.Combine(_backgroundFolder!, $"background{index}.png");

    private static void StartRotationTimer(double seconds)
    {
        _rotationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _rotationTimer.Tick += (s, e) =>
        {
            _backgroundIndex = (_backgroundIndex + 1) % _backgroundCount;
            WeakReferenceMessenger.Default.Send(new BackgroundChangedMessage());
        };
        _rotationTimer.Start();
    }

    // Behind the main menu, there may be none
    public static Bitmap? StartPicture => GetBitmap(GetImagePath("Main", "start.png"));

    public static Bitmap? Background => _backgroundCount == 0 ? null : GetBitmap(GetBackgroundPath(_backgroundIndex));

    /// <summary>
    /// Gets or sets the current style name
    /// </summary>
    public static string CurrentStyleName
    {
        get => _currentStyleName;
        set
        {
            if (_currentStyleName != value && _availableStyles.Contains(value))
            {
                _currentStyleName = value;
                Refresh();
            }
        }
    }
    
    /// <summary>
    /// Event raised when the current style changes
    /// </summary>
    public static event EventHandler? StyleChanged;
    
    /// <summary>
    /// Gets all available style names
    /// </summary>
    public static IReadOnlyList<string> AvailableStyles => _availableStyles.AsReadOnly();
    
    /// <summary>
    /// Refreshes the list of available styles from the Styles directory
    /// </summary>
    public static void RefreshAvailableStyles()
    {
        _availableStyles.Clear();
        
        // An empty folder is not a style yet
        var styleFolders = new[] { PathService.StylesRootPath, PathService.UserStylesPath }.Where(Directory.Exists).SelectMany(Directory.GetDirectories)
            .Where(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any())
            .Select(Path.GetFileName)
            .Where(name => name != null)
            .Select(name => name!)
            .Distinct()
            .Order()
            .ToList();
            
        _availableStyles.AddRange(styleFolders);
        
        // Ensure "Default" is always available and first
        if (_availableStyles.Contains("Default"))
        {
            _availableStyles.Remove("Default");
            _availableStyles.Insert(0, "Default");
        }
        else
        {
            _availableStyles.Insert(0, "Default");
        }
    }
    
    /// <summary>
    /// Gets the path to the current style's main style file
    /// </summary>
    public static string GetCurrentStyleFilePath()
    {
        return PathService.GetStyleFilePath(CurrentStyleName);
    }
    
    /// <summary>
    /// Gets a styled image path with fallback to default
    /// </summary>
    public static string GetImagePath(string imageType, string imageFileName)
    {
        // The path of Default also when nothing exists, for the messages about missing files
        return FindImage(CurrentStyleName, CurrentTier, imageType, imageFileName)
            ?? Path.Combine(PathService.GetDefaultStyleImagesFolderPath(imageType), imageFileName);
    }
    
    /// <summary>
    /// Checks if a specific image exists in the current style (without falling back)
    /// </summary>
    public static bool HasImageInCurrentStyle(string imageType, string imageFileName)
    {
        var currentStylePath = Path.Combine(
            PathService.GetStyleImagesFolderPath(CurrentStyleName, imageType),
            imageFileName);
            
        return File.Exists(currentStylePath);
    }
    
    /// <summary>
    /// Creates a new style folder with the given name
    /// </summary>
    public static bool CreateStyle(string styleName)
    {
        if (string.IsNullOrWhiteSpace(styleName))
            return false;
            
        var stylePath = PathService.GetStyleFolderPath(styleName);
        
        if (Directory.Exists(stylePath))
            return false;
            
        Directory.CreateDirectory(stylePath);
        
        // Create basic directory structure
        Directory.CreateDirectory(Path.Combine(stylePath, "Images", "Menu"));
        Directory.CreateDirectory(Path.Combine(stylePath, "Images", "Formation"));
        Directory.CreateDirectory(Path.Combine(stylePath, "Images", "Tactics"));
        Directory.CreateDirectory(Path.Combine(stylePath, "Images", "Training"));
        
        RefreshAvailableStyles();
        return true;
    }
    
    /// <summary>
    /// Loads the current style as an Avalonia StyleInclude from file system
    /// </summary>
    public static IStyle? LoadCurrentStyle()
    {
        var stylePath = GetCurrentStyleFilePath();
        
        if (!File.Exists(stylePath))
        {
            // Fall back to default if current style doesn't have the file
            stylePath = PathService.DefaultStyleFile;
            
            if (!File.Exists(stylePath))
                return null;
        }
        
        try
        {
            // Read XAML content from file
            var xamlContent = File.ReadAllText(stylePath);
            // Parse XAML to IStyle
            // Note: This uses Avalonia's XAML parsing infrastructure
            // We'll use a simpler approach for now - create a StyleInclude
            // with a file URI
            var uri = new Uri($"file://{stylePath}");
            var styleInclude = new StyleInclude(uri);
            return styleInclude;
        }
        catch (Exception ex)
        {
            // Log error or handle gracefully
            Console.WriteLine($"Error loading style from {stylePath}: {ex.Message}");
            return null;
        }
    }
    
    /// <summary>
    /// Loads a style from a .axaml file at runtime
    /// </summary>
    private static IStyle? LoadStyleFromFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
                return null;
                
            var xamlContent = File.ReadAllText(filePath);
            var style = AvaloniaRuntimeXamlLoader.Parse<IStyle>(xamlContent);
            return style;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading style from {filePath}: {ex.Message}");
            return null;
        }
    }
    
    /// <summary>
    /// Gets all styles that should be loaded (default + current)
    /// </summary>
    public static List<IStyle> GetStyles()
    {
        var styles = new List<IStyle>();
        
        // 1. ALWAYS load default style first (base)
        var defaultStylePath = PathService.DefaultStyleFile;
        var defaultStyle = LoadStyleFromFile(defaultStylePath);
        if (defaultStyle != null)
        {
            styles.Add(defaultStyle);
        }
        else
        {
            Console.WriteLine($"ERROR: Default style not found at: {defaultStylePath}");
        }
        
        // 2. If current style is not Default, load it too (overrides)
        if (CurrentStyleName != "Default")
        {
            // Optional, most styles only have a style.json
            var currentStylePath = GetCurrentStyleFilePath();
            if (File.Exists(currentStylePath))
            {
                var currentStyle = LoadStyleFromFile(currentStylePath);
                if (currentStyle != null)
                {
                    styles.Add(currentStyle);
                }
            }
        }
        
        return styles;
    }
    
}