using Floodlight.Core.Resources;
using Floodlight.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Floodlight.Core.Services;

/// <summary>
/// Shared match simulation math used by both LiveMatchEngine and BatchSimEngine.
/// Instantiate once per match; the internal Random stays consistent across all calls.
/// SimpleMatchEngine is untouched and continues to operate independently.
/// </summary>
public class MatchSimCore
{
    private readonly Random _random;

    public MatchSimCore(Random? random = null)
    {
        _random = random ?? new Random();
    }

    // -----------------------------------------------------------------------
    // Core scaling
    // -----------------------------------------------------------------------

    /// <summary>Maps a 0–13 pitch rating to a power value for ratio comparisons.</summary>
    public double S(double pitchRating) =>
        Math.Pow(Math.Max(0.1, pitchRating) / 6.5, 1.5);

    // How much strength differences count: 1.0 = plain ratio, higher = the better player wins more often
    private const double StrengthImpact = 2.0;

    /// <summary>
    /// Share of the first side in a duel (0-1). Equal strength always gives 0.5.
    /// </summary>
    private static double DuelShare(double power, double otherPower)
    {
        double share = power / (power + otherPower);
        return Math.Clamp(0.5 + (share - 0.5) * StrengthImpact, 0.0, 1.0);
    }

    public double ClampRatio(double ratio, double max) =>
        Math.Min(ratio, max);

    // -----------------------------------------------------------------------
    // Tactic modifiers
    // -----------------------------------------------------------------------

    public double GetAttackModifier(TacticSettings t)
    {
        double mod = t.PlayStyle switch
        {
            PlayStyle.TotalDefense     => 0.60,
            PlayStyle.CounterAttack    => 0.75,
            PlayStyle.Cautious         => 0.85,
            PlayStyle.Normal           => 1.00,
            PlayStyle.ControlledAttack => 1.10,
            PlayStyle.Offensive        => 1.20,
            PlayStyle.AllOutAttack     => 1.35,
            _                          => 1.00
        };

        mod *= t.Commitment switch
        {
            Commitment.None       => 0.80,
            Commitment.Low        => 0.90,
            Commitment.Normal100  => 1.00,
            Commitment.Percent110 => 1.08,
            Commitment.Percent120 => 1.15,
            Commitment.Percent150 => 1.30,
            _                     => 1.00
        };

        if (t.SpecialTactic == SpecialTactic.ShootOnSight) mod *= 1.10;
        if (t.SpecialTactic == SpecialTactic.EndToEnd)     mod *= 1.15;
        if (t.SpecialTactic == SpecialTactic.CalmDown)     mod *= 0.90;
        if (t.SpecialTactic == SpecialTactic.ClearBall)    mod *= 0.92;

        return mod;
    }

    private static double GetPlayStyleDefense(PlayStyle style) => style switch
    {
        PlayStyle.TotalDefense     => 1.35,
        PlayStyle.CounterAttack    => 1.20,
        PlayStyle.Cautious         => 1.10,
        PlayStyle.Normal           => 1.00,
        PlayStyle.ControlledAttack => 0.95,
        PlayStyle.Offensive        => 0.88,
        PlayStyle.AllOutAttack     => 0.75,
        _                          => 1.00
    };

    public double GetDefenseModifier(TacticSettings t)
    {
        double mod = GetPlayStyleDefense(t.PlayStyle);

        if (t.SpecialTactic == SpecialTactic.ClearBall) mod *= 1.10;
        if (t.SpecialTactic == SpecialTactic.CalmDown)  mod *= 1.05;

        return mod * TacticEffects.GetTackling(t) * TacticEffects.GetOrder(t);
    }

    // -----------------------------------------------------------------------
    // Line strength
    // -----------------------------------------------------------------------

    public double CalculateLineStrength(List<SquadSlot> players, bool isMidfield = false)
    {
        double total = 0;
        foreach (var ps in players)
        {
            double rating = ps.CurrentRating * ps.RatingScale;

            if (isMidfield)
            {
                rating *= ps.Player.GetSkillFactor(SkillType.Playmaker, 1.12);
                rating *= ps.Player.GetSkillFactor(SkillType.Vision, 1.06);
                rating *= ps.Player.GetSkillFactor(SkillType.BallHolding, 1.06);
                rating *= ps.Player.GetSkillFactor(SkillType.Passing, 1.05);
            }
            else
            {
                rating *= ps.Player.GetSkillFactor(SkillType.BackFour, 1.08);
                rating *= ps.Player.GetSkillFactor(SkillType.Tackling, 1.06);
            }

            total += rating;
        }
        return players.Count > 0 ? total / players.Count : 1.0;
    }

    // -----------------------------------------------------------------------
    // Possession split
    // -----------------------------------------------------------------------

    /// <summary>
    /// Returns home possession as a 0–1 value.
    /// Caller is responsible for applying pressing mods to the lists before calling.
    /// </summary>
    public double CalculatePossession(
        List<SquadSlot> homeMid, List<SquadSlot> awayMid,
        bool isNeutralGround, GameConfig config,
        double homeScale = 1.0, double awayScale = 1.0)
    {
        double homeMidStr = CalculateLineStrength(homeMid, isMidfield: true) * homeScale;
        double awayMidStr = CalculateLineStrength(awayMid, isMidfield: true) * awayScale;

        if (!isNeutralGround) homeMidStr *= config.HomeAdvantageMultiplier;

        double poss = S(homeMidStr) / (S(homeMidStr) + S(awayMidStr));
        poss += (_random.NextDouble() * 0.06) - 0.03;
        return Math.Clamp(poss, 0.30, 0.70);
    }

    /// <summary>Possession after one side has started or stopped pressing, the factors are those of the strength of the midfields.</summary>
    public double ShiftPossession(double homePossession, double homeChange, double awayChange)
    {
        double home = homePossession * Math.Pow(homeChange, 1.5), away = (1 - homePossession) * Math.Pow(awayChange, 1.5);
        return Math.Clamp(home / (home + away), 0.30, 0.70);
    }

    // -----------------------------------------------------------------------
    // Chances split
    // -----------------------------------------------------------------------

    /// <summary>
    /// Splits the chances between both teams. An attacking play style creates more own
    /// chances but opens the defence, a defensive one has fewer own chances and allows fewer.
    /// </summary>
    public (int Home, int Away) SplitChances(
        int total, double homePoss,
        TacticSettings homeTactics, TacticSettings awayTactics,
        bool isNeutralGround)
    {
        double home = total * homePoss;
        double away = total - home;

        // Home ground bonus
        if (!isNeutralGround) home *= 1.05;

        home += total * 0.5 * (GetAttackModifier(homeTactics) - GetPlayStyleDefense(awayTactics.PlayStyle) * TacticEffects.GetControl(awayTactics));
        away += total * 0.5 * (GetAttackModifier(awayTactics) - GetPlayStyleDefense(homeTactics.PlayStyle) * TacticEffects.GetControl(homeTactics));

        return ((int)Math.Round(Math.Max(0, home)), (int)Math.Round(Math.Max(0, away)));
    }

    // -----------------------------------------------------------------------
    // Who gets the chance
    // -----------------------------------------------------------------------

    /// <summary>
    /// How often a position gets the ball in front of goal. The striker is the goalscorer,
    /// everybody else gets his share the closer he plays to the goal.
    /// </summary>
    private static double GetChanceWeight(Position position) => position switch
    {
        Position.GK                                        => 0.0,
        Position.ST                                        => 8.5,
        Position.LW or Position.RW                         => 5.0,
        Position.AM                                        => 4.5,
        Position.LM or Position.RM                         => 4.0,
        Position.CM                                        => 2.2,
        Position.DM                                        => 1.2,
        Position.LB or Position.RB
            or Position.LWB or Position.RWB                => 0.8,
        _                                                  => 0.6
    };

