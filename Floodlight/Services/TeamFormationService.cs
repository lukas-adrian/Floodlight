using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Services;

namespace Floodlight.Services;

public static class TeamFormationService
{
    private static readonly Random _random = new Random();


    public static void AutoFillFormation(MatchSquad squad)
    {
        if (squad == null) return;

        // The "Custom" placeholder has no slots and would leave the team without players
        var formations = FormationLibrary.GetDefaultFormations()
            .Where(f => f.Slots.Count > 0)
            .ToList();
        if (formations.Count == 0) return;

        // Assign random formation if not already set
        squad.Formation ??= formations[_random.Next(formations.Count)];

        // Clear existing assignments
        squad.PitchPlayers = new List<Player?>(new Player?[11]);
        squad.BenchPlayers = new List<Player?>();

        // Get all available players
        var availablePlayers = squad.Team.Players
            .Where(p => PlayerAvailability.IsAvailable(p, squad.Competition)).ToList();

        // 1. Fill goalkeeper position first
        var gkSlotIndex = squad.Formation.Slots.FindIndex(s =>
            TacticalZoneMapper.ToPosition(s.Zone) == Position.GK);

        if (gkSlotIndex >= 0 && gkSlotIndex < squad.PitchPlayers.Count)
        {
            var gkPlayer = availablePlayers.Where(p => p.Position == Position.GK).MaxBy(p => p.MainSkill);
            if (gkPlayer != null)
            {
                squad.PitchPlayers[gkSlotIndex] = gkPlayer;
                availablePlayers.Remove(gkPlayer);
            }
        }

        // 2. Fill other positions based on best match rating
        for (int i = 0; i < squad.Formation.Slots.Count && i < squad.PitchPlayers.Count; i++)
        {
            if (squad.PitchPlayers[i] != null) continue;

            var slot = squad.Formation.Slots[i];
            var targetPosition = TacticalZoneMapper.ToPosition(slot.Zone);

            var bestFit = availablePlayers
                .OrderByDescending(p => p.CalculateMatchRating(targetPosition))
                .FirstOrDefault();

            if (bestFit != null)
            {
                squad.PitchPlayers[i] = bestFit;
                availablePlayers.Remove(bestFit);
            }
        }

        // 3. Fill any remaining empty slots
        for (int i = 0; i < squad.PitchPlayers.Count; i++)
        {
            if (squad.PitchPlayers[i] == null && availablePlayers.Count > 0)
            {
                var bestPlayer = availablePlayers
                    .OrderByDescending(p => p.MainSkill)
                    .FirstOrDefault();

                if (bestPlayer != null)
                {
                    squad.PitchPlayers[i] = bestPlayer;
                    availablePlayers.Remove(bestPlayer);
                }
            }
        }

        // 4. Fill bench
        // The second goalkeeper first, otherwise a field player has to replace an injured keeper
        var secondKeeper = availablePlayers.Where(p => p.Position == Position.GK).MaxBy(p => p.MainSkill);
        squad.BenchPlayers = availablePlayers
            .OrderByDescending(p => p == secondKeeper)
            .ThenByDescending(p => p.MainSkill)
            .Take(squad.Team.League?.MaxBenchPlayers ?? 7)
            .Select(p => (Player?)p)
            .ToList();

        // Assign players to formation slots
        if (squad.Formation != null)
        {
            for (int i = 0; i < squad.Formation.Slots.Count && i < squad.PitchPlayers.Count; i++)
            {
                squad.Formation.Slots[i].AssignedPlayer = squad.PitchPlayers[i];
            }
        }
    }
}