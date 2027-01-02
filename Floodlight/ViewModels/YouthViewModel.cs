using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record JuniorRow(YouthPlayer Junior, string Name, string Position, int Age, string Strength, string Talent, bool IsLeaving, bool CanSign);

public record SecondTeamRow(Player Player, string Name, string Position, int Age, string Strength, string Talent, string Matches);

/// <summary>Youth academy and second team.</summary>
public partial class YouthViewModel : ViewModelBase
{
    private static readonly Talent[] Talents = [Talent.None, Talent.Low, Talent.Normal, Talent.High, Talent.Mega];

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _world;
    private readonly YouthService _youth;
    // Lineup and other screens have to follow
    private readonly Action _changed;
    private bool _isRefreshing;

    public ObservableCollection<JuniorRow> Juniors { get; } = new();
    public ObservableCollection<SecondTeamRow> SecondTeam { get; } = new();
    public ObservableCollection<SecondTeamRow> FirstTeam { get; } = new();
    public SortHeads<YouthPlayer> JuniorSorting { get; }
    public SortHeads<Player> SecondSorting { get; }
    public SortHeads<Player> FirstSorting { get; }
    public List<EnumChoice<YouthFocus>> Focuses { get; } = Enum.GetValues<YouthFocus>().Select(f => new EnumChoice<YouthFocus>(f)).ToList();

    [ObservableProperty] private EnumChoice<YouthFocus>? _selectedFocus;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _levelText = string.Empty;
    [ObservableProperty] private string _costText = string.Empty;
    [ObservableProperty] private string _upgradeText = string.Empty;
    [ObservableProperty] private bool _canUpgrade;
    [ObservableProperty] private bool _canDowngrade;
    [ObservableProperty] private bool _hasSecondTeam;
    [ObservableProperty] private string _secondTeamTitle = string.Empty;
    [ObservableProperty] private string _secondTeamText = string.Empty;
    [ObservableProperty] private bool _canFound;
    [ObservableProperty] private string _foundText = string.Empty;

    public YouthViewModel(Team team, GameWorld gameWorld, WorldSeason world, YouthService youth, Action changed)
    {
        _team = team;
        _gameWorld = gameWorld;
        _world = world;
        _youth = youth;
        _changed = changed;
        JuniorSorting = new SortHeads<YouthPlayer>(Refresh, p => p.Skill, 3, false,
            (Tr.T("Name"), p => p.FullName, true), (Tr.T("Pos"), p => p.Position, true), (Tr.T("Age"), p => p.GetAge(_gameWorld.CurrentDate), false),
            (Tr.T("St"), p => p.Skill, false), (Tr.T("Talent"), p => p.Talent, false));
        SecondSorting = CreateSorting(1);
        // The weakest are at the top
        FirstSorting = CreateSorting(3);
    }

    private SortHeads<Player> CreateSorting(int start) => new(Refresh, p => p.MainSkill, start, true,
        (Tr.T("Name"), p => p.ShortName, true), (Tr.T("Pos"), p => p.Position, true), (Tr.T("Age"), p => p.GetAge(_gameWorld.CurrentDate), false),
        (Tr.T("St"), p => p.MainSkill, false), (Tr.T("Talent"), p => p.Talent, false),
        (Tr.T("Season"), p => (_world.GetTotals(p).Matches, _world.GetTotals(p).Goals), false));

    public void OnActivated()
    {
        Message = string.Empty;
        Refresh();
    }

    private static string GetTalent(int talent) => Tr.Name(Talents[Math.Clamp(talent, 0, Talents.Length - 1)]);

    private SecondTeamRow CreateRow(Player player) => new(player, player.ShortName, Tr.Short(player.Position),
        player.GetAge(_gameWorld.CurrentDate), player.MainSkill.ToString("0.0"), GetTalent(player.Talent),
        Tr.F($"{_world.GetTotals(player).Matches} matches, {_world.GetTotals(player).Goals} goals"));

