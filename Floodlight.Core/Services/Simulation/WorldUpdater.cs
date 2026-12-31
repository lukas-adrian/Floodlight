using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using System.Collections.Generic;
using System.Linq;

namespace Floodlight.Core.Services.Simulation;

public class WorldUpdater
{
    private readonly GameWorld _world;
    private readonly Dictionary<string, ILeagueRules> _ruleEngines;

    public WorldUpdater(GameWorld world, IEnumerable<ILeagueRules> ruleEngines)
    {
        _world = world;
        _ruleEngines = ruleEngines.ToDictionary(r => r.RuleSetId);
    }

    public void ProcessEndOfSeason()
    {
        foreach (var country in _world.Countries)
        {
            ProcessCountry(country);
        }
    }

    private void ProcessCountry(Country country)
    {
        var allLeagues = country.Leagues.OrderBy(l => l.Tier).ToList();
        
        // Step 1: Calculate all moves without modifying the leagues yet
        var moves = new List<(Team Team, League From, League To)>();

        foreach (var league in allLeagues)
        {
            if (_ruleEngines.TryGetValue(league.RulesId, out var ruleEngine))
            {
                var result = ruleEngine.ResolveSeason(league);

                // Plan Relegations
                foreach (var team in result.RelegatedTeams)
                {
                    var leagueBelow = allLeagues.FirstOrDefault(l => l.Tier == league.Tier + 1);
                    if (leagueBelow != null)
                    {
                        moves.Add((team, league, leagueBelow));
                    }
                }

                // Plan Promotions
                foreach (var team in result.PromotedTeams)
                {
                    var leagueAbove = allLeagues.FirstOrDefault(l => l.Tier == league.Tier - 1);
                    if (leagueAbove != null)
                    {
                        moves.Add((team, league, leagueAbove));
                    }
                }
            }
        }

        // Step 2: Execute all moves
        foreach (var move in moves)
        {
            if (move.From.Teams.Contains(move.Team))
            {
                move.From.Teams.Remove(move.Team);
                move.To.Teams.Add(move.Team);
            }
        }
        
        // Step 3: Reset tables for the new season
        foreach (var league in allLeagues)
        {
            league.InitializeTable();
        }
    }
}
