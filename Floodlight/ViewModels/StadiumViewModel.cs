using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Models.Stadium;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Stand in the plan of the stadium. Row and column belong to a grid with three of each.</summary>
public record StandRow(Stand Stand, int Row, int Column, string Text, string Extras, string Color);

public record FeatureRow(StadiumFeature Feature, string Name, string Effect, string StatusText, bool CanBuild);

/// <summary>Request or booked event.</summary>
public record EventRow(StadiumEvent Event, string Name, string Text, string AnswerText);

public record StadiumMatchRow(string Date, string Opponent, string Visitors, string Weather, string Income, Team Team);

/// <summary>Stadium in three tabs: stands, equipment, events and matches. Tickets and sponsors belong to the finances.</summary>
public partial class StadiumViewModel : ViewModelBase
{
    private const string Empty = "#D1D5DB";
    private const string Open = "#93C5FD";
    private const string Covered = "#3B82F6";
    private const string Building = "#F59E0B";

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly StadiumManager _manager;
    private readonly Action _onEventsChanged;
    private readonly Action _showGrounds;
    private readonly Action<string> _showFinance;

    private ClubStadium Data => _manager.Stadium;
    private Stand SelectedStand => Data.Stands.First(s => s.Location == SelectedLocation);

    // For the drawing. It is told to draw again by the version, the stadium stays the same object
    public ClubStadium Stadium => _manager.Stadium;
    public Team Team => _team;
    [ObservableProperty] private int _version;
    [ObservableProperty] private SegmentLocation _selectedLocation = SegmentLocation.West;
    [ObservableProperty] private bool _isPlan;

    public ObservableCollection<StandRow> Stands { get; } = new();
    public ObservableCollection<FeatureRow> Features { get; } = new();
    public ObservableCollection<string> Projects { get; } = new();
    public ObservableCollection<StadiumMatchRow> Matches { get; } = new();
    public ObservableCollection<string> News { get; } = new();
    public ObservableCollection<EventRow> Requests { get; } = new();
    public ObservableCollection<EventRow> Events { get; } = new();

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _overview = string.Empty;
    [ObservableProperty] private string _balanceText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _pitchText = string.Empty;
    [ObservableProperty] private string _turfText = string.Empty;
    [ObservableProperty] private string _tab = "Stands";
    [ObservableProperty] private string _ticketsText = string.Empty;
    [ObservableProperty] private string _sponsorText = string.Empty;
    [ObservableProperty] private bool _hasProjects;
    [ObservableProperty] private bool _hasRequests;
    // Mistake in stadium_events.json
    [ObservableProperty] private string _catalogError = string.Empty;

    // Selected stand
    [ObservableProperty] private string _standTitle = string.Empty;
    [ObservableProperty] private string _standText = string.Empty;
    [ObservableProperty] private decimal _newStanding;
    [ObservableProperty] private decimal _newSeats = 1000;
    [ObservableProperty] private decimal _newVip;
    [ObservableProperty] private string _placesText = string.Empty;
    [ObservableProperty] private string _seatingText = string.Empty;
    [ObservableProperty] private string _roofText = string.Empty;
    [ObservableProperty] private string _heatersText = string.Empty;
    [ObservableProperty] private bool _canConvert;
    [ObservableProperty] private bool _canCover;
    [ObservableProperty] private bool _canHeat;

    [ObservableProperty] private bool _allowsConcerts;

    public FansViewModel? Fans { get; init; }

    public StadiumViewModel(Team team, GameWorld gameWorld, StadiumManager manager, Action onEventsChanged, Action showGrounds, Action<string> showFinance)
    {
        _showFinance = showFinance;
        _showGrounds = showGrounds;
        _team = team;
        _gameWorld = gameWorld;
        _manager = manager;
        _onEventsChanged = onEventsChanged;
    }

    public void OnActivated()
    {
        Message = string.Empty;
        Refresh();
        Fans?.Refresh();
    }

    partial void OnNewStandingChanged(decimal value) => ShowPlacesCost();
    partial void OnNewSeatsChanged(decimal value) => ShowPlacesCost();
    partial void OnNewVipChanged(decimal value) => ShowPlacesCost();
    partial void OnAllowsConcertsChanged(bool value) => Data.AllowsConcerts = value;

    public const string StandsTab = "Stands";
    // With the number of open requests, the badge in the menu leads here
    [ObservableProperty] private string _eventsTitle = string.Empty;

