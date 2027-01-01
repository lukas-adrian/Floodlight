using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;
using Floodlight.StyleEditor.Services;
using Floodlight.ViewModels;

namespace Floodlight.StyleEditor.ViewModels;

public record StyleRow(string Folder, string Name);

/// <summary>Tier null = everything that does not depend on the league.</summary>
public record TierRow(int? Tier, string Name);

/// <summary>A picture of the game and where it comes from. Path is where an own one is saved.</summary>
public record PictureRow(string Title, string Path, Bitmap? Picture, string Origin, bool IsOwn, bool CanRemove, string RemoveText, PictureAdvice Advice, int? Background = null)
{
    public string SizeText => (Picture == null ? "" : $"{Picture.PixelSize.Width} x {Picture.PixelSize.Height}, ") + Advice.Text;
    public string Warning => Advice.GetWarning(Picture?.PixelSize);
}

/// <summary>Window of the style editor. Pictures are saved at once, colors and the pitch with Save.</summary>
public partial class StyleEditorViewModel : ViewModelBase
{
    private const int PicturesPerPage = 8;
    private const int HighestTier = 99;

    private const string SkillFolder = "Skills";

    // Only what the game really shows
    private static readonly (string Type, string File, string Title)[] Catalog =
    [
        ("Formation", "pitch.png", "Picture of the pitch"), ("Formation", "playercard.png", "Player card"),
        ("Menu", "formation.png", "Menu: Lineup"), ("Menu", "tactics.png", "Menu: Tactics"), ("Menu", "training.png", "Menu: Training"),
        ("Menu", "stadium.png", "Menu: Stadium"), ("Menu", "finance.png", "Menu: Finances"), ("Menu", "settings.png", "Menu: Settings"),
        .. Enum.GetValues<SkillType>().Select(s => (SkillFolder, $"{s}.png", s.ToString()))
    ];

    private readonly DispatcherTimer _backgroundTimer = new();
    private readonly List<Bitmap> _backgrounds = [];
    private int _backgroundIndex;
    // Asked once before something is deleted
    private string? _asked;
    // Own values of the chosen folder
    private StyleFile _file = new();
    // What the game would take without them
    private StyleFile _others = new();
    private readonly ResourceDictionary _colors = new();

