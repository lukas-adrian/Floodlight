using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Player is null if he is not in the game any more. Value = the number of the chosen ranking.</summary>
public record ScorerRow(int Position, string Name, string TeamName, int Matches, string Value, string RowColor, Player? Player);

/// <summary>Entry of the season selection.</summary>
public record SeasonChoice(int Year, bool IsCurrent)
{
    public override string ToString() => $"{Year}/{(Year + 1) % 100:00}{(IsCurrent ? Tr.T(" (current)") : "")}";
}

/// <summary>Entry of the selection above the table.</summary>
public record TableChoice(string Name, TableKind Kind)
{
    public override string ToString() => Name;
}

/// <summary>Ranking of the players.</summary>
public record RankingChoice(string Name, Func<ArchivedPlayer, double> Value, string Format = "0", bool IsNote = false)
{
    public override string ToString() => Name;
}

public record MatchdayRow(string HomeName, string ResultText, string AwayName, string RowColor, Team? HomeTeam = null, Team? AwayTeam = null, string? Report = null,
    DateTime? Date = null, bool IsNeutral = false)
{
    // Stored with the match since the reports exist
    public bool HasReport => !string.IsNullOrEmpty(Report);
    public bool HasNoReport => !HasReport;
    // Opens the report
    public IRelayCommand? OpenCommand { get; init; }

    /// <summary>All matches of a cup leg.</summary>
    public static List<MatchdayRow> Build(WorldSeason world, CupRound round, int leg, int myTeamId) =>
        round.Legs.Count <= leg ? [] : round.Legs[leg].OrderByDescending(m => m.Involves(myTeamId)).Select(m => new MatchdayRow(
            world.GetTeam(m.HomeId).Name, m.ResultText, world.GetTeam(m.AwayId).Name,
            m.Involves(myTeamId) ? StyleTheme.OwnRow : "Transparent", world.GetTeam(m.HomeId), world.GetTeam(m.AwayId), m.Report,
            round.Dates[leg], round.IsNeutral)).ToList();
}

/// <summary>Entry of the selection, a league or a cup.</summary>
public record LeagueChoice(League League, Cup? Cup = null)
{
    public override string ToString() => Cup != null ? $"{(Cup.CountryCode != null ? League.Country?.Name : Tr.T("Europe"))} - {Cup.Name}"
        : League.Country != null ? $"{League.Country.Name} - {League.Name}" : League.Name;
}

/// <summary>Title of the own club with the years.</summary>
public record TrophyRow(string Name, int Count, string Years);

/// <summary>Champion and cup winner of a season in the own country.</summary>
public record WinnerRow(string Season, Team? Champion, string ChampionName, Team? CupWinner, string CupWinnerName);

/// <summary>Statistics tab: table, results and rankings of all leagues and cups, also of older seasons.</summary>
public partial class StatisticsViewModel : ViewModelBase
{
    private static string MyTeamColor => StyleTheme.OwnRow;
    private const string DefaultColor = "Transparent";
    private const int RankingRows = 15;
    // A rating after one or two matches says nothing
    private const int MinMatchesForRating = 5;

    private readonly Team _team;
    private readonly WorldSeason _world;
    private readonly SeasonArchive _archive;
    private readonly Func<Task> _simulateToSeasonEnd;
    private readonly Action<Cup, CupRound> _showDraw;

    // Matchdays or cup rounds of the selection
    private List<(string Title, Func<List<MatchdayRow>> GetRows, CupRound? Round)> _matchdays = new();
    private int _matchdayIndex;
    private List<ArchivedPlayer> _players = new();

    public ObservableCollection<LeagueTableEntryRow> Table { get; } = new();
    public ObservableCollection<ScorerRow> TopScorers { get; } = new();
    public ObservableCollection<MatchdayRow> Matches { get; } = new();
    // Way of the own team through the cup
    public ObservableCollection<MatchdayRow> CupPath { get; } = new();

