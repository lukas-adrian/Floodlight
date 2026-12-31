// SquadGroup.cs
namespace Floodlight.Core.Models;

public class SquadGroup
{
    public SquadSlot? Keeper { get; set; }
    public List<SquadSlot> Defenders   { get; set; } = new();
    public List<SquadSlot> Midfielders { get; set; } = new();
    public List<SquadSlot> Attackers   { get; set; } = new();
    public TeamRoles? Roles { get; set; }
    public TeamDrill? Drill { get; set; }

    public static SquadGroup FromMatchSquad(MatchSquad squad)
    {
        var group = new SquadGroup { Roles = squad.Roles, Drill = squad.Drill };
        foreach (var slot in squad.Formation.Slots)
        {
            if (slot.AssignedPlayer == null) continue;
            var p   = slot.AssignedPlayer;
            var pos = TacticalZoneMapper.ToPosition(slot.Zone);
            var s   = new SquadSlot(p, pos);

            if (slot.Zone == TacticalZone.Goalkeeper)
                group.Keeper = s;
            else if (IsDefender(slot.Zone))
                group.Defenders.Add(s);
            else if (IsMidfielder(slot.Zone))
                group.Midfielders.Add(s);
            else
                group.Attackers.Add(s);
        }
        return group;
    }

    /// <summary>The team after players were sent off, the others are weaker because they have to do more.</summary>
    public SquadGroup Without(ICollection<Player> players)
    {
        int left = Defenders.Concat(Midfielders).Concat(Attackers).Append(Keeper)
            .Count(s => s != null && !players.Contains(s.Player));
        double factor = Services.MatchIncidents.GetTeamFactor(left);
        List<SquadSlot> Reduce(IEnumerable<SquadSlot> slots) => slots.Where(s => !players.Contains(s.Player))
            .Select(s => new SquadSlot(s.Player, s.AssignedPosition)
                { RatingScale = s.RatingScale, PerformanceFactor = s.PerformanceFactor * factor }).ToList();

        return new SquadGroup
        {
            Roles       = Roles,
            Drill       = Drill,
            Keeper      = Keeper == null ? null : Reduce([Keeper]).FirstOrDefault(),
            Defenders   = Reduce(Defenders),
            Midfielders = Reduce(Midfielders),
            Attackers   = Reduce(Attackers)
        };
    }

    private static bool IsDefender(TacticalZone z) =>
        z is TacticalZone.Sweeper
            or TacticalZone.LeftFullback   or TacticalZone.RightFullback
            or TacticalZone.LeftCenterBack or TacticalZone.CenterBack or TacticalZone.RightCenterBack;

    private static bool IsMidfielder(TacticalZone z) =>
        z is TacticalZone.DefensiveMidfielder
            or TacticalZone.LeftMidfielder    or TacticalZone.RightMidfielder
            or TacticalZone.CentralMidfielder or TacticalZone.AttackingMidfielder;
}