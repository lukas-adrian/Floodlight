using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Which other positions a player knows: from the database (SidePosition) and learned in training.</summary>
public static class SidePositions
{
    // Never quite as good as on his own position
    public const double KnownFit = 0.95;

    // Everything there is on the pitch except for the goalkeeper, see TacticalZoneMapper
    public static readonly Position[] Field =
        [Position.SW, Position.CB, Position.LB, Position.RB, Position.DM, Position.CM, Position.LM, Position.RM, Position.AM, Position.LW, Position.RW, Position.ST];

    // The engines ask for this all the time. One bit for every position
    private static readonly int[,] Known = BuildTable();

    /// <summary>The flags are the old ones of Anstoss 3, left and right depend on where the player is at home.</summary>
    private static int[,] BuildTable()
    {
        var positions = Enum.GetValues<Position>();
        var table = new int[positions.Length, 128];
        foreach (var natural in positions.Where(p => p != Position.GK))
        {
            for (int value = 0; value < 128; value++)
            {
                var flags = (SidePositionFlags)value;
                bool isDefender = natural is Position.SW or Position.CB or Position.LB or Position.RB or Position.LWB or Position.RWB;
                bool isForward = natural is Position.ST or Position.LW or Position.RW || flags.HasFlag(SidePositionFlags.STR);
                int mask = 0;
                void Add(Position position) => mask |= 1 << (int)position;

                if (flags.HasFlag(SidePositionFlags.STR)) Add(Position.ST);
                if (flags.HasFlag(SidePositionFlags.CAM)) Add(Position.AM);
                if (flags.HasFlag(SidePositionFlags.DM)) Add(Position.DM);
                if (flags.HasFlag(SidePositionFlags.Center)) Add(isDefender || natural == Position.DM ? Position.CB : natural == Position.CM ? Position.DM : Position.CM);
                AddSide(SidePositionFlags.Left, Position.LB, Position.LWB, Position.LM, Position.LW);
                AddSide(SidePositionFlags.Right, Position.RB, Position.RWB, Position.RM, Position.RW);
                table[(int)natural, value] = mask & ~(1 << (int)natural);

                void AddSide(SidePositionFlags side, Position back, Position wingBack, Position middle, Position wing)
                {
                    if (!flags.HasFlag(side)) return;
                    if (isDefender) Add(natural == back || natural == wingBack ? middle : back);
                    else if (natural == middle) Add(back);
                    else Add(middle);
                    if (isForward) Add(wing);
                }
            }
        }
        return table;
    }

    public static bool Has(Position natural, SidePositionFlags? flags, Position target) =>
        flags is { } known && (Known[(int)natural, (int)known & 127] & (1 << (int)target)) != 0;

    /// <summary>All other positions he really knows, the learned ones last.</summary>
    public static List<Position> Get(Player player) => Field.Where(p => Has(player.Position, player.SidePosition, p))
        .Concat(player.PositionProgress.Where(p => p.Value >= 100).Select(p => p.Key)).Where(p => p != player.Position).Distinct().ToList();
}
