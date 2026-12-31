using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services;

/// <summary>
/// Whether a lineup has enough players in every part of the pitch. All usual formations have (every value is 1).
/// The lines only count the average of their players, without this one defender would be as good as four.
/// </summary>
public static class TeamBalance
{
    private const double NeededCover = 4.0;
    // Midfielders help at the back, but they do not replace the defenders
    private const double MaxCoverOfMidfield = 1.25;
    private const double NeededMidfield = 3.0;
    private const double NeededThreat = 2.2;

    /// <summary>What the assistant coach says about the lineup, nothing for the usual formations.</summary>
    public static List<string> GetWarnings(SquadGroup squad)
    {
        var warnings = new List<string>();
        if (squad.Keeper != null && squad.Keeper.Player.Position != Position.GK)
            warnings.Add(Tr.F($"{squad.Keeper.Player.ShortName} is no goalkeeper, almost every shot goes in."));
        if (GetCover(squad) < Enough) warnings.Add(Tr.T("Too few defenders, the opponent often runs through alone."));
        if (GetMidfield(squad) < Enough) warnings.Add(Tr.T("Too few players in midfield, we lose the ball too often."));
        if (GetThreat(squad) < Enough) warnings.Add(Tr.T("Too few players in attack, we hardly get a chance."));
        return warnings;
    }

    // Small gaps are not worth a warning
    private const double Enough = 0.95;

    /// <summary>Share of the attacks of the opponent that meet a defender, the others run through alone.</summary>
    public static double GetCover(SquadGroup squad)
    {
        // Nobody is there who could stop them
        if (squad.Defenders.Count == 0) return 0;
        double midfield = 0;
        foreach (var slot in squad.Midfielders) midfield += slot.AssignedPosition switch
        {
            Position.DM => 0.40,
            Position.AM => 0.10,
            _           => 0.25
        };
        return Math.Min(1, (squad.Defenders.Count + Math.Min(midfield, MaxCoverOfMidfield)) / NeededCover);
    }

    /// <summary>Strength of the midfield in the fight for the ball. Wingers come back and help.</summary>
    public static double GetMidfield(SquadGroup squad)
    {
        double players = squad.Midfielders.Count;
        foreach (var slot in squad.Attackers)
        {
            if (slot.AssignedPosition is Position.LW or Position.RW) players += 0.5;
        }
        return Math.Min(1, players / NeededMidfield);
    }

    /// <summary>Share of the own attacks that find somebody in front.</summary>
    public static double GetThreat(SquadGroup squad)
    {
        double threat = squad.Attackers.Count;
        foreach (var slot in squad.Midfielders) threat += slot.AssignedPosition switch
        {
            Position.AM                => 0.60,
            Position.LM or Position.RM => 0.35,
            Position.CM                => 0.20,
            _                          => 0.10
        };
        foreach (var slot in squad.Defenders)
        {
            if (slot.AssignedPosition is not (Position.CB or Position.SW)) threat += 0.10;
        }
        return Math.Min(1, threat / NeededThreat);
    }
}
