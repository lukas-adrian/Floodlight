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

/// <summary>Shows the draw of a cup round, one team after the other. The matches are already known.</summary>
public partial class CupDrawViewModel : ViewModelBase
{
    private static readonly TimeSpan Pace = TimeSpan.FromMilliseconds(600);
    // Big rounds would take minutes otherwise
    private const int MaxSteps = 40;

    private readonly WorldSeason _world;
    private readonly CupRound _round;
    private readonly int _myTeamId;
    private readonly Action _onContinue;
    private readonly List<CupMatch> _matches;
    private readonly DispatcherTimer _timer = new() { Interval = Pace };
    private int _teamsDrawn;

    public string Title { get; }
    public string Subtitle { get; }
    // The last drawn match is on top
    private readonly List<MatchdayRow> _drawn = new();
    public PagedList<MatchdayRow> Drawn { get; } = new(18);

    [ObservableProperty] private string _ballText = string.Empty;
    [ObservableProperty] private string _hintText = string.Empty;
    [ObservableProperty] private string _hintColor = StyleTheme.SoftText;
    [ObservableProperty] private int _teamsLeft;
    [ObservableProperty] private bool _isFinished;

    public CupDrawViewModel(WorldSeason world, Cup cup, CupRound round, int myTeamId, Action onContinue)
    {
        _world = world;
        _round = round;
        _myTeamId = myTeamId;
        _onContinue = onContinue;
        // The own match comes out of the pot anywhere, not always at the same place
        _matches = round.Legs[0].ToList();
        Title = cup.Name;
        Subtitle = Tr.F($"Draw: {Tr.T(round.Name)}, {string.Join(Tr.T(" and "), round.Dates.Select(d => d.ToString("dd.MM.yyyy")))}");
        TeamsLeft = _matches.Count * 2;
        _timer.Tick += (_, _) => Next();
        _timer.Start();
    }

    /// <summary>Draws the next team, in big rounds more than one at once.</summary>
    private void Next()
    {
        int count = Math.Max(1, (int)Math.Ceiling(_matches.Count * 2.0 / MaxSteps));
        for (int i = 0; i < count && _teamsDrawn < _matches.Count * 2; i++) DrawTeam();
        if (_teamsDrawn == _matches.Count * 2) Finish();
    }

    private void DrawTeam()
    {
        var match = _matches[_teamsDrawn / 2];
        bool isHome = _teamsDrawn % 2 == 0;
        var home = _world.GetTeam(match.HomeId);
        var away = _world.GetTeam(match.AwayId);
        BallText = isHome ? home.Name : away.Name;
        string color = match.Involves(_myTeamId) ? StyleTheme.OwnRow : "Transparent";
        if (isHome) _drawn.Insert(0, new MatchdayRow(home.Name, "-", "", color, home));
        else _drawn[0] = new MatchdayRow(home.Name, "-", away.Name, color, home, away);
        Drawn.Set(_drawn);

        _teamsDrawn++;
        TeamsLeft = _matches.Count * 2 - _teamsDrawn;
        if (!isHome && match.Involves(_myTeamId)) ShowOwnMatch(match);
    }

    private void ShowOwnMatch(CupMatch match)
    {
        bool isHome = match.HomeId == _myTeamId;
        var opponent = _world.GetTeam(isHome ? match.AwayId : match.HomeId);
        string place = _round.IsNeutral ? Tr.T("on neutral ground") : _round.Dates.Count > 1
            ? isHome ? Tr.T("first at home") : Tr.T("first away") : isHome ? Tr.T("at home") : Tr.T("away");
        HintText = Tr.F($"You play against {opponent.Name} ({opponent.League.Name}), {place}.");
        HintColor = StyleTheme.Good;
    }

    private void Finish()
    {
        _timer.Stop();
        IsFinished = true;
        BallText = Tr.T("All matches are drawn");
        if (HintText == "" && _round.ByeIds.Contains(_myTeamId)) HintText = Tr.T("You have a bye in this round.");
    }

    [RelayCommand]
    private void Skip()
    {
        while (_teamsDrawn < _matches.Count * 2) DrawTeam();
        Finish();
    }

    [RelayCommand]
    private void Continue()
    {
        _timer.Stop();
        _onContinue();
    }
}