    // A single striker is marked more closely, two or more make room for each other.
    // Otherwise he would score far more than any striker in a pair
    private const double LoneStrikerFactor = 0.6;

    /// <summary>How often a position plays the decisive pass.</summary>
    private static double GetPassWeight(Position position) => position switch
    {
        Position.GK                                        => 0.0,
        Position.AM                                        => 5.0,
        Position.CM or Position.LW or Position.RW          => 4.0,
        Position.LM or Position.RM                         => 3.5,
        Position.DM                                        => 3.0,
        Position.ST                                        => 1.5,
        Position.LB or Position.RB
            or Position.LWB or Position.RWB                => 1.5,
        _                                                  => 0.7
    };

    /// <summary>How often a position is the target of a cross. Centre backs come forward for headers.</summary>
    private static double GetHeaderWeight(SquadSlot slot)
    {
        double weight = slot.AssignedPosition switch
        {
            Position.GK                                    => 0.0,
            Position.ST                                    => 10.0,
            Position.AM or Position.LW or Position.RW      => 2.5,
            Position.LM or Position.RM                     => 2.0,
            Position.CB or Position.SW                     => 2.0,
            Position.CM                                    => 1.5,
            Position.DM                                    => 1.2,
            _                                              => 0.4
        };
        return weight * slot.Player.GetSkillFactor(SkillType.Heading, 1.5);
    }

    /// <summary>Finishing compared to a striker of the same strength.</summary>
    private static double GetFinishingFactor(Position position) => position switch
    {
        Position.ST                                        => 1.00,
        Position.LW or Position.RW or Position.AM          => 0.95,
        Position.LM or Position.RM                         => 0.92,
        Position.CM                                        => 0.90,
        _                                                  => 0.85
    };

    // -----------------------------------------------------------------------
    // Single attack resolution
    // -----------------------------------------------------------------------

    /// <summary>
    /// Simulates one attacking chance. Returns a MatchEvent or null if the attack fizzles.
    /// Caller tracks shots/goals on their own state object.
    /// onAction reports every good or bad action of a player, input for the match note.
    /// </summary>
    public AttackResult? SimulateAttack(
        SquadGroup attack, SquadGroup defend,
        bool isHomeTeam,
        int minute,
        GameConfig config,
        bool isNeutralGround,
        TacticSettings attackerTactics,
        TacticSettings defenderTactics,
        double defenderOffsideMod,
        double attackerScale = 1.0,
        double defenderScale = 1.0,
        Action<SquadSlot, double>? onAction = null,
        double penaltyFactor = 1.0)
    {
        void Rate(SquadSlot? slot, double points)
        {
            if (slot != null) onAction?.Invoke(slot, points);
        }

        void RateShot(AttackResult shot, SquadSlot shooter)
        {
            // The goal itself is counted by the note calculation
            if (shot.IsGoal)
                Rate(defend.Keeper, -0.20);
            else if (shot.IsOnTarget)
                Rate(defend.Keeper, 0.35);
            else
                Rate(shooter, -0.15);
        }

        double kind = _random.NextDouble(), penaltyShare = PenaltyShare * penaltyFactor;
        if (kind < penaltyShare + FreeKickShare + CornerShare)
        {
            var setPiece = kind < penaltyShare
                ? ShootPenalty(attack, defend, isHomeTeam, minute, attackerScale)
                : kind < penaltyShare + FreeKickShare
                    ? ShootFreeKick(attack, defend, isHomeTeam, minute, attackerScale)
                    : TakeCorner(attack, defend, isHomeTeam, minute, config, attackerScale, attackerTactics, defenderTactics, isNeutralGround);
            if (setPiece is { } shot && FindSlot(attack, shot.MainPlayer) is { } shooter) RateShot(shot, shooter);
            return setPiece;
        }

        var sb = new StringBuilder();

        // Too few players in front, the attack comes to nothing
        if (_random.NextDouble() >= TeamBalance.GetThreat(attack)) return null;

        bool useLongBall = attackerTactics.SpecialTactic == SpecialTactic.LongBallsToStrikers;
        var outfield    = attack.Attackers.Concat(attack.Midfielders).Concat(attack.Defenders).ToList();
        var playmaker   = PickWeighted(outfield, p => GetPassWeight(p.AssignedPosition));
        double strikerFactor = outfield.Count(p => p.AssignedPosition == Position.ST) == 1 ? LoneStrikerFactor : 1.0;
        double MarkingFactor(SquadSlot p) => p.AssignedPosition == Position.ST ? strikerFactor : 1.0;
        // Nobody passes to himself
        var target      = PickWeighted(outfield.Where(p => p != playmaker), p =>
            GetChanceWeight(p.AssignedPosition) * MarkingFactor(p)
            * (useLongBall && p.AssignedPosition == Position.ST ? 2.0 : 1.0)
            * TacticEffects.GetSideWeight(attackerTactics.AttackSide, p.AssignedPosition));
        var interceptor = PickPlayer(defend.Midfielders) ?? PickPlayer(defend.Defenders);

        if (playmaker == null || target == null) return null;

        // --- Pass / build-up phase ---

        double passSkill = playmaker.CurrentRating * attackerScale;
        passSkill *= playmaker.Player.GetSkillFactor(SkillType.Playmaker, 1.20);
        passSkill *= playmaker.Player.GetSkillFactor(SkillType.Vision, 1.12);
        passSkill *= playmaker.Player.GetSkillFactor(SkillType.Passing, 1.15);

        if (useLongBall) passSkill *= 0.85;
        passSkill *= TacticEffects.GetPassing(attackerTactics, playmaker.Player);
        // A goalkeeper who can play or starts attacks quickly is one more man
        if (attack.Keeper is { } first)
            passSkill *= first.Player.GetSkillFactor(SkillType.Passing, 1.04) * first.Player.GetSkillFactor(SkillType.LongKicks, 1.02) * first.Player.GetSkillFactor(SkillType.LongThrows, 1.02);

        double interceptSkill = interceptor != null
            ? interceptor.CurrentRating
            : 1.0;
        if (interceptor != null)
        {
            interceptSkill *= interceptor.Player.GetSkillFactor(SkillType.Tackling, 1.15);
            interceptSkill *= interceptor.Player.GetSkillFactor(SkillType.Vision, 1.08);
        }

        double passPower  = S(passSkill);
        double interPower = useLongBall ? S(interceptSkill) * 0.75 : S(interceptSkill);

        if (_random.NextDouble() < 0.38 + DuelShare(interPower, passPower) * 0.27)
        {
            // Intercepted
            Rate(playmaker, -0.15);
            Rate(interceptor, 0.15);
            return null;
        }
        Rate(playmaker, 0.15);
        Rate(interceptor, -0.10);

        sb.Append(Tr.F($"{playmaker.Player.ShortName} plays a ball to {target.Player.ShortName}. "));

        // --- Dribble / advance phase ---
        // With too few defenders he often has nobody in front of him
        var defender = _random.NextDouble() >= TeamBalance.GetCover(defend) ? null : PickWeighted(defend.Defenders, p =>
            TacticEffects.GetDefenderWeight(attackerTactics.AttackSide, target.AssignedPosition, p.AssignedPosition));

        double attackSkill = target.CurrentRating * attackerScale
            * TacticEffects.GetAdvance(attackerTactics, target.Player) * TacticEffects.GetSurprise(attackerTactics.AttackSide);
        bool preferCross = attackerTactics.SpecialTactic == SpecialTactic.HighCrosses
                        || (attackerTactics.AttackSide & AttackSide.Wings) != 0;

        // Wide players cross or cut inside and shoot themselves
        double crossChance = target.AssignedPosition switch
        {
            Position.LW or Position.RW                     => 0.50,
            Position.LM or Position.RM                     => 0.60,
            Position.LB or Position.RB
                or Position.LWB or Position.RWB            => 0.85,
            _                                              => 0.0
        };
        if (preferCross && crossChance > 0) crossChance = Math.Min(0.90, crossChance + 0.20);
        bool isCross = _random.NextDouble() < crossChance;

        if (preferCross && isCross) attackSkill *= 1.10;

        if (isCross)
        {
            attackSkill *= target.Player.GetSkillFactor(SkillType.Crossing, 1.20);
            attackSkill *= target.Player.GetSkillFactor(SkillType.Speed, 1.08);
        }
        else
        {
            attackSkill *= target.Player.GetSkillFactor(SkillType.Dribbling, 1.20);
            attackSkill *= target.Player.GetSkillFactor(SkillType.Technique, 1.12);
            attackSkill *= target.Player.GetSkillFactor(SkillType.Speed, 1.08);
        }

        double defendSkill = defender != null
            ? defender.CurrentRating * defenderScale
            : 1.0;
        if (defender != null)
        {
            defendSkill *= defender.Player.GetSkillFactor(SkillType.Tackling, 1.20);
            defendSkill *= defender.Player.GetSkillFactor(SkillType.BackFour, 1.08);
            defendSkill *= defender.Player.GetSkillFactor(SkillType.Speed, 1.08);
        }

        defendSkill *= GetDefenseModifier(defenderTactics);
        attackSkill *= defenderOffsideMod;

        double atkPower = S(attackSkill);
        double defPower = S(defendSkill);

        if (defender != null &&
            _random.NextDouble() < 0.40 + DuelShare(defPower, atkPower) * 0.30)
        {
            Rate(defender, 0.25);
            Rate(target, -0.15);
            sb.Append(Tr.F($"Stopped by {defender.Player.ShortName}!"));
            return new AttackResult
            {
                Minute        = minute,
                IsGoal        = false,
                IsOnTarget    = false,
                IsHomeTeam    = isHomeTeam,
                Description   = sb.ToString(),
                MainPlayer    = target.Player,
                AssistPlayer  = playmaker.Player,
                KeeperPlayer  = null
            };
        }

        Rate(target, 0.20);
        Rate(defender, -0.25);

        // --- Shot phase ---
        double keeperSkill = defend.Keeper != null
            ? defend.Keeper.CurrentRating
            : 1.0;

        if (isCross)
        {
            var headerSlot = PickWeighted(outfield.Where(p => p != target),
                p => GetHeaderWeight(p) * MarkingFactor(p)) ?? target;
            sb.Append(Tr.F($"Cross comes in to {headerSlot.Player.ShortName}... "));

            double headerSkill = headerSlot.CurrentRating * GetFinishingFactor(headerSlot.AssignedPosition);
            headerSkill *= headerSlot.Player.GetSkillFactor(SkillType.Heading, 1.25);
            headerSkill *= headerSlot.Player.GetSkillFactor(SkillType.GoalInstinct, 1.10);
            headerSkill *= TacticEffects.GetFinishing(attackerTactics, defenderTactics);

            double saveQuality = keeperSkill;
            if (defend.Keeper != null)
            {
                saveQuality *= defend.Keeper.Player.GetSkillFactor(SkillType.Reflexes, 1.15);
                saveQuality *= defend.Keeper.Player.GetSkillFactor(SkillType.Crossing, 1.15);
                saveQuality *= TacticEffects.GetKeeping(defenderTactics, attackerTactics, isCross);
            }

            var header = ResolveShot(sb, minute, isHomeTeam, config,
                headerSkill, saveQuality,
                headerSlot.Player, target.Player, defend.Keeper?.Player,
                isHeader: true, isNeutralGround);
            RateShot(header, headerSlot);
            return header;
        }
        else
        {
            sb.Append(Tr.T("He shoots! "));

            double shotSkill = target.CurrentRating * GetFinishingFactor(target.AssignedPosition);
            shotSkill *= target.Player.GetSkillFactor(SkillType.ShotPower, 1.18);
            shotSkill *= target.Player.GetSkillFactor(SkillType.GoalInstinct, 1.18);
            shotSkill *= target.Player.GetSkillFactor(SkillType.Technique, 1.08);
            shotSkill *= TacticEffects.GetFinishing(attackerTactics, defenderTactics);

            double saveQuality = keeperSkill;
            if (defend.Keeper != null)
            {
                saveQuality *= defend.Keeper.Player.GetSkillFactor(SkillType.Reflexes, 1.20);
                saveQuality *= defend.Keeper.Player.GetSkillFactor(SkillType.OneOnOne, 1.15);
                saveQuality *= TacticEffects.GetKeeping(defenderTactics, attackerTactics, isCross);
            }

            var shot = ResolveShot(sb, minute, isHomeTeam, config,
                shotSkill, saveQuality,
                target.Player, playmaker.Player, defend.Keeper?.Player,
                isHeader: false, isNeutralGround);
            RateShot(shot, target);
            return shot;
        }
    }