    public List<TableChoice> TableKinds { get; } =
    [
        new(Tr.T("Current table"), TableKind.Normal),
        new(Tr.T("Home table"), TableKind.Home),
        new(Tr.T("Away table"), TableKind.Away),
        new(Tr.T("First half of the season"), TableKind.FirstRound),
        new(Tr.T("Second half of the season"), TableKind.SecondRound),
        new(Tr.T("Table of the first halves"), TableKind.FirstHalf),
        new(Tr.T("Table of the second halves"), TableKind.SecondHalf),
        new(Tr.T("Two points for a win"), TableKind.TwoPoints),
        new(Tr.T("Forecast"), TableKind.Forecast),
        new(Tr.T("All results"), TableKind.Results),
        new(Tr.T("Goals scored"), TableKind.GoalsScored),
        new(Tr.T("Goals conceded"), TableKind.GoalsConceded),
        new(Tr.T("Goal difference"), TableKind.GoalDifference),
        new(Tr.T("Goals in all matches"), TableKind.TotalGoals)
    ];
    [ObservableProperty] private TableChoice _selectedTableKind;
    [ObservableProperty] private ResultMatrix? _matrix;
    [ObservableProperty] private string _tableHint = "";
    [ObservableProperty] private bool _canChooseTable;
    // Finished matches of the shown league
    private List<TableMatch> _tableMatches = new();

    // Report of a match, null = closed
    [ObservableProperty] private MatchReportViewModel? _report;
    [RelayCommand] private void CloseReport() => Report = null;

    public ObservableCollection<SeasonChoice> Seasons { get; } = new();
    [ObservableProperty] private SeasonChoice? _selectedSeason;

