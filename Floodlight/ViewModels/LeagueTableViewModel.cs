using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;

namespace Floodlight.ViewModels;

public partial class LeagueTableViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _leagueName = string.Empty;

    public ObservableCollection<TableEntryViewModel> Entries { get; } = new();

    public LeagueTableViewModel(League league)
    {
        LeagueName = league.Name;
        Update(league);
    }

    public void Update(League league)
    {
        Entries.Clear();
        int rank = 1;
        foreach (var entry in league.Table.Entries)
        {
            Entries.Add(new TableEntryViewModel(rank++, entry));
        }
    }
}

public class TableEntryViewModel
{
    public int Rank { get; }
    public string TeamName { get; }
    public double BaseStrength { get; } // Added this property
    public int Played { get; }
    public int Won { get; }
    public int Drawn { get; }
    public int Lost { get; }
    public int GoalsFor { get; }
    public int GoalsAgainst { get; }
    public int GoalDifference { get; }
    public int Points { get; }

    public TableEntryViewModel(int rank, TableEntry entry)
    {
        Rank = rank;
        TeamName = entry.Team.Name;
        BaseStrength = entry.Team.BaseStrength; // Populate the new property
        Played = entry.Played;
        Won = entry.Won;
        Drawn = entry.Drawn;
        Lost = entry.Lost;
        GoalsFor = entry.GoalsFor;
        GoalsAgainst = entry.GoalsAgainst;
        GoalDifference = entry.GoalDifference;
        Points = entry.Points;
    }
}
