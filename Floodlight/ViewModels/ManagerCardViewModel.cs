using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>The manager at a glance, all clubs together. Opened with a click on the face, which can be changed here too.</summary>
public partial class ManagerCardViewModel(ManagerCareer career, GameWorld gameWorld, ManagerPictureViewModel face, Func<string> getName) : ViewModelBase
{
    // Fewer matches say nothing about a club
    private const int EnoughMatches = 10;

    [ObservableProperty] private bool _isOpen;
    // Faces and birthday instead of the record
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private Bitmap? _picture;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _info = "";
    [ObservableProperty] private string _nickname = "";
    [ObservableProperty] private string _quote = "";
    [ObservableProperty] private List<DetailRow> _record = [];
    [ObservableProperty] private List<DetailRow> _success = [];

    public ManagerPictureViewModel Face => face;
    public DateTimeOffset? BirthDate
    {
        get => career.BirthDate is { } born ? new DateTimeOffset(DateTime.SpecifyKind(born, DateTimeKind.Unspecified), TimeSpan.Zero) : null;
        set
        {
            career.BirthDate = value?.Date;
            Refresh();
        }
    }

    [RelayCommand]
    private void Open()
    {
        IsEditing = false;
        Refresh();
        IsOpen = true;
    }

    [RelayCommand] private void Close() => IsOpen = false;
    [RelayCommand] private void Edit() => IsEditing = true;
    [RelayCommand] private void StopEditing() => IsEditing = false;

    public void Refresh()
    {
        var today = gameWorld.CurrentDate.Date;
        var stations = career.Stations;
        int won = stations.Sum(s => s.Won), drawn = stations.Sum(s => s.Drawn), lost = stations.Sum(s => s.Lost), matches = won + drawn + lost;
        Picture = ManagerPictures.Get(career.Picture);
        Name = getName() is { Length: > 0 } name ? name : Tr.T("You");
        string club = career.Station?.TeamName ?? Tr.T("Without a club");
        Info = career.BirthDate is { } born ? Tr.F($"{GetAge(born, today)} years, {club}") : club;
        Nickname = career.Image.Known.Count == 0 ? "" : $"„{string.Join(", ", career.Image.Known.Select(ImageService.GetName))}“";
        Record =
        [
            new(Tr.T("Matches"), matches.ToString("N0")),
            new(Tr.T("Won"), won.ToString("N0")),
            new(Tr.T("Drawn"), drawn.ToString("N0")),
            new(Tr.T("Lost"), lost.ToString("N0")),
            new(Tr.T("Matches won"), matches == 0 ? "-" : $"{100.0 * won / matches:0} %")
        ];
        var longest = stations.MaxBy(s => (s.To ?? today) - s.From);
        var best = stations.Where(s => GetMatches(s) >= EnoughMatches).MaxBy(GetShare);
        Success =
        [
            new(Tr.T("Titles"), stations.Sum(s => s.Titles).ToString()),
            new(Tr.T("Promotions"), stations.Sum(s => s.Promotions).ToString()),
            new(Tr.T("Relegations"), stations.Sum(s => s.Relegations).ToString()),
            new(Tr.T("Longest time"), longest == null ? "-" : $"{longest.TeamName}, {GetTime(longest.From, longest.To ?? today)}"),
            new(Tr.T("Best club"), best == null ? "-" : Tr.F($"{best.TeamName}, {100 * GetShare(best):0} % won"))
        ];
        Quote = GetQuote(stations, matches, won, drawn);
        OnPropertyChanged(nameof(BirthDate));
    }

    private static int GetMatches(CareerStation station) => station.Won + station.Drawn + station.Lost;
    private static double GetShare(CareerStation station) => (double)station.Won / GetMatches(station);

    private static int GetAge(DateTime born, DateTime today) => today.Year - born.Year - (today.AddYears(born.Year - today.Year) < born ? 1 : 0);

    private static string GetTime(DateTime from, DateTime to)
    {
        int months = (to.Year - from.Year) * 12 + to.Month - from.Month - (to.Day < from.Day ? 1 : 0);
        return months >= 24 ? Tr.F($"{months / 12} years") : months >= 12 ? Tr.T("1 year") : months == 1 ? Tr.T("1 month") : months > 1 ? Tr.F($"{months} months") : Tr.T("just started");
    }

    /// <summary>The first sentence that fits, the most unusual ones come first.</summary>
    private static string GetQuote(List<CareerStation> stations, int matches, int won, int drawn)
    {
        int dismissed = stations.Count(s => s.Reason == DepartureReason.Dismissed), titles = stations.Sum(s => s.Titles);
        if (matches == 0) return Tr.T("Has never lost a match. Has never had one either.");
        if (dismissed >= 3) return Tr.T("Knows every back door of the league.");
        if (titles >= 5) return Tr.T("Needs a second shelf.");
        if (stations.Sum(s => s.Relegations) >= 2) return Tr.T("Knows the lower leagues personally.");
        if (stations.Sum(s => s.Promotions) >= 2) return Tr.T("Only ever takes the lift upwards.");
        if (titles >= 1) return Tr.T("Has polished a trophy of their own.");
        if (dismissed >= 1) return Tr.T("Has been sent off before, with warm words and cold coffee.");
        if (matches < EnoughMatches) return Tr.T("Still looking for the coffee machine.");
        if (won >= 0.6 * matches) return Tr.T("The opponents ask for the result before the match.");
        if (won < 0.25 * matches) return Tr.T("Says after every match that the performance was right.");
        if (drawn >= 0.35 * matches) return Tr.T("Likes to share, above all points.");
        return Tr.T("Decent work. The groundsman says hello by now.");
    }
}