    // Leagues or cups, see IsCupView
    public ObservableCollection<LeagueChoice> Leagues { get; } = new();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNationalTab), nameof(IsEuropeTab))]
    private LeagueChoice? _selectedLeague;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeagueTab), nameof(IsCupTab), nameof(IsNationalTab), nameof(IsEuropeTab), nameof(HasSeason), nameof(HasTables))]
    private bool _isCupView;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeagueTab), nameof(IsCupTab), nameof(IsNationalTab), nameof(IsEuropeTab), nameof(HasSeason), nameof(HasTables))]
    private bool _isTrophyView;
    // Records of the own club
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeagueTab), nameof(IsCupTab), nameof(IsNationalTab), nameof(IsEuropeTab), nameof(HasSeason), nameof(HasTables))]
    private bool _isClubView;
    // Series, places and minutes of a league
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeagueTab), nameof(IsCupTab), nameof(IsNationalTab), nameof(IsEuropeTab), nameof(HasSeason), nameof(HasTables))]
    private bool _isCourseView;
    public bool IsLeagueTab => HasTables && !IsCupView;
    public bool IsCupTab => HasTables && IsCupView;
    // The selection of the season and the league
    public bool HasSeason => !IsTrophyView && !IsClubView;
    // Table, matches and scorers
    public bool HasTables => HasSeason && !IsCourseView;

    [ObservableProperty] private ClubRecordsViewModel? _clubRecords;
    public LeagueCourseViewModel Course { get; }
    public bool IsEuropeTab => IsCupTab && IsEuropean(SelectedLeague);
    public bool IsNationalTab => IsCupTab && !IsEuropeTab;

    private static bool IsEuropean(LeagueChoice? choice) => choice?.Cup is { CountryCode: null };

    private const int WinnerRows = 20;
    [ObservableProperty] private List<TrophyRow> _trophies = [];
    [ObservableProperty] private List<WinnerRow> _winners = [];
    [ObservableProperty] private bool _hasNoTrophies;
    [ObservableProperty] private bool _hasNoWinners;

    // Awards of the league the own team played in, of the chosen season
    public ObservableCollection<SeasonChoice> AwardSeasons { get; } = new();
    [ObservableProperty] private SeasonChoice? _selectedAwardSeason;
    [ObservableProperty] private string _awardTitle = "";
    [ObservableProperty] private List<AwardCard> _awards = [];

    partial void OnSelectedAwardSeasonChanged(SeasonChoice? value)
    {
        var found = value != null ? _archive.GetAwards(value.Year, _team) : null;
        AwardTitle = found is { } season ? Tr.F($"Honours - {season.League.Name}") : Tr.T("Honours");
        Awards = found?.Awards.Select(a => SeasonAwardsViewModel.CreateCard(a, _team)).ToList() ?? [];
    }

    public string TrophyTitle => Tr.F($"Trophies of {_team.Name}");

    public List<RankingChoice> Rankings { get; } =
    [
        new(Tr.T("Goals"), p => p.Goals),
        new(Tr.T("Assists"), p => p.Assists),
        new(Tr.T("Scorers (goals + assists)"), p => p.Goals + p.Assists),
        new(Tr.T("Clean sheets (goalkeepers)"), p => p.CleanSheets),
        new(Tr.T("Yellow cards"), p => p.YellowCards),
        new(Tr.T("Red cards"), p => p.RedCards),
        new(Tr.T("Matches"), p => p.Matches),
        new(Tr.T("Rating"), p => p.Matches >= MinMatchesForRating ? p.Rating ?? 0 : 0, "0.00", IsNote: true)
    ];
    [ObservableProperty] private RankingChoice _selectedRanking;

    [ObservableProperty] private string _matchdayTitle = string.Empty;
    [ObservableProperty] private bool _hasMatchdays;
    [ObservableProperty] private bool _canShowDraw;
    [ObservableProperty] private bool _hasNoScorers = true;
    [ObservableProperty] private bool _hasTable;
    [ObservableProperty] private string _cupStatus = string.Empty;

    // Places of the home team on a day, true = only a guess
    private readonly Func<Team, DateTime, (int Visitors, int Capacity, bool IsGuess)> _getVisitors;

    // True while a list is filled, the selections change then too
    private bool _isRefreshing;

    public StatisticsViewModel(Team team, WorldSeason world, SeasonArchive archive, Func<Task> simulateToSeasonEnd,
        Action<Cup, CupRound> showDraw, Func<Team, DateTime, (int Visitors, int Capacity, bool IsGuess)> getVisitors)
    {
        _team = team;
        _world = world;
        _archive = archive;
        _simulateToSeasonEnd = simulateToSeasonEnd;
        _showDraw = showDraw;
        _getVisitors = getVisitors;
        _selectedRanking = Rankings[0];
        _selectedTableKind = TableKinds[0];
        Course = new LeagueCourseViewModel(team);
    }

    partial void OnSelectedSeasonChanged(SeasonChoice? value)
    {
        if (value != null && !_isRefreshing) ShowCompetitions();
    }

    partial void OnIsCupViewChanged(bool value) => ShowCompetitions();

    partial void OnSelectedLeagueChanged(LeagueChoice? value)
    {
        if (value != null && !_isRefreshing) ShowCompetition(value);
    }

    partial void OnSelectedTableKindChanged(TableChoice value)
    {
        if (SelectedLeague is { Cup: null } league) ShowCompetition(league);
    }

    partial void OnSelectedRankingChanged(RankingChoice value) => ShowRanking();

    private void CloseViews() => (IsTrophyView, IsClubView, IsCourseView) = (false, false, false);

    [RelayCommand]
    private void ShowLeagues()
    {
        CloseViews();
        IsCupView = false;
    }

    [RelayCommand]
    private void ShowClub()
    {
        CloseViews();
        ClubRecords = new ClubRecordsViewModel(_team, _world, _archive);
        IsClubView = true;
    }

    [RelayCommand]
    private void ShowCourse()
    {
        CloseViews();
        IsCourseView = true;
        // Otherwise the change of the view has just done it
        if (IsCupView) IsCupView = false;
        else if (SelectedLeague is { Cup: null } league) ShowCompetition(league);
    }

    [RelayCommand] private void ShowCups() => ShowCups(isEurope: false);
    [RelayCommand] private void ShowEurope() => ShowCups(isEurope: true);

    /// <summary>Opens the cup of the own team, or the first one if it plays in none.</summary>
    private void ShowCups(bool isEurope)
    {
        CloseViews();
        IsCupView = true;
        if (SelectedLeague != null && IsEuropean(SelectedLeague) == isEurope) return;
        var cups = Leagues.Where(c => IsEuropean(c) == isEurope).ToList();
        SelectedLeague = cups.FirstOrDefault(c => !c.Cup!.IsSupercup && c.Cup.Tiers.ContainsKey(_team.Id))
            ?? cups.FirstOrDefault(c => c.Cup!.Tiers.ContainsKey(_team.Id)) ?? cups.FirstOrDefault() ?? SelectedLeague;
    }

    [RelayCommand]
    private void ShowTrophies()
    {
        CloseViews();
        FillTrophies();
        IsTrophyView = true;
    }

    /// <summary>Only seasons that were played in this game.</summary>
    private void FillTrophies()
    {
        static string Season(int year) => $"{year}/{(year + 1) % 100:00}";
        Trophies = _archive.GetSeasons(_team).Where(s => s.Place == 1).Select(s => (s.Year, Name: Tr.F($"Champion {s.LeagueName}")))
            .Concat(_archive.GetCupWins(_team)).GroupBy(t => t.Name)
            .Select(g => new TrophyRow(g.Key, g.Count(), string.Join(", ", g.OrderByDescending(t => t.Year).Select(t => Season(t.Year)))))
            .OrderByDescending(t => t.Count).ToList();
        HasNoTrophies = Trophies.Count == 0;

        var league = _world.Leagues.Select(l => l.League).Where(l => l.CountryId == _team.League.CountryId).OrderBy(l => l.Tier).ThenBy(l => l.Id).First();
        Winners = _archive.GetYears().Take(WinnerRows).Select(year =>
        {
            var champion = _archive.GetTable(year, league).FirstOrDefault()?.Team;
            var cup = _archive.GetCups(year).FirstOrDefault(c => c.IsMain && c.CountryCode != null && c.CountryCode == league.Country?.Code);
            var winner = cup?.WinnerId is { } id ? _world.GetTeam(id) : null;
            return new WinnerRow(Season(year), champion, champion?.Name ?? "-", winner, winner?.Name ?? "-");
        }).ToList();
        HasNoWinners = Winners.Count == 0;

        int? chosen = SelectedAwardSeason?.Year;
        AwardSeasons.Clear();
        foreach (int year in _archive.GetYears()) AwardSeasons.Add(new SeasonChoice(year, false));
        SelectedAwardSeason = AwardSeasons.FirstOrDefault(s => s.Year == chosen) ?? AwardSeasons.FirstOrDefault();
    }

    // One click must not end the season by mistake
    [ObservableProperty] private bool _isAskingSimulation;

    [RelayCommand]
    private void AskSimulation() => IsAskingSimulation = !IsAskingSimulation;

    /// <summary>Plays the rest of the season at once.</summary>
    [RelayCommand]
    private Task SimulateToSeasonEnd()
    {
        IsAskingSimulation = false;
        return _simulateToSeasonEnd();
    }

    /// <summary>Reads everything again and shows the last matchday played.</summary>
    public void OnActivated()
    {
        IsAskingSimulation = false;
        Report = null;
        _isRefreshing = true;
        int year = SelectedSeason?.Year ?? _world.Year;
        Seasons.Clear();
        Seasons.Add(new SeasonChoice(_world.Year, true));
        foreach (int older in _archive.GetYears()) Seasons.Add(new SeasonChoice(older, false));
        SelectedSeason = Seasons.FirstOrDefault(s => s.Year == year) ?? Seasons[0];
        _isRefreshing = false;
        if (IsTrophyView) FillTrophies();
        if (IsClubView) ClubRecords = new ClubRecordsViewModel(_team, _world, _archive);
        ShowCompetitions();
    }

    /// <summary>Fills the list of leagues or cups and keeps the selection if possible.</summary>
    private void ShowCompetitions()
    {
        if (SelectedSeason is not { } season) return;

        _isRefreshing = true;
        var old = SelectedLeague;
        var leagues = _world.Leagues.Select(l => l.League)
            // The own country first
            .OrderByDescending(l => l.CountryId == _team.League.CountryId)
            .ThenBy(l => l.Country?.Name).ThenBy(l => l.Tier).ThenBy(l => l.Id).ToList();
        Leagues.Clear();
        if (IsCupView)
        {
            var cups = season.IsCurrent ? _world.Cups : _archive.GetCups(season.Year);
            var choices = cups.Select(c => new LeagueChoice(
                leagues.FirstOrDefault(l => l.Country?.Code == c.CountryCode && c.CountryCode != null) ?? _team.League, c));
            // Own country and Europe before the others
            foreach (var choice in choices.OrderByDescending(c => c.League.CountryId == _team.League.CountryId)) Leagues.Add(choice);
            SelectedLeague = Leagues.FirstOrDefault(c => c.Cup!.Id == old?.Cup?.Id) ?? Leagues.FirstOrDefault();
        }
        else
        {
            foreach (var league in leagues) Leagues.Add(new LeagueChoice(league));
            SelectedLeague = Leagues.FirstOrDefault(c => old is { Cup: null } && c.League.Id == old.League.Id)
                ?? Leagues.First(c => c.League.Id == _team.League.Id);
        }
        _isRefreshing = false;

        if (SelectedLeague != null) ShowCompetition(SelectedLeague);
        else Clear();
    }

    private void Clear()
    {
        Table.Clear();
        CupPath.Clear();
        _players = new();
        _matchdays = new();
        _matchdayIndex = 0;
        _tableMatches = new();
        Matrix = null;
        TableHint = "";
        CanChooseTable = false;
        CupStatus = IsCupView ? Tr.T("No cups in this season") : string.Empty;
        HasTable = false;
        ShowRanking();
        ShowMatchday();
    }

    private void ShowCompetition(LeagueChoice choice)
    {
        Clear();
        if (choice.Cup is { } cup) ShowCup(cup);
        else if (SelectedSeason!.IsCurrent) ShowLeague(_world.Get(choice.League));
        else ShowOldLeague(choice.League, SelectedSeason.Year);
        if (choice.Cup == null && IsCourseView) FillCourse(choice.League);
        if (choice.Cup == null) ShowOtherTable(choice.League);
        HasTable = Table.Count > 0;
        ShowRanking();
        ShowMatchday();
    }

    /// <summary>Before the table is replaced by another one.</summary>
    private void FillCourse(League league)
    {
        bool isCurrent = SelectedSeason!.IsCurrent;
        int last = _tableMatches.Count > 0 ? _tableMatches.Max(m => m.Matchday) : 0;
        Course.Show(league, Table.Select(r => r.Team!).ToList(), _tableMatches, isCurrent ? league.RegularMatchdays : Math.Min(league.RegularMatchdays, last),
            isCurrent ? _matchdays.Count : last, isCurrent ? Tr.T("Nothing has been played yet.")
                : Tr.T("The single results of this league are not kept after the season, only the final table."));
    }

    /// <summary>Replaces the normal table if another one is chosen.</summary>
    private void ShowOtherTable(League league)
    {
        CanChooseTable = Table.Count > 0;
        var kind = SelectedTableKind.Kind;
        if (kind == TableKind.Normal || Table.Count == 0) return;
        if (kind == TableKind.Forecast)
        {
            ShowForecast(league);
            return;
        }
        if (_tableMatches.Count == 0)
        {
            TableHint = SelectedSeason!.IsCurrent ? Tr.T("Nothing has been played yet.") : Tr.T("The single results of this league are not kept after the season, only the final table.");
            return;
        }
        var teams = Table.Select(r => r.Team!).ToList();
        if (kind == TableKind.Results)
        {
            Table.Clear();
            Matrix = ResultMatrix.Build(teams.OrderBy(t => t.Name).ToList(), _tableMatches, _team.Id);
            return;
        }
        int regular = SelectedSeason!.IsCurrent ? league.RegularMatchdays : Math.Min(league.RegularMatchdays, _tableMatches.Max(m => m.Matchday));
        var rows = LeagueTableEntryRow.Build(TableStatistics.Build(teams, _tableMatches, kind, regular), _team.Id).ToList();
        if (kind == TableKind.TwoPoints)
            foreach (var row in rows) row.Points = row.Wins * 2 + row.Draws;
        if (kind == TableKind.TotalGoals)
        {
            foreach (var row in rows) row.TeamName += "  " + Tr.F($"({row.GoalsFor + row.GoalsAgainst} goals)");
        }
        if (kind is TableKind.FirstHalf or TableKind.SecondHalf && _tableMatches.Count(m => m.Report == null) is > 0 and var missing)
            TableHint = Tr.F($"{missing} older matches are missing, their half time was not stored.");
        Table.Clear();
        foreach (var row in rows) Table.Add(row);
    }

    private void ShowForecast(League league)
    {
        if (!SelectedSeason!.IsCurrent)
        {
            TableHint = Tr.T("There is only a forecast for the current season.");
            return;
        }
        var season = _world.Get(league);
        var rows = TableStatistics.Forecast(season);
        Table.Clear();
        int position = 1;
        foreach (var row in rows)
        {
            string chance = row.Champion >= 0.005 ? "  " + Tr.F($"1st place {row.Champion * 100:0} %") : row.Relegation >= 0.005 ? "  " + Tr.F($"relegation {row.Relegation * 100:0} %") : "";
            Table.Add(new LeagueTableEntryRow
            {
                Position = position++, Team = row.Entry.Team, TeamName = row.Entry.Team.Name + chance, Played = row.Entry.Played, Wins = row.Entry.Won, Draws = row.Entry.Drawn,
                Losses = row.Entry.Lost, GoalsFor = row.Entry.GoalsFor, GoalsAgainst = row.Entry.GoalsAgainst, GoalDifference = row.Entry.GoalDifference,
                Points = (int)Math.Round(row.Points), RowColor = row.Entry.Team.Id == _team.Id ? MyTeamColor : DefaultColor
            });
        }
        TableHint = Tr.T("Points at the end of the season, estimated from the squads and the results so far. Everything else is the current state.");
    }

    private void ShowLeague(LeagueSeason season)
    {
        foreach (var row in LeagueTableEntryRow.Build(season.League, _team.Id)) Table.Add(row);
        _players = season.Results.AllScorers.Select(s => new ArchivedPlayer(s.Player.ShortName, s.Team.Name, s.Team.Id, s.Player, s.Matches,
            s.Goals, s.Assists, s.CleanSheets, s.YellowCards, s.RedCards, s.AverageRating)).ToList();
        _matchdays = season.Fixtures.Select((round, i) => (Tr.F($"Matchday {i + 1} - {Format(season.Dates[i])}"),
            (Func<List<MatchdayRow>>)(() => round.Select(m =>
            {
                var result = season.Results.GetResult(m.Home, m.Away, i + 1);
                return ToRow(m.Home, m.Away, result != null ? $"{result.HomeGoals} : {result.AwayGoals}" : "- : -", result?.Report, season.Dates[i]);
            }).ToList()), (CupRound?)null)).ToList();
        _matchdayIndex = Math.Max(0, season.Results.LastMatchday - 1);
        if (SelectedTableKind.Kind is TableKind.Normal or TableKind.Forecast && !IsCourseView) return;
        _tableMatches = season.Fixtures.SelectMany((round, i) => round.Select(m => season.Results.GetResult(m.Home, m.Away, i + 1) is { } r
            ? new TableMatch(m.Home, m.Away, i + 1, r.HomeGoals, r.AwayGoals, NeedsReport ? MatchReport.Read(r.Report) : null) : null)).OfType<TableMatch>().ToList();
    }

    private bool NeedsReport => IsCourseView || SelectedTableKind.Kind is TableKind.FirstHalf or TableKind.SecondHalf;

    private void ShowOldLeague(League league, int year)
    {
        foreach (var row in LeagueTableEntryRow.Build(_archive.GetTable(year, league), _team.Id)) Table.Add(row);
        _players = _archive.GetPlayers(year, league);
        var matches = _archive.GetMatches(year, league);
        _tableMatches = matches.Select(m => new TableMatch(m.Home, m.Away, m.Matchday, m.HomeGoals, m.AwayGoals, NeedsReport ? MatchReport.Read(m.Report) : null)).ToList();
        _matchdays = matches.GroupBy(m => m.Matchday).OrderBy(g => g.Key).Select(g => (Tr.F($"Matchday {g.Key}"),
            (Func<List<MatchdayRow>>)(() => g.Select(m => ToRow(m.Home, m.Away, $"{m.HomeGoals} : {m.AwayGoals}", m.Report)).ToList()),
            (CupRound?)null)).ToList();
        _matchdayIndex = Math.Max(0, _matchdays.Count - 1);
    }

    private void ShowCup(Cup cup)
    {
        int position = 1;
        foreach (var entry in cup.GetTable())
            Table.Add(new LeagueTableEntryRow
            {
                Position = position++, TeamName = _world.GetTeam(entry.TeamId).Name, Team = _world.GetTeam(entry.TeamId), Played = entry.Played,
                Wins = entry.Won, Draws = entry.Drawn, Losses = entry.Lost, Points = entry.Points,
                GoalsFor = entry.GoalsFor, GoalsAgainst = entry.GoalsAgainst, GoalDifference = entry.GoalDifference,
                RowColor = entry.TeamId == _team.Id ? MyTeamColor : DefaultColor
            });

        foreach (var fixture in cup.Fixtures.Where(f => f.Match.Involves(_team.Id)))
            CupPath.Add(WithReport(new MatchdayRow(_world.GetTeam(fixture.Match.HomeId).Name, fixture.Match.ResultText,
                _world.GetTeam(fixture.Match.AwayId).Name, DefaultColor,
                _world.GetTeam(fixture.Match.HomeId), _world.GetTeam(fixture.Match.AwayId), fixture.Match.Report,
                fixture.Round.Dates[fixture.Leg], fixture.Round.IsNeutral), $"{cup.Name}, {fixture.Round.GetName(fixture.Leg)}"));
        CupStatus = cup.WinnerId is { } winner ? Tr.F($"Winner: {_world.GetTeam(winner).Name}")
            : !cup.Tiers.ContainsKey(_team.Id) ? Tr.F($"{_team.Name} does not take part")
            : IsOut(cup, _team.Id) ? Tr.F($"{_team.Name} is out") : Tr.F($"{_team.Name} is still in the cup");

        var names = _archive.GetPlayerNames(cup.PlayerStats.Select(s => s.PlayerId));
        _players = cup.PlayerStats.Select(s => new ArchivedPlayer(names.GetValueOrDefault(s.PlayerId, "?"), _world.GetTeam(s.TeamId).Name,
            s.TeamId, _archive.FindPlayer(s.PlayerId), s.Matches, s.Goals, s.Assists, s.CleanSheets, s.YellowCards, s.RedCards, null)).ToList();

        var legs = cup.Rounds.SelectMany(r => Enumerable.Range(0, r.Dates.Count).Select(leg => (Round: r, Leg: leg))).ToList();
        _matchdays = legs.Select(l => ($"{l.Round.GetName(l.Leg)} - {Format(l.Round.Dates[l.Leg])}",
            (Func<List<MatchdayRow>>)(() => MatchdayRow.Build(_world, l.Round, l.Leg, _team.Id)), (CupRound?)l.Round)).ToList();
        int next = cup.GetNextLeg() is { } open ? legs.FindIndex(l => l.Round == open.Round && l.Leg == open.Leg) : legs.Count - 1;
        _matchdayIndex = Math.Max(0, next);
    }

    /// <summary>True if the team was in the cup and has lost.</summary>
    public static bool IsOut(Cup cup, int teamId)
    {
        var last = cup.Rounds.LastOrDefault(r => r.IsDrawn && !r.IsLeaguePhase);
        // Teams that join later are not out
        return last != null && !last.ByeIds.Contains(teamId)
            && cup.Rounds.Skip(cup.Rounds.IndexOf(last) + 1).All(r => !r.EntryIds.Contains(teamId))
            && Enumerable.Range(0, last.Legs[0].Count).All(i => !last.Legs[0][i].Involves(teamId)
                || last.GetWinner(i) is { } winner && winner != teamId);
    }

    private static string Format(DateTime date) => date.ToString("ddd, dd.MM.yyyy", Strings.Culture ?? CultureInfo.CurrentUICulture);

    private MatchdayRow ToRow(Team home, Team away, string result, string? report, DateTime? date = null) =>
        new(home.Name, result, away.Name, home.Id == _team.Id || away.Id == _team.Id ? MyTeamColor : DefaultColor, home, away, report, date);

    /// <summary>The result can be clicked if there is a report.</summary>
    private MatchdayRow WithReport(MatchdayRow row, string title) => !row.HasReport ? row : row with { OpenCommand = new RelayCommand(() =>
    {
        if (MatchReport.Read(row.Report) is not { } report) return;
        var ids = report.Events.SelectMany(e => new[] { e.PlayerId, e.SecondPlayerId }).Concat((report.Players ?? []).Select(p => p.PlayerId)).Where(id => id != 0);
        var names = _archive.GetPlayerNames(ids);
        Report = new MatchReportViewModel(report, title, row.HomeTeam!, row.AwayTeam!, row.ResultText, GetVisitors(row, report), id => names.GetValueOrDefault(id, "?"));
    }) };

    /// <summary>Empty for older seasons, unless it was stored with the match.</summary>
    private string GetVisitors(MatchdayRow row, MatchReport report)
    {
        if (row.IsNeutral) return Tr.F($"{Tr.T("Visitors")}: {Tr.T("sold out")}");
        var (visitors, places, isGuess) = report.Visitors > 0 ? (report.Visitors, report.Capacity, report.IsGuess)
            : row.Date is { } date ? _getVisitors(row.HomeTeam!, date) : default;
        if (visitors == 0) return "";
        return Tr.F($"{Tr.T("Visitors")}: {(isGuess ? Tr.F($"about {visitors:N0} of {places:N0}") : Tr.F($"{visitors:N0} of {places:N0}"))}");
    }

    private void ShowRanking()
    {
        TopScorers.Clear();
        var ranking = SelectedRanking;
        var best = _players.Where(p => ranking.Value(p) > 0).OrderByDescending(ranking.Value).ThenBy(p => p.Matches).ThenBy(p => p.Name);
        int position = 1;
        foreach (var player in best.Take(RankingRows))
            TopScorers.Add(new ScorerRow(position++, player.Name, player.TeamName, player.Matches,
                ranking.IsNote ? MatchNoteText.Get(ranking.Value(player), ranking.Format) : ranking.Value(player).ToString(ranking.Format),
                player.TeamId == _team.Id ? MyTeamColor : DefaultColor, player.Player));
        HasNoScorers = TopScorers.Count == 0;
    }

    [RelayCommand(CanExecute = nameof(CanShowPrevious))]
    private void PreviousMatchday()
    {
        _matchdayIndex--;
        ShowMatchday();
    }

    [RelayCommand(CanExecute = nameof(CanShowNext))]
    private void NextMatchday()
    {
        _matchdayIndex++;
        ShowMatchday();
    }

    private bool CanShowPrevious() => _matchdayIndex > 0;
    private bool CanShowNext() => _matchdayIndex < _matchdays.Count - 1;

    /// <summary>Shows the draw of the selected cup round again.</summary>
    [RelayCommand]
    private void ShowDraw()
    {
        if (SelectedLeague?.Cup is { } cup && _matchdays[_matchdayIndex].Round is { } round) _showDraw(cup, round);
    }

    private void ShowMatchday()
    {
        Matches.Clear();
        HasMatchdays = _matchdays.Count > 0;
        if (HasMatchdays)
        {
            var (title, getRows, round) = _matchdays[_matchdayIndex];
            MatchdayTitle = title;
            CanShowDraw = round is { IsDrawn: true } && SelectedLeague?.Cup?.HasDraw(round) == true;
            foreach (var row in getRows()) Matches.Add(WithReport(row, title));
        }
        PreviousMatchdayCommand.NotifyCanExecuteChanged();
        NextMatchdayCommand.NotifyCanExecuteChanged();
    }
}
