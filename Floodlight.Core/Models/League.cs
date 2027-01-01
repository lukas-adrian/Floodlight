using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Floodlight.Core.Models;

public class League
{
    public int Id { get; set; }
    public string Name { get; set; }
    
    public int? CountryId { get; set; }
    
    public int Tier { get; set; }
    
    [NotMapped]
    public LeagueTable Table { get; set; } = new();
    
    public string? RulesId { get; set; }
    
    [NotMapped]
    public LeagueRules? Rules { get; set; }
    
    // Only for leagues with a championship round
    [NotMapped]
    public LeagueSplit? Split { get; set; }

    // Only for leagues with other numbers than the usual ones
    [NotMapped]
    public LeagueSubstitutions? Substitutions { get; set; }

    // Only for leagues in the background
    [NotMapped]
    public SideLeague? Side { get; set; }

    /// <summary>Matchdays before the league is divided, or of the whole season. With an odd number somebody always has no match.</summary>
    [NotMapped]
    public int RegularMatchdays => (Rules?.RoundsPerSeason ?? 2) * (Teams.Count - 1 + Teams.Count % 2);

    /// <summary>Matchdays of the championship round and the relegation round.</summary>
    [NotMapped]
    public int SplitMatchdays
    {
        get
        {
            if (Split == null || Split.GroupSize < 2 || Teams.Count - Split.GroupSize < 2) return 0;
            int biggest = Math.Max(Split.GroupSize, Teams.Count - Split.GroupSize);
            return Split.Rounds * (biggest - 1 + biggest % 2);
        }
    }

    public Country Country { get; set; }
    public List<Team> Teams { get; set; } = new();
    
    [NotMapped]
    public int RelegationSpots => Rules?.RelegationSpots ?? 0;

    [NotMapped]
    public int MaxPlayersPerTeam => 99; // Not in Rules yet? Defaulting.

    [NotMapped]
    public int MaxBenchPlayers => Rules?.MaxBenchPlayers ?? 7;

    [NotMapped]
    public int MaxU21Players => 0; // Not in Rules yet?

    [NotMapped]
    public int PlayersOnField => 11; // Standard
    
    public void InitializeTable()
    {
        Table = SplitMatchdays == 0
            ? new LeagueTable(Teams)
            : new LeagueTable(Teams, Split, (Rules?.RoundsPerSeason ?? 2) * (Teams.Count - 1));
    }
}
