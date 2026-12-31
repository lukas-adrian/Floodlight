using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// What the settings of the tactics screen do in a match. Every advantage has a price,
/// and the default settings change nothing (all factors are 1).
/// </summary>
public static class TacticEffects
{
    // The sliders run from 0 to 6
    private const int Neutral = 3;
    // Time wasting: share of the attacks that are lost
    private const double OwnAttacksWasted = 0.45;
    private const double OtherAttacksWasted = 0.30;
    private const int FinalStage = 75;

    // --- Hardness and dirty tricks ---

    /// <summary>Strength in the tackle.</summary>
    public static double GetTackling(TacticSettings t) => (t.DirtyTricks ? 1.03 : 1.0) * t.Hardness switch
    {
        Hardness.UltraFair => 0.94,
        Hardness.Fair      => 0.97,
        Hardness.Rough     => 1.03,
        Hardness.Hard      => 1.06,
        Hardness.Brutal    => 1.09,
        _                  => 1.0
    };

    public static double GetCardFactor(TacticSettings t) => (t.DirtyTricks ? 1.4 : 1.0) * t.Hardness switch
    {
        Hardness.UltraFair => 0.35,
        Hardness.Fair      => 0.65,
        Hardness.Rough     => 1.4,
        Hardness.Hard      => 2.0,
        Hardness.Brutal    => 3.0,
        _                  => 1.0
    } * (t.TimeWasting == TimeWasting.Always ? 1.25 : 1.0);

    /// <summary>Injuries: the opponent kicks, the own effort costs health too.</summary>
    public static double GetInjuryFactor(TacticSettings own, TacticSettings opponent) => GetEffort(own) * opponent.Hardness switch
    {
        Hardness.UltraFair => 0.7,
        Hardness.Fair      => 0.85,
        Hardness.Rough     => 1.25,
        Hardness.Hard      => 1.6,
        Hardness.Brutal    => 2.3,
        _                  => 1.0
    };

    // --- Effort ---

    /// <summary>How fast the players get tired, 1 = normal.</summary>
    public static double GetEffort(TacticSettings t) => (t.Pressing ? 1.12 : 1.0) * t.Commitment switch
    {
        Commitment.None       => 0.60,
        Commitment.Low        => 0.80,
        Commitment.Percent110 => 1.12,
        Commitment.Percent120 => 1.25,
        Commitment.Percent150 => 1.55,
        _                     => 1.0
    };

    // --- Passing and positions ---

    /// <summary>Quality of the pass that starts an attack.</summary>
    public static double GetPassing(TacticSettings t, Player passer)
    {
        int length = t.PassingLength - Neutral;
        double factor = (1 - length * 0.03) * (1 - (t.PassingRisk - Neutral) * 0.05);
        // Good passers make the most of a short game
        if (length < 0 && passer.HasSkill(SkillType.Passing)) factor *= 1 - length * 0.02;
        return factor * t.SpecialTactic switch
        {
            SpecialTactic.SlowBuildUp => 1.12,
            SpecialTactic.CalmDown    => 1.05,
            SpecialTactic.ClearBall   => 0.85,
            _                         => 1.0
        };
    }

    /// <summary>Strength of the player who has got the ball, against his defender.</summary>
    public static double GetAdvance(TacticSettings t, Player attacker)
    {
        int length = t.PassingLength - Neutral;
        // A long ball leaves the defence no time to get in order
        double factor = (1 + length * 0.03) * (1 - (t.PositionalDiscipline - Neutral) * 0.025);
        if (length > 0 && attacker.HasSkill(SkillType.Speed)) factor *= 1 + length * 0.02;
        // The defence is back in order
        if (t.SpecialTactic == SpecialTactic.SlowBuildUp) factor *= 0.92;
        return factor;
    }

    /// <summary>A risky pass that arrives is a better chance, and who beats the offside trap is alone in front of the goal.</summary>
    public static double GetFinishing(TacticSettings t, TacticSettings defender) => (1 + (t.PassingRisk - Neutral) * 0.035)
        * (t.SpecialTactic == SpecialTactic.ShootOnSight ? 0.90 : 1.0)
        * (defender.OffsideTrap ? 1.08 : 1.0);

