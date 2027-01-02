using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Controls;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Kind of building in the catalog on the right.</summary>
public record GroundsTypeRow(GroundsType Type, string Name, string Info, string Effect, string CountText);

/// <summary>Building that already stands on the grounds.</summary>
public record OwnedBuildingRow(GroundsBuilding Building, string Name, string Info, string Result, string ResultColor);

/// <summary>What the fans ask for. Percent = how many of them get it.</summary>
public record FanWishRow(FanWish Wish, string Text, string Help, double Percent, string Color);

/// <summary>Building site in the window with all of them.</summary>
public record GroundsWorkRow(string Name, string Kind, string Time, string Date);

public record GroundsStaffRow(string Job, string Count, string Wages);

/// <summary>Map of the club grounds with the stadium in the middle. Click a building in the list, then a place on the map.</summary>
public partial class GroundsViewModel : ViewModelBase
{
    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly StadiumManager _stadium;
    private readonly Action _showStadium;

    private (int X, int Y)? _tile;
    // Planned object that was clicked
    private PlannedItem? _planned;
    // Where the player wanted to go when the question about the plan came
    private Action? _leave;
    // Asked once before a building is gone
    private GroundsBuilding? _demolition;
    private bool _isRefreshing;
    // Corners of the land the player would like to buy
    private (int From, int To)? _area;
    private LandPlan? _land;

    private GroundsManager Manager => _stadium.Grounds;
    private GroundsBuilding? SelectedBuilding => _tile is { } t && SelectedType == null ? Manager.GetBuilding(t.X, t.Y) : null;

    // For the map
    public GroundsManager MapManager => Manager;
    public ClubStadium MapStadium => _stadium.Stadium;
    public Team Team => _team;
    [ObservableProperty] private GroundsSelection _selection = new();
    [ObservableProperty] private int _version;
    // Cars on the map. Some are always there
    [ObservableProperty] private double _carShare = 20;

    // Everything that is placed but not built
    [ObservableProperty] private string _planText = string.Empty;
    [ObservableProperty] private string _planColor = Good;
    [ObservableProperty] private bool _canBuildPlan;
    [ObservableProperty] private bool _isPlannedSelected;
    [ObservableProperty] private bool _isAskingPlan;

    // Signs on the map, empty if the player does not want to see them
    [ObservableProperty] private IReadOnlyList<GroundsHint> _hints = [];
    [ObservableProperty] private bool _areHintsVisible = true;
    [ObservableProperty] private string _hintsText = string.Empty;
    private List<GroundsHint> _allHints = new();
    // The hint of the stadium was clicked, it has no building to select
    private GroundsHint? _stadiumHint;

    public ObservableCollection<GroundsTypeRow> Types { get; } = new();

    [ObservableProperty] private GroundsTypeRow? _selectedType;

    // Long buildings can also stand upright. It stays like this for the next one
    private bool _isTurned;
    private GroundsType? PlacedType => SelectedType?.Type is { } type ? _isTurned ? type.Turned : type : null;
    [ObservableProperty] private bool _canTurn;

    [RelayCommand]
    private void Turn()
    {
        if (!CanTurn) return;
        _isTurned = !_isTurned;
        Message = string.Empty;
        Refresh();
    }

