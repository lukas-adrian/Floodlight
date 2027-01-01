using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public record SeriesChoice(string Name, SeriesKind Kind)
{
    public override string ToString() => Name;
}

public record SeriesRow(Team Team, string Name, int Longest, string Current, string RowColor);

public record TeamChoice(Team Team)
{
    public override string ToString() => Team.Name;
}

/// <summary>Goals of a quarter of an hour, heights in pixels.</summary>
public record GoalMinutesRow(string Name, int Scored, int Conceded, double ScoredHeight, double ConcededHeight);

/// <summary>Series of all teams of a league, the way of one team through the table and when the goals are scored.</summary>
public partial class LeagueCourseViewModel : ViewModelBase
{
    private const double BarHeight = 90;

    private readonly Team _team;
    private List<Team> _teams = new();
    private List<TableMatch> _matches = new();
    private League? _league;
    private int _regularMatchdays;
    // The real place, with the deductions of the association. 0 = not known
    private Dictionary<int, int> _lastPlaces = new();
    private bool _isFilling;

    public List<SeriesChoice> Kinds { get; } =
    [
        new(Tr.T("Without defeat"), SeriesKind.Unbeaten),
        new(Tr.T("Wins in a row"), SeriesKind.Wins),
        new(Tr.T("Without a win"), SeriesKind.Winless),
        new(Tr.T("Defeats in a row"), SeriesKind.Defeats),
        new(Tr.T("Without a goal against"), SeriesKind.CleanSheets),
        new(Tr.T("Scored in every match"), SeriesKind.Scored),
        new(Tr.T("Without scoring"), SeriesKind.NoGoal)
    ];
    [ObservableProperty] private SeriesChoice _selectedKind;
    public ObservableCollection<SeriesRow> Series { get; } = new();

    public ObservableCollection<TeamChoice> Teams { get; } = new();
    [ObservableProperty] private TeamChoice? _selectedTeam;
    [ObservableProperty] private List<int> _places = [];
    [ObservableProperty] private int _teamCount;
    [ObservableProperty] private int _matchdayCount;
    [ObservableProperty] private int _relegationSpots;
    [ObservableProperty] private List<GoalMinutesRow> _goalMinutes = [];
    [ObservableProperty] private string _goalMinutesHint = "";

    // Instead of everything else
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMatches))] private string _hint = "";
    public bool HasMatches => Hint == "";

    public LeagueCourseViewModel(Team team)
    {
        _team = team;
        _selectedKind = Kinds[0];
    }

    /// <summary>The teams are in the order of the table.</summary>
    public void Show(League league, List<Team> teams, List<TableMatch> matches, int regularMatchdays, int matchdays, string hint)
    {
        (_league, _teams, _matches, _regularMatchdays) = (league, teams, matches, regularMatchdays);
        _lastPlaces = teams.Select((t, i) => (t.Id, i)).ToDictionary(t => t.Id, t => t.i + 1);
        Hint = matches.Count == 0 ? hint : "";
        (TeamCount, MatchdayCount, RelegationSpots) = (teams.Count, matchdays, league.Rules?.RelegationSpots ?? 0);
        int chosen = SelectedTeam?.Team.Id ?? _team.Id;
        _isFilling = true;
        Teams.Clear();
        foreach (var team in teams.OrderBy(t => t.Name)) Teams.Add(new TeamChoice(team));
        SelectedTeam = Teams.FirstOrDefault(t => t.Team.Id == chosen) ?? Teams.FirstOrDefault(t => t.Team.Id == _team.Id) ?? Teams.FirstOrDefault();
        _isFilling = false;
        ShowSeries();
        ShowTeam();
    }

    partial void OnSelectedKindChanged(SeriesChoice value) => ShowSeries();

    partial void OnSelectedTeamChanged(TeamChoice? value)
    {
        if (!_isFilling) ShowTeam();
    }

    private void ShowSeries()
    {
        Series.Clear();
        if (!HasMatches) return;
        foreach (var series in ClubStatistics.GetSeries(_teams, _matches, SelectedKind.Kind))
            Series.Add(new SeriesRow(series.Team, series.Team.Name, series.Longest, series.Current > 0 ? series.Current.ToString() : "-", series.Team.Id == _team.Id ? StyleTheme.OwnRow : "Transparent"));
    }

    private void ShowTeam()
    {
        if (!HasMatches || SelectedTeam?.Team is not { } team || _league == null)
        {
            (Places, GoalMinutes, GoalMinutesHint) = ([], [], "");
            return;
        }
        var places = ClubStatistics.GetPlaces(_teams, _matches, team, _regularMatchdays, _league.Split);
        if (places.Count > 0) places[^1] = _lastPlaces[team.Id];
        Places = places;

        var goals = ClubStatistics.GetGoalMinutes(team, _matches);
        double most = Math.Max(1, goals.Scored.Concat(goals.Conceded).Max());
        GoalMinutes = Enumerable.Range(0, ClubStatistics.Quarters).Select(i => new GoalMinutesRow($"{i * 15 + 1} - {(i + 1) * 15}", goals.Scored[i], goals.Conceded[i],
            goals.Scored[i] / most * BarHeight, goals.Conceded[i] / most * BarHeight)).ToList();
        GoalMinutesHint = goals.Missing > 0 ? Tr.F($"{goals.Missing} older matches are missing, their goals were not stored.") : "";
    }
}
