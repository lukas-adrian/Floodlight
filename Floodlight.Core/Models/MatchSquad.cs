using System.Collections.Generic;

namespace Floodlight.Core.Models;

public class MatchSquad
{
    public Team Team { get; set; }
    public Formation Formation { get; set; }
    public TacticSettings Tactics { get; set; }
    public List<Player> PitchPlayers { get; set; }
    public List<Player> BenchPlayers { get; set; }
    // Decides who is banned
    public Competition Competition { get; set; } = Competition.League;
    // Only of the home team: more than 1 on a bad pitch
    public double InjuryFactor { get; set; } = 1.0;
    // Only of the home team, null = the match has no referee with a name
    public MatchReferee? Referee { get; set; }
    // Talk and bonus before the match, 1.0 = none
    public double Morale { get; set; } = 1.0;
    // Null for computer clubs, then the best player does it
    public TeamRoles? Roles { get; set; }
    // Null for computer clubs, they have rehearsed nothing special
    public TeamDrill? Drill { get; set; }
}