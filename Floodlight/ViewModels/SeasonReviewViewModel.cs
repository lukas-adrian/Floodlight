using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Asks MainViewModel to open the season that has just been prepared.</summary>
public record NewSeasonMessage(Team Team);

/// <summary>One line of the review: name on the left, value on the right.</summary>
public partial class ReviewRow(string name, string value, string color) : ObservableObject
{
    public ReviewRow(string name, string value) : this(name, value, Neutral) { }

    public string Name { get; } = name;
    [ObservableProperty] private string _value = value;
    [ObservableProperty] private string _color = color;
    // This player is the next one
    [ObservableProperty] private bool _isNext;

    public static string Neutral => StyleTheme.Text;
    public static string Good => StyleTheme.Good;
    public static string Bad => StyleTheme.Bad;
}

/// <summary>A box of the review with a title.</summary>
public record ReviewSection(string Title, List<ReviewRow> Rows);

/// <summary>What happened in the summer or in the winter break. Shown instead of the lineup screen.</summary>
public partial class SeasonReviewViewModel : ViewModelBase
{
    // Time to hope before every player
    private static readonly TimeSpan Pace = TimeSpan.FromMilliseconds(900);

    private readonly Action _onContinue;
    // New strengths that are still hidden, one player after the other
    private readonly Queue<(ReviewRow Row, SkillChange Change)> _hidden;
    private readonly DispatcherTimer _timer = new() { Interval = Pace };

    public string Title { get; }
    public string Subtitle { get; }
    public string ContinueText { get; }
    public List<ReviewSection> LeftSections { get; }
    public List<ReviewSection> MiddleSections { get; }
    public List<ReviewSection> RightSections { get; }

    // Honours, only at the end of the season
    public SeasonAwardsViewModel? Awards { get; private init; }
    // The honours are shown first, then the review
    [ObservableProperty] private bool _isAwardsVisible;
    [ObservableProperty] private bool _isRevealing;

    private SeasonReviewViewModel(string title, string subtitle, string continueText, List<ReviewSection> left,
        List<ReviewSection> middle, List<ReviewSection> right, List<(ReviewRow Row, SkillChange Change)> skills, Action onContinue)
    {
        Title = title;
        Subtitle = subtitle;
        ContinueText = continueText;
        LeftSections = left;
        MiddleSections = middle;
        RightSections = right;
        _onContinue = onContinue;
        _hidden = new(skills);
        IsRevealing = skills.Count > 0;
        _timer.Tick += (_, _) => RevealNext();
    }

    /// <summary>Starts with the first player as soon as the review can be seen.</summary>
    public void Start()
    {
        if (IsAwardsVisible || _hidden.Count == 0) return;
        _hidden.Peek().Row.IsNext = true;
        _timer.Start();
    }

    private void RevealNext()
    {
        if (_hidden.TryDequeue(out var skill))
        {
            double difference = skill.Change.Difference;
            skill.Row.Value = difference == 0 ? Tr.F($"{skill.Change.After:F1}  (unchanged)")
                : $"{skill.Change.Before:F1} > {skill.Change.After:F1}  ({difference:+0.0;-0.0})";
            skill.Row.Color = difference > 0 ? ReviewRow.Good : difference < 0 ? ReviewRow.Bad : ReviewRow.Neutral;
            skill.Row.IsNext = false;
        }
        if (_hidden.TryPeek(out var next)) next.Row.IsNext = true;
        else
        {
            _timer.Stop();
            IsRevealing = false;
        }
    }

    [RelayCommand]
    private void ShowAll()
    {
        while (IsRevealing) RevealNext();
    }

    [RelayCommand]
    private void ShowReview()
    {
        IsAwardsVisible = false;
        Start();
    }

    [RelayCommand]
    private void Continue() => _onContinue();

    public static SeasonReviewViewModel ForWinter(Team team, List<SkillChange> changes, Action onContinue)
    {
        // Also those who stay the same, otherwise the list would already tell who has changed
        var known = changes.Where(c => c.Team.Id == team.Id).ToList();
        var skills = GetSkillRows(team, known.Concat(team.Players.Except(known.Select(c => c.Player))
            .Select(p => new SkillChange(p, team, p.MainSkill, p.MainSkill))));
        var rows = skills.Select(s => s.Row).ToList();
        int half = (rows.Count + 1) / 2;
        return new SeasonReviewViewModel(Tr.T("Winter break"), Tr.F($"New strength of your players - {team.Name}"), Tr.T("Continue"),
            [new ReviewSection(Tr.T("Players"), rows.Take(half).ToList())],
            [new ReviewSection(Tr.T("Players"), rows.Skip(half).ToList())],
            [], skills, onContinue);
    }

