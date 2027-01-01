using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using Floodlight.Core.Services;

namespace Floodlight.Core.Models;

public class Team
{
    public int Id { get; set; }
    public string Name { get; set; }
    
    // FIX: Foreign keys must be nullable to handle missing data
    public int? LeagueId { get; set; }
    public int? NationalityId { get; set; }
    public int? CoachId { get; set; }
    
    public string HomeStadium { get; set; }
    public int? RivalTeamId { get; set; }
    
    public int InternationalPrestige { get; set; }
    public int DomesticPrestige { get; set; }
    
    public long TransferBudgetEur { get; set; }
    public long ClubWorthEur { get; set; }
    
    public float StartingXiAverageAge { get; set; }
    public float WholeTeamAverageAge { get; set; }
    
    // Tactical Settings
    public string DefensiveStyle { get; set; }
    public string OffensiveStyle { get; set; }
    
    public TacticSettings Tactic { get; set; } = new();
    
    // Navigation Properties
    public League League { get; set; }
    public Coach Coach { get; set; }
    public List<Player> Players { get; set; } = new();
    
    public Formation? Formation { get; set; }

    // Changes of the editor, null = the usual values
    [NotMapped] public ClubSetup? Setup { get; set; }
    // Only for a second team: id of the first team, see reserve_teams.json
    [NotMapped] public int? FirstTeamId { get; set; }
    // Good name after the last seasons on the scale of the strength, 0 = no season yet, see ClubReputation
    [NotMapped] public double Reputation { get; set; }
    // Visitors this club would have in the first division, 0 = not estimated yet, see FanBase
    [NotMapped] public double FanBase { get; set; }
    // Only the managed team: a nice clubhouse impresses players, see GroundsManager
    [NotMapped] public double GroundsAttraction { get; set; }
    // Percent more progress and fewer injuries in the training, and trust of the board per match
    [NotMapped] public double GroundsTraining { get; set; }
    [NotMapped] public double GroundsSafety { get; set; }
    [NotMapped] public double GroundsTrust { get; set; }
    // Of the association in the running season, see LicenceService
    [NotMapped] public int PointsDeduction { get; set; }

}