    // -----------------------------------------------------------------------
    // Set pieces
    // -----------------------------------------------------------------------

    // Share of all chances
    private const double PenaltyShare = 0.0072;
    private const double FreeKickShare = 0.04;
    private const double CornerShare = 0.17;

    private static IEnumerable<SquadSlot> GetSlots(SquadGroup group) =>
        group.Attackers.Concat(group.Midfielders).Concat(group.Defenders).Concat(group.Keeper == null ? [] : [group.Keeper]);

    private static SquadSlot? FindSlot(SquadGroup group, Player? player) => GetSlots(group).FirstOrDefault(s => s.Player == player);

    private static SquadSlot? PickTaker(SquadGroup group, TeamRole role) =>
        FindSlot(group, RolePicker.Pick(role, group.Roles?.Get(role), GetSlots(group).Select(s => s.Player)));

    /// <summary>Difference of two ratings as a small plus or minus for the chance.</summary>
    private static double Compare(double rating, double otherRating, double weight) => Math.Clamp((rating - otherRating) * weight, -0.06, 0.06);

    /// <summary>Chance of a goal from the spot, also in a penalty shootout.</summary>
    public static double GetPenaltyChance(SquadSlot taker, SquadSlot? keeper, double takerScale = 1.0) => Math.Clamp(
        0.70 + RolePicker.GetPenaltySkill(taker.Player) * 0.01
        + Compare(taker.CurrentRating * takerScale, keeper?.CurrentRating ?? 1.0, 0.01)
        - ((keeper?.Player.GetSkillFactor(SkillType.PenaltyKiller, 1.12) ?? 1) - 1), 0.50, 0.92);

    private AttackResult? ShootPenalty(SquadGroup attack, SquadGroup defend, bool isHomeTeam, int minute, double attackerScale)
    {
        if (PickTaker(attack, TeamRole.Penalties) is not { } taker) return null;
        var keeper = defend.Keeper;
        return ResolveSetPiece(Tr.F($"Penalty! {taker.Player.ShortName} takes it. "), GetPenaltyChance(taker, keeper, attackerScale), 0.75,
            isHomeTeam, minute, taker.Player, keeper?.Player, isPenalty: true);
    }

    private AttackResult? ShootFreeKick(SquadGroup attack, SquadGroup defend, bool isHomeTeam, int minute, double attackerScale)
    {
        if (PickTaker(attack, TeamRole.FreeKicks) is not { } taker) return null;
        double chance = 0.01 + RolePicker.GetFreeKickSkill(taker.Player) * 0.0065
            + Compare(taker.CurrentRating * attackerScale, defend.Keeper?.CurrentRating ?? 1.0, 0.006);
        if (!IsKeeper(defend.Keeper?.Player)) chance *= NoKeeperFactor;
        return ResolveSetPiece(Tr.F($"Free kick from {taker.Player.ShortName}... "), Math.Clamp(chance, 0.02, 0.20), 0.40,
            isHomeTeam, minute, taker.Player, defend.Keeper?.Player, isPenalty: false);
    }