    private void Refresh()
    {
        Name = Data.Name;
        EventsTitle = Tr.T("Matches and events") + (Data.EventRequests.Count > 0 ? $" ({Data.EventRequests.Count})" : "");
        Overview = Tr.F($"{Data.Capacity:N0} places: {Data.Stands.Sum(s => s.Standing):N0} standing, {Data.Stands.Sum(s => s.Seats):N0} seats, ")
            + Tr.F($"{Data.Stands.Sum(s => s.Vip):N0} VIP. Upkeep {FinanceViewModel.FormatMoney(_manager.GetUpkeep())} per season");
        BalanceText = FinanceViewModel.FormatMoney(_team.TransferBudgetEur);
        PitchText = Tr.F($"Pitch: {Data.Pitch:0} %") + (Data.Pitch < 60 ? Tr.T(", danger of injuries") : "");
        TurfText = Tr.F($"New turf ({FinanceViewModel.FormatMoney(_manager.GetTurfCost())})");

        Stands.Clear();
        foreach (var stand in Data.Stands)
        {
            var (row, column) = GetCell(stand.Location);
            string extras = string.Join(", ", new[] { stand.IsCovered ? Tr.T("roof") : "", stand.HasHeaters ? Tr.T("heaters") : "" }.Where(e => e != ""));
            Stands.Add(new StandRow(stand, row, column, stand.Capacity == 0 ? Tr.T("empty") : stand.Capacity.ToString("N0"), extras,
                Data.Projects.Any(p => p.Location == stand.Location) ? Building : stand.Capacity == 0 ? Empty : stand.IsCovered ? Covered : Open));
        }
        Version++;
        ShowStand();

        Features.Clear();
        foreach (var feature in Enum.GetValues<StadiumFeature>())
        {
            var project = Data.Projects.FirstOrDefault(p => p.Feature == feature);
            bool canBuild = !Data.Has(feature) && project == null;
            Features.Add(new FeatureRow(feature, StadiumManager.GetName(feature), StadiumManager.GetEffect(feature),
                project != null ? Tr.F($"until {project.End:dd.MM.yyyy}") : canBuild
                    ? Tr.F($"{FinanceViewModel.FormatMoney(_manager.GetCost(feature))}, {StadiumManager.GetWeeks(feature)} weeks") : Tr.T("built"), canBuild));
        }

        Projects.Clear();
        foreach (var project in Data.Projects.OrderBy(p => p.End)) Projects.Add(Tr.F($"{StadiumManager.GetName(project)}, until {project.End:dd.MM.yyyy}"));
        HasProjects = Projects.Count > 0;

        var prices = _manager.GetPrices();
        TicketsText = Tr.F($"Tickets: standing {prices.Standing}, seat {prices.Seat}, VIP {prices.Vip} euros");
        SponsorText = Data.Sponsors.FirstOrDefault(s => s.Slot == SponsorSlot.StadiumName) is { } sponsor
            ? Tr.F($"Name of the stadium: {sponsor.Name} until 30.06.{sponsor.Until}") : Tr.T("Name of the stadium: not sold");
        AllowsConcerts = Data.AllowsConcerts;
        CatalogError = _manager.Catalog.Error;
        Requests.Clear();
        foreach (var request in Data.EventRequests.OrderBy(r => r.Date)) Requests.Add(GetRow(request));
        HasRequests = Requests.Count > 0;
        Events.Clear();
        foreach (var show in Data.Events.OrderBy(e => e.Date)) Events.Add(GetRow(show));

        Matches.Clear();
        foreach (var match in Data.History.Take(10))
            Matches.Add(new StadiumMatchRow(match.Date.ToString("dd.MM.yyyy"), _gameWorld.Teams[match.OpponentId].Name + (match.IsTopMatch ? " *" : ""),
                $"{match.Visitors:N0} ({100.0 * match.Visitors / Math.Max(1, match.Capacity):0} %)", match.Weather, FinanceViewModel.FormatMoney(match.Income), _gameWorld.Teams[match.OpponentId]));
        News.Clear();
        foreach (var news in Data.News.Take(6)) News.Add($"{news.Date:dd.MM.}  {news.Text}");
    }

    /// <summary>Same directions as in the drawing: the pitch lies from left to right.</summary>
    private static (int Row, int Column) GetCell(SegmentLocation location) => location switch
    {
        SegmentLocation.SouthWest => (0, 0),
        SegmentLocation.West      => (0, 1),
        SegmentLocation.NorthWest => (0, 2),
        SegmentLocation.South     => (1, 0),
        SegmentLocation.North     => (1, 2),
        SegmentLocation.SouthEast => (2, 0),
        SegmentLocation.East      => (2, 1),
        _                         => (2, 2)
    };

    private EventRow GetRow(StadiumEvent show) => new(show, $"{show.Name} ({_manager.Catalog.GetKindName(show.Kind)})",
        Tr.F($"{show.Date:ddd, dd.MM.yyyy}: {show.Visitors:N0} visitors, {FinanceViewModel.FormatMoney(show.Fee)}, pitch -{_manager.GetPitchDamage(show):0} %"),
        Tr.F($"Answer until {show.AnswerUntil:dd.MM.}"));

