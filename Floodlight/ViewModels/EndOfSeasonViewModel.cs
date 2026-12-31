using System.Collections.Generic;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;

namespace Floodlight.ViewModels;

public partial class EndOfSeasonViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _leagueName;

    public List<Team> PromotedTeams { get; }
    public List<Team> RelegatedTeams { get; }
    
    public ICommand StartNewSeasonCommand { get; }

    public EndOfSeasonViewModel(League league, List<Team> promoted, List<Team> relegated, ICommand startNewSeasonCommand)
    {
        _leagueName = $"{league.Name} - Season End";
        PromotedTeams = promoted;
        RelegatedTeams = relegated;
        StartNewSeasonCommand = startNewSeasonCommand;
    }
}
