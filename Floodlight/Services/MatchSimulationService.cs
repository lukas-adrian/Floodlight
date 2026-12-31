using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.ViewModels;

namespace Floodlight.Services;

public class MatchSimulationService
{
    private readonly IMatchEngineSimple _matchEngineSimple;
    private readonly GameConfig _gameConfig;

    public MatchSimulationService()
    {
        _matchEngineSimple = new SimpleMatchEngineSimple();
        _gameConfig = GameConfig.LoadGameGeneralConfig();
    }

    /// <summary>
    /// Simulates all matches for a given match day in parallel
    /// </summary>
    /// <param name="matches">List of matches (Home, Away)</param>
    /// <param name="leagueTable">League table to update with results</param>
    /// <returns>List of match results with details</returns>
    public async Task<List<MatchResultDisplay>> SimulateMatchDayAsync(
        List<(Team Home, Team Away)> matches, 
        LeagueTable leagueTable)
    {
        // Create tasks for each match
        var simulationTasks = matches.Select(match => 
            Task.Run(() => SimulateSingleMatch(match.Home, match.Away, leagueTable))
        ).ToList();

        // Run all matches in parallel
        var results = await Task.WhenAll(simulationTasks);
        
        return results.ToList();
    }

    /// <summary>
    /// Simulates a single match and updates the league table
    /// </summary>
    private MatchResultDisplay SimulateSingleMatch(Team home, Team away, LeagueTable leagueTable)
    {
        var homeSquad = CreateMatchSquad(home);
        var awaySquad = CreateMatchSquad(away);
    
        var matchResult = _matchEngineSimple.SimulateMatch(homeSquad, awaySquad, _gameConfig);
    
        // Update league table
        leagueTable.ProcessMatch(home, away, matchResult.HomeGoals, matchResult.AwayGoals);
    
        return new MatchResultDisplay
        {
            HomeTeamId = home.Id,
            HomeTeamName = home.Name,
            AwayTeamId = away.Id,
            AwayTeamName = away.Name,
            HomeGoals = matchResult.HomeGoals,
            AwayGoals = matchResult.AwayGoals
        };
    }

    /// <summary>
    /// Creates a MatchSquad from a Team
    /// </summary>
    private MatchSquad CreateMatchSquad(Team team)
    {
        var formation = team.Formation ?? FormationLibrary.GetDefaultFormations().First();
    
        var pitchPlayers = team.Players
            .Where(p => p != null)
            .Take(11)
            .ToList();
    
        while (pitchPlayers.Count < 11)
            pitchPlayers.Add(null);
    
        return new MatchSquad
        {
            Team = team,
            Formation = formation,
            PitchPlayers = pitchPlayers,
            BenchPlayers = new List<Player>(), // Empty bench for other teams
            Tactics = TacticSettings.CreateDefault() // Default tactics for AI teams
        };
    }
    
    public MatchResultSimple SimulateMatch(MatchSquad home, MatchSquad away)
    {
        var config = GameConfig.LoadGameGeneralConfig();
        return _matchEngineSimple.SimulateMatch(home, away, config);
    }
}