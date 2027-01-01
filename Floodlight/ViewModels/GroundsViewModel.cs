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
    // Asked once before a building is gone
    private GroundsBuilding? _demolition;
    private bool _isRefreshing;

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

    // Signs on the map, empty if the player does not want to see them
    [ObservableProperty] private IReadOnlyList<GroundsHint> _hints = [];
    [ObservableProperty] private bool _areHintsVisible = true;
    [ObservableProperty] private string _hintsText = string.Empty;
    private List<GroundsHint> _allHints = new();
    // The hint of the stadium was clicked, it has no building to select
    private GroundsHint? _stadiumHint;

    public ObservableCollection<GroundsTypeRow> Types { get; } = new();

    [ObservableProperty] private GroundsTypeRow? _selectedType;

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
    private static readonly string[] Groups = ["fans", "club", "leisure", "landscape"];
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
    [ObservableProperty] private string _buildText = string.Empty;
    [ObservableProperty] private string _upgradeText = string.Empty;
    [ObservableProperty] private string _demolishText = string.Empty;
    [ObservableProperty] private string _landText = string.Empty;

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
        SelectedType = null;
        _stadiumHint = null;
        _tile = null;
        Refresh();
    }

    [RelayCommand]
    private void ShowStadium() => _showStadium();

    partial void OnSelectedTypeChanged(GroundsTypeRow? value)
    {
        if (_isRefreshing) return;
        _tile = null;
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
        _demolition = null;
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
        if (SelectedType == null && GroundsManager.GetParcel(x, y) == GroundsManager.StadiumParcel)
        {
            _showStadium();
            return;
        }
        if (SelectedType?.Type is { IsRoad: true } road && _tile is { } start)
        {
            DrawRoad(road, start, GroundsManager.GetPlace(road, x, y));
            return;
        }
        _tile = SelectedType is { } row ? GroundsManager.GetPlace(row.Type, x, y) : (x, y);
        Refresh();
    }

    /// <summary>The second click. The next piece can start where this one ends.</summary>
    private void DrawRoad(GroundsType road, (int X, int Y) from, (int X, int Y) to)
    {
        var plan = Manager.PlanRoad(road, from, to);
        string obstacle = Manager.BuildRoad(road, plan);
        bool isWide = Math.Abs(to.X - from.X) >= Math.Abs(to.Y - from.Y);
        if (obstacle == "") _tile = plan.Removes ? null : isWide ? (to.X, from.Y) : (from.X, to.Y);
        Finish(obstacle, plan.Removes ? Tr.F($"{road.Name}: {plan.Tiles.Count} tiles removed.") : Tr.F($"{road.Name}: {plan.Tiles.Count} tiles for {Money(plan.Cost)}."));
    }

    // -----------------------------------------------------------------------
    // Texts
    // -----------------------------------------------------------------------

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
        Overview = Tr.F($"{data.Buildings.Count} buildings, {data.Parcels.Count} of {Manager.GetParcelLimit()} parcels. Rents minus upkeep: {Money(Manager.GetResult())} per season, plus matchday sales");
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
                Tr.F($"{type.Width} x {type.Height}, {Money(Manager.Scale(type.Levels[0].Cost))}, {type.Levels[0].Weeks} wks")
                + (type.Levels.Count > 1 ? Tr.F($", {type.Levels.Count} levels") : ""),
                GetEffect(type, type.Levels[0]), type.Max > 0 ? $"{count}/{type.Max}" : count > 0 ? count.ToString() : ""));
        }
        SelectedType = Types.FirstOrDefault(t => t.Type.Id == selected);

        ShowParking();
        _allHints = Manager.GetHints();
        Hints = AreHintsVisible ? _allHints : [];
        HintsText = AreHintsVisible ? Tr.T("Hide hints") : Tr.F($"Show hints ({_allHints.Count})");
        if (_tile != null || SelectedType != null) _stadiumHint = null;
        ShowOwnedBuildings();
        ShowFanWishes();
        ShowDetails();
        CarShare = Math.Max(20, ParkingShare);
        Selection = new GroundsSelection(SelectedBuilding, SelectedType == null && SelectedBuilding == null && _tile is { } t && !Manager.IsOwned(t.X, t.Y)
            ? GroundsManager.GetParcel(t.X, t.Y) : null, _tile, SelectedType?.Type, _isCentering);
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
        (Title, Details, BuildText, UpgradeText, DemolishText, LandText) = ("", "", "", "", "", "");
        if (SelectedType is { } row)
        {
            var type = row.Type;
            Title = row.Name;
            if (type.IsRoad)
            {
                Details = _tile == null ? type.Description : Tr.T("Now click on the end of this piece.");
                return;
            }
            if (_tile is not { } place)
            {
                Details = $"{type.Description}\n{Tr.T("Click on the map where it should stand.")}".Trim();
                return;
            }
            string obstacle = Manager.GetObstacle(type, place.X, place.Y);
            double factor = Manager.GetRentFactor(type, place.X, place.Y);
            long clearing = Manager.GetClearingCost(type, place.X, place.Y);
            Details = obstacle != "" ? obstacle : Describe(type, type.Levels[0]) + GetPlaceText(factor)
                + (clearing > 0 ? "\n" + Tr.F($"The trees have to go: {Money(clearing)}, included in the price") : "");
            if (obstacle == "") BuildText = Tr.F($"Build here ({Money(Manager.GetBuildCost(type, place.X, place.Y))})");
            return;
        }
        if (_stadiumHint != null && _allHints.FirstOrDefault(h => h.Building == null) is { } stadiumHint)
        {
            Title = Tr.T("Too few parking spaces");
            Details = $"{stadiumHint.Reason}\n{Tr.T("Extend a car park or build another one.")}";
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
            DemolishText = _demolition == building ? Tr.F($"Really demolish? ({Money(Manager.GetDemolitionCost(building))})") : Tr.T("Demolish");
            return;
        }
        if (Manager.IsOwned(tile.X, tile.Y))
        {
            if (Manager.GetDemolitionEnd(GroundsManager.GetParcel(tile.X, tile.Y)) is { } end)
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
            return;
        }
        int parcel = GroundsManager.GetParcel(tile.X, tile.Y);
        bool isForest = Manager.GetTerrain(parcel) == GroundsTerrain.Forest, isCity = Manager.GetTerrain(parcel) == GroundsTerrain.City;
        Title = isForest ? Tr.T("Forest for sale") : isCity ? Tr.T("City land") : Tr.T("Land for sale");
        Details = Tr.F($"{GroundsManager.ParcelSize} x {GroundsManager.ParcelSize} tiles. Every further parcel is more expensive.")
            + (isForest ? "\n" + Tr.T("Cheaper, but trees have to be cut down for every building. Houses at the edge of the forest earn 10 % more.")
                : isCity ? "\n" + Tr.F($"People live here, so it is very expensive. The price includes new homes for them and the demolition. After {Manager.Catalog.CityWeeks} weeks you can build.") : "");
        LandText = Tr.F($"Buy ({Money(Manager.GetLandCost(parcel))})");
    }

    private static string GetPlaceText(double factor) => factor < 1 ? "\n" + Tr.F($"Noise next door: {(factor - 1) * 100:0} % rent")
        : factor > 1 ? "\n" + Tr.F($"Nice surroundings: +{(factor - 1) * 100:0} % rent") : "";

    // -----------------------------------------------------------------------
    // Commands
    // -----------------------------------------------------------------------

    private void Finish(string obstacle, string success)
    {
        Message = obstacle != "" ? obstacle : success;
        _demolition = null;
        Refresh();
    }

    [RelayCommand]
    private void Build()
    {
        if (SelectedType is not { } row || _tile is not { } tile) return;
        string obstacle = Manager.Build(row.Type, tile.X, tile.Y, _gameWorld.CurrentDate);
        // The next one of the same kind can follow at once
        if (obstacle == "") _tile = null;
        Finish(obstacle, Tr.F($"{row.Type.Name}: the work begins."));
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
            _demolition = building;
            Refresh();
            return;
        }
        Finish(Manager.Demolish(building), Tr.T("The building is gone."));
    }

    [RelayCommand]
    private void BuyLand()
    {
        if (_tile is { } tile) Finish(Manager.BuyLand(GroundsManager.GetParcel(tile.X, tile.Y), _gameWorld.CurrentDate), Tr.T("The land belongs to the club now."));
    }

    [RelayCommand]
    private void Cancel()
    {
        _demolition = null;
        _stadiumHint = null;
        _tile = null;
        SelectedType = null;
        Refresh();
    }
}