    private void ShowStand()
    {
        var stand = SelectedStand;
        StandTitle = Tr.F($"{Tr.Name(stand.Location)} stand");
        StandText = Tr.F($"{stand.Standing:N0} standing, {stand.Seats:N0} seats, {stand.Vip:N0} VIP. Room for {StadiumManager.GetMaxCapacity(stand.Location):N0}")
            + (stand.IsCovered ? Tr.T(". Covered") : "") + (stand.HasHeaters ? Tr.T(", heated") : "");
        CanConvert = stand.Standing >= StadiumManager.StandingPerSeat;
        SeatingText = Tr.F($"Seats instead of standing ({FinanceViewModel.FormatMoney(_manager.GetSeatingCost(stand))})");
        CanCover = !stand.IsCovered && stand.Capacity > 0;
        RoofText = Tr.F($"Roof ({FinanceViewModel.FormatMoney(_manager.GetRoofCost(stand))})");
        CanHeat = stand.IsCovered && !stand.HasHeaters;
        HeatersText = Tr.F($"Radiant heaters ({FinanceViewModel.FormatMoney(_manager.GetHeaterCost(stand))})");
        ShowPlacesCost();
    }

    private void ShowPlacesCost()
    {
        int places = (int)(NewStanding + NewSeats + NewVip);
        PlacesText = Tr.F($"{places:N0} places, {FinanceViewModel.FormatMoney(_manager.GetPlacesCost(SelectedStand, (int)NewStanding, (int)NewSeats, (int)NewVip))}, ")
            + Tr.F($"{StadiumManager.GetPlacesWeeks(places)} weeks");
    }

    [RelayCommand]
    private void ShowGrounds() => _showGrounds();

    // The 3D program does not belong to every installation
    public bool HasViewer { get; } = Services.StadiumViewer.IsAvailable;

    // The button is disabled until the window is there
    [RelayCommand]
    private async Task ShowViewer()
    {
        // As full as in the last matches
        var last = Data.History.Take(5).ToList();
        double fill = last.Count > 0 ? last.Average(m => (double)m.Visitors / Math.Max(1, m.Capacity)) : 0.8;
        if (!Services.StadiumViewer.Show(Data, _team, fill))
        {
            Message = Tr.T("The 3D view could not be started.");
            return;
        }
        Message = Tr.T("The 3D view is loading ...");
        await Services.StadiumViewer.BringToFront();
        Message = "";
    }

    [RelayCommand]
    private void ShowTab(string? tab)
    {
        if (tab is "Fans" or "Shop") Fans?.Refresh();
        if (tab != null) Tab = tab;
    }

    [RelayCommand]
    private void ShowTickets() => _showFinance(FinanceViewModel.TicketsTab);

    [RelayCommand]
    private void ShowSponsors() => _showFinance(FinanceViewModel.SponsorsTab);

    [RelayCommand]
    private void Select(StandRow? row)
    {
        if (row == null) return;
        SelectedLocation = row.Stand.Location;
        ShowStand();
    }

    [RelayCommand]
    private void SelectLocation(SegmentLocation location)
    {
        SelectedLocation = location;
        ShowStand();
    }

    [RelayCommand]
    private void BuildPlaces() => Finish(_manager.BuildPlaces(SelectedStand, (int)NewStanding, (int)NewSeats, (int)NewVip, _gameWorld.CurrentDate));

    [RelayCommand]
    private void Convert() => Finish(_manager.ConvertToSeats(SelectedStand, _gameWorld.CurrentDate));

    [RelayCommand]
    private void BuildRoof() => Finish(_manager.BuildRoof(SelectedStand, _gameWorld.CurrentDate));

    [RelayCommand]
    private void BuildHeaters() => Finish(_manager.BuildHeaters(SelectedStand, _gameWorld.CurrentDate));

    [RelayCommand]
    private void RenewTurf() => Finish(_manager.RenewTurf(_gameWorld.CurrentDate));

    [RelayCommand]
    private void BuildFeature(FeatureRow? row)
    {
        if (row != null) Finish(_manager.BuildFeature(row.Feature, _gameWorld.CurrentDate));
    }

    [RelayCommand]
    private void AcceptEvent(EventRow? row)
    {
        if (row == null) return;
        Finish(_manager.Accept(row.Event), Tr.F($"{row.Event.Name} is booked."));
        _onEventsChanged();
    }

    [RelayCommand]
    private void DeclineEvent(EventRow? row)
    {
        if (row == null) return;
        _manager.Decline(row.Event);
        Finish("", Tr.F($"You turned {row.Event.Name} down."));
        _onEventsChanged();
    }

    private void Finish(string obstacle, string? success = null)
    {
        Message = obstacle != "" ? obstacle : success ?? Tr.T("The work begins.");
        Refresh();
    }
}