    // Second tab: what is already there
    public ObservableCollection<OwnedBuildingRow> Owned { get; } = new();
    [ObservableProperty] private OwnedBuildingRow? _selectedOwned;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTypesTab))]
    private bool _isOwnedTab;

    // Third tab: what the fans say
    public ObservableCollection<FanWishRow> Wishes { get; } = new();
    [ObservableProperty] private FanWishRow? _selectedWish;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTypesTab))]
    private bool _isWishesTab;
    [ObservableProperty] private string _wishesTitle = string.Empty;
    [ObservableProperty] private string _wishesText = string.Empty;
    public bool IsTypesTab => !IsOwnedTab && !IsWishesTab;

    // Part of the list of buildings. Kinds without a group are with the club
    private static readonly string[] Groups = ["fans", "club", "leisure", "landscape", "sights"];
    [ObservableProperty] private string _group = Groups[0];
    private static string GetGroup(GroundsType type) => Groups.Contains(type.Group) ? type.Group : "club";

    [RelayCommand]
    private void ShowGroup(string group)
    {
        Group = group;
        _tile = null;
        SelectedType = null;
        Refresh();
    }
    [ObservableProperty] private string _ownedTitle = string.Empty;
    // The map moves to the selected building
    private bool _isCentering;
    [ObservableProperty] private string _balanceText = string.Empty;
    [ObservableProperty] private string _overview = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _catalogError = string.Empty;

    // Details of the selected place
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _details = string.Empty;
    [ObservableProperty] private string _upgradeText = string.Empty;
    [ObservableProperty] private string _demolishText = string.Empty;
    [ObservableProperty] private string _sellText = string.Empty;
    // Asked once before a building is sold
    private GroundsBuilding? _sale;

    // Windows above the map: Staff, Works or empty
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStaffOpen), nameof(IsWorksOpen))]
    private string _window = string.Empty;
    public bool IsStaffOpen => Window == "Staff";
    public bool IsWorksOpen => Window == "Works";
    public ObservableCollection<GroundsStaffRow> StaffRows { get; } = new();
    public ObservableCollection<GroundsWorkRow> WorkRows { get; } = new();
    [ObservableProperty] private string _staffTotal = string.Empty;
    [ObservableProperty] private string _worksText = string.Empty;
    public bool HasNoWorks => WorkRows.Count == 0;

    [RelayCommand]
    private void OpenWindow(string window) => Window = window;

    [RelayCommand]
    private void CloseWindow() => Window = string.Empty;

    private void ShowWindows()
    {
        var staff = Manager.GetStaff();
        StaffRows.Clear();
        foreach (var job in staff) StaffRows.Add(new GroundsStaffRow(job.Job, job.Count.ToString("N0"), Money(job.Wages)));
        StaffTotal = Tr.F($"{staff.Sum(s => s.Count):N0} people, {Money(staff.Sum(s => s.Wages))} per season. This is a part of the upkeep, not an extra cost.");
        WorkRows.Clear();
        foreach (var work in Manager.GetWorks())
        {
            int weeks = Math.Max(1, (int)Math.Ceiling((work.End.Date - _gameWorld.CurrentDate.Date).TotalDays / 7));
            WorkRows.Add(new GroundsWorkRow(work.Name, work.Kind, weeks == 1 ? Tr.T("1 week") : Tr.F($"{weeks} weeks"), work.End.ToString("dd.MM.yyyy")));
        }
        WorksText = Tr.F($"Building sites ({WorkRows.Count})");
        OnPropertyChanged(nameof(HasNoWorks));
    }
    [ObservableProperty] private string _landText = string.Empty;
    // Dragging on the map marks land
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LandModeText))]
    private bool _isBuyingLand;
    public string LandModeText => IsBuyingLand ? Tr.T("Stop buying land") : Tr.T("Buy land");

    // Parking
    [ObservableProperty] private string _parkingText = string.Empty;
    [ObservableProperty] private string _parkingHint = string.Empty;
    [ObservableProperty] private string _parkingColor = Good;
    [ObservableProperty] private double _parkingShare;
    [ObservableProperty] private decimal _parkingFee;

    public GroundsViewModel(Team team, GameWorld gameWorld, StadiumManager stadium, Action showStadium)
    {
        _team = team;
        _gameWorld = gameWorld;
        _stadium = stadium;
        _showStadium = showStadium;
    }

    public void OnActivated()
    {
        Message = string.Empty;
        IsBuyingLand = false;
        SelectedType = null;
        _stadiumHint = null;
        _planned = null;
        StayHere();
        _tile = null;
        _area = null;
        Refresh();
    }

    [RelayCommand]
    private void ToggleLand()
    {
        Cancel();
        Message = string.Empty;
        IsBuyingLand = !IsBuyingLand;
        Refresh();
    }

    /// <summary>Like the button above the map, but the marked land stays.</summary>
    [RelayCommand]
    private void StartMarking()
    {
        IsBuyingLand = true;
        Refresh();
    }
    public bool CanMark => _land != null && !IsBuyingLand;

    [RelayCommand]
    private void MarkLand((int From, int To) area)
    {
        Message = string.Empty;
        _tile = null;
        _planned = null;
        _area = area;
        Refresh();
    }

    [RelayCommand]
    private void ShowStadium() => _showStadium();

    partial void OnSelectedTypeChanged(GroundsTypeRow? value)
    {
        if (_isRefreshing) return;
        if (value != null) IsBuyingLand = false;
        _planned = null;
        _tile = null;
        _area = null;
        Refresh();
    }

    [RelayCommand]
    private void ShowOwned() => (IsWishesTab, IsOwnedTab) = (false, true);

    [RelayCommand]
    private void ShowTypes() => (IsWishesTab, IsOwnedTab) = (false, false);

    [RelayCommand]
    private void ShowWishes() => (IsOwnedTab, IsWishesTab) = (false, true);

    /// <summary>A wish leads to the building that helps.</summary>
    partial void OnSelectedWishChanged(FanWishRow? value)
    {
        if (_isRefreshing || value == null) return;
        Message = string.Empty;
        ShowTypes();
        var type = Manager.Catalog.Buildings.Where(b => value.Wish.Wish.Buildings.ContainsKey(b.Id))
            .OrderBy(b => b.Max > 0 && Manager.Data.Buildings.Count(o => o.Type == b.Id) >= b.Max).ThenBy(b => b.Levels[0].Cost).First();
        ShowGroup(GetGroup(type));
        SelectedType = Types.FirstOrDefault(t => t.Type.Id == type.Id);
    }

    private void ShowFanWishes()
    {
        var wishes = Manager.GetWishes();
        Wishes.Clear();
        foreach (var wish in wishes)
        {
            var names = Manager.Catalog.Buildings.Where(b => wish.Wish.Buildings.ContainsKey(b.Id)).Select(b => b.Name).ToList();
            if (wish.Wish.Catering > 0) names.Add(Tr.T("Catering in the stadium"));
            int percent = wish.IsDone ? 100 : (int)Math.Min(99, wish.Served * 100);
            Wishes.Add(new FanWishRow(wish, $"{wish.Wish.Symbol} {wish.Wish.GetText(wish.Served)}", wish.IsDone ? "" : Tr.F($"Helps: {string.Join(", ", names)}"),
                percent, wish.IsDone ? Good : wish.Served >= 0.5 ? StyleTheme.Warn : Bad));
        }
        SelectedWish = null;
        WishesTitle = Tr.F($"Fans' wishes ({wishes.Count(w => !w.IsDone)})");
        WishesText = Tr.F($"Mood after every home match: +{Manager.GetWishMood(wishes):0.0} % of at most {GroundsManager.MaxWishMood:0.0} %. Click a wish to build.");
    }

    partial void OnSelectedOwnedChanged(OwnedBuildingRow? value)
    {
        if (_isRefreshing || value == null) return;
        Message = string.Empty;
        SelectedType = null;
        IsBuyingLand = false;
        _area = null;
        _tile = (value.Building.X, value.Building.Y);
        _isCentering = true;
        Refresh();
    }

    private void ShowOwnedBuildings()
    {
        Owned.Clear();
        foreach (var building in Manager.Data.Buildings.OrderBy(b => Manager.Catalog.Buildings.FindIndex(t => t.Id == b.Type)).ThenByDescending(b => b.Level))
        {
            if (Manager.GetType(building) is not { } type)
            {
                Owned.Add(new OwnedBuildingRow(building, building.Type, "", "", Good));
                continue;
            }
            var level = type.Levels[Math.Clamp(building.Level, 1, type.Levels.Count) - 1];
            var (income, upkeep) = building.Level == 0 ? (0, 0) : Manager.GetYear(type, level, building.X, building.Y);
            var info = new List<string>();
            if (building.BuildUntil is { } ready) info.Add(Tr.F($"Building site until {ready:dd.MM.yyyy}"));
            if (level.Spaces > 0 && building.Level > 0) info.Add(Tr.F($"{level.Spaces:N0} spaces"));
            if (type.Sales != null) info.Add(Tr.F($"sells to {type.Sales.Guests:N0} visitors per match"));
            if (building.Level > 0 && Manager.GetRentFactor(type, building.X, building.Y) is var factor and not 1) info.Add(GetPlaceText(factor).Trim());
            Owned.Add(new OwnedBuildingRow(building, $"{type.Symbol} {Manager.GetName(building)}", string.Join(", ", info),
                building.Level == 0 ? "" : Tr.F($"{Money(income - upkeep)} per season"), income >= upkeep ? Good : Bad));
        }
        OwnedTitle = Tr.F($"Existing ({Owned.Count})");
        SelectedOwned = Owned.FirstOrDefault(o => o.Building == SelectedBuilding);
    }

    partial void OnParkingFeeChanged(decimal value)
    {
        if (!_isRefreshing) Manager.Data.ParkingFee = (int)Math.Clamp(value, 0, GroundsManager.MaxParkingFee);
    }

    [RelayCommand]
    private void ToggleHints()
    {
        AreHintsVisible = !AreHintsVisible;
        Refresh();
    }

    /// <summary>A sign on the map was clicked: the building with the reason and the buttons, or the text about the stadium.</summary>
    [RelayCommand]
    private void ClickHint(GroundsHint hint)
    {
        Message = string.Empty;
        _demolition = _sale = null;
        _area = null;
        _planned = null;
        _tile = hint.Building is { } building ? (building.X, building.Y) : null;
        _stadiumHint = hint.Building == null ? hint : null;
        Refresh();
    }

    [RelayCommand]
    private void ClickTile((int X, int Y) tile) => Click(tile.X, tile.Y);

    /// <summary>Tile of the map that was clicked. A new building stands with its middle there.</summary>
    public void Click(int x, int y)
    {
        if (x < 0 || y < 0 || x >= GroundsManager.MapSize || y >= GroundsManager.MapSize) return;
        Message = string.Empty;
        if (SelectedType == null && GroundsManager.IsStadium(x, y))
        {
            _showStadium();
            return;
        }
        if (SelectedType?.Type is { IsRoad: true } road && _tile is { } start)
        {
            DrawRoad(road, start, GroundsManager.GetPlace(road, x, y));
            return;
        }
        _demolition = _sale = null;
        if (SelectedType is { } row)
        {
            var placed = PlacedType ?? row.Type;
            var place = GroundsManager.GetPlace(placed, x, y);
            // The first click of a road is only its start
            if (row.Type.IsRoad) _tile = place;
            else Place(placed, place.X, place.Y);
            Refresh();
            return;
        }
        _planned = Manager.GetPlanned(x, y);
        _tile = _planned == null ? (x, y) : null;
        _area = _planned == null && !Manager.IsOwned(x, y) && GroundsManager.GetSquare(x, y) is var square ? (square, square) : null;
        Refresh();
    }

    /// <summary>Only planned, the next one of the same kind can follow at once.</summary>
    private void Place(GroundsType type, int x, int y)
    {
        string obstacle = Manager.GetObstacle(type, x, y);
        string effects = type.IsInstant ? "" : GetPlaceText(Manager.GetRentFactor(type, x, y)) + GetClearingText(type, x, y);
        if (obstacle == "") obstacle = Manager.AddToPlan(type, x, y);
        Message = obstacle != "" ? obstacle : Tr.F($"{type.Name} planned.") + effects;
    }

    private string GetClearingText(GroundsType type, int x, int y) => Manager.GetClearingCost(type, x, y) is > 0 and var clearing
        ? "\n" + Tr.F($"The trees have to go: {Money(clearing)}, included in the price") : "";

    /// <summary>The second click. The next piece can start where this one ends.</summary>
    private void DrawRoad(GroundsType road, (int X, int Y) from, (int X, int Y) to)
    {
        var plan = Manager.PlanRoad(road, from, to);
        // An own road is taken away at once, that costs nothing
        string obstacle = plan.Removes ? Manager.BuildRoad(road, plan) : Manager.AddToPlan(road, plan);
        bool isWide = Math.Abs(to.X - from.X) >= Math.Abs(to.Y - from.Y);
        if (obstacle == "") _tile = plan.Removes ? null : isWide ? (to.X, from.Y) : (from.X, to.Y);
        Finish(obstacle, plan.Removes ? Tr.F($"{road.Name}: {plan.Tiles.Count} tiles removed.") : Tr.F($"{road.Name}: {plan.Tiles.Count} tiles for {Money(plan.Cost)}."));
    }

    // -----------------------------------------------------------------------
    // Plan
    // -----------------------------------------------------------------------

    private void ShowPlan()
    {
        int count = Manager.Planned.Count;
        long cost = Manager.PlannedCost, rest = _team.TransferBudgetEur - cost;
        CanBuildPlan = count > 0 && rest >= 0;
        PlanColor = rest >= 0 ? Good : Bad;
        string objects = count == 1 ? Tr.T("1 object planned") : Tr.F($"{count} objects planned");
        PlanText = count == 0 ? "" : rest >= 0 ? Tr.F($"{objects}: {Money(cost)}, {Money(rest)} left afterwards")
            : Tr.F($"{objects}: {Money(cost)}, {Money(-rest)} too much");
        IsPlannedSelected = _planned != null;
    }

    [RelayCommand]
    private void BuildPlan()
    {
        int count = Manager.Planned.Count;
        string obstacle = Manager.BuildPlan(_gameWorld.CurrentDate);
        if (obstacle == "") (_tile, _planned) = (null, null);
        Finish(obstacle, count == 1 ? Tr.T("1 object is being built.") : Tr.F($"{count} objects are being built."));
        if (obstacle == "") Leave();
    }

    [RelayCommand]
    private void DiscardPlan()
    {
        Manager.ClearPlan();
        (_tile, _planned) = (null, null);
        Finish("", "");
        Leave();
    }

    [RelayCommand]
    private void RemovePlanned(PlannedItem? item)
    {
        if ((item ?? _planned) is not { } planned) return;
        Manager.RemoveFromPlan(planned);
        _planned = null;
        // A road must not go on from a piece that is gone
        _tile = null;
        Finish("", Tr.F($"{planned.Type.Name} removed from the plan."));
    }

    /// <summary>True if there is a plan: the page stays open until the player has decided, then leave is called.</summary>
    public bool HoldBack(Action leave)
    {
        if (Manager.Planned.Count == 0) return false;
        _leave = leave;
        IsAskingPlan = true;
        return true;
    }

    [RelayCommand]
    private void StayHere() => (IsAskingPlan, _leave) = (false, null);

    private void Leave()
    {
        var leave = _leave;
        StayHere();
        leave?.Invoke();
    }

    // -----------------------------------------------------------------------
    // Texts
    // -----------------------------------------------------------------------

    private static int GetSquares(int tiles) => (tiles + GroundsManager.SquareSize - 1) / GroundsManager.SquareSize;

    private string Money(long amount) => FinanceViewModel.FormatMoney(amount);

    private string GetEffect(GroundsType type, GroundsLevel level)
    {
        var parts = new List<string>();
        if (level.Spaces > 0) parts.Add(Tr.F($"{level.Spaces:N0} spaces"));
        if (level.Income > 0) parts.Add(Tr.F($"income {Money(Manager.Scale(level.Income))}"));
        if (level.Upkeep > 0) parts.Add(Tr.F($"upkeep {Money(Manager.Scale(level.Upkeep))}"));
        if (type.Sales != null) parts.Add(Tr.F($"sells to {type.Sales.Guests:N0} visitors per match"));
        if (type.Improves) parts.Add(Tr.T("houses next to it earn 10 % more"));
        foreach (var (name, value) in type.GetEffects(level))
            parts.Add(name switch
            {
                "visitors"   => Tr.F($"{value:0.#} % more visitors"),
                "youth"      => Tr.F($"juniors improve by {value:0.00} more per year"),
                "healing"    => Tr.T("injured players recover faster"),
                "condition"  => Tr.F($"fitness of the team +{value:0.00} per day"),
                "freshness"  => Tr.F($"freshness of the team +{value:0.0} per day"),
                "training"   => Tr.F($"{value:0.#} % more progress in the training"),
                "injuries"   => value < 0 ? Tr.F($"{-value:0.#} % more injuries in the training") : Tr.F($"{value:0.#} % fewer injuries in the training"),
                "motivation" => Tr.F($"motivation of the team +{value:0.00} per day"),
                "trust"      => Tr.T("the board is in a better mood after every match"),
                "attraction" => Tr.F($"good name of the club +{value:0.0}"),
                _            => name
            });
        return string.Join(", ", parts);
    }

    private string Describe(GroundsType type, GroundsLevel level) => $"{type.Description}\n{GetEffect(type, level)}".Trim();

    private void Refresh()
    {
        _isRefreshing = true;
        var data = Manager.Data;
        BalanceText = Money(_team.TransferBudgetEur);
        Overview = Tr.F($"{data.Buildings.Count} buildings, {Manager.LandCount} squares of land. Rents minus upkeep: {Money(Manager.GetResult())} per season, plus matchday sales");
        CatalogError = Manager.Catalog.Error;

        string? selected = SelectedType?.Type.Id;
        Types.Clear();
        foreach (var type in Manager.Catalog.Buildings.Where(b => GetGroup(b) == Group))
        {
            int count = type.IsRoad ? data.Roads.Values.Count(r => r == type.Id) : data.Buildings.Count(b => b.Type == type.Id);
            if (type.IsRoad)
            {
                Types.Add(new GroundsTypeRow(type, $"{type.Symbol} {type.Name}", Tr.F($"{Money(Manager.Scale(type.Levels[0].Cost * 10))} for 10 tiles, ready at once"), "", count > 0 ? count.ToString() : ""));
                continue;
            }
            Types.Add(new GroundsTypeRow(type, $"{type.Symbol} {type.Name}",
                (type.IsInstant ? Tr.F($"{GetSquares(type.Width)} x {GetSquares(type.Height)}, {Money(Manager.Scale(type.Levels[0].Cost))}, ready at once")
                    : Tr.F($"{GetSquares(type.Width)} x {GetSquares(type.Height)}, {Money(Manager.Scale(type.Levels[0].Cost))}, {type.Levels[0].Weeks} wks"))
                + (type.Levels.Count > 1 ? Tr.F($", {type.Levels.Count} levels") : ""),
                GetEffect(type, type.Levels[0]), type.Max > 0 ? $"{count}/{type.Max}" : count > 0 ? count.ToString() : ""));
        }
        SelectedType = Types.FirstOrDefault(t => t.Type.Id == selected);
        CanTurn = SelectedType?.Type is { IsRoad: false, CanTurn: true };

        _land = _area is { } area ? Manager.PlanLand(area.From, area.To) : null;
        OnPropertyChanged(nameof(CanMark));
        ShowPlan();
        ShowParking();
        _allHints = Manager.GetHints();
        Hints = AreHintsVisible ? _allHints : [];
        HintsText = AreHintsVisible ? Tr.T("Hide hints") : Tr.F($"Show hints ({_allHints.Count})");
        if (_tile != null || _planned != null || SelectedType != null) _stadiumHint = null;
        ShowOwnedBuildings();
        ShowFanWishes();
        ShowWindows();
        ShowDetails();
        CarShare = Math.Max(20, ParkingShare);
        Selection = new GroundsSelection(SelectedBuilding, _land, _tile, PlacedType, _isCentering, _planned);
        _isCentering = false;
        Version++;
        _isRefreshing = false;
    }

    private void ShowParking()
    {
        int spaces = Manager.GetSpaces(), needed = Manager.GetNeededSpaces();
        ParkingFee = Manager.Data.ParkingFee;
        var last = _stadium.Stadium.History.FirstOrDefault(m => m.Spaces > 0);
        ParkingShare = last == null ? 0 : 100.0 * last.Cars / last.Spaces;
        ParkingText = last == null ? Tr.F($"{spaces:N0} spaces, no home match yet")
            : Tr.F($"Last home match: {last.Cars:N0} of {last.Spaces:N0} spaces ({ParkingShare:0} %)");
        bool isFull = last != null && last.Cars >= last.Spaces;
        ParkingColor = isFull ? Bad : ParkingShare > 90 ? StyleTheme.Warn : Good;
        ParkingHint = isFull && spaces <= last!.Spaces ? Tr.T("Full! Fans stay at home. Extend a car park or build another one.")
            : spaces < needed ? Tr.F($"A sold out stadium needs {needed:N0} spaces, there are {spaces:N0}.")
            : Tr.F($"Enough even for a sold out stadium ({needed:N0} of {spaces:N0}).");
    }

    private void ShowDetails()
    {
        (Title, Details, UpgradeText, DemolishText, LandText, SellText) = ("", "", "", "", "", "");
        if (SelectedType is { } row)
        {
            var type = row.Type;
            Title = row.Name;
            if (type.IsRoad)
            {
                Details = _tile == null ? type.Description : Tr.T("Now click on the end of this piece.");
                return;
            }
            Details = $"{type.Description}\n{Tr.T("Click on the map where it should stand.")}".Trim();
            return;
        }
        if (_planned is { } planned)
        {
            Title = $"{planned.Type.Symbol} {planned.Type.Name}";
            Details = Tr.F($"Planned for {Money(planned.Cost)}, not built yet.") + (planned.Type.IsRoad ? "" : "\n" + Describe(planned.Type, planned.Type.Levels[0])
                + GetPlaceText(Manager.GetRentFactor(planned.Type, planned.X, planned.Y)) + GetClearingText(planned.Type, planned.X, planned.Y));
            return;
        }
        if (_stadiumHint != null && _allHints.FirstOrDefault(h => h.Building == null) is { } stadiumHint)
        {
            Title = Tr.T("Too few parking spaces");
            Details = $"{stadiumHint.Reason}\n{Tr.T("Extend a car park or build another one.")}";
            return;
        }
        if (_land is { } land)
        {
            ShowLand(land);
            return;
        }
        if (IsBuyingLand)
        {
            Title = Tr.T("Buy land");
            Details = Tr.T("Drag over the land you want to have, a single square is enough. Over your own empty land you can sell it. The right mouse button moves the map.")
                + "\n" + Tr.F($"One square costs: meadow {Money(Manager.GetLandCost(GroundsTerrain.Meadow))}, forest {Money(Manager.GetLandCost(GroundsTerrain.Forest))}, with houses {Money(Manager.GetLandCost(GroundsTerrain.City))}.");
            return;
        }
        if (_tile is not { } tile)
        {
            Title = Tr.T("Club grounds");
            Details = Tr.T("Choose a building on the right, or click on the map: a building, land for sale or the stadium.");
            return;
        }
        if (SelectedBuilding is { } building && Manager.GetType(building) is { } kind)
        {
            Title = $"{kind.Symbol} {Manager.GetName(building)}";
            var level = kind.Levels[Math.Max(1, building.Level) - 1];
            Details = Describe(kind, level) + (building.Level > 0 ? GetPlaceText(Manager.GetRentFactor(kind, building.X, building.Y)) : "");
            foreach (var hint in _allHints.Where(h => h.Building == building && h.Reason != "")) Details += $"\n{hint.Symbol} {hint.Reason}";
            if (building.BuildUntil is { } ready) Details += "\n" + Tr.F($"Building site until {ready:dd.MM.yyyy}");
            if (Manager.GetNextLevel(building) is { } next)
            {
                UpgradeText = Tr.F($"Extend to level {building.Level + 1} ({Money(Manager.Scale(next.Cost))}, {next.Weeks} wks)");
                Details += "\n" + Tr.F($"Next level: {GetEffect(kind, next)}");
            }
            if (Manager.GetSalePrice(building) is > 0 and var price)
                SellText = _sale == building ? Tr.F($"Really sell? ({Money(price)})") : Tr.F($"Sell for {Money(price)}");
            DemolishText = _demolition == building ? Tr.F($"Really demolish? ({Money(Manager.GetDemolitionCost(building))})") : Tr.T("Demolish");
            return;
        }
        if (Manager.GetDemolitionEnd(GroundsManager.GetSquare(tile.X, tile.Y)) is { } end)
        {
            Title = Tr.T("Demolition");
            Details = Tr.F($"The old houses are still being pulled down, until {end:dd.MM.yyyy}.");
            return;
        }
        if (Manager.GetRoad(tile.X, tile.Y) is { } own && Manager.Catalog.Buildings.Find(b => b.Id == own) is { } ownRoad)
        {
            Title = $"{ownRoad.Symbol} {ownRoad.Name}";
            Details = Tr.T("To remove it, choose it in the list on the right and click on its start and its end.");
            return;
        }
        Title = Tr.T("Free land");
        Details = Tr.T("Choose a building on the right to use it.");
    }

    private void ShowLand(LandPlan land)
    {
        var terrains = land.Squares.Select(Manager.GetTerrain).Distinct().ToList();
        bool isForest = terrains.Contains(GroundsTerrain.Forest), isCity = terrains.Contains(GroundsTerrain.City);
        if (land.IsSale)
        {
            Title = Tr.T("Your land");
            Details = Tr.F($"{land.Squares.Count} squares without buildings. Others pay half of the usual price.");
            LandText = Tr.F($"Sell for {Money(land.Cost)}");
            return;
        }
        Title = terrains.Count > 1 ? Tr.T("Land for sale") : isForest ? Tr.T("Forest for sale") : isCity ? Tr.T("City land") : Tr.T("Land for sale");
        if (land.Squares.Count == 0)
        {
            Details = land.Obstacle;
            return;
        }
        Details = Tr.F($"{land.Squares.Count} squares. A kiosk needs one. The more land you have, the more expensive it gets.")
            + (isForest ? "\n" + Tr.T("Cheaper, but trees have to be cut down for every building. Houses at the edge of the forest earn 10 % more.") : "")
            + (isCity ? "\n" + Tr.F($"People live here, so it is very expensive. The price includes new homes for them and the demolition. After {Manager.Catalog.CityWeeks} weeks you can build.") : "")
            + (IsBuyingLand ? "" : "\n" + Tr.T("Drag from here to mark a bigger area."))
            + (land.Obstacle != "" ? "\n" + land.Obstacle : "");
        if (land.Obstacle == "") LandText = Tr.F($"Buy ({Money(land.Cost)})");
    }

    private static string GetPlaceText(double factor) => factor < 1 ? "\n" + Tr.F($"Noise next door: {(factor - 1) * 100:0} % rent")
        : factor > 1 ? "\n" + Tr.F($"Nice surroundings: +{(factor - 1) * 100:0} % rent") : "";

    // -----------------------------------------------------------------------
    // Commands
    // -----------------------------------------------------------------------

    private void Finish(string obstacle, string success)
    {
        Message = obstacle != "" ? obstacle : success;
        _demolition = _sale = null;
        Refresh();
    }

    [RelayCommand]
    private void Upgrade()
    {
        if (SelectedBuilding is { } building) Finish(Manager.Upgrade(building, _gameWorld.CurrentDate), Tr.T("The work begins."));
    }

    [RelayCommand]
    private void Demolish()
    {
        if (SelectedBuilding is not { } building) return;
        if (_demolition != building)
        {
            (_demolition, _sale) = (building, null);
            Refresh();
            return;
        }
        Finish(Manager.Demolish(building), Tr.T("The building is gone."));
    }

    [RelayCommand]
    private void Sell()
    {
        if (SelectedBuilding is not { } building) return;
        if (_sale != building)
        {
            (_sale, _demolition) = (building, null);
            Refresh();
            return;
        }
        Manager.Sell(building);
        Finish("", Tr.T("Sold. The buyer builds it up again somewhere else."));
    }

    [RelayCommand]
    private void BuyLand()
    {
        if (_land is not { } land) return;
        if (land.IsSale)
        {
            Manager.SellLand(land);
            (_area, _tile) = (null, null);
            Finish("", Tr.T("The land is sold."));
            return;
        }
        string obstacle = Manager.BuyLand(land, _gameWorld.CurrentDate);
        if (obstacle == "") (_area, _tile) = (null, null);
        Finish(obstacle, Tr.T("The land belongs to the club now."));
    }

    [RelayCommand]
    private void Cancel()
    {
        _demolition = _sale = null;
        _stadiumHint = null;
        _planned = null;
        _tile = null;
        _area = null;
        SelectedType = null;
        Refresh();
    }
}
