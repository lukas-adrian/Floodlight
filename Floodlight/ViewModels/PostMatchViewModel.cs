using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using Avalonia.Layout;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public partial class PostMatchPlayerRow : ObservableObject
{
    public string Name { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int YellowCards { get; set; }
    public bool RedCard { get; set; }
    // 0 = too short on the pitch for a note
    public float Rating { get; set; }
    public string RatingText => Rating > 0 ? MatchNoteText.Get(Rating) : "-";
    public string RatingColor => Rating >= 7 ? StyleTheme.Good : Rating is > 0 and < 5 ? StyleTheme.Bad : StyleTheme.Text;
    public bool IsHomeTeam { get; set; }
    // For the context menu
    public Player? Player { get; set; }
    public int Minutes { get; set; }
    // An empty cell is easier to read than a zero
    public string GoalsText => Goals > 0 ? Goals.ToString() : "";
    public string AssistsText => Assists > 0 ? Assists.ToString() : "";
    // Red replaces yellow, transparent = no card
    public string CardColor => RedCard ? "#D32F2F" : YellowCards > 0 ? "#F4C20D" : "Transparent";
    // Best note of the match
    public string RowColor { get; set; } = "Transparent";
}

/// <summary>Card, injury, substitution or missed penalty.</summary>
public record PostMatchEventRow(string Minute, string Symbol, string Color, string Text);

/// <summary>Visitors and weather, and the money that this match brings or costs.</summary>
public record MatchMoneyReport(List<DetailRow> Facts, List<(string Name, double Amount)> Items);

public record MatchMoneyRow(string Name, string Amount, string Color);

public class LeagueTableEntryRow
{
    public int Position { get; set; }
    public string TeamName { get; set; } = string.Empty;
    // For the crest
    public Team? Team { get; set; }
    public int Played { get; set; }
    public int Wins { get; set; }
    public int Draws { get; set; }
    public int Losses { get; set; }
    public int Points { get; set; }
    public int GoalsFor { get; set; }
    public int GoalsAgainst { get; set; }
    public int GoalDifference { get; set; }
    // The own team is highlighted
    public string RowColor { get; set; } = "Transparent";

    // Line below the championship round
    public Avalonia.Thickness Separator { get; set; }

    public string GoalsText => $"{GoalsFor}:{GoalsAgainst}";
    public string GoalDifferenceText => GoalDifference > 0 ? $"+{GoalDifference}" : GoalDifference.ToString();

    /// <summary>Rows in table order, used on the result screen and in the statistics.</summary>
    public static IEnumerable<LeagueTableEntryRow> Build(League league, int? myTeamId) =>
        Build(league.Table.GetSortedEntries(), myTeamId);

    /// <summary>For the sorted table of an older season.</summary>
    public static IEnumerable<LeagueTableEntryRow> Build(IEnumerable<LeagueTableEntry> entries, int? myTeamId)
    {
        var table = entries.ToList();
        return table.Select((entry, index) => new LeagueTableEntryRow
        {
            Separator      = GetSeparator(table, index),
            Position       = index + 1,
            TeamName       = entry.Deduction > 0 ? $"{entry.Team.Name} (-{entry.Deduction})" : entry.Team.Name,
            Team           = entry.Team,
            Played         = entry.Played,
            Wins           = entry.Won,
            Draws          = entry.Drawn,
            Losses         = entry.Lost,
            Points         = entry.Points,
            GoalsFor       = entry.GoalsFor,
            GoalsAgainst   = entry.GoalsAgainst,
            GoalDifference = entry.GoalDifference,
            RowColor       = entry.Team.Id == myTeamId ? StyleTheme.OwnRow : "Transparent"
        });
    }

    /// <summary>The teams above and below this line do not play against each other any more.</summary>
    public static Avalonia.Thickness GetSeparator(IReadOnlyList<LeagueTableEntry> table, int index) =>
        index + 1 < table.Count && !table[index].IsInLowerGroup && table[index + 1].IsInLowerGroup ? new(0, 0, 0, 2) : default;
}

public partial class PostMatchViewModel : ViewModelBase
{
    // Match result
    public Team HomeTeam { get; }
    public Team AwayTeam { get; }
    public string HomeTeamName { get; }
    public string AwayTeamName { get; }
    public int HomeGoals { get; }
    public int AwayGoals { get; }
    // Extra time or penalties, empty for a normal match
    public string ResultNote { get; }
    // Happy or sad with the own team
    public MascotViewModel Mascot { get; } = new();
    // Face of the manager, happy after a win and angry after a defeat. Null = none chosen
    public Avalonia.Media.Imaging.Bitmap? ManagerPicture { get; private set; }
    private Floodlight.Services.ManagerMood _mood;
    // The manager stands next to the own club, the mascot on the other side
    public int ManagerColumn { get; private set; }
    public HorizontalAlignment ManagerSide => ManagerColumn == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    public int MascotColumn => ManagerPicture == null ? 0 : 2 - ManagerColumn;
    public HorizontalAlignment MascotSide => MascotColumn == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;

    public void ShowManager(string? picture)
    {
        ManagerPicture = Floodlight.Services.ManagerPictures.Get(picture, _mood);
        OnPropertyChanged(nameof(ManagerPicture));
        OnPropertyChanged(nameof(MascotColumn));
        OnPropertyChanged(nameof(MascotSide));
    }

    public string HalfTimeText { get; }
    public string HomeScorers { get; }
    public string AwayScorers { get; }

    public List<MatchStatRow> Statistics { get; }
    public List<PostMatchEventRow> HomeEvents { get; }
    public List<PostMatchEventRow> AwayEvents { get; }
    public string BestPlayerText { get; } = "";

    // Visitors and money
    public List<DetailRow> Facts { get; private set; } = new();
    public List<MatchMoneyRow> Money { get; private set; } = new();
    public string MoneyTotal { get; private set; } = "";
    public string MoneyTotalColor { get; private set; } = Good;
    public bool HasMoney => Money.Count > 0;

    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;

    // Players
    public ObservableCollection<PostMatchPlayerRow> HomePlayers { get; } = new();
    public ObservableCollection<PostMatchPlayerRow> AwayPlayers { get; } = new();

    // League table
    public ObservableCollection<LeagueTableEntryRow> LeagueTable { get; } = new();

    // Results of the round, shown instead of the table after a cup match
    public string TableTitle { get; } = Tr.T("League table");
    public bool IsCupMatch { get; }
    public List<MatchdayRow> CupResults { get; } = new();

    // Next matchday of the own league, next to the table
    public string NextTitle { get; private set; } = "";
    public List<MatchdayRow> NextMatches { get; private set; } = new();
    public bool HasNextMatches => NextMatches.Count > 0;

    // View state
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowingReport))]
    private bool _isShowingTable;
    public bool IsShowingReport => !IsShowingTable;
    private bool _isDone;

    public Func<Task>? OnContinue { get; set; }

    public PostMatchViewModel(LiveMatchState state, CupFixture fixture, WorldSeason world, int myTeamId)
        : this(state, world.GetTeam(myTeamId).League, myTeamId)
    {
        IsCupMatch = true;
        TableTitle = fixture.Title;
        CupResults = MatchdayRow.Build(world, fixture.Round, fixture.Leg, myTeamId);
    }

    public PostMatchViewModel(LiveMatchState state, League league, int? myTeamId = null)
    {
        ResultNote = state.HomePenalties.HasValue ? Tr.F($"{state.HomePenalties} : {state.AwayPenalties} on penalties")
            : state.IsExtraTime ? Tr.T("after extra time") : "";
        HomeTeam = state.Home.Team;
        AwayTeam = state.Away.Team;
        HomeTeamName = state.Home.Team.Name;
        AwayTeamName = state.Away.Team.Name;
        HomeGoals = state.HomeGoals;
        AwayGoals = state.AwayGoals;
        if (myTeamId != null)
        {
            int lead = state.HomePenalties is { } penalties ? penalties - (state.AwayPenalties ?? 0) : HomeGoals - AwayGoals;
            if (HomeTeam.Id != myTeamId) lead = -lead;
            _mood = lead > 0 ? Floodlight.Services.ManagerMood.Happy : lead < 0 ? Floodlight.Services.ManagerMood.Angry : Floodlight.Services.ManagerMood.Usual;
            ManagerColumn = HomeTeam.Id == myTeamId ? 0 : 2;
            Mascot.Show(lead > 0 ? "WIN" : lead < 0 ? "LOSS" : "DRAW");
        }
        var goals = state.Events.Where(e => e.Type is MatchEventType.Goal or MatchEventType.OwnGoal).OrderBy(e => e.Minute).ToList();
        HalfTimeText = Tr.F($"Half time {goals.Count(g => g.IsHomeTeam && g.Minute <= 45)} : {goals.Count(g => !g.IsHomeTeam && g.Minute <= 45)}");
        HomeScorers = GetScorers(goals.Where(g => g.IsHomeTeam));
        AwayScorers = GetScorers(goals.Where(g => !g.IsHomeTeam));
        Statistics = MatchTeamViewModel.GetStatistics(state);
        if (state.Referee is { } referee)
            RefereeText = state.Mistakes.Count == 0 ? Tr.F($"Referee {referee.Referee.Name}: no mistakes")
                : Tr.F($"Referee {referee.Referee.Name}, mistakes: {state.Mistakes.Count}");
        HomeEvents = GetEvents(state, true);
        AwayEvents = GetEvents(state, false);

        BuildPlayerRows(state, state.Home, true);
        BuildPlayerRows(state, state.Away, false);
        if (HomePlayers.Concat(AwayPlayers).MaxBy(p => p.Rating) is { Rating: > 0 } best)
        {
            best.RowColor = StyleTheme.StarRow;
            BestPlayerText = Tr.F($"{best.Name} ({(best.IsHomeTeam ? HomeTeamName : AwayTeamName)}), note {best.RatingText}");
        }

        foreach (var row in LeagueTableEntryRow.Build(league, myTeamId))
            LeagueTable.Add(row);
    }

    // Empty without a referee
    public string RefereeText { get; } = "";

    internal static string GetScorers(IEnumerable<MatchEvent> goals) => string.Join(", ", goals.Select(g =>
        $"{g.Minute}' {g.MainPlayer?.ShortName}"
        + (g.Type == MatchEventType.OwnGoal ? Tr.T(" (own goal)") : g.IsPenalty ? Tr.T(" (penalty)") : g.SecondaryPlayer is { } helper ? $" ({helper.ShortName})" : "")));

    private static List<PostMatchEventRow> GetEvents(LiveMatchState state, bool isHome)
    {
        var rows = new List<PostMatchEventRow>();
        foreach (var ev in state.Events.Where(e => e.IsHomeTeam == isHome).OrderBy(e => e.Minute))
        {
            string name = ev.MainPlayer?.ShortName ?? "";
            (string Symbol, string Color, string Text)? row = ev.Type switch
            {
                MatchEventType.YellowCard    => ("■", "#F4C20D", name),
                MatchEventType.YellowRedCard => ("■", "#D32F2F", Tr.F($"{name} (second yellow)")),
                MatchEventType.RedCard       => ("■", "#D32F2F", name),
                MatchEventType.Injury        => ("✚", "#D32F2F", Tr.F($"{name} injured")),
                MatchEventType.GoalCancelled => ("⚑", StyleTheme.SoftText, Tr.F($"{name}: goal did not count")),
                MatchEventType.PenaltyMissed => ("○", StyleTheme.SoftText, Tr.F($"{name} misses a penalty")),
                MatchEventType.Substitution  => ("⇄", StyleTheme.Good, Tr.F($"{ev.PlayerIn?.ShortName} for {name}")),
                _                            => null
            };
            if (row is { } r) rows.Add(new PostMatchEventRow($"{ev.Minute}'", r.Symbol, r.Color, r.Text));
        }
        // Next to the team that had the advantage
        rows.AddRange(state.Mistakes.Where(m => m.IsForHome == isHome).Select(m => new PostMatchEventRow($"{m.Minute}'", "⚠", StyleTheme.Warn, m.Text)));
        return rows;
    }

    public void SetMoney(MatchMoneyReport report)
    {
        Facts = report.Facts;
        Money = report.Items.Select(i => new MatchMoneyRow(i.Name, FinanceViewModel.FormatMoney((long)i.Amount), i.Amount < 0 ? Bad : Good)).ToList();
        double total = report.Items.Sum(i => i.Amount);
        MoneyTotal = FinanceViewModel.FormatMoney((long)total);
        MoneyTotalColor = total < 0 ? Bad : Good;
    }

    private void BuildPlayerRows(LiveMatchState state, SquadMatchState squad, bool isHome)
    {
        var target = isHome ? HomePlayers : AwayPlayers;
        var allSlots = squad.PitchPlayers.Concat(squad.BenchPlayers);

        foreach (var slot in allSlots)
        {
            if (slot.MinutesPlayed == 0) continue;

            float rating = MatchNoteCalculator.HasNote(slot) ? (float)MatchNoteCalculator.Calculate(state, squad, slot) : 0;
            target.Add(new PostMatchPlayerRow
            {
                Name        = slot.Player.ShortName,
                Position    = Tr.Short(slot.AssignedPosition),
                Goals       = slot.Goals,
                Assists     = slot.Assists,
                YellowCards = slot.YellowCards,
                RedCard     = slot.RedCard,
                Rating      = rating,
                IsHomeTeam  = isHome,
                Player      = slot.Player,
                Minutes     = slot.MinutesPlayed
            });
        }
    }

    /// <summary>Empty after the last matchday.</summary>
    public void SetNextMatchday(LeagueSeason season, int myTeamId)
    {
        if (season.GetNextMatchday() is not { } matchday) return;
        NextTitle = Tr.F($"Next matchday: {matchday} - {season.Dates[matchday - 1].ToString("ddd, dd.MM.yyyy", Strings.Culture ?? System.Globalization.CultureInfo.CurrentUICulture)}");
        var places = season.League.Table.GetSortedEntries().Select((e, i) => (e.Team.Id, Place: i + 1)).ToDictionary(e => e.Id, e => e.Place);
        NextMatches = season.Fixtures[matchday - 1].Select(m => new MatchdayRow(m.Home.Name, $"{places[m.Home.Id]}. - {places[m.Away.Id]}.", m.Away.Name,
            m.Home.Id == myTeamId || m.Away.Id == myTeamId ? StyleTheme.OwnRow : "Transparent", m.Home, m.Away)).ToList();
    }

    [RelayCommand]
    private async Task Continue()
    {
        if (IsShowingReport)
        {
            IsShowingTable = true;
            return;
        }
        // The week must not go on twice
        if (_isDone || OnContinue == null) return;
        _isDone = true;
        await OnContinue();
    }
}