    private AttackResult ResolveSetPiece(string text, double goalChance, double onTargetShare, bool isHomeTeam, int minute,
        Player taker, Player? keeper, bool isPenalty)
    {
        bool isGoal = _random.NextDouble() < goalChance;
        bool isOnTarget = isGoal || _random.NextDouble() < onTargetShare;
        taker.SetPieces.Add(isPenalty ? TeamRole.Penalties : TeamRole.FreeKicks, isGoal);
        return new AttackResult
        {
            Minute       = minute,
            IsGoal       = isGoal,
            IsOnTarget   = isOnTarget,
            IsHomeTeam   = isHomeTeam,
            IsPenalty    = isPenalty,
            IsFreekick   = !isPenalty,
            Description  = text + (isGoal ? Tr.T("GOAL!!!") : isOnTarget ? Tr.T("Saved!") : Tr.T("Wide!")),
            MainPlayer   = taker,
            KeeperPlayer = keeper
        };
    }

    /// <summary>Null if the ball does not reach anybody.</summary>
    private AttackResult? TakeCorner(SquadGroup attack, SquadGroup defend, bool isHomeTeam, int minute, GameConfig config, double attackerScale,
        TacticSettings attackerTactics, TacticSettings defenderTactics, bool isNeutralGround)
    {
        if (PickTaker(attack, TeamRole.Corners) is not { } taker) return null;
        if (_random.NextDouble() > 0.075 + RolePicker.GetCornerSkill(taker.Player) * 0.012)
        {
            taker.Player.SetPieces.Add(TeamRole.Corners, false);
            return null;
        }

        // The tall defenders come forward
        var header = PickWeighted(GetSlots(attack).Where(s => s != taker), s =>
            GetHeaderWeight(s) * (s.AssignedPosition is Position.CB or Position.SW ? 2.0 : 1.0));
        if (header == null) return null;

        double skill = header.CurrentRating * attackerScale * GetFinishingFactor(header.AssignedPosition);
        skill *= header.Player.GetSkillFactor(SkillType.Heading, 1.25);
        skill *= TacticEffects.GetFinishing(attackerTactics, defenderTactics);
        double save = defend.Keeper?.CurrentRating ?? 1.0;
        save *= defend.Keeper?.Player.GetSkillFactor(SkillType.Crossing, 1.15) ?? 1;
        save *= defend.Keeper?.Player.GetSkillFactor(SkillType.Punching, 1.10) ?? 1;

        var text = new StringBuilder(Tr.F($"Corner from {taker.Player.ShortName} to {header.Player.ShortName}... "));
        var result = ResolveShot(text, minute, isHomeTeam, config, skill, save, header.Player, taker.Player, defend.Keeper?.Player, isHeader: true, isNeutralGround);
        taker.Player.SetPieces.Add(TeamRole.Corners, result.IsGoal);
        return result;
    }

    // Nobody wants to lose the point at the end
    private const int CautiousFrom = 75;
    private const double Caution = 0.35;

    /// <summary>True if an attack comes to nothing, because both teams are careful in the last minutes of a drawn match.</summary>
    public bool IsTooCautious(int minute, bool isDrawn) => isDrawn && minute is >= CautiousFrom and <= 90 && _random.NextDouble() < Caution;

    // -----------------------------------------------------------------------
    // Shot resolution
    // -----------------------------------------------------------------------

    // With the usual home advantage of 1.10 it is 0.18 at home and 0.11 away
    private const double UsualShotChance = 0.145;
    private const double HomeShotBonus = 0.35;

    // Somebody else in goal, or nobody at all: almost every good shot goes in
    private const double NoKeeperFactor = 1.5;

    private static bool IsKeeper(Player? player) => player?.Position == Position.GK;

