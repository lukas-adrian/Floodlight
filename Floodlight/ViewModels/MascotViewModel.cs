using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Switched on or off in the settings.</summary>
public record MascotChangedMessage;

/// <summary>The cup that stands on the menu bar: another picture on every page and a tip after a click.</summary>
public partial class MascotViewModel : ViewModelBase
{
    // Shown when the picture of a page is missing. Every set of pictures needs it
    private const string UsualPicture = "normal";

    // Second picture for December to February, for example with a cap: normal_winter.png. It may be missing
    private const string WinterEnding = "_winter";

    /// <summary>Set from the date of the game.</summary>
    public static bool IsWinter { get; set; }

    private readonly List<MascotPlace> _places = MascotPlace.Load(PathService.MascotPath);
    private MascotPlace? _place;
    // Every page goes on with its next tip
    private readonly Dictionary<string, int> _nextTip = new();

    [ObservableProperty] private Bitmap? _picture;
    [ObservableProperty] private string _tip = string.Empty;
    // Off in the settings or no picture at all
    [ObservableProperty] private bool _isVisible;

    [ObservableProperty] private bool _isHovered;
    partial void OnIsHoveredChanged(bool value) => ShowPicture();

    public MascotViewModel() => WeakReferenceMessenger.Default.Register<MascotChangedMessage>(this,
        (recipient, _) => ((MascotViewModel)recipient).Refresh());

    /// <summary>Changes to the picture and the tips of this page, see mascot.json.</summary>
    public void Show(string place)
    {
        _place = _places.FirstOrDefault(p => p.Place == place);
        Refresh();
    }

    /// <summary>Another style or league tier can have other pictures.</summary>
    public void Refresh()
    {
        Tip = string.Empty;
        ShowPicture();
        IsVisible = Picture != null && new SettingsService().Settings.ShowMascot;
    }

    private void ShowPicture() =>
        Picture = (IsHovered ? Load(_place?.Hover) : null) ?? Load(_place?.Picture) ?? Load(UsualPicture);

    /// <summary>Only from the folder with the usual picture: a wooden cup must not turn into gold on some pages.</summary>
    private static Bitmap? Load(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        string folder = Path.GetDirectoryName(StyleService.GetImagePath("Mascot", UsualPicture + ".png"))!;
        return (IsWinter ? StyleService.GetBitmap(Path.Combine(folder, name + WinterEnding + ".png")) : null)
            ?? StyleService.GetBitmap(Path.Combine(folder, name + ".png"));
    }

    [RelayCommand]
    private void Talk()
    {
        if (_place is not { Tips.Count: > 0 } place) return;
        int index = _nextTip.GetValueOrDefault(place.Place);
        _nextTip[place.Place] = index + 1;
        Tip = HouseRulesFile.GetText(place.Tips[index % place.Tips.Count]);
    }
}
