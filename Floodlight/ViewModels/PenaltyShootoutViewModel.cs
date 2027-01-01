using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Controls;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;

namespace Floodlight.ViewModels;

/// <summary>Circle for a shot. Null = not taken yet.</summary>
public record PenaltyMark(bool? IsGoal, string PlayerName = "")
{
    public bool IsScored => IsGoal == true;
    public bool IsMissed => IsGoal == false;
    public string Symbol => IsMissed ? "✕" : "";
}

/// <summary>Penalty shootout, one shot after the other. The result is already known, it is only shown here.</summary>
public partial class PenaltyShootoutViewModel : ViewModelBase
{
    private readonly List<PenaltyShot> _shots;
    private readonly bool _isManagedTeamHome;
    private readonly Action<PenaltyShot> _onShot;
    private readonly Action _onContinue;
    private readonly Random _random = new();
    // Shots that are finished. In between the player stands at the spot
    private int _index;
    private bool _isRunUp;

    public Team HomeTeam { get; }
    public Team AwayTeam { get; }
    public ObservableCollection<PenaltyMark> HomeMarks { get; } = new();
    public ObservableCollection<PenaltyMark> AwayMarks { get; } = new();
    [ObservableProperty] private int _homeScore;
    [ObservableProperty] private int _awayScore;
    [ObservableProperty] private string _headline = Tr.T("Penalty shootout");
    [ObservableProperty] private string _detail = Tr.T("The teams stand at the halfway line, arm in arm.");
    // Colours of the headline, good or bad for the own team
    [ObservableProperty] private bool _isGood;
    [ObservableProperty] private bool _isBad;
    [ObservableProperty] private PenaltyScene? _scene;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsRunning))] private bool _isFinished;
    public bool IsRunning => !IsFinished;

    public PenaltyShootoutViewModel(Team home, Team away, List<PenaltyShot> shots, bool isManagedTeamHome, Action<PenaltyShot> onShot, Action onContinue)
    {
        (HomeTeam, AwayTeam, _shots, _isManagedTeamHome, _onShot, _onContinue) = (home, away, shots, isManagedTeamHome, onShot, onContinue);
        for (int i = 0; i < KnockoutMatch.Shots; i++)
        {
            HomeMarks.Add(new PenaltyMark(null));
            AwayMarks.Add(new PenaltyMark(null));
        }
    }

    private Team GetTeam(bool isHome) => isHome ? HomeTeam : AwayTeam;

    /// <summary>The next player goes to the spot or shoots. Returns the milliseconds until the next step, 0 at the end.</summary>
    public int Step()
    {
        if (IsFinished) return 0;
        if (_index >= _shots.Count)
        {
            Finish();
            return 0;
        }
        var shot = _shots[_index];
        if (!_isRunUp)
        {
            _isRunUp = true;
            ShowRunUp(shot);
            return 1700;
        }
        _isRunUp = false;
        _index++;
        Book(shot);
        ShowShot(shot);
        _onShot(shot);
        return 1900;
    }

    private void ShowRunUp(PenaltyShot shot)
    {
        (IsGood, IsBad, Scene) = (false, false, null);
        Headline = shot.Player.ShortName;
        int home = _shots.Take(_index).Count(s => s.IsHomeTeam), away = _index - home;
        bool IsOver(int goal) => KnockoutMatch.IsDecided(HomeScore + (shot.IsHomeTeam ? goal : 0), AwayScore + (shot.IsHomeTeam ? 0 : goal),
            home + (shot.IsHomeTeam ? 1 : 0), away + (shot.IsHomeTeam ? 0 : 1));
        string team = GetTeam(shot.IsHomeTeam).Name;
        Detail = IsOver(1) ? Tr.F($"If this one goes in, {team} has won!") : IsOver(0) ? Tr.F($"{team} has to score, otherwise it is over!") : Tr.F($"takes the penalty for {team}");
    }

    private void Book(PenaltyShot shot)
    {
        var marks = shot.IsHomeTeam ? HomeMarks : AwayMarks;
        var mark = new PenaltyMark(shot.IsGoal, shot.Player.ShortName);
        int free = marks.ToList().FindIndex(m => m.IsGoal == null);
        if (free >= 0) marks[free] = mark;
        else marks.Add(mark);
        if (!shot.IsGoal) return;
        if (shot.IsHomeTeam) HomeScore++;
        else AwayScore++;
    }

    private void ShowShot(PenaltyShot shot)
    {
        bool isOwn = shot.IsHomeTeam == _isManagedTeamHome;
        (IsGood, IsBad) = (isOwn == shot.IsGoal, isOwn != shot.IsGoal);
        // Left, or the same on the right side
        double corner = 0.06 + _random.NextDouble() * 0.24, height = 0.15 + _random.NextDouble() * 0.7;
        bool isRight = _random.Next(2) == 0, isSaved = _random.NextDouble() < 0.7;
        double Turn(double x) => isRight ? 1 - x : x;
        if (shot.IsGoal)
        {
            // Mostly into the other corner
            Scene = new PenaltyScene(Turn(corner), height, Turn(_random.NextDouble() < 0.75 ? 1 : 0.5));
            Headline = Tr.T("GOAL!!!");
            Detail = Tr.F($"{shot.Player.ShortName} scores.");
        }
        else if (isSaved)
        {
            Scene = new PenaltyScene(Turn(0.07), 0.5, Turn(0));
            Headline = Tr.T("SAVED!");
            Detail = Tr.F($"The goalkeeper stops the shot of {shot.Player.ShortName}.");
        }
        else
        {
            bool isOver = _random.Next(2) == 0;
            Scene = isOver ? new PenaltyScene(Turn(0.3), -0.13, Turn(1)) : new PenaltyScene(Turn(-0.12), 0.7, Turn(1));
            Headline = Tr.T("MISSED!");
            Detail = isOver ? Tr.F($"{shot.Player.ShortName} shoots over the bar.") : Tr.F($"{shot.Player.ShortName} shoots past the post.");
        }
    }

    private void Finish()
    {
        bool isHomeWinner = HomeScore > AwayScore;
        (IsGood, IsBad) = (isHomeWinner == _isManagedTeamHome, isHomeWinner != _isManagedTeamHome);
        Headline = Tr.F($"{GetTeam(isHomeWinner).Name} wins!");
        Detail = Tr.F($"{HomeScore} : {AwayScore} on penalties");
        IsFinished = true;
    }

    /// <summary>Books all other shots at once.</summary>
    [RelayCommand]
    private void Skip()
    {
        if (IsFinished) return;
        for (; _index < _shots.Count; _index++) Book(_shots[_index]);
        Finish();
    }

    [RelayCommand]
    private void Continue() => _onContinue();
}