    [ObservableProperty] private List<StyleRow> _styles = [];
    [ObservableProperty] private StyleRow? _selectedStyle;
    [ObservableProperty] private List<TierRow> _tiers = [];
    [ObservableProperty] private TierRow? _selectedTier;
    [ObservableProperty] private string _newName = string.Empty;
    [ObservableProperty] private decimal? _newTier = 1;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSwitch))] private bool _hasChanges;
    [ObservableProperty] private ColorValue? _selectedColor;
    [ObservableProperty] private int _selectedPage;

    // Preview
    [ObservableProperty] private Bitmap? _background;
    [ObservableProperty] private Bitmap? _pitchPicture;
    [ObservableProperty] private Bitmap? _cardPicture;
    [ObservableProperty] private List<Bitmap?> _menuPictures = [];
    [ObservableProperty] private ThemeVariant _previewVariant = ThemeVariant.Light;

    public PagedList<PictureRow> Pictures { get; } = new(PicturesPerPage);
    public List<ColorValue> Colors { get; }
    public List<NumberValue> Numbers { get; }
    public static List<IBrush> Palette { get; } = new[]
    {
        "#FFFFFF", "#F4ECD8", "#D9C39A", "#C8CDD3", "#6B7280", "#1C1C1E", "#1B2230", "#3B2616",
        "#6B4423", "#007AFF", "#1D4ED8", "#2F6B3A", "#16A34A", "#F59E0B", "#C2410C", "#B91C1C"
    }.Select(c => (IBrush)new SolidColorBrush(Color.Parse(c))).ToList();

    /// <summary>The preview has to take over the new colors.</summary>
    public event Action<StyleFile>? PreviewChanged;

    public StyleEditorViewModel()
    {
        ColorValue NewColor(string title, string tip, Func<string?> get, Action<string?> set, string key) =>
            new(Tr.T(title), Tr.T(tip), get, set, () => (_colors[key] as SolidColorBrush)?.Color ?? Avalonia.Media.Colors.White, OnValueChanged);
        Colors =
        [
            NewColor("Panels", "The boxes with lists, tables and buttons.", () => _file.Panel, v => _file.Panel = v, "StyleSolidPanel"),
            NewColor("Title bars", "The bar with the title at the top of a box.", () => _file.PanelTitle, v => _file.PanelTitle = v, "StyleTitle"),
            NewColor("Frames", "The line around the boxes. It is only seen if the frames have a thickness.", () => _file.PanelBorder, v => _file.PanelBorder = v, "StyleBorder"),
            NewColor("Translucent areas", "The big areas on the lineup and in the match. The background shines through.", () => _file.Glass, v => _file.Glass = v, "StyleGlass"),
            NewColor("Buttons and selection", "Buttons, sliders, check marks and the selected row.", () => _file.Accent, v => _file.Accent = v, "StyleAccent"),
            NewColor("Menu bar", "The bar at the bottom of the screen.", () => _file.Menu, v => _file.Menu = v, "StyleMenu"),
            NewColor("Text", "The normal text in the boxes.", () => _file.Text, v => _file.Text = v, "StyleText"),
            NewColor("Soft text", "Notes and less important text.", () => _file.SoftText, v => _file.SoftText = v, "StyleSoftText"),
            NewColor("Text of the menu bar", "Text on the bar at the bottom of the screen.", () => _file.MenuText, v => _file.MenuText = v, "StyleMenuText")
        ];
        Numbers =
        [
            new(Tr.T("Panels: how solid"), Tr.T("100 % = the background picture cannot be seen through the boxes. The text stays as it is."), 30, 100, 1, 100, () => _file.PanelOpacity, v => _file.PanelOpacity = v, () => Effective.PanelOpacity ?? 1, OnValueChanged),
            new(Tr.T("Translucent areas: how solid"), Tr.T("For the big areas on the lineup and in the match. Higher = easier to read, lower = more of the picture."), 0, 100, 1, 100, () => _file.GlassOpacity, v => _file.GlassOpacity = v, () => Effective.GlassOpacity ?? 0.7, OnValueChanged),
            new(Tr.T("Thickness of the frames"), Tr.T("0 = no frames around the boxes."), 0, 6, 0.5, 1, () => _file.PanelBorderThickness, v => _file.PanelBorderThickness = v, () => Effective.PanelBorderThickness ?? 0, OnValueChanged),
            new(Tr.T("Round corners"), Tr.T("0 = square corners."), 0, 30, 1, 1, () => _file.PanelCorners, v => _file.PanelCorners = v, () => Effective.PanelCorners ?? 12, OnValueChanged),
            new(Tr.T("Buttons under the mouse: how solid"), Tr.T("How solid a button and its text stay when the mouse is on it. 100 % = always easy to read, the button does not change."), 30, 100, 1, 100, () => _file.ButtonHoverOpacity, v => _file.ButtonHoverOpacity = v, () => Effective.ButtonHoverOpacity ?? StyleTheme.UsualHoverOpacity, OnValueChanged),
            new(Tr.T("Next background after … seconds"), Tr.T("If a style has several background pictures, they take turns. This is how long each one is shown. With one picture nothing happens."), 0.5, 60, 0.5, 1, () => _file.BackgroundSeconds, v => _file.BackgroundSeconds = v, () => Effective.BackgroundSeconds ?? 1, OnValueChanged)
        ];
        _backgroundTimer.Tick += (_, _) => ShowNextBackground();
        ShowStyles(new SettingsService().Settings.Style);
    }

    /// <summary>Own values first, then those of the other folders.</summary>
    public StyleFile Effective
    {
        get
        {
            var result = new StyleFile();
            result.FillFrom(_file);
            result.FillFrom(_others);
            return result;
        }
    }

    // Another choice would lose the changes
    public bool CanSwitch => !HasChanges;
    public bool CanDeleteStyle => SelectedStyle is { Folder: not StyleLibrary.DefaultStyle };
    public bool CanDeleteTier => SelectedTier?.Tier != null;
    public string DeleteStyleText => _asked == "style" ? Tr.T("Really delete?") : Tr.T("Delete style");
    public string DeleteTierText => _asked == "tier" ? Tr.T("Really delete?") : Tr.T("Delete tier");
    public string FolderText => Folder;

    public string StyleName
    {
        get => _file.Name ?? SelectedStyle?.Folder ?? "";
        set
        {
            if (value == null || value == StyleName || SelectedTier?.Tier != null) return;
            _file.Name = value.Trim() == "" ? null : value.Trim();
            HasChanges = true;
        }
    }

    private string Folder => SelectedStyle == null ? "" : StyleLibrary.GetFolder(SelectedStyle.Folder, SelectedTier?.Tier);

    // --- Choice of the style and the tier ---

    private void ShowStyles(string? folder)
    {
        Styles = StyleService.AvailableStyles.Select(s => new StyleRow(s, Tr.T(StyleService.GetDisplayName(s)))).ToList();
        SelectedStyle = Styles.FirstOrDefault(s => s.Folder == folder) ?? Styles.FirstOrDefault();
    }

    partial void OnSelectedStyleChanged(StyleRow? value) => ShowTiers(null);

    private void ShowTiers(int? tier)
    {
        if (SelectedStyle == null) return;
        var tiers = StyleService.GetTiers(SelectedStyle.Folder);
        Tiers = tiers.Select((t, i) => new TierRow(t, i == tiers.Count - 1 ? Tr.F($"League {t} and below")
                : tiers[i + 1] == t + 1 ? Tr.F($"League {t}") : Tr.F($"League {t} to {tiers[i + 1] - 1}")))
            .Prepend(new TierRow(null, Tr.T("Basis for all leagues"))).ToList();
        SelectedTier = Tiers.FirstOrDefault(t => t.Tier == tier) ?? Tiers[0];
    }

    partial void OnSelectedTierChanged(TierRow? value)
    {
        // The list is empty for a moment while it is filled
        if (value != null) Load();
    }

    private void Load()
    {
        if (SelectedStyle == null) return;
        _asked = null;
        _file = StyleFile.Load(Folder);
        _others = new StyleFile();
        foreach (string folder in OtherFolders) _others.FillFrom(StyleFile.Load(folder));
        HasChanges = false;
        SelectedColor ??= Colors[0];
        ShowPictures();
        ShowValues();
        OnPropertyChanged(string.Empty);
    }

    private IEnumerable<string> Folders => StyleService.GetFolders(SelectedStyle!.Folder, SelectedTier?.Tier ?? 0);
    private IEnumerable<string> OtherFolders => Folders.Where(f => f != Folder);

    private void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);

    /// <summary>Files can be locked or write protected.</summary>
    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, true);
            return false;
        }
    }

    [RelayCommand]
    private void CreateStyle() => AddStyle(() => StyleLibrary.Create(NewName));

    [RelayCommand]
    private void CopyStyle()
    {
        if (SelectedStyle is { } style) AddStyle(() => StyleLibrary.Copy(style.Folder, NewName));
    }

    private void AddStyle(Func<string?> add)
    {
        if (HasChanges) return;
        string? folder = null;
        if (!Try(() => folder = add())) return;
        if (folder == null)
        {
            // Also when only signs are left out that no folder can have
            Show(WorldLibrary.GetFileName(NewName) == "" ? Tr.T("Enter a name for the new style first.") : Tr.T("There already is a style with this name."), true);
            return;
        }
        NewName = "";
        ShowStyles(folder);
        Show(Tr.F($"\"{SelectedStyle?.Name}\" is ready."));
    }

    [RelayCommand]
    private void RenameStyle()
    {
        if (!CanDeleteStyle || HasChanges) return;
        string name = NewName.Trim(), folder = SelectedStyle!.Folder;
        if (name == "")
        {
            Show(Tr.T("Enter the new name of the style first."), true);
            return;
        }
        // The game chooses the style by its name
        if (Styles.Any(s => s.Folder != folder && s.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
        {
            Show(Tr.T("There already is a style with this name."), true);
            return;
        }
        if (!Try(() => StyleLibrary.Rename(folder, name))) return;
        NewName = "";
        ShowStyles(folder);
        Show(Tr.F($"The style is called \"{name}\" now."));
    }

    [RelayCommand]
    private void DeleteStyle()
    {
        if (!CanDeleteStyle || HasChanges || !Ask("style")) return;
        string name = SelectedStyle!.Name;
        if (!Try(() => StyleLibrary.Delete(SelectedStyle.Folder))) return;
        ShowStyles(null);
        Show(Tr.F($"\"{name}\" is deleted."));
    }

    [RelayCommand]
    private void AddTier()
    {
        if (SelectedStyle == null || HasChanges || NewTier is not { } number) return;
        int tier = Math.Clamp((int)number, 1, HighestTier);
        if (!Try(() => StyleLibrary.AddTier(SelectedStyle.Folder, tier))) return;
        ShowTiers(tier);
        Show(Tr.T("Everything you do not change here comes from the next higher league."));
    }

    [RelayCommand]
    private void DeleteTier()
    {
        if (SelectedTier?.Tier is not { } tier || HasChanges || !Ask("tier")) return;
        if (!Try(() => StyleLibrary.DeleteTier(SelectedStyle!.Folder, tier))) return;
        ShowTiers(null);
        Show("");
    }

    /// <summary>True on the second click.</summary>
    private bool Ask(string what)
    {
        bool isSure = _asked == what;
        _asked = isSure ? null : what;
        OnPropertyChanged(nameof(DeleteStyleText));
        OnPropertyChanged(nameof(DeleteTierText));
        return isSure;
    }

    // --- Pictures ---

    private void ShowPictures()
    {
        var rows = new List<PictureRow>();
        int own = StyleLibrary.CountBackgrounds(Folder);
        // All backgrounds come from one folder
        string? source = Folders.FirstOrDefault(f => StyleLibrary.CountBackgrounds(f) > 0);
        bool isDefault = Folder == PathService.DefaultStylePath;
        _backgrounds.Clear();
        for (int i = 0; source != null && i < StyleLibrary.CountBackgrounds(source); i++)
        {
            string path = StyleLibrary.GetBackgroundPath(source, i);
            var picture = ReadPicture(path);
            if (picture != null) _backgrounds.Add(picture);
            string target = StyleLibrary.GetBackgroundPath(Folder, i);
            // Own ones replace all of the other folder, so only the first can be set there
            if (own > 0 || i == 0)
                rows.Add(new PictureRow(Tr.F($"Background {i + 1}"), target, picture, GetOrigin(source), own > 0, own > (isDefault ? 1 : 0), GetRemoveText(target), PictureAdvice.Get("Main", ""), i));
        }

        var pictures = new Dictionary<string, Bitmap?>();
        foreach (var (type, file, title) in Catalog)
        {
            string? found = Folders.FirstOrDefault(f => File.Exists(StyleLibrary.GetImagePath(f, type, file)));
            var picture = found == null ? null : ReadPicture(StyleLibrary.GetImagePath(found, type, file));
            string target = StyleLibrary.GetImagePath(Folder, type, file);
            pictures[file] = picture;
            // Default has to stay complete
            rows.Add(new PictureRow(type == SkillFolder ? Tr.F($"Skill: {Tr.Name(Enum.Parse<SkillType>(title))}") : Tr.T(title), target, picture, GetOrigin(found), found == Folder, found == Folder && !isDefault, GetRemoveText(target), PictureAdvice.Get(type, file)));
        }
        Pictures.Set(rows);

        PitchPicture = pictures["pitch.png"];
        CardPicture = pictures["playercard.png"];
        MenuPictures = Catalog.Where(c => c.Type == "Menu").Select(c => pictures[c.File]).ToList();
        _backgroundIndex = 0;
        Background = _backgrounds.FirstOrDefault();
    }

    private string GetRemoveText(string path) => _asked == path ? Tr.T("Really delete?") : Tr.T("Remove");

    private string GetOrigin(string? folder)
    {
        if (folder == null) return Tr.T("missing");
        if (folder == Folder) return Tr.T("own picture");
        string name = Path.GetFileName(folder);
        return name.StartsWith("Tier") && int.TryParse(name[4..], out int tier) ? Tr.F($"from league {tier}")
            : folder == PathService.DefaultStylePath || folder == PathService.GameDefaultStylePath ? Tr.T("from the default style") : Tr.T("from the basis of this style");
    }

    private static Bitmap? ReadPicture(string path)
    {
        try
        {
            return File.Exists(path) ? new Bitmap(path) : null;
        }
        // A file can contain anything
        catch (Exception ex)
        {
            Console.WriteLine($"{path}: {ex.Message}");
            return null;
        }
    }

    public void SetPicture(PictureRow row, string source)
    {
        bool isPitch = Path.GetFileName(row.Path) == "pitch.png";
        if (!Import(source, row.Path)) return;
        Show(isPitch ? Tr.T("Now drag the frame onto the outer lines of the pitch.") : Tr.T("The picture is saved."));
        if (isPitch) SelectedPage = 1;
    }

    public void AddBackground(string source)
    {
        if (Import(source, StyleLibrary.GetBackgroundPath(Folder, StyleLibrary.CountBackgrounds(Folder)))) Show(Tr.T("The picture is saved."));
    }

    private bool Import(string source, string target)
    {
        try
        {
            StyleLibrary.SetImage(source, UserData.MakeStyleOwn(target));
        }
        // Not every file is a picture
        catch (Exception ex)
        {
            Show(Tr.F($"This picture cannot be used: {ex.Message}"), true);
            return false;
        }
        _asked = null;
        ShowPictures();
        ShowValues();
        return true;
    }

    [RelayCommand]
    private void RemovePicture(PictureRow? row)
    {
        if (row is not { CanRemove: true }) return;
        if (!Ask(row.Path))
        {
            ShowPictures();
            return;
        }
        if (!Try(() =>
            {
                if (row.Background is { } index) StyleLibrary.RemoveBackground(UserData.MakeStyleOwn(Folder), index);
                else File.Delete(UserData.MakeStyleOwn(row.Path));
            })) return;
        Show("");
        ShowPictures();
        ShowValues();
    }

    private void ShowNextBackground()
    {
        if (_backgrounds.Count == 0) return;
        _backgroundIndex = (_backgroundIndex + 1) % _backgrounds.Count;
        Background = _backgrounds[_backgroundIndex];
    }

    // --- Pitch ---

    /// <summary>The frame belongs to the picture, so it can only be changed where the picture is.</summary>
    public bool HasOwnPitch => SelectedStyle != null && File.Exists(StyleLibrary.GetImagePath(Folder, "Formation", "pitch.png"));

    public PitchArea PitchArea
    {
        get
        {
            if (SelectedStyle == null) return new PitchArea();
            if (HasOwnPitch) return _file.Pitch is { IsValid: true } own ? own : DefaultPitch;
            string? path = Folders.Select(f => StyleLibrary.GetImagePath(f, "Formation", "pitch.png")).FirstOrDefault(File.Exists);
            return path == null ? DefaultPitch : StyleService.GetPitchArea(path);
        }
        set
        {
            if (value is not { IsValid: true } || !HasOwnPitch || ReferenceEquals(value, PitchArea)) return;
            _file.Pitch = value;
            HasChanges = true;
            ShowPitch();
        }
    }

    private static PitchArea DefaultPitch => new()
    {
        Left = PitchConstants.LeftOffset, Top = PitchConstants.TopOffset, Right = PitchConstants.RightOffset, Bottom = PitchConstants.BottomOffset
    };

    // Shares of the picture in percent, for the last bit that is hard to hit with the mouse
    public decimal? PitchLeft { get => ToPercent(PitchArea.Left); set => SetPitch(value, (a, v) => a.Left = v, a => a.Left); }
    public decimal? PitchTop { get => ToPercent(PitchArea.Top); set => SetPitch(value, (a, v) => a.Top = v, a => a.Top); }
    public decimal? PitchRight { get => ToPercent(PitchArea.Right); set => SetPitch(value, (a, v) => a.Right = v, a => a.Right); }
    public decimal? PitchBottom { get => ToPercent(PitchArea.Bottom); set => SetPitch(value, (a, v) => a.Bottom = v, a => a.Bottom); }

    private static decimal ToPercent(double share) => Math.Round((decimal)share * 100, 1);

    private void SetPitch(decimal? percent, Action<PitchArea, double> set, Func<PitchArea, double> get)
    {
        if (percent is not { } value || value == ToPercent(get(PitchArea))) return;
        var now = PitchArea;
        var area = new PitchArea { Left = now.Left, Top = now.Top, Right = now.Right, Bottom = now.Bottom };
        set(area, Math.Round((double)value / 100, 4));
        PitchArea = area;
    }

    private void ShowPitch()
    {
        OnPropertyChanged(nameof(HasOwnPitch));
        OnPropertyChanged(nameof(PitchArea));
        OnPropertyChanged(nameof(PitchLeft));
        OnPropertyChanged(nameof(PitchTop));
        OnPropertyChanged(nameof(PitchRight));
        OnPropertyChanged(nameof(PitchBottom));
    }

    // --- Colors and numbers ---

    // Sliders of the chosen color
    public double Red { get => SelectedColor?.Color.R ?? 0; set => SetPart(value, (c, v) => Color.FromRgb(v, c.G, c.B)); }
    public double Green { get => SelectedColor?.Color.G ?? 0; set => SetPart(value, (c, v) => Color.FromRgb(c.R, v, c.B)); }
    public double Blue { get => SelectedColor?.Color.B ?? 0; set => SetPart(value, (c, v) => Color.FromRgb(c.R, c.G, v)); }

    private void SetPart(double value, Func<Color, byte, Color> change)
    {
        if (SelectedColor is not { } row) return;
        var now = Color.FromRgb(row.Color.R, row.Color.G, row.Color.B);
        var color = change(now, (byte)Math.Clamp(Math.Round(value), 0, 255));
        if (color != now) row.Set(color);
    }

    [RelayCommand]
    private void TakeColor(IBrush? brush)
    {
        if (brush is ISolidColorBrush solid) SelectedColor?.Set(solid.Color);
    }

    partial void OnSelectedColorChanged(ColorValue? value) => ShowSliders();

    private void ShowSliders()
    {
        OnPropertyChanged(nameof(Red));
        OnPropertyChanged(nameof(Green));
        OnPropertyChanged(nameof(Blue));
    }

    // --- Font ---

    public bool HasOwnFont => !string.IsNullOrEmpty(_file.TitleFont);
    public string FontName => StyleFonts.Get(Effective.TitleFontPath)?.Name ?? Tr.T("Usual font");

    /// <summary>Copied into the style, so it can be passed on with everything.</summary>
    public void SetFont(string source)
    {
        if (StyleFonts.Get(source) == null)
        {
            Show(Tr.T("This file is not a font that can be used."), true);
            return;
        }
        string file = System.IO.Path.GetFileName(source), target = "";
        if (!Try(() => target = StyleLibrary.SetFont(source, UserData.MakeStyleOwn(Folder)))) return;
        _file.TitleFont = file;
        _file.TitleFontPath = target;
        OnValueChanged();
    }

    [RelayCommand]
    private void RemoveFont()
    {
        _file.TitleFont = _file.TitleFontPath = null;
        OnValueChanged();
    }

    private void OnValueChanged()
    {
        HasChanges = true;
        ShowValues();
    }

    private void ShowValues()
    {
        var style = Effective;
        StyleTheme.Fill(_colors, style);
        foreach (var color in Colors) color.Refresh();
        foreach (var number in Numbers) number.Refresh();
        ShowSliders();
        ShowPitch();
        PreviewVariant = StyleTheme.GetVariant(style);
        OnPropertyChanged(nameof(HasOwnFont));
        OnPropertyChanged(nameof(FontName));
        PreviewChanged?.Invoke(style);

        _backgroundTimer.Stop();
        _backgroundTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.1, style.BackgroundSeconds ?? 1));
        if (_backgrounds.Count > 1) _backgroundTimer.Start();
    }

    // --- Saving ---

    [RelayCommand]
    private void Save()
    {
        if (SelectedStyle == null || !Try(() => _file.Save(UserData.MakeStyleOwn(Folder)))) return;
        HasChanges = false;
        // The name in the list
        string folder = SelectedStyle.Folder;
        int? tier = SelectedTier?.Tier;
        ShowStyles(folder);
        ShowTiers(tier);
        Show(Tr.T("Saved. The game shows it after the next start or when you choose the style again."));
    }

    [RelayCommand]
    private void Discard()
    {
        Load();
        Show("");
    }
}
