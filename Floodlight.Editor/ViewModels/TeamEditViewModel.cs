using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Models.Stadium;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

/// <summary>One of the four colours of a club.</summary>
public partial class ClubColor : ObservableObject
{
    private readonly Func<ClubLook, string> _get;
    private readonly Action<string> _set;
    private readonly Func<ClubLook> _look;

    public string Title { get; }
    [ObservableProperty] private bool _isSelected;

    public ClubColor(string title, Func<ClubLook> look, Func<ClubLook, string> get, Action<string> set) => (Title, _look, _get, _set) = (title, look, get, set);

    public IBrush Brush => new SolidColorBrush(Color.TryParse(Hex, out var color) ? color : Colors.Gray);

    public string Hex
    {
        get => _get(_look());
        set
        {
            string hex = (value ?? "").Trim().ToUpperInvariant();
            // A wrong text changes nothing, the field shows the old colour again
            if (hex != Hex && hex.Length == 7 && hex[0] == '#' && hex[1..].All(Uri.IsHexDigit)) _set(hex);
            Refresh();
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Hex));
        OnPropertyChanged(nameof(Brush));
    }
}

/// <summary>Places and roof of one side of the stadium.</summary>
public class StandRow : ObservableObject
{
    private readonly StadiumStart _stadium;
    private readonly SegmentLocation _location;
    private readonly Action _onChanged;

    public string Title { get; }
    public int Maximum => StadiumManager.GetMaxCapacity(_location);

    public StandRow(StadiumStart stadium, SegmentLocation location, string title, Action onChanged) =>
        (_stadium, _location, Title, _onChanged) = (stadium, location, title, onChanged);

    private void Set(int standing, int seats, int vip)
    {
        if ((standing, seats, vip) == _stadium.GetPlaces(_location)) return;
        // The side has only room for a certain number of places
        int free = Maximum;
        int Take(int places)
        {
            places = Math.Clamp(places, 0, free);
            free -= places;
            return places;
        }
        vip = Take(vip);
        seats = Take(seats);
        _stadium.SetPlaces(_location, Take(standing), seats, vip);
        OnPropertyChanged(nameof(Standing));
        OnPropertyChanged(nameof(Seats));
        OnPropertyChanged(nameof(Vip));
        _onChanged();
    }

    public decimal? Standing
    {
        get => _stadium.GetPlaces(_location).Standing;
        set => Set((int)(value ?? 0), _stadium.GetPlaces(_location).Seats, _stadium.GetPlaces(_location).Vip);
    }
    public decimal? Seats
    {
        get => _stadium.GetPlaces(_location).Seats;
        set => Set(_stadium.GetPlaces(_location).Standing, (int)(value ?? 0), _stadium.GetPlaces(_location).Vip);
    }
    public decimal? Vip
    {
        get => _stadium.GetPlaces(_location).Vip;
        set => Set(_stadium.GetPlaces(_location).Standing, _stadium.GetPlaces(_location).Seats, (int)(value ?? 0));
    }
    public bool HasHeaters
    {
        get => _stadium.Heaters.Contains(_location);
        set
        {
            if (value == HasHeaters) return;
            if (value) _stadium.Heaters.Add(_location);
            else _stadium.Heaters.Remove(_location);
            OnPropertyChanged();
            _onChanged();
        }
    }
    public bool HasRoof
    {
        get => _stadium.Roof.Contains(_location);
        set
        {
            if (value == HasRoof) return;
            if (value) _stadium.Roof.Add(_location);
            else _stadium.Roof.Remove(_location);
            OnPropertyChanged();
            _onChanged();
        }
    }
}

