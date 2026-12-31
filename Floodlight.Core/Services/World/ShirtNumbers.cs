using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Shirt numbers of a club from 1 to 99. Every number is worn only once.</summary>
public static class ShirtNumbers
{
    public const int Highest = 99;
    private const int FirstEleven = 11;

    // The best number first
    private static readonly Dictionary<Position, int[]> Usual = new()
    {
        [Position.GK] = [1], [Position.SW] = [5, 4], [Position.CB] = [4, 5, 3], [Position.RB] = [2], [Position.LB] = [3],
        [Position.RWB] = [2, 7], [Position.LWB] = [3, 11], [Position.DM] = [6, 8], [Position.CM] = [8, 6, 10], [Position.AM] = [10, 8],
        [Position.RM] = [7], [Position.LM] = [11], [Position.RW] = [7], [Position.LW] = [11], [Position.ST] = [9, 11, 10]
    };

    /// <summary>Gives the player the number. Who had it before gets the old number of the player and is returned.</summary>
    public static Player? Change(Team team, Player player, int number)
    {
        var other = team.Players.FirstOrDefault(p => p != player && p.ClubJerseyNumber == number);
        int old = player.ClubJerseyNumber;
        player.ClubJerseyNumber = number;
        if (other != null) other.ClubJerseyNumber = IsValid(old) && old != number ? old : PlayerGenerator.GetFreeNumber(team);
        return other;
    }

    /// <summary>1 to 11 for the first eleven by position. The others keep their number if nobody else has it.</summary>
    public static void Distribute(Team team, IEnumerable<(Player Player, Position Position)> eleven)
    {
        var open = eleven.Where(e => team.Players.Contains(e.Player)).DistinctBy(e => e.Player).OrderByDescending(e => e.Player.MainSkill).ToList();
        var numbers = new Dictionary<int, Player>();
        for (int wish = 0; wish < Usual.Values.Max(u => u.Length); wish++)
            foreach (var entry in open.ToList())
                if (Usual[entry.Position] is var usual && wish < usual.Length && numbers.TryAdd(usual[wish], entry.Player)) open.Remove(entry);
        foreach (var entry in open)
            numbers[Enumerable.Range(1, Highest).First(n => !numbers.ContainsKey(n))] = entry.Player;

        var others = team.Players.Except(numbers.Values).ToList();
        // The second goalkeeper gets the 12
        var without = others.Where(p => !IsValid(p.ClubJerseyNumber) || !numbers.TryAdd(p.ClubJerseyNumber, p)).OrderBy(p => p.Position).ToList();
        foreach (var player in without)
            numbers[Enumerable.Range(FirstEleven + 1, 200).First(n => !numbers.ContainsKey(n))] = player;
        foreach (var (number, player) in numbers) player.ClubJerseyNumber = number;
    }

    private static bool IsValid(int number) => number is >= 1 and <= Highest;
}
