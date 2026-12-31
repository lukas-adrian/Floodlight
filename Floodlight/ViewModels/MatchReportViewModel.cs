using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Resources;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public record ReportPlayerRow(string Position, string Name, string Minutes, string Note, string NoteColor);

/// <summary>Goals, cards and notes of an older match, opened with a click on the result.</summary>
public class MatchReportViewModel
{
    private readonly Func<int, string> _getName;

    public MatchReportViewModel(MatchReport report, string title, Team home, Team away, string result, string visitors, Func<int, string> getName)
    {
        _getName = getName;
        Title = title;
        HomeTeam = home;
        AwayTeam = away;
        ResultText = result;
        VisitorsText = visitors;
        HalfTimeText = Tr.F($"Half time {report.HalfTimeHome} : {report.HalfTimeAway}");
        HomeEvents = GetRows(report, true);
        AwayEvents = GetRows(report, false);
        HomePlayers = GetPlayers(report, true);
        AwayPlayers = GetPlayers(report, false);
    }

    public string Title { get; }
    public Team HomeTeam { get; }
    public Team AwayTeam { get; }
    public string ResultText { get; }
    public string HalfTimeText { get; }
    public string VisitorsText { get; }
    public List<PostMatchEventRow> HomeEvents { get; }
    public List<PostMatchEventRow> AwayEvents { get; }
    // Only for own matches
    public List<ReportPlayerRow> HomePlayers { get; }
    public List<ReportPlayerRow> AwayPlayers { get; }
    public bool HasPlayers => HomePlayers.Count > 0;

    private List<PostMatchEventRow> GetRows(MatchReport report, bool isHome) => report.Events.Where(e => e.IsHomeTeam == isHome).Select(e =>
    {
        string name = _getName(e.PlayerId);
        var (symbol, color, text) = e.Type switch
        {
            MatchEventType.Goal          => ("●", StyleTheme.Text, name + (e.IsPenalty ? Tr.T(" (penalty)") : e.SecondPlayerId != 0 ? $" ({_getName(e.SecondPlayerId)})" : "")),
            MatchEventType.OwnGoal       => ("●", StyleTheme.Text, name + Tr.T(" (own goal)")),
            MatchEventType.YellowCard    => ("■", "#F4C20D", name),
            MatchEventType.YellowRedCard => ("■", "#D32F2F", Tr.F($"{name} (second yellow)")),
            MatchEventType.RedCard       => ("■", "#D32F2F", name),
            MatchEventType.Injury        => ("✚", "#D32F2F", Tr.F($"{name} injured")),
            MatchEventType.PenaltyMissed => ("○", StyleTheme.SoftText, Tr.F($"{name} misses a penalty")),
            _                            => ("⇄", StyleTheme.Good, Tr.F($"{_getName(e.SecondPlayerId)} for {name}"))
        };
        return new PostMatchEventRow($"{e.Minute}'", symbol, color, text);
    }).ToList();

    private List<ReportPlayerRow> GetPlayers(MatchReport report, bool isHome) => (report.Players ?? []).Where(p => p.IsHomeTeam == isHome)
        .Select(p => new ReportPlayerRow(Tr.Short(p.Position), _getName(p.PlayerId), $"{p.Minutes}'", p.Note > 0 ? MatchNoteText.Get(p.Note) : "-",
            p.Note >= 7 ? StyleTheme.Good : p.Note is > 0 and < 5 ? StyleTheme.Bad : StyleTheme.Text)).ToList();
}
