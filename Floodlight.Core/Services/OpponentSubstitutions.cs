using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Substitutions of the computer-controlled opponent in the live match.
/// He only knows what the player can see too: strength, tiredness and match note.
/// </summary>
public class OpponentSubstitutions
{
    private const int FirstMinute = 55;
    // Not in the last minutes, it would not help any more
    private const int LastMinutes = 2;
    // Chance per minute that he thinks about a substitution, spreads them over the second half
    private const double DecisionChance = 0.15;

    private readonly Random _random = new();
    private readonly ManagerInterventionHandler _interventions;

    public OpponentSubstitutions(ManagerInterventionHandler interventions)
    {
        _interventions = interventions;
    }

    /// <summary>Replaces injured players and a goalkeeper who was sent off. Called once per minute.</summary>
    public bool ReplaceMissing(LiveMatchState state, bool isHome)
    {
        var squad = isHome ? state.Home : state.Away;
        if (squad.SubstitutionsUsed >= squad.MaxSubstitutions) return false;

        var onPitch = squad.PitchPlayers.Where(p => p.IsOnPitch).ToList();
        var off = onPitch.FirstOrDefault(p => p.IsInjured);
        var keeper = squad.PitchPlayers.FirstOrDefault(p => p.RedCard && p.Zone == TacticalZone.Goalkeeper);
        bool needsKeeper = keeper != null && onPitch.All(p => p.Zone != TacticalZone.Goalkeeper)
                           && squad.BenchPlayers.Any(p => p.Player.Position == Position.GK);
        // Somebody from the attack has to make room for the second goalkeeper
        if (needsKeeper) off = onPitch.OrderByDescending(p => p.AssignedPosition).FirstOrDefault();
        if (off == null) return false;

        var place = needsKeeper ? keeper! : off;
        bool isKeeperPlace = place.Zone == TacticalZone.Goalkeeper;
        var on = squad.BenchPlayers.OrderByDescending(p => (p.Player.Position == Position.GK) == isKeeperPlace)
            .ThenByDescending(p => p.Player.CalculateMatchRating(place.AssignedPosition)).FirstOrDefault();
        if (on == null || !_interventions.MakeSubstitution(state, isHome, off.Player, on.Player).Success) return false;

        return !needsKeeper || _interventions.ReassignPosition(state, isHome, on.Player,
            place.AssignedPosition, place.Zone, place.PitchPosition).Success;
    }

    /// <summary>Called once per minute. Returns true if a player was substituted.</summary>
    public bool Tick(LiveMatchState state, bool isHome)
    {
        var squad = isHome ? state.Home : state.Away;

        if (state.CurrentMinute < FirstMinute || state.CurrentMinute > state.EndMinute - LastMinutes) return false;
        if (squad.SubstitutionsUsed >= squad.MaxSubstitutions) return false;
        if (_random.NextDouble() > DecisionChance) return false;

        PlayerMatchSlot? bestOff = null;
        PlayerMatchSlot? bestOn = null;
        double bestGain = 0;

        // Keepers stay on, and nobody who has just come on is taken off again
        foreach (var off in squad.PitchPlayers.Where(p => p.IsOnPitch && !p.RedCard
                     && p.Zone != TacticalZone.Goalkeeper && p.MinutesPlayed == state.CurrentMinute))
        {
            // A bad note hints at a bad day
            double note = MatchNoteCalculator.Calculate(state, squad, off);
            double current = off.Player.CalculateMatchRating(off.AssignedPosition)
                             * off.FitnessFactor * (1.0 + (note - 6.0) * 0.06);

            foreach (var on in squad.BenchPlayers.Where(p =>
                         p.Player.Position != Position.GK && p.Player.InjuryDaysRemaining == 0))
            {
                double gain = on.Player.CalculateMatchRating(off.AssignedPosition) - current;
                if (gain <= bestGain) continue;
                bestGain = gain;
                bestOff = off;
                bestOn = on;
            }
        }

        if (bestOff == null || bestOn == null) return false;
        return _interventions.MakeSubstitution(state, isHome, bestOff.Player, bestOn.Player).Success;
    }
}
