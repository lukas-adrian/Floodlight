using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;
using System.Collections.ObjectModel;

namespace Floodlight.ViewModels;

public partial class TeamViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _teamName;

    [ObservableProperty]
    private string _formationName;

    [ObservableProperty]
    private string _tacticName;

    public ObservableCollection<Player> Players { get; } = new();

    public TeamViewModel(Team team)
    {
        _teamName = team.Name;
        _formationName = team.Formation.Name;
        _tacticName = team.Tactic.Name;

        foreach (var player in team.Players)
        {
            Players.Add(player);
        }
    }
}