/// <summary>Something the stadium has or has not, like undersoil heating.</summary>
public class FeatureRow(StadiumStart stadium, StadiumFeature feature, Action onChanged) : ObservableObject
{
    public string Text { get; } = StadiumManager.GetName(feature);
    public bool IsBuilt
    {
        get => stadium.Features.Contains(feature);
        set
        {
            if (value == IsBuilt) return;
            if (value) stadium.Features.Add(feature);
            else stadium.Features.RemoveAll(f => f == feature);
            OnPropertyChanged();
            onChanged();
        }
    }
}

/// <summary>League null = the nearest division. No record: an equal choice of the last club would be taken over by the next one.</summary>
public class RegionChoice(League? value, string text)
{
    public League? Value => value;
    public string Text => text;
    public override string ToString() => text;
}

/// <summary>Money, board, colours and stadium of one club.</summary>
public partial class TeamEditViewModel : ViewModelBase
{
    public static List<Choice<double>> Boards { get; } = Enumerable.Range(0, 6).Select(i => new Choice<double>(i, CareerViewModel.GetCalmText(i))).ToList();
    public static List<Choice<string>> Shirts { get; } =
        [new("plain", Tr.T("plain")), new("stripes", Tr.T("stripes")), new("hoops", Tr.T("hoops")), new("halves", Tr.T("halves")), new("sash", Tr.T("sash")), new("sleeves", Tr.T("other sleeves"))];
    public static List<Choice<string>> Crests { get; } = [new("round", Tr.T("round")), new("shield", Tr.T("shield")), new("diamond", Tr.T("diamond"))];
    public static List<IBrush> Palette { get; } = new[]
    {
        "#FFFFFF", "#9CA3AF", "#1C1C1E", "#DC052D", "#8B1E2D", "#E8651A", "#FDE100", "#1D9053", "#0B4A2B", "#5BB4E5", "#0B4EA2", "#14213D", "#5B2C83"
    }.Select(c => (IBrush)new SolidColorBrush(Color.Parse(c))).ToList();

    private readonly WorldEditor _editor;
    private readonly Team _team;
    private readonly Action _onChanged;
    private StadiumStart _stadium = new();

    public List<ClubColor> Colors { get; }
    [ObservableProperty] private List<StandRow> _stands = [];
    // A new object after every change, so the pictures are drawn again
    [ObservableProperty] private Team _preview = new();

    public TeamEditViewModel(WorldEditor editor, Team team, Action onChanged)
    {
        (_editor, _team, _onChanged) = (editor, team, onChanged);
        ClubColor Create(string title, Func<ClubLook, string> get, Action<ClubLook, string> set) =>
            new(title, () => ClubLooks.Get(_team), get, hex => ChangeLook(l => set(l, hex)));
        Colors =
        [
            Create(Tr.T("Home shirt"), l => l.Primary, (l, c) => l.Primary = c), Create(Tr.T("Second colour"), l => l.Secondary, (l, c) => l.Secondary = c),
            Create(Tr.T("Away shirt"), l => l.Away, (l, c) => l.Away = c), Create(Tr.T("Second colour away"), l => l.AwaySecondary, (l, c) => l.AwaySecondary = c)
        ];
        Colors[0].IsSelected = true;
        Sounds = new SoundEditViewModel(editor, team, onChanged);
        ShowStadium();
        ShowPreview();
    }

    private void ShowPreview() => Preview = new Team { Id = _team.Id, Name = _team.Name, FirstTeamId = _team.FirstTeamId, Setup = _team.Setup };

    // --- Region ---

    public bool HasRegion => _editor.HasRegions(_team.League.CountryId);
    private List<RegionChoice>? _regions;
    public List<RegionChoice> Regions => _regions ??= _editor.GetParallelLeagues(_team.League.CountryId).Select(l => new RegionChoice(l, l.Name))
        .Prepend(new RegionChoice(null, Tr.T("the nearest division"))).ToList();

