using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Services;

public class FixtureService
{
    private List<(Team Home, Team Away)[]> _fixtures = new();
    private List<(Team Home, Team Away, DateTime Date)> _allMatchesWithDates = new();
    private List<DateTime> _matchDates = new();
    
    /// <summary>savedFixtures = fixtures of a loaded game, null draws new ones.</summary>
    public FixtureService(League league, List<(Team Home, Team Away)[]>? savedFixtures = null)
    {
        _fixtures = savedFixtures
            ?? FixtureGenerator.Generate(league.Teams, league.Rules?.RoundsPerSeason ?? 2, Random.Shared);
    }

    /// <summary>
    /// Get all matches for a specific round index
    /// </summary>
    public (Team Home, Team Away)[] GetMatchesForRound(int roundIndex)
    {
        if (roundIndex >= 0 && roundIndex < _fixtures.Count)
            return _fixtures[roundIndex];
        return Array.Empty<(Team Home, Team Away)>();
    }
    
    public void AssignDates(List<DateTime> matchDates)
    {
        _matchDates = matchDates;
        _allMatchesWithDates.Clear();
        var allFixtures = GetAllFixtures(); // returns List<(Team, Team)[]>
        
        for (int i = 0; i < allFixtures.Count && i < matchDates.Count; i++)
        {
            var round = allFixtures[i];
            var date = matchDates[i];
            
            foreach (var match in round)
            {
                _allMatchesWithDates.Add((match.Home, match.Away, date));
            }
        }
    }
    
    public List<(Team Home, Team Away, DateTime Date)> GetAllMatchesWithDates()
    {
        return _allMatchesWithDates;
    }
    
    /// <summary>Matchday on this date, starting at 1. 0 if nobody plays.</summary>
    public int GetMatchday(DateTime date) => _matchDates.FindIndex(d => d.Date == date.Date) + 1;

    public List<(Team Home, Team Away)> GetMatchesForDate(DateTime date)
    {
        return _allMatchesWithDates
            .Where(m => m.Date.Date == date.Date)
            .Select(m => (m.Home, m.Away))
            .ToList();
    }
    

    /// <summary>
    /// Get the round index for a given match date
    /// </summary>
    public int GetRoundIndexForDate(DateTime date, CalendarViewModel calendar)
    {
        // Find which round this date corresponds to by checking your team's match
        foreach (var month in calendar.Months)
        {
            var day = month.Days.FirstOrDefault(d => d.Date.Date == date.Date);
            if (day?.NextMatch != null)
            {
                // Find which round this match belongs to
                for (int i = 0; i < _fixtures.Count; i++)
                {
                    if (_fixtures[i].Contains(day.NextMatch.Value))
                        return i;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// Get all matches for a specific date
    /// </summary>
    public List<(Team Home, Team Away)> GetAllMatchesForDate(DateTime date, CalendarViewModel calendar)
    {
        var result = new List<(Team Home, Team Away)>();

        int roundIndex = GetRoundIndexForDate(date, calendar);
        if (roundIndex >= 0)
        {
            result.AddRange(_fixtures[roundIndex]);
        }

        return result;
    }

    public List<(Team Home, Team Away)[]> GetAllFixtures()
    {
        return _fixtures;
    }
}