    private void Refresh()
    {
        _isRefreshing = true;
        var today = _gameWorld.CurrentDate;
        var state = _youth.State;
        var second = _youth.SecondTeam;
        var leaving = _youth.GetLeaving(new DateTime(PlayerMarket.GetSeasonEnd(today), 7, 1)).ToHashSet();

        Juniors.Clear();
        foreach (var junior in JuniorSorting.Sort(state.Players))
            Juniors.Add(new JuniorRow(junior, junior.FullName, Tr.Short(junior.Position), junior.GetAge(today), junior.Skill.ToString("0.0"),
                GetTalent(junior.Talent), leaving.Contains(junior), junior.GetAge(today) >= 16));

        HasSecondTeam = second != null;
        SecondTeam.Clear();
        FirstTeam.Clear();
        if (second != null)
        {
            foreach (var player in SecondSorting.Sort(second.Players)) SecondTeam.Add(CreateRow(player));
            foreach (var player in FirstSorting.Sort(_team.Players.OrderBy(p => p.MainSkill).Take(15))) FirstTeam.Add(CreateRow(player));
            var table = second.League.Table.GetSortedEntries();
            var entry = table.First(e => e.Team.Id == second.Id);
            SecondTeamTitle = second.Name;
            SecondTeamText = $"{second.League.Name}" + (entry.Played == 0 ? "" : Tr.F($", {table.IndexOf(entry) + 1}. place, {entry.Points} points")
                + $", {entry.GoalsFor}:{entry.GoalsAgainst}") + GetLastMatch(second);
        }
        else
        {
            string obstacle = _youth.GetFoundingObstacle();
            CanFound = obstacle == "";
            FoundText = obstacle != "" ? obstacle
                : state.IsFounding ? Tr.T("The second team is registered. It starts next summer in the lowest division.")
                : Tr.T("The club has no second team. A new one starts next summer in the lowest division of the country.");
        }

        LevelText = Tr.F($"Level {state.Level} of {YouthService.MaxLevel}");
        CostText = Tr.F($"Costs per season: {FinanceViewModel.FormatMoney(_youth.GetCosts(state.Level))}");
        UpgradeText = state.UpgradeUntil is { } ready ? Tr.F($"The next level is ready on {ready:dd.MM.yyyy}.")
            : state.Level >= YouthService.MaxLevel ? Tr.T("The academy cannot be better.")
            : Tr.F($"Next level: {FinanceViewModel.FormatMoney(_youth.GetUpgradeCosts())}, half a year, then {FinanceViewModel.FormatMoney(_youth.GetCosts(state.Level + 1))} per season");
        CanUpgrade = state.UpgradeUntil == null && state.Level < YouthService.MaxLevel;
        CanDowngrade = state.UpgradeUntil == null && state.Level > 1;
        SelectedFocus = Focuses.First(f => f.Value == state.Focus);
        _isRefreshing = false;
    }

    /// <summary>Result of the last match day.</summary>
    private string GetLastMatch(Team second)
    {
        var season = _world.Get(second.League);
        for (int day = season.Results.LastMatchday; day > 0; day--)
        {
            var match = season.Fixtures[day - 1].FirstOrDefault(m => m.Home.Id == second.Id || m.Away.Id == second.Id);
            if (match.Home != null && season.Results.GetResult(match.Home, match.Away, day) is { } result)
                return Tr.F($". Last match: {match.Home.Name} {result.HomeGoals}:{result.AwayGoals} {match.Away.Name}");
        }
        return "";
    }

    partial void OnSelectedFocusChanged(EnumChoice<YouthFocus>? value)
    {
        if (!_isRefreshing && value != null) _youth.State.Focus = value.Value;
    }

    private void Finish(string message)
    {
        Message = message;
        Refresh();
        _changed();
    }

    private void Sign(JuniorRow row, bool toSecondTeam)
    {
        string error = _youth.Promote(row.Junior, toSecondTeam, _gameWorld.CurrentDate);
        Finish(error != "" ? error
            : Tr.F($"{row.Name} has signed his first contract with {(toSecondTeam ? _youth.SecondTeam!.Name : _team.Name)}."));
    }

    [RelayCommand] private void SignForFirst(JuniorRow row) => Sign(row, false);
    [RelayCommand] private void SignForSecond(JuniorRow row) => Sign(row, true);

    [RelayCommand]
    private void Release(JuniorRow row)
    {
        _youth.Release(row.Junior);
        Finish(Tr.F($"{row.Name} leaves the youth team."));
    }

    private void Move(SecondTeamRow row, bool toSecondTeam)
    {
        string error = _youth.Move(row.Player, toSecondTeam, _gameWorld.CurrentDate);
        Finish(error != "" ? error
            : toSecondTeam ? Tr.F($"{row.Name} plays for the second team now.") : Tr.F($"{row.Name} moves up to the first team."));
    }

    [RelayCommand] private void MoveUp(SecondTeamRow row) => Move(row, false);
    [RelayCommand] private void MoveDown(SecondTeamRow row) => Move(row, true);

    [RelayCommand] private void Upgrade() => Finish(_youth.Upgrade(_gameWorld.CurrentDate));

    [RelayCommand]
    private void Downgrade()
    {
        _youth.Downgrade();
        Finish("");
    }

    [RelayCommand]
    private void Found()
    {
        _youth.State.IsFounding = !_youth.State.IsFounding;
        Finish("");
    }
}

/// <summary>Enum value with its translated name for a selection box.</summary>
public record EnumChoice<T>(T Value) where T : struct, Enum
{
    public override string ToString() => Tr.Name(Value);
}
