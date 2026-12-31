using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using System.Linq;
using System.Collections.Generic;

namespace Floodlight.Core.Services.Simulation;

public class SeasonSimulator
{
    private readonly GameWorld _world;
    private readonly IMatchEngine _matchEngine;
    private readonly ConfigService _configService;
    private readonly Dictionary<string, ILeagueRules> _ruleEngines;

    private Dictionary<League, List<MatchFixture>> _schedules = new();
    private int _currentMatchDay = 1;

    public SeasonSimulator(GameWorld world, IMatchEngine matchEngine, ConfigService configService, IEnumerable<ILeagueRules> ruleEngines)
    {
        _world = world;
        _matchEngine = matchEngine;
        _configService = configService;
        _ruleEngines = ruleEngines.ToDictionary(r => r.RuleSetId);
        
        GenerateAllSchedules();
    }

    private void GenerateAllSchedules()
    {
        _schedules.Clear();
        foreach (var league in _world.Countries.SelectMany(c => c.Leagues))
        {
            if (_ruleEngines.TryGetValue(league.RulesId, out var ruleEngine))
            {
                _schedules[league] = ruleEngine.GenerateFixtures(league);
                league.InitializeTable();
            }
        }
    }

    public void StartNewSeason()
    {
        _currentMatchDay = 1;
        GenerateAllSchedules();
    }

    public void SimulateNextMatchDay()
    {
        foreach (var league in _schedules.Keys)
        {
            var fixturesForDay = _schedules[league].Where(f => f.MatchDay == _currentMatchDay && !f.IsPlayed);
            var country = _world.Countries.First(c => c.Leagues.Contains(league));
            var config = _configService.GetConfigForLeague(country.Code, league.Tier);

            foreach (var fixture in fixturesForDay)
            {
                var result = _matchEngine.SimulateMatch(fixture.Home, fixture.Away, config);
                league.Table.ProcessMatch(fixture.Home, fixture.Away, result.HomeGoals, result.AwayGoals);
                fixture.IsPlayed = true;
            }
        }
        _currentMatchDay++;
    }

    public void SimulateFullSeason()
    {
        if (!_schedules.Any()) return;

        int totalMatchDays = _schedules.Values.Max(s => s.Any() ? s.Max(f => f.MatchDay) : 0);
        for (int i = _currentMatchDay; i <= totalMatchDays; i++)
        {
            SimulateNextMatchDay();
        }
    }
}
