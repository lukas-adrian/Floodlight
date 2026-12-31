using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Interfaces;

namespace Floodlight.Tests;

public class TestMatchStats
{
    // public static void Run100Matches(Team homeTeamIn, Team awayTeamIn)
    // {
    //     // Minimal setup: just create two teams with placeholder players
    //     // var homeTeam = new Team { Id = 103, Name = "Home Team 103" };
    //     // var awayTeam = new Team { Id = 101, Name = "Away Team 101" };
    //     //
    //     // // // Add 22 generic players per team to avoid crashes
    //     // int skillHome = 60;
    //     // int skillAway = 50;
    //     // for (int i = 0; i < 22; i++)
    //     // {
    //     //     Position pos = i switch {
    //     //         0 => Position.GK,
    //     //         1 or 2 => Position.CB,
    //     //         3 => Position.LB,
    //     //         4 => Position.RB,
    //     //         5 => Position.DM,
    //     //         6 or 7 => Position.CM,
    //     //         8 => Position.AM,
    //     //         9 or 10 => Position.ST,
    //     //         _ => Position.CM // bench
    //     //     };
    //     //     homeTeam.Players.Add(new Player { Id = 1030 + i, FullName = $"H{i}", MainSkill = skillHome, Form = 10, Position = pos });
    //     //     awayTeam.Players.Add(new Player { Id = 1010 + i, FullName = $"A{i}", MainSkill = skillAway, Form = 10, Position = pos });
    //     // }
    //     
    //     var homeTeam = homeTeamIn;
    //     var awayTeam = homeTeamIn;
    //
    //     Console.WriteLine($"Running 100 matches: {homeTeam.Name} (home) vs {awayTeam.Name} (away)");
    //
    //     var engine = new SimpleMatchEngineSimple();
    //     var config = GameConfig.LoadGameGeneralConfig();
    //
    //     var results = new List<MatchResult>();
    //
    //     for (int i = 0; i < 1000; i++)
    //     {
    //         // Clone teams to avoid form carryover
    //         var homeClone = CloneTeam(homeTeam);
    //         var awayClone = CloneTeam(awayTeam);
    //
    //         // Set default formations/players if not set
    //         EnsureTeamHasLineup(homeClone);
    //         EnsureTeamHasLineup(awayClone);
    //
    //         var result = engine.SimulateMatch(homeClone, awayClone, config, false);
    //         results.Add(result);
    //     }
    //
    //     // Aggregate statistics
    //     double avgHomePoss = results.Average(r => r.HomePossession);
    //     double avgAwayPoss = results.Average(r => r.AwayPossession);
    //     double avgHomeShots = results.Average(r => r.HomeShots);
    //     double avgAwayShots = results.Average(r => r.AwayShots);
    //     double avgHomeSOT = results.Average(r => r.HomeShotsOnTarget);
    //     double avgAwaySOT = results.Average(r => r.AwayShotsOnTarget);
    //
    //     var homeWins = results.Count(r => r.HomeGoals > r.AwayGoals);
    //     var draws = results.Count(r => r.HomeGoals == r.AwayGoals);
    //     var awayWins = results.Count(r => r.HomeGoals < r.AwayGoals);
    //
    //     var avgHomeGoals = results.Average(r => r.HomeGoals);
    //     var avgAwayGoals = results.Average(r => r.AwayGoals);
    //
    //     Console.WriteLine("\n=== 1000-Match Statistics ===");
    //     Console.WriteLine($"Home (103) Wins: {homeWins}, Draws: {draws}, Away (101) Wins: {awayWins}");
    //     Console.WriteLine($"Avg Goals: Home {avgHomeGoals:F2}, Away {avgAwayGoals:F2}");
    //     Console.WriteLine($"Avg Possession: Home {avgHomePoss:P1}, Away {avgAwayPoss:P1}");
    //     Console.WriteLine($"Avg Shots: Home {avgHomeShots:F1}, Away {avgAwayShots:F1}");
    //     Console.WriteLine($"Avg Shots on Target: Home {avgHomeSOT:F1}, Away {avgAwaySOT:F1}");
    //
    //     // Optional: save raw results
    //     var json = JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
    //     File.WriteAllText("match_results_100.json", json);
    //     Console.WriteLine("\nRaw results saved to match_results_100.json");
    // }

    private static Team CloneTeam(Team original)
    {
        // Simple shallow clone for simulation purposes
        var json = JsonSerializer.Serialize(original);
        return JsonSerializer.Deserialize<Team>(json)!;
    }

    private static void EnsureTeamHasLineup(Team team)
    {
        if (team.Formation?.Slots?.Any() != true)
        {
            team.Formation = FormationLibrary.GetDefaultFormations().First();
        }

        var bestPlayers = team.Players.OrderByDescending(p => p.MainSkill).Take(11).ToList();
        for (int i = 0; i < bestPlayers.Count && i < team.Formation.Slots.Count; i++)
        {
            team.Formation.Slots[i].AssignedPlayer = bestPlayers[i];
        }
    }
}