    /// <summary>league and table = where the team played, it may be in another league by now.</summary>
    public static SeasonReviewViewModel ForSeasonEnd(Team team, League league, List<LeagueTableEntry> table,
        SeasonEndReport report, Action onContinue)
    {
        int place = table.FindIndex(e => e.Team.Id == team.Id) + 1;
        var myEntry = table[place - 1];
        var myMove = report.Moves.FirstOrDefault(m => m.Team.Id == team.Id);
        string fate = place == 1 ? Tr.T("Champion! ") : "";
        if (myMove != null) fate += myMove.IsPromotion ? Tr.F($"Promoted to {myMove.To.Name}. ") : Tr.F($"Relegated to {myMove.To.Name}. ");

        var home = report.Leagues.Where(l => l.League.CountryId == league.CountryId)
            .OrderBy(l => l.League.Tier).ThenBy(l => l.League.Id).ToList();
        string Winner(Cup cup) => report.CupWinners[cup.Id].Name;
        ReviewRow CupRow(Cup cup) => new(cup.Name, Winner(cup), cup.WinnerId == team.Id ? ReviewRow.Good : ReviewRow.Neutral);
        foreach (var cup in report.Cups.Where(c => c.WinnerId == team.Id)) fate += Tr.F($"{cup.Name} winner! ");

        var left = home.Select(l => new ReviewSection(l.League.Name, GetLeagueRows(l, report))).ToList();

        var retired = report.Retired.Where(r => r.Team.Id == team.Id)
            .Select(r => report.FormerPlayers.Find(m => m.Name == r.Player.FullName && m.Born == r.Player.DateOfBirth) is { } former
                ? new ReviewRow(r.Player.FullName, Tr.F($"Retired, applies: {StaffViewModel.GetName(former.Post)}"), ReviewRow.Good)
                : new ReviewRow(r.Player.FullName, Tr.T("Retired"), ReviewRow.Bad));
        var young = report.Youth.Where(y => y.Team.Id == team.Id)
            .Select(y => new ReviewRow(y.Player.FullName, $"{Tr.Short(y.Player.Position)}, {y.Player.MainSkill:F1}", ReviewRow.Good));
        var ended = report.ContractsEnded.Select(p => new ReviewRow(p.FullName, Tr.T("Contract ended"), ReviewRow.Bad));
        var skills = GetSkillRows(team, report.SkillChanges.Where(c => report.Retired.All(r => r.Player != c.Player)));
        var middle = new List<ReviewSection>
        {
            new(Tr.T("Leaving and new players"), retired.Concat(ended).Concat(young).ToList()),
            new(Tr.T("Strength"), skills.Select(s => s.Row).ToList())
        };

        var right = new List<ReviewSection>
        {
            new(Tr.T("Cup winners"), report.Cups.Where(c => c.CountryCode == league.Country?.Code || c.CountryCode == null)
                .Select(CupRow).ToList()),
            new(Tr.T("Champions abroad"), report.Leagues
                .Where(l => l.League.Tier == 1 && l.League.CountryId != league.CountryId)
                .Select(l => new ReviewRow($"{l.League.Name} ({l.League.Country?.Code})", l.Champion.Name)).ToList()),
            new(Tr.T("Cup winners abroad"), report.Cups.Where(c => c.IsMain && c.CountryCode != null && c.CountryCode != league.Country?.Code)
                .Select(CupRow).ToList()),
            new(Tr.T("Finances"), report.Accounts.Where(a => a.Amount != 0).OrderBy(a => a.Category)
                .Select(a => new ReviewRow(FinanceViewModel.GetName(a.Category), FinanceViewModel.FormatMoney(a.Amount),
                    a.Amount < 0 ? ReviewRow.Bad : ReviewRow.Neutral))
                .Append(new ReviewRow(Tr.T("Balance"), FinanceViewModel.FormatMoney(team.TransferBudgetEur),
                    team.TransferBudgetEur < 0 ? ReviewRow.Bad : ReviewRow.Good)).ToList())
        };

        return new SeasonReviewViewModel(Tr.F($"End of the season {report.Year}/{(report.Year + 1) % 100:00}"),
            Tr.F($"{team.Name}: {fate}Place {place} with {myEntry.Points} points and {myEntry.GoalsFor}:{myEntry.GoalsAgainst} goals"),
            Tr.T("New season"), left, middle, right, skills, onContinue)
        {
            Awards = new SeasonAwardsViewModel(team, league, place, report),
            IsAwardsVisible = true
        };
    }

    private static List<ReviewRow> GetLeagueRows(FinishedLeagueSeason season, SeasonEndReport report)
    {
        var rows = new List<ReviewRow> { new(season.Champion.Name, Tr.T("Champion"), ReviewRow.Good) };
        if (season.TopScorers.FirstOrDefault() is { } scorer)
            rows.Add(new ReviewRow($"{scorer.Player.ShortName} ({scorer.Team.Name})", Tr.F($"{scorer.Goals} goals")));
        rows.AddRange(report.Moves.Where(m => m.From.Id == season.League.Id).OrderByDescending(m => m.IsPromotion)
            .Select(m => new ReviewRow(m.Team.Name, m.IsPromotion ? Tr.T("Promoted") : Tr.T("Relegated"),
                m.IsPromotion ? ReviewRow.Good : ReviewRow.Bad)));
        return rows;
    }

    // In the order of the positions, so nobody knows what comes next
    private static List<(ReviewRow Row, SkillChange Change)> GetSkillRows(Team team, IEnumerable<SkillChange> changes) => changes
        .Where(c => c.Team.Id == team.Id)
        .OrderBy(c => c.Player.Position).ThenBy(c => c.Player.ShortName)
        .Select(c => (new ReviewRow($"{Tr.Short(c.Player.Position)}  {c.Player.ShortName}", $"{c.Before:F1} > ?"), c))
        .ToList();
}
