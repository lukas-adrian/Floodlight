using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

/// <summary>Another club and what it is to this one.</summary>
public class TieRow(WorldEditor editor, ClubTie tie, string club, Action onChanged) : ObservableObject
{
    public ClubTie Tie => tie;
    public string Club => club;

    public Choice<TieKind>? Kind
    {
        get => TiesViewModel.Kinds.First(k => k.Value == tie.Kind);
        set
        {
            if (value == null || value.Value == tie.Kind) return;
            editor.ChangeTie(tie, value.Value, tie.Name);
            OnPropertyChanged();
            onChanged();
        }
    }

    public string Name
    {
        get => tie.Name;
        set
        {
            if ((value ?? "") == tie.Name) return;
            editor.ChangeTie(tie, tie.Kind, value ?? "");
            OnPropertyChanged();
            onChanged();
        }
    }
}

/// <summary>Derbies, rivals and friends of a club. A pair counts for both clubs.</summary>
public partial class TiesViewModel : ViewModelBase
{
    public static List<Choice<TieKind>> Kinds { get; } = Enum.GetValues<TieKind>().Select(k => new Choice<TieKind>(k, ClubTieText.Get(k))).ToList();

    private readonly WorldEditor _editor;
    private readonly Team _team;
    private readonly Action _onChanged;

    [ObservableProperty] private List<TieRow> _rows = [];
    public List<LeagueRow> Leagues { get; }
    [ObservableProperty] private LeagueRow? _league;
    [ObservableProperty] private List<TeamRow> _teams = [];
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddCommand))] private TeamRow? _team2;

    public TiesViewModel(WorldEditor editor, Team team, List<LeagueRow> leagues, Action onChanged)
    {
        (_editor, _team, Leagues, _onChanged) = (editor, team, leagues, onChanged);
        ShowRows();
        League = leagues.FirstOrDefault(l => l.League == team.League);
    }

    private void ShowRows()
    {
        var clubs = _editor.Leagues.SelectMany(l => l.Teams).ToDictionary(t => t.Id, t => t.Name);
        Rows = _editor.Ties.Where(t => t.Has(_team.Id) && clubs.ContainsKey(t.GetOther(_team.Id)))
            .Select(t => new TieRow(_editor, t, clubs[t.GetOther(_team.Id)], _onChanged)).ToList();
        ShowTeams();
    }

    partial void OnLeagueChanged(LeagueRow? value) => ShowTeams();

    // Only clubs that are not in the list yet
    private void ShowTeams() => Teams = League?.League.Teams.Where(t => t != _team && !_editor.Ties.Any(x => x.Has(_team.Id) && x.Has(t.Id)))
        .OrderBy(t => t.Name).Select(t => new TeamRow(t, t.Name)).ToList() ?? [];

    private bool CanAdd => Team2 != null;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        _editor.AddTie(_team, Team2!.Team, TieKind.Derby);
        ShowRows();
        _onChanged();
    }

    [RelayCommand]
    private void Remove(TieRow row)
    {
        _editor.RemoveTie(row.Tie);
        ShowRows();
        _onChanged();
    }
}
