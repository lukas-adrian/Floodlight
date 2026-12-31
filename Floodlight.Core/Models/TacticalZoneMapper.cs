namespace Floodlight.Core.Models;

public static class TacticalZoneMapper
{
    public static Position ToPosition(TacticalZone zone) => zone switch
    {
        TacticalZone.Goalkeeper => Position.GK,
        TacticalZone.Sweeper => Position.SW,
        TacticalZone.LeftFullback => Position.LB,
        TacticalZone.LeftCenterBack => Position.CB,
        TacticalZone.CenterBack => Position.CB,
        TacticalZone.RightCenterBack => Position.CB,
        TacticalZone.RightFullback => Position.RB,
        TacticalZone.DefensiveMidfielder => Position.DM,
        TacticalZone.LeftMidfielder => Position.LM,
        TacticalZone.CentralMidfielder => Position.CM,
        TacticalZone.RightMidfielder => Position.RM,
        TacticalZone.AttackingMidfielder => Position.AM,
        TacticalZone.LeftWinger => Position.LW,
        TacticalZone.RightWinger => Position.RW,
        TacticalZone.Striker => Position.ST,
        _ => Position.CM
    };
}