using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Asks MainViewModel to open the season that has just been prepared.</summary>
public record NewSeasonMessage(Team Team);

/// <summary>One line of the review: name on the left, value on the right.</summary>
public record ReviewRow(string Name, string Value, string Color)
{
    public ReviewRow(string name, string value) : this(name, value, Neutral) { }

    public static string Neutral => StyleTheme.Text;
    public static string Good => StyleTheme.Good;
    public static string Bad => StyleTheme.Bad;
}

/// <summary>A box of the review with a title.</summary>
public record ReviewSection(string Title, List<ReviewRow> Rows);

/// <summary>What happened in the summer or in the winter break. Shown instead of the lineup screen.</summary>
public partial class SeasonReviewViewModel : ViewModelBase
{
    private readonly Action _onContinue;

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

    private SeasonReviewViewModel(string title, string subtitle, string continueText, List<ReviewSection> left,
        List<ReviewSection> middle, List<ReviewSection> right, Action onContinue)
    {
        Title = title;
        Subtitle = subtitle;
        ContinueText = continueText;
        LeftSections = left;
        MiddleSections = middle;
        RightSections = right;
        _onContinue = onContinue;
    }

    [RelayCommand]
    private void ShowReview() => IsAwardsVisible = false;

    [RelayCommand]
    private void Continue() => _onContinue();

    public static SeasonReviewViewModel ForWinter(Team team, List<SkillChange> changes, Action onContinue)
    {
        var rows = GetSkillRows(team, changes);
        int half = (rows.Count + 1) / 2;
        return new SeasonReviewViewModel(Tr.T("Winter break"), Tr.F($"New strength of your players - {team.Name}"), Tr.T("Continue"),
            [new ReviewSection(Tr.T("Players"), rows.Take(half).ToList())],
            [new ReviewSection(Tr.T("Players"), rows.Skip(half).ToList())],
            [], onContinue);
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
        var middle = new List<ReviewSection>
        {
            new(Tr.T("Leaving and new players"), retired.Concat(ended).Concat(young).ToList()),
            new(Tr.T("Strength"), GetSkillRows(team, report.SkillChanges
                .Where(c => report.Retired.All(r => r.Player != c.Player)).ToList()))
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
            Tr.T("New season"), left, middle, right, onContinue)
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

    private static List<ReviewRow> GetSkillRows(Team team, List<SkillChange> changes) => changes
        .Where(c => c.Team.Id == team.Id)
        .OrderByDescending(c => c.Difference)
        .Select(c => new ReviewRow(c.Player.ShortName, $"{c.Before:F1} > {c.After:F1}  ({c.Difference:+0.0;-0.0})",
            c.Difference > 0 ? ReviewRow.Good : ReviewRow.Bad))
        .ToList();
}