    public AttackResult ResolveShot(
        StringBuilder sb, int minute, bool isHomeTeam, GameConfig config,
        double attackerSkill, double keeperSkill,
        Player mainPlayer, Player assister, Player? keeper,
        bool isHeader, bool isNeutralGround = false)
    {
        double atkPower  = S(attackerSkill);
        double keepPower = S(keeperSkill);

        double skillRatio = DuelShare(atkPower, keepPower);
        double homeBonus = isNeutralGround ? 0 : (config.HomeAdvantageMultiplier - 1) * HomeShotBonus;
        double baseChance = UsualShotChance + (isHomeTeam ? homeBonus : -homeBonus);
        double goalChance = baseChance + skillRatio * (config.BaseFinishingChance - baseChance);
        goalChance /= (config.BaseSaveChance + _random.NextDouble() * config.VarianceFactor);
        if (!IsKeeper(keeper)) goalChance *= NoKeeperFactor;
        goalChance = Math.Clamp(goalChance, 0.05, 0.75);

        bool isGoal = _random.NextDouble() < goalChance;

        if (isGoal)
        {
            sb.Append(isHeader ? Tr.T("HEADER GOAL!!!") : Tr.T("GOAL!!!"));
            return new AttackResult
            {
                Minute       = minute,
                IsGoal       = true,
                IsOnTarget   = true,
                IsHomeTeam   = isHomeTeam,
                IsHeader     = isHeader,
                Description  = sb.ToString(),
                MainPlayer   = mainPlayer,
                AssistPlayer = assister,
                KeeperPlayer = keeper
            };
        }

        bool onTarget = _random.NextDouble() > 0.55;
        sb.Append(onTarget
            ? (isHeader ? Tr.T("Saved by the keeper!") : Tr.T("Saved!"))
            : (isHeader ? Tr.T("He heads it wide!")    : Tr.T("Wide!")));

        return new AttackResult
        {
            Minute       = minute,
            IsGoal       = false,
            IsOnTarget   = onTarget,
            IsHomeTeam   = isHomeTeam,
            IsHeader     = isHeader,
            Description  = sb.ToString(),
            MainPlayer   = mainPlayer,
            AssistPlayer = assister,
            KeeperPlayer = keeper
        };
    }

    // -----------------------------------------------------------------------
    // Day form fluctuation
    // -----------------------------------------------------------------------

    /// <summary>
    /// Hidden strength factor of a player for one match: mostly within 12 % of normal,
    /// never more than 36 % away from it.
    /// </summary>
    public double RollDayForm()
    {
        // The sum of three rolls makes extreme days rare
        double roll = _random.NextDouble() + _random.NextDouble() + _random.NextDouble() - 1.5;
        return 1.0 + roll * 0.24;
    }

    public void ApplyDayForm(Team team)
    {
        foreach (var player in team.Players)
        {
            int fluctuation = _random.Next(-2, 3);
            player.Form = Math.Clamp(player.Form + fluctuation, 0, 20);
        }
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    public int PickMinute(HashSet<int> usedMinutes, int firstMinute = 1, int lastMinute = 90)
    {
        int minute = _random.Next(firstMinute, lastMinute + 1);
        if (!usedMinutes.Contains(minute)) return minute;

        for (int i = 0; i < 15; i++)
        {
            int m = _random.Next(firstMinute, lastMinute + 1);
            if (!usedMinutes.Contains(m)) return m;
        }
        return minute;
    }

    public SquadSlot? PickPlayer(List<SquadSlot> players)
    {
        if (players.Count == 0) return null;
        return players[_random.Next(players.Count)];
    }

    /// <summary>Picks a player at random, a double weight means twice as often.</summary>
    private SquadSlot? PickWeighted(IEnumerable<SquadSlot> players, Func<SquadSlot, double> getWeight)
    {
        var weighted = players.Select(p => (Slot: p, Weight: getWeight(p))).Where(p => p.Weight > 0).ToList();
        if (weighted.Count == 0) return null;

        double roll = _random.NextDouble() * weighted.Sum(p => p.Weight);
        foreach (var (slot, weight) in weighted)
        {
            roll -= weight;
            if (roll < 0) return slot;
        }
        return weighted[^1].Slot;
    }
}