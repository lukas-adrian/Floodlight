using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Who plays on another position for a long time feels at home there. The manager decides if it becomes his own one.</summary>
public static class PositionChange
{
    private const int YoungAge = 21;
    private const int OldAge = 30;
    private const int YoungMatches = 30;
    private const int Matches = 40;
    private const int OldMatches = 60;
    // A match on his own position takes back half a match on the other one
    private const double Return = 0.5;
    // After a no there are some more matches until the next question
    private const double AfterRefusal = 0.75;

    /// <summary>Whole matches on the other position until he could change.</summary>
    public static int GetNeeded(Player player, DateTime date)
    {
        int age = player.GetAge(date);
        return age <= YoungAge ? YoungMatches : age >= OldAge ? OldMatches : Matches;
    }

    /// <summary>Call this after every match. Only positions he already knows count.</summary>
    public static void AddMatch(Player player, Position position, int minutes)
    {
        if (minutes <= 0 || player.Position == Position.GK || position == Position.GK) return;
        double share = Math.Min(1, minutes / 90.0);
        if (position == player.Position)
        {
            foreach (var other in player.PositionMatches.Keys.ToList())
            {
                player.PositionMatches[other] -= share * Return;
                if (player.PositionMatches[other] <= 0) player.PositionMatches.Remove(other);
            }
        }
        else if (player.GetPositionFit(position) >= SidePositions.KnownFit)
        {
            player.PositionMatches[position] = player.PositionMatches.GetValueOrDefault(position) + share;
        }
    }

    /// <summary>Position that could become his own one now.</summary>
    public static Position? GetReady(Player player, DateTime date)
    {
        int needed = GetNeeded(player, date);
        var ready = player.PositionMatches.Where(p => p.Key != player.Position && p.Value >= needed).OrderByDescending(p => p.Value).ToList();
        return ready.Count > 0 ? ready[0].Key : null;
    }

    public static void Refuse(Player player, Position position, DateTime date) =>
        player.PositionMatches[position] = GetNeeded(player, date) * AfterRefusal;

    /// <summary>He forgets nothing: the old position and all others stay as positions he knows.</summary>
    public static void Change(Player player, Position position)
    {
        var known = SidePositions.Field.Where(p => player.GetPositionFit(p) >= SidePositions.KnownFit).ToList();
        var before = player.Position;
        // The flags of the database mean something else for another position
        (player.Position, player.SidePosition) = (position, SidePositionFlags.None);
        foreach (var other in known) player.PositionProgress[other] = 100;
        // Wing-backs are not on the pitch under this name, see TacticalZoneMapper
        if (before is Position.LWB or Position.RWB) player.PositionProgress[before == Position.LWB ? Position.LB : Position.RB] = 100;
        player.PositionProgress.Remove(position);
        player.PositionMatches.Clear();
    }
}
