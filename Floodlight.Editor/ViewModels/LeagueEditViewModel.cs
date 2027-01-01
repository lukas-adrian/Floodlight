using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

/// <summary>Level, season, promotion, relegation and championship round of one league.</summary>
public partial class LeagueEditViewModel : ViewModelBase
{
    private readonly WorldEditor _editor;
    private readonly League _league;
    private readonly LeagueRules _rules;
    private readonly Action _onChanged;
    // The levels are different now, so everything has to be shown again
    private readonly Action _onMoved;

    [ObservableProperty] private List<string> _problems = [];
    public bool HasProblems => Problems.Count > 0;

    public LeagueEditViewModel(WorldEditor editor, League league, Action onChanged, Action onMoved)
    {
        (_editor, _league, _rules, _onChanged, _onMoved) = (editor, league, league.Rules ?? new LeagueRules(), onChanged, onMoved);
        StartMonths = GetMonths([7, 8, 9], _rules.StartMonth);
        EndMonths = GetMonths([4, 5, 6], _rules.EndMonth);
        BreakStartMonths = GetMonths([11, 12], _rules.WinterBreakStartMonth);
        BreakEndMonths = GetMonths([1, 2, 3], _rules.WinterBreakEndMonth);
        Refresh();
    }

    public string InfoText => HasRules ? Tr.F($"Division {_league.Tier}, {_league.Teams.Count} teams, {_league.RegularMatchdays + _league.SplitMatchdays} matchdays")
        : Tr.F($"{_league.Teams.Count} clubs without matches. They only play in the European cups.");
    public bool IsSide => _league.Side != null;
    // Leagues in the background have none
    public bool HasRules => _league.Rules != null;
    public bool IsRegional => _editor.IsRegional(_league);
    // Only divisions with others next to them need a region
    public bool HasParallel => _editor.GetParallelLeagues(_league.CountryId).Count > 0;
    public bool HasRegions
    {
        get => _editor.HasRegions(_league.CountryId);
        set
        {
            if (value != HasRegions) Change(() => _editor.SetRegions(_league.CountryId, value), nameof(HasRegions), nameof(IsRegional));
        }
    }
    public bool HasLeagueAbove => _league.Tier > 1;

    public void Refresh()
    {
        Problems = _editor.GetProblems();
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(InfoText));
    }

    private void Change(Action change, params string[] names)
    {
        change();
        foreach (string name in names) OnPropertyChanged(name);
        Refresh();
        _onChanged();
    }

    private LeaguePromotion Promotion => _editor.GetPromotion(_league);

    public decimal? PromotionSpots
    {
        get => Promotion.PromotionSpots;
        set { if (value is { } v && v != Promotion.PromotionSpots) Change(() => Promotion.PromotionSpots = (int)v, nameof(PromotionSpots)); }
    }
    public decimal? PlayoffSpots
    {
        get => Promotion.PlayoffSpots;
        set { if (value is { } v && v != Promotion.PlayoffSpots) Change(() => Promotion.PlayoffSpots = (int)v, nameof(PlayoffSpots)); }
    }
    public bool IsPlayoffAgainstUpper
    {
        get => Promotion.PlayoffAgainstUpperLeague;
        set { if (value != Promotion.PlayoffAgainstUpperLeague) Change(() => Promotion.PlayoffAgainstUpperLeague = value, nameof(IsPlayoffAgainstUpper)); }
    }
    public decimal? RelegationSpots
    {
        get => _rules.RelegationSpots;
        set { if (value is { } v && v != _rules.RelegationSpots) Change(() => _rules.RelegationSpots = (int)v, nameof(RelegationSpots)); }
    }
    public bool HasRelegationPlayoff
    {
        get => _rules.RelegationPlayoffSpots > 0;
        set { if (value != HasRelegationPlayoff) Change(() => _rules.RelegationPlayoffSpots = value ? 1 : 0, nameof(HasRelegationPlayoff)); }
    }
    public decimal? Rounds
    {
        get => _rules.RoundsPerSeason;
        set { if (value is { } v && v != _rules.RoundsPerSeason) Change(() => _rules.RoundsPerSeason = (int)v, nameof(Rounds)); }
    }

    // --- Substitutions ---

    private LeagueSubstitutions Numbers => _editor.GetSubstitutions(_league);

    public decimal? BenchPlayers
    {
        get => _rules.MaxBenchPlayers;
        set { if (value is { } v && v != _rules.MaxBenchPlayers) Change(() => _rules.MaxBenchPlayers = (int)v, nameof(BenchPlayers)); }
    }
    public decimal? Substitutions
    {
        get => Numbers.MaxSubstitutions;
        set { if (value is { } v && v != Numbers.MaxSubstitutions) Change(() => Numbers.MaxSubstitutions = (int)v, nameof(Substitutions)); }
    }
    public decimal? Windows
    {
        get => Numbers.MaxWindows;
        set { if (value is { } v && v != Numbers.MaxWindows) Change(() => Numbers.MaxWindows = (int)v, nameof(Windows)); }
    }

    // --- Level ---

    public string? UpText => GetMoveText(true);
    public string? DownText => GetMoveText(false);

    private string? GetMoveText(bool isUp)
    {
        if (_editor.GetMove(_league, isUp) is not { } isOwn) return null;
        if (isOwn) return isUp ? Tr.T("▲ Own level above") : Tr.T("▼ Own level below");
        var levels = _editor.GetLevels(_league.CountryId);
        var other = levels[levels.FindIndex(l => l.Contains(_league)) + (isUp ? -1 : 1)];
        string name = other.Count == 1 ? other[0].Name : Tr.F($"level {other[0].Tier}");
        return isUp ? Tr.F($"▲ Next to {name}") : Tr.F($"▼ Next to {name}");
    }

    [RelayCommand]
    private void Move(string direction)
    {
        _editor.MoveLeague(_league, direction == "Up");
        _onMoved();
    }

    /// <summary>As many teams go up as go down in the whole country.</summary>
    [RelayCommand]
    private void Fix()
    {
        _editor.FixPromotions(_league.CountryId);
        _onMoved();
    }

    [RelayCommand]
    private void Play()
    {
        _editor.PlaySide(_league);
        _onMoved();
    }

    // --- Season ---

    // The game starts in July, a season ends in the next year
    public List<string> StartMonths { get; }
    public List<string> EndMonths { get; }
    public List<string> BreakStartMonths { get; }
    public List<string> BreakEndMonths { get; }
    public List<string> Weeks { get; } = ["1.", "2.", "3.", "4."];

    private static string GetMonth(int month) => month is < 1 or > 12 ? "" : (Strings.Culture ?? CultureInfo.CurrentUICulture).DateTimeFormat.GetMonthName(month);
    private static List<string> GetMonths(int[] months, int current) => months.Append(current).Where(m => m > 0).Distinct().Order().Select(GetMonth).ToList();
    private static string GetWeek(int week) => $"{week}.";

    private void SetMonth(string? value, int current, Action<int> set, string name)
    {
        int month = Enumerable.Range(1, 12).FirstOrDefault(m => GetMonth(m) == value);
        if (month > 0 && month != current) Change(() => set(month), name);
    }

    private void SetWeek(string? value, int current, Action<int> set, string name)
    {
        int week = Weeks.IndexOf(value ?? "") + 1;
        if (week > 0 && week != current) Change(() => set(week), name);
    }

    public string? StartMonth { get => GetMonth(_rules.StartMonth); set => SetMonth(value, _rules.StartMonth, m => _rules.StartMonth = m, nameof(StartMonth)); }
    public string? StartWeek { get => GetWeek(_rules.StartWeekOfMonth); set => SetWeek(value, _rules.StartWeekOfMonth, w => _rules.StartWeekOfMonth = w, nameof(StartWeek)); }
    public string? EndMonth { get => GetMonth(_rules.EndMonth); set => SetMonth(value, _rules.EndMonth, m => _rules.EndMonth = m, nameof(EndMonth)); }
    public string? EndWeek { get => GetWeek(_rules.EndWeekOfMonth); set => SetWeek(value, _rules.EndWeekOfMonth, w => _rules.EndWeekOfMonth = w, nameof(EndWeek)); }
    public string? BreakStartMonth { get => GetMonth(_rules.WinterBreakStartMonth); set => SetMonth(value, _rules.WinterBreakStartMonth, m => _rules.WinterBreakStartMonth = m, nameof(BreakStartMonth)); }
    public string? BreakStartWeek { get => GetWeek(_rules.WinterBreakStartWeek); set => SetWeek(value, _rules.WinterBreakStartWeek, w => _rules.WinterBreakStartWeek = w, nameof(BreakStartWeek)); }
    public string? BreakEndMonth { get => GetMonth(_rules.WinterBreakEndMonth); set => SetMonth(value, _rules.WinterBreakEndMonth, m => _rules.WinterBreakEndMonth = m, nameof(BreakEndMonth)); }
    public string? BreakEndWeek { get => GetWeek(_rules.WinterBreakEndWeek); set => SetWeek(value, _rules.WinterBreakEndWeek, w => _rules.WinterBreakEndWeek = w, nameof(BreakEndWeek)); }

    public bool HasBreak
    {
        get => _rules.WinterBreakStartMonth > 0;
        set
        {
            if (value == HasBreak) return;
            Change(() => (_rules.WinterBreakStartMonth, _rules.WinterBreakStartWeek, _rules.WinterBreakEndMonth, _rules.WinterBreakEndWeek) = value ? (12, 4, 1, 1) : (0, 0, 0, 0),
                nameof(HasBreak), nameof(BreakStartMonth), nameof(BreakStartWeek), nameof(BreakEndMonth), nameof(BreakEndWeek));
        }
    }

    // --- Championship round ---

    public bool IsDivided
    {
        get => _league.Split != null;
        set
        {
            if (value != IsDivided) Change(() => _editor.SetSplit(_league, value), nameof(IsDivided), nameof(GroupSize), nameof(SplitRounds), nameof(HalvePoints));
        }
    }
    public decimal? GroupSize
    {
        get => _league.Split?.GroupSize ?? 0;
        set { if (_league.Split is { } split && value is { } v && v != split.GroupSize) Change(() => split.GroupSize = (int)v, nameof(GroupSize)); }
    }
    public decimal? SplitRounds
    {
        get => _league.Split?.Rounds ?? 0;
        set { if (_league.Split is { } split && value is { } v && v != split.Rounds) Change(() => split.Rounds = (int)v, nameof(SplitRounds)); }
    }
    public bool HalvePoints
    {
        get => _league.Split?.HalvePoints ?? false;
        set { if (_league.Split is { } split && value != split.HalvePoints) Change(() => split.HalvePoints = value, nameof(HalvePoints)); }
    }
}
