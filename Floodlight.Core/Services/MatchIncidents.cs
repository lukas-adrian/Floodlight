using Floodlight.Core.Resources;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Player who can get a card or an injury.</summary>
public record IncidentCandidate(Player Player, Position Position, bool IsBooked, double Fatigue = 0.5);

/// <summary>Cards and injuries of a match, the same for the live match and the simulated ones.</summary>
public static class MatchIncidents
{
    // Per team and match
    private const double YellowCards = 1.9;
    private const double RedCards = 0.04;
    private const double Injuries = 0.15;

    // Strength of the others for every missing player
    public const double ShortHandedFactor = 0.92;

    // Name, chance, shortest and longest break in days
    private static readonly (string Name, double Chance, int Min, int Max)[] InjuryTypes =
    [
        ("knock", 0.45, 3, 8), ("muscle pull", 0.25, 10, 21), ("sprain", 0.15, 14, 35),
        ("concussion", 0.05, 7, 12), ("fracture", 0.07, 45, 90), ("torn knee ligament", 0.03, 120, 210)
    ];

    /// <summary>Strength of a team that is not complete any more.</summary>
    public static double GetTeamFactor(int playersOnPitch) =>
        Math.Pow(ShortHandedFactor, Math.Max(0, 11 - playersOnPitch));

    /// <summary>
    /// Called once per team and minute. The players are only read if something happens.
    /// </summary>
    public static MatchIncident? Roll(int minute, bool isHomeTeam, TacticSettings tactics, TacticSettings opponent,
        Func<List<IncidentCandidate>> getPlayers,
        double injuryFactor = 1.0, double cardFactor = 1.0)
    {
        double cards = TacticEffects.GetCardFactor(tactics) * cardFactor;
        double yellow = YellowCards * (tactics.Pressing ? 1.2 : 1.0) * cards / 90;
        double red = RedCards * cards / 90;
        injuryFactor *= TacticEffects.GetInjuryFactor(tactics, opponent);
        double roll = Random.Shared.NextDouble();
        if (roll > yellow + red + Injuries * injuryFactor / 90) return null;

        var players = getPlayers();
        if (roll > yellow + red)
        {
            var injured = Pick(players, p => 1.0 + p.Fatigue);
            if (injured == null) return null;
            var (name, days) = RollInjury();
            return new MatchIncident(minute, MatchEventType.Injury, isHomeTeam, injured.Player, days,
                Tr.F($"{injured.Player.ShortName} is injured ({Tr.T(name)}, about {days} days)."));
        }

        if (roll > yellow)
        {
            var sinner = Pick(players, GetCardWeight);
            return sinner == null ? null : new MatchIncident(minute, MatchEventType.RedCard, isHomeTeam, sinner.Player,
                Random.Shared.Next(2, 5), Tr.F($"Red card for {sinner.Player.ShortName}!"));
        }

        // Who is already booked takes more care
        var booked = Pick(players, p => GetCardWeight(p) * (p.IsBooked ? 0.35 : 1.0));
        if (booked == null) return null;
        return booked.IsBooked
            ? new MatchIncident(minute, MatchEventType.YellowRedCard, isHomeTeam, booked.Player, 1,
                Tr.F($"Second yellow card, {booked.Player.ShortName} is sent off!"))
            : new MatchIncident(minute, MatchEventType.YellowCard, isHomeTeam, booked.Player, 0,
                Tr.F($"Yellow card for {booked.Player.ShortName}."));
    }

    /// <summary>All cards and injuries of a match that is simulated at once.</summary>
    public static List<MatchIncident> RollMatch(MatchSquad home, MatchSquad away)
    {
        var incidents = new List<MatchIncident>();
        for (int minute = 1; minute <= 90; minute++)
        {
            foreach (bool isHome in new[] { true, false })
            {
                var squad = isHome ? home : away;
                var other = isHome ? away : home;
                // Substitutes are not simulated: injured players only miss the next matches
                var incident = Roll(minute, isHome, squad.Tactics ?? TacticSettings.CreateDefault(),
                    other.Tactics ?? TacticSettings.CreateDefault(), () => squad.Formation.Slots
                    .Where(s => s.AssignedPlayer != null && !incidents.Any(i => i.Player == s.AssignedPlayer
                        && (i.IsSentOff || i.Type == MatchEventType.Injury)))
                    .Select(s => new IncidentCandidate(s.AssignedPlayer!, TacticalZoneMapper.ToPosition(s.Zone),
                        incidents.Any(i => i.Player == s.AssignedPlayer))).ToList(), home.InjuryFactor);
                if (incident != null) incidents.Add(incident);
            }
        }
        return incidents;
    }

    public static (string Name, int Days) RollInjury()
    {
        double roll = Random.Shared.NextDouble();
        foreach (var type in InjuryTypes)
        {
            roll -= type.Chance;
            if (roll < 0) return (type.Name, Random.Shared.Next(type.Min, type.Max + 1));
        }
        return (InjuryTypes[0].Name, InjuryTypes[0].Min);
    }

    private static double GetCardWeight(IncidentCandidate candidate)
    {
        double weight = candidate.Position switch
        {
            Position.GK                                                    => 0.2,
            Position.DM or Position.CB                                     => 1.5,
            Position.SW or Position.LB or Position.RB or Position.LWB
                or Position.RWB or Position.CM                             => 1.2,
            _                                                              => 0.8
        };
        var player = candidate.Player;
        if (player.Character1 == PlayerCharacter.Hothead || player.Character2 == PlayerCharacter.Hothead) weight *= 1.8;
        return weight;
    }

    private static IncidentCandidate? Pick(List<IncidentCandidate> players, Func<IncidentCandidate, double> getWeight)
    {
        double roll = Random.Shared.NextDouble() * players.Sum(getWeight);
        foreach (var player in players)
        {
            roll -= getWeight(player);
            if (roll < 0) return player;
        }
        return players.LastOrDefault();
    }
}