    /// <summary>A sweeper keeper gets to long balls first, but he is not on his line when a cross comes in.</summary>
    public static double GetKeeping(TacticSettings t, TacticSettings attacker, bool isHeader)
    {
        if (!t.SweeperKeeper) return 1.0;
        if (isHeader) return 0.94;
        return attacker.SpecialTactic == SpecialTactic.LongBallsToStrikers || attacker.PassingLength > Neutral ? 1.12 : 1.04;
    }

    /// <summary>Who keeps his position defends better.</summary>
    public static double GetOrder(TacticSettings t) => 1 + (t.PositionalDiscipline - Neutral) * 0.025;

    /// <summary>How many attacks the opponent gets, 1 = normal. Above that the team keeps him busy.</summary>
    public static double GetControl(TacticSettings t) => t.SpecialTactic switch
    {
        SpecialTactic.EndToEnd    => 0.85,
        SpecialTactic.SlowBuildUp => 1.05,
        SpecialTactic.CalmDown    => 1.10,
        _                         => 1.0
    };

    // --- Side of the attack ---

    private static bool IsLeft(Position p) => p is Position.LM or Position.LW or Position.LB or Position.LWB;
    private static bool IsRight(Position p) => p is Position.RM or Position.RW or Position.RB or Position.RWB;
    private static bool IsCentral(Position p) => p is Position.ST or Position.AM or Position.CM or Position.DM;

    /// <summary>The wings already are both sides, so they do not go together with a single one.</summary>
    public static AttackSide ToggleSide(AttackSide sides, AttackSide side, bool isOn)
    {
        if (!isOn) return sides & ~side;
        if (side == AttackSide.Wings) sides &= ~(AttackSide.Left | AttackSide.Right);
        else if (side is AttackSide.Left or AttackSide.Right) sides &= ~AttackSide.Wings;
        return sides | side;
    }

    /// <summary>How much more often a player gets the ball.</summary>
    public static double GetSideWeight(AttackSide side, Position position)
    {
        bool isPreferred = side.HasFlag(AttackSide.Left) && IsLeft(position)
            || side.HasFlag(AttackSide.Right) && IsRight(position)
            || side.HasFlag(AttackSide.Middle) && IsCentral(position)
            || side.HasFlag(AttackSide.Wings) && (IsLeft(position) || IsRight(position));
        return isPreferred ? 1.8 : 1.0;
    }

    /// <summary>
    /// Who stops this attacker. With a chosen side he runs at the player who defends there,
    /// so the weak spot of the opponent is worth looking for.
    /// </summary>
    public static double GetDefenderWeight(AttackSide side, Position attacker, Position defender)
    {
        if (side == AttackSide.None) return 1.0;
        bool isOpposite = IsLeft(attacker) ? IsRight(defender)
            : IsRight(attacker) ? IsLeft(defender)
            : defender is Position.CB or Position.SW;
        return isOpposite ? 4.0 : 1.0;
    }

    /// <summary>The opponent sees through a team that always comes over one side.</summary>
    public static double GetSurprise(AttackSide side) =>
        side is AttackSide.Left or AttackSide.Right or AttackSide.Middle ? 0.97 : 1.0;

    // --- Time wasting ---

    /// <summary>True if this attack does not happen because a team runs down the clock. Nobody does that when behind.</summary>
    public static bool IsWasted(TacticSettings attacker, TacticSettings defender, int minute, int attackerLead, Random random)
    {
        static bool Wastes(TacticSettings t, int minute, int lead) => t.TimeWasting switch
        {
            TimeWasting.Always      => lead >= 0,
            TimeWasting.FinalStages => lead > 0 && minute >= FinalStage,
            _                       => false
        };
        double lost = (Wastes(attacker, minute, attackerLead) ? OwnAttacksWasted : 0)
            + (Wastes(defender, minute, -attackerLead) ? OtherAttacksWasted : 0);
        return lost > 0 && random.NextDouble() < lost;
    }
}
