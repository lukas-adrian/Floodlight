using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Finds the strongest eleven for the given places.</summary>
public static class LineupPicker
{
    // Keepers belong into the goal and nobody else, unless there is no other way
    private const double WrongGoalkeeper = -1000;

    /// <summary>
    /// The players in the order of the zones, null if there are not enough. Looks at the sum of all ratings: the best
    /// player for a place stands somewhere else if the team gets stronger by that.
    /// </summary>
    public static Player?[] GetBest(IReadOnlyList<TacticalZone> zones, IReadOnlyList<Player> players, Func<Player, double>? getBonus = null)
    {
        // best[mask] = highest sum when exactly the places of the mask are taken
        int count = 1 << zones.Count;
        var best = new double[count];
        Array.Fill(best, double.NegativeInfinity);
        best[0] = 0;
        var chosen = new sbyte[players.Count, count];

        var positions = zones.Select(TacticalZoneMapper.ToPosition).ToList();
        for (int p = 0; p < players.Count; p++)
        {
            double bonus = getBonus?.Invoke(players[p]) ?? 0;
            var ratings = zones.Select((zone, i) => players[p].CalculateMatchRating(positions[i]) + bonus
                + ((zone == TacticalZone.Goalkeeper) == (players[p].Position == Position.GK) ? 0 : WrongGoalkeeper)).ToArray();

            // Downwards, so every player is used only once
            for (int mask = count - 1; mask > 0; mask--)
            {
                chosen[p, mask] = -1;
                for (int i = 0; i < ratings.Length; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    double sum = best[mask ^ (1 << i)] + ratings[i];
                    if (sum <= best[mask]) continue;
                    best[mask] = sum;
                    chosen[p, mask] = (sbyte)i;
                }
            }
        }

        // With too few players the fullest eleven
        int rest = Enumerable.Range(0, count).Where(m => !double.IsNegativeInfinity(best[m]))
            .OrderByDescending(m => System.Numerics.BitOperations.PopCount((uint)m)).ThenByDescending(m => best[m]).First();
        var result = new Player?[zones.Count];
        for (int p = players.Count - 1; p >= 0 && rest > 0; p--)
        {
            int place = chosen[p, rest];
            if (place < 0) continue;
            result[place] = players[p];
            rest ^= 1 << place;
        }
        return result;
    }
}