    public RegionChoice? Region
    {
        get => Regions.FirstOrDefault(r => r.Value != null && r.Value.Id == _editor.GetRegion(_team)?.LeagueId) ?? Regions[0];
        set { if (value != null && value != Region) ChangeRegion(value.Value, Latitude, Longitude); }
    }
    public decimal? Latitude
    {
        get => (decimal)Math.Round(_editor.GetRegion(_team)?.Latitude ?? 0, 2);
        set { if (value is { } v && v != Latitude) ChangeRegion(Region?.Value, v, Longitude); }
    }
    public decimal? Longitude
    {
        get => (decimal)Math.Round(_editor.GetRegion(_team)?.Longitude ?? 0, 2);
        set { if (value is { } v && v != Longitude) ChangeRegion(Region?.Value, Latitude, v); }
    }

    private void ChangeRegion(League? league, decimal? latitude, decimal? longitude)
    {
        _editor.SetRegion(_team, league, (double)(latitude ?? 0), (double)(longitude ?? 0));
        foreach (string name in new[] { nameof(Region), nameof(Latitude), nameof(Longitude) }) OnPropertyChanged(name);
        _onChanged();
    }

    // --- Money and board ---

    public decimal? Money
    {
        get => _team.TransferBudgetEur;
        set
        {
            if ((long)(value ?? 0) == _team.TransferBudgetEur) return;
            _team.TransferBudgetEur = (long)(value ?? 0);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMoneyAutomatic));
            _onChanged();
        }
    }
    // Without a sum the game takes it from the strength of the squad
    public bool IsMoneyAutomatic => _team.TransferBudgetEur == 0;

    public Choice<double>? Board
    {
        get => Boards[(int)Math.Round(BoardRoom.GetStartCalm(_team))];
        set
        {
            if (value == null || value == Board) return;
            _editor.SetBoard(_team, value.Value);
            OnPropertyChanged();
            _onChanged();
        }
    }

    // --- Colours ---

    private void ChangeLook(Action<ClubLook> change)
    {
        _editor.ChangeLook(_team, change);
        ShowPreview();
        _onChanged();
    }

    public string Letters
    {
        get => ClubLooks.Get(_team).Letters;
        set
        {
            string letters = (value ?? "").Trim();
            // Without letters the game takes them from the name
            if (letters == "") letters = ClubLooks.GetLetters(_team.Name);
            if (letters != Letters) ChangeLook(l => l.Letters = letters);
            OnPropertyChanged();
        }
    }
    public Choice<string>? Shirt
    {
        get => Shirts.FirstOrDefault(s => s.Value == ClubLooks.Get(_team).Shirt) ?? Shirts[0];
        set
        {
            if (value == null || value == Shirt) return;
            ChangeLook(l => l.Shirt = value.Value);
            OnPropertyChanged();
        }
    }
    public Choice<string>? Crest
    {
        get => Crests.FirstOrDefault(c => c.Value == ClubLooks.Get(_team).Crest) ?? Crests[0];
        set
        {
            if (value == null || value == Crest) return;
            ChangeLook(l => l.Crest = value.Value);
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void SelectColor(ClubColor? color)
    {
        if (color == null) return;
        foreach (var other in Colors) other.IsSelected = other == color;
    }

    /// <summary>The chosen field gets this colour.</summary>
    [RelayCommand]
    private void TakeColor(IBrush? brush)
    {
        if (brush is SolidColorBrush { Color: var c }) Colors.First(f => f.IsSelected).Hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    // --- Picture and sounds ---

    public SoundEditViewModel Sounds { get; }
    [ObservableProperty] private string _pictureError = "";
    public bool HasPicture => ClubLooks.Get(_team).CrestFile != "";

    public void SetPicture(string path)
    {
        PictureError = "";
        try
        {
            // Fails if it is no picture
            using (new Bitmap(path)) { }
            string file = ClubFiles.Import(path, _team.Name, ClubFiles.PictureTypes);
            ChangeLook(l => l.CrestFile = file);
        }
        catch (Exception ex)
        {
            // Every decoder has its own exception
            PictureError = ex is InvalidDataException or IOException ? ex.Message : Tr.T("This file is not a picture.");
        }
        OnPropertyChanged(nameof(HasPicture));
    }

    [RelayCommand]
    private void RemovePicture()
    {
        PictureError = "";
        ChangeLook(l => l.CrestFile = "");
        OnPropertyChanged(nameof(HasPicture));
    }

    // --- Stadium ---

    public string StadiumName
    {
        get => _team.HomeStadium == StadiumManager.UnknownStadium ? "" : _team.HomeStadium;
        set
        {
            string name = (value ?? "").Trim();
            if (name == StadiumName) return;
            _team.HomeStadium = name == "" ? StadiumManager.UnknownStadium : name;
            _onChanged();
        }
    }

    public string CapacityText => Tr.F($"{Enum.GetValues<SegmentLocation>().Select(_stadium.GetPlaces).Sum(p => p.Standing + p.Seats + p.Vip):N0} places") +
        (StadiumStarts.Get(_team) == null ? "  " + Tr.T("(estimated, nothing is known about this stadium)") : "");

    // Empty = estimated again
    public decimal? Fans
    {
        get => (decimal)Math.Round(_stadium.Fans ?? FanBase.Estimate(_team));
        set
        {
            int? fans = value is > 0 ? (int)value : null;
            if (fans == _stadium.Fans || _stadium.Fans == null && value == Fans) return;
            _stadium.Fans = fans;
            _team.FanBase = 0;
            OnStadiumChanged();
        }
    }

    public string FansText => Tr.F($"In this league about {FanBase.GetVisitors(_team):N0} visitors per match") + (_stadium.Fans == null ? "  " + Tr.T("(estimated)") : "");

    private void ShowStadium()
    {
        _stadium = _editor.GetStadium(_team);
        StandRow Create(SegmentLocation location, string title) => new(_stadium, location, title, OnStadiumChanged);
        Stands =
        [
            Create(SegmentLocation.West, Tr.T("Main stand (west)")), Create(SegmentLocation.East, Tr.T("Opposite stand (east)")),
            Create(SegmentLocation.North, Tr.T("Behind the goal (north)")), Create(SegmentLocation.South, Tr.T("Behind the goal (south)")),
            Create(SegmentLocation.NorthWest, Tr.T("Corner north west")), Create(SegmentLocation.NorthEast, Tr.T("Corner north east")),
            Create(SegmentLocation.SouthWest, Tr.T("Corner south west")), Create(SegmentLocation.SouthEast, Tr.T("Corner south east"))
        ];
        Features = Enum.GetValues<StadiumFeature>().Select(f => new FeatureRow(_stadium, f, OnStadiumChanged)).ToList();
        _team.FanBase = 0;
        OnPropertyChanged(nameof(CapacityText));
        OnPropertyChanged(nameof(Fans));
        OnPropertyChanged(nameof(FansText));
    }

    [ObservableProperty] private List<FeatureRow> _features = [];

    private void OnStadiumChanged()
    {
        _editor.SetStadium(_team, _stadium);
        // Without an own value the stadium tells how many fans there are
        _team.FanBase = 0;
        OnPropertyChanged(nameof(CapacityText));
        OnPropertyChanged(nameof(Fans));
        OnPropertyChanged(nameof(FansText));
        _onChanged();
    }

    /// <summary>Colours, crest, sounds, stadium and board as before the first change.</summary>
    [RelayCommand]
    private void Reset()
    {
        _editor.ResetSetup(_team);
        foreach (var color in Colors) color.Refresh();
        OnPropertyChanged(nameof(Board));
        OnPropertyChanged(nameof(Letters));
        OnPropertyChanged(nameof(Shirt));
        OnPropertyChanged(nameof(Crest));
        OnPropertyChanged(nameof(HasPicture));
        Sounds.Refresh();
        ShowStadium();
        ShowPreview();
        _onChanged();
    }
}
