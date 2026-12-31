using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;

namespace Floodlight.Core.Services;

/// <summary>
/// Match engine calibrated for 0–13 PitchMatchRating scale (Anstoss 3 style).
/// Player strength comes from Player.CalculateMatchRating(assignedPosition),
/// which already incorporates MainSkill, Motivation, Form, and Condition.
/// Tactics, special skills, and config values all feed into per-chance resolution.
/// </summary>
public class SimpleMatchEngineSimple : IMatchEngineSimple
{
    private readonly Random _random = new();

    // --- Core scaling ---
    // Maps a 0–13 pitch rating to a power value used in ratio comparisons.
    // Exponent ~1.5 gives meaningful but not extreme differentiation.
    private double S(double pitchRating) => Math.Pow(Math.Max(0.1, pitchRating) / 6.5, 1.5);

    // Clamps a ratio so a big skill gap doesn't cause cricket scores.
    private double ClampRatio(double ratio, double max) => Math.Min(ratio, max);

    public MatchResultSimple SimulateMatch(MatchSquad home, MatchSquad away, GameConfig config, bool isNeutralGround = false)
    {
        var result = new MatchResultSimple();

        // Day form fluctuation (small random adjustment to Form each match)
        ApplyDayForm(home.Team);
        ApplyDayForm(away.Team);

        var homeSquad = new SquadData(home);
        var awaySquad = new SquadData(away);

        // --- Tactic modifiers (computed once per match) ---
        var homeTactics = home.Tactics ?? TacticSettings.CreateDefault();
        var awayTactics = away.Tactics ?? TacticSettings.CreateDefault();

        double homeAttackMod = GetAttackModifier(homeTactics);
        double homeDefenseMod = GetDefenseModifier(homeTactics);
        double awayAttackMod = GetAttackModifier(awayTactics);
        double awayDefenseMod = GetDefenseModifier(awayTactics);

        // Pressing: reduces opponent midfield passing efficiency
        double homePressingMod = homeTactics.Pressing ? 0.90 : 1.0; // applied to away mid
        double awayPressingMod = awayTactics.Pressing ? 0.90 : 1.0; // applied to home mid

        // Offside trap: reduces opponent attack success rate
        double homeOffsideMod = homeTactics.OffsideTrap ? 0.88 : 1.0; // applied to away attacks
        double awayOffsideMod = awayTactics.OffsideTrap ? 0.88 : 1.0; // applied to home attacks

        // --- Possession / chances split via midfield strength ---
        double homeMidStr = CalculateLineStrength(homeSquad.Midfielders, isMidfield: true) * awayPressingMod;
        double awayMidStr = CalculateLineStrength(awaySquad.Midfielders, isMidfield: true) * homePressingMod;

        if (!isNeutralGround) homeMidStr *= config.HomeAdvantageMultiplier;

        double homePoss = S(homeMidStr) / (S(homeMidStr) + S(awayMidStr));
        homePoss += (_random.NextDouble() * 0.06) - 0.03; // ±3% variance
        homePoss = Math.Clamp(homePoss, 0.30, 0.70);

        result.HomePossession = homePoss;
        result.AwayPossession = 1.0 - homePoss;

        // Chances split by possession, then play style adjusts total aggression
        int totalChances = config.TotalChancesInMatch;
        int homeChances = (int)Math.Round(totalChances * homePoss);
        int awayChances = totalChances - homeChances; // always adds up to total

        if (!isNeutralGround)
            homeChances = (int)Math.Round(homeChances * 1.05);

// Apply attack modifier AFTER split, as extra chances beyond the pool
        if (homeAttackMod > 1.0) homeChances += (int)Math.Round(totalChances * (homeAttackMod - 1.0) * 0.5);
        if (awayAttackMod > 1.0) awayChances += (int)Math.Round(totalChances * (awayAttackMod - 1.0) * 0.5);

        // Home ground gives a small extra chance bonus
        if (!isNeutralGround)
            homeChances = (int)Math.Round(homeChances * 1.05);

        var usedMinutes = new HashSet<int>();

        for (int i = 0; i < homeChances; i++)
        {
            var ev = SimulateAttack(
                homeSquad, awaySquad,
                isHomeTeam: true,
                usedMinutes, result, config,
                isNeutralGround,
                attackerTactics: homeTactics,
                defenderTactics: awayTactics,
                defenderOffsideMod: awayOffsideMod);

            if (ev != null)
            {
                if (ev.Type == MatchEventTypeSimple.Goal) result.HomeGoals++;
                result.Events.Add(ev);
                usedMinutes.Add(ev.Minute);
            }
        }

        for (int i = 0; i < awayChances; i++)
        {
            var ev = SimulateAttack(
                awaySquad, homeSquad,
                isHomeTeam: false,
                usedMinutes, result, config,
                isNeutralGround,
                attackerTactics: awayTactics,
                defenderTactics: homeTactics,
                defenderOffsideMod: homeOffsideMod);

            if (ev != null)
            {
                if (ev.Type == MatchEventTypeSimple.Goal) result.AwayGoals++;
                result.Events.Add(ev);
                usedMinutes.Add(ev.Minute);
            }
        }

        result.Events.Sort((a, b) => a.Minute.CompareTo(b.Minute));
        return result;
    }

    // -----------------------------------------------------------------------
    // Tactic modifiers
    // -----------------------------------------------------------------------

    /// <summary>How aggressively this team attacks (affects chances generated).</summary>
    private double GetAttackModifier(TacticSettings t)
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
            Commitment.None        => 0.80,
            Commitment.Low         => 0.90,
            Commitment.Normal100   => 1.00,
            Commitment.Percent110  => 1.08,
            Commitment.Percent120  => 1.15,
            Commitment.Percent150  => 1.30,
            _                      => 1.00
        };

        // Special tactics that push forward
        if (t.SpecialTactic == SpecialTactic.ShootOnSight) mod *= 1.10;
        if (t.SpecialTactic == SpecialTactic.EndToEnd)     mod *= 1.05;

        return mod;
    }

    /// <summary>How well this team defends (affects opponent finishing success).</summary>
    private double GetDefenseModifier(TacticSettings t)
    {
        double mod = t.PlayStyle switch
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

        if (t.SpecialTactic == SpecialTactic.ClearBall) mod *= 1.10;
        if (t.SpecialTactic == SpecialTactic.CalmDown)  mod *= 1.05;

        return mod;
    }

    // -----------------------------------------------------------------------
    // Line strength
    // -----------------------------------------------------------------------

    private double CalculateLineStrength(List<PlayerSlot> players, bool isMidfield = false)
    {
        double total = 0;
        foreach (var ps in players)
        {
            var p = ps.Player;
            // PitchMatchRating is already adjusted for position, motivation, form, condition
            double rating = p.CalculateMatchRating(ps.AssignedPosition);

            // Special skill bonuses on line strength
            if (isMidfield)
            {
                if (p.HasSkill(SkillType.Playmaker))  rating *= 1.12;
                if (p.HasSkill(SkillType.Vision))     rating *= 1.06;
                if (p.HasSkill(SkillType.BallHolding)) rating *= 1.06;
                if (p.HasSkill(SkillType.Passing))    rating *= 1.05;
            }
            else
            {
                if (p.HasSkill(SkillType.BackFour))   rating *= 1.08;
                if (p.HasSkill(SkillType.Tackling))   rating *= 1.06;
            }

            total += rating;
        }
        // Return average so S() works correctly on 0–13 scale
        return players.Count > 0 ? total / players.Count : 1.0;
    }

    // -----------------------------------------------------------------------
    // Single attack resolution
    // -----------------------------------------------------------------------

    private MatchEventSimple? SimulateAttack(
        SquadData attack, SquadData defend,
        bool isHomeTeam,
        HashSet<int> usedMinutes,
        MatchResultSimple stats,
        GameConfig config,
        bool isNeutralGround,
        TacticSettings attackerTactics,
        TacticSettings defenderTactics,
        double defenderOffsideMod)
    {
        int minute = PickMinute(usedMinutes);
        var sb = new StringBuilder();

        // --- Pick participants ---
        var playmaker   = PickPlayer(attack.Midfielders) ?? PickPlayer(attack.Defenders);
        var target      = PickPlayer(attack.Attackers)   ?? PickPlayer(attack.Midfielders);
        var interceptor = PickPlayer(defend.Midfielders) ?? PickPlayer(defend.Defenders);

        if (playmaker == null || target == null) return null;

        // --- Pass / build-up phase ---
        double passSkill = playmaker.Player.CalculateMatchRating(playmaker.AssignedPosition);
        if (playmaker.Player.HasSkill(SkillType.Playmaker)) passSkill *= 1.20;
        if (playmaker.Player.HasSkill(SkillType.Vision))    passSkill *= 1.12;
        if (playmaker.Player.HasSkill(SkillType.Passing))   passSkill *= 1.15;

        // Long ball tactic: bypasses midfield intercept but reduces quality
        bool useLongBall = attackerTactics.SpecialTactic == SpecialTactic.LongBallsToStrikers;
        if (useLongBall) passSkill *= 0.85; // less precise but skips press

        double interceptSkill = interceptor != null
            ? interceptor.Player.CalculateMatchRating(interceptor.AssignedPosition)
            : 1.0;
        if (interceptor != null)
        {
            if (interceptor.Player.HasSkill(SkillType.Tackling)) interceptSkill *= 1.15;
            if (interceptor.Player.HasSkill(SkillType.Vision))   interceptSkill *= 1.08;
        }

        //double homeBonus = (isHomeTeam && !isNeutralGround) ? config.HomeAdvantageMultiplier : 1.0;

        double passPower = S(passSkill);// * homeBonus;
        double interPower = useLongBall ? S(interceptSkill) * 0.60 : S(interceptSkill);

        // Intercept check — attack fails if interceptor wins
        if (_random.NextDouble() < 0.38 + (interPower / (passPower + interPower)) * 0.27)
            return null;

        sb.Append($"{playmaker.Player.ShortName} plays a ball to {target.Player.ShortName}. ");

        // --- Dribble / advance phase ---
        var defender = PickPlayer(defend.Defenders);

        double attackSkill = target.Player.CalculateMatchRating(target.AssignedPosition);
        bool isCross = target.AssignedPosition is Position.LW or Position.RW or Position.LM or Position.RM;

        // Attack-side tactic: crossing / winger play
        bool preferCross = attackerTactics.SpecialTactic == SpecialTactic.HighCrosses
                        || (attackerTactics.AttackSide & (AttackSide.Wings)) != 0;
        if (preferCross && isCross) attackSkill *= 1.10;

        if (isCross)
        {
            if (target.Player.HasSkill(SkillType.Crossing)) attackSkill *= 1.20;
            if (target.Player.HasSkill(SkillType.Speed))    attackSkill *= 1.08;
        }
        else
        {
            if (target.Player.HasSkill(SkillType.Dribbling))  attackSkill *= 1.20;
            if (target.Player.HasSkill(SkillType.Technique))  attackSkill *= 1.12;
            if (target.Player.HasSkill(SkillType.Speed))      attackSkill *= 1.08;
        }

        double defendSkill = defender != null
            ? defender.Player.CalculateMatchRating(defender.AssignedPosition)
            : 1.0;
        if (defender != null)
        {
            if (defender.Player.HasSkill(SkillType.Tackling)) defendSkill *= 1.20;
            if (defender.Player.HasSkill(SkillType.BackFour)) defendSkill *= 1.08;
            if (defender.Player.HasSkill(SkillType.Speed))    defendSkill *= 1.08;
        }

        // Defender's tactic defensive bonus
        double defTacticMod = GetDefenseModifier(defenderTactics);
        defendSkill *= defTacticMod;

        // Offside trap reduces attacker effectiveness
        attackSkill *= defenderOffsideMod;

        double atkPower = S(attackSkill);// * homeBonus;
        double defPower = S(defendSkill);

        if (defender != null && _random.NextDouble() < 0.40 + (defPower / (atkPower + defPower)) * 0.30)
        {
            sb.Append($"Stopped by {defender.Player.ShortName}!");
            return new MatchEventSimple
            {
                Minute = minute, Type = MatchEventTypeSimple.Miss, IsHomeTeam = isHomeTeam,
                Description = sb.ToString(), MainPlayer = target.Player, SecondaryPlayer = defender.Player
            };
        }

        // --- Shot phase ---
        if (isHomeTeam) stats.HomeShots++; else stats.AwayShots++;

        var keeper = defend.Keeper;
        double keeperSkill = keeper != null
            ? keeper.Player.CalculateMatchRating(keeper.AssignedPosition)
            : 1.0;

        if (isCross)
        {
            // Pick a header target (preferably a striker)
            var headerSlot = PickPlayer(attack.Attackers) ?? target;
            sb.Append($"Cross comes in to {headerSlot.Player.ShortName}... ");

            double headerSkill = headerSlot.Player.CalculateMatchRating(headerSlot.AssignedPosition);
            if (headerSlot.Player.HasSkill(SkillType.Heading))     headerSkill *= 1.25;
            if (headerSlot.Player.HasSkill(SkillType.GoalInstinct)) headerSkill *= 1.10;

            double saveQuality = keeperSkill;
            if (keeper != null)
            {
                if (keeper.Player.HasSkill(SkillType.Reflexes))  saveQuality *= 1.15;
                if (keeper.Player.HasSkill(SkillType.Crossing))  saveQuality *= 1.15;
                if (defenderTactics.SweeperKeeper)               saveQuality *= 1.08;
            }

            return ResolveShot(
                sb, minute, isHomeTeam, stats, config,
                headerSkill, saveQuality,
                headerSlot.Player, target.Player, keeper?.Player,
                isHeader: true);
        }
        else
        {
            sb.Append("He shoots! ");

            double shotSkill = target.Player.CalculateMatchRating(target.AssignedPosition);
            if (target.Player.HasSkill(SkillType.ShotPower))   shotSkill *= 1.18;
            if (target.Player.HasSkill(SkillType.GoalInstinct)) shotSkill *= 1.18;
            if (target.Player.HasSkill(SkillType.Technique))   shotSkill *= 1.08;

            // ShootOnSight tactic
            if (attackerTactics.SpecialTactic == SpecialTactic.ShootOnSight) shotSkill *= 1.08;

            double saveQuality = keeperSkill;
            if (keeper != null)
            {
                if (keeper.Player.HasSkill(SkillType.Reflexes))  saveQuality *= 1.20;
                if (keeper.Player.HasSkill(SkillType.OneOnOne))  saveQuality *= 1.15;
                if (defenderTactics.SweeperKeeper)               saveQuality *= 1.08;
            }

            return ResolveShot(
                sb, minute, isHomeTeam, stats, config,
                shotSkill, saveQuality,
                target.Player, playmaker.Player, keeper?.Player,
                isHeader: false);
        }
    }

    // -----------------------------------------------------------------------
    // Shot resolution (shared for direct shot and header)
    // -----------------------------------------------------------------------

    private MatchEventSimple ResolveShot(
        StringBuilder sb, int minute, bool isHomeTeam, MatchResultSimple stats, GameConfig config,
        double attackerSkill, double keeperSkill,
        Player mainPlayer, Player assister, Player? keeper,
        bool isHeader)
    {
        double atkPower  = S(attackerSkill);
        double keepPower = S(keeperSkill);

        // BaseSaveChance from config: higher = harder to score (keeper-favored variance)
        double skillRatio = atkPower / (atkPower + keepPower);
        double baseChance = isHomeTeam ? 0.18 : 0.11;
        double goalChance = baseChance + skillRatio * (config.BaseFinishingChance - baseChance);
        goalChance /= (config.BaseSaveChance + _random.NextDouble() * config.VarianceFactor);
        goalChance = Math.Clamp(goalChance, 0.05, 0.75);
        bool isGoal = _random.NextDouble() < goalChance;

        if (isGoal)
        {
            if (isHomeTeam) stats.HomeShotsOnTarget++; else stats.AwayShotsOnTarget++;
            sb.Append(isHeader ? "HEADER GOAL!!!" : "GOAL!!!");
            return new MatchEventSimple()
            {
                Minute = minute, Type = MatchEventTypeSimple.Goal, IsHomeTeam = isHomeTeam,
                Description = sb.ToString(), MainPlayer = mainPlayer, SecondaryPlayer = assister
            };
        }
        else
        {
            bool onTarget = _random.NextDouble() > 0.55;
            if (onTarget)
            {
                if (isHomeTeam) stats.HomeShotsOnTarget++; else stats.AwayShotsOnTarget++;
                sb.Append(isHeader ? "Saved by the keeper!" : "Saved!");
            }
            else
            {
                sb.Append(isHeader ? "He heads it wide!" : "Wide!");
            }
            return new MatchEventSimple
            {
                Minute = minute, Type = MatchEventTypeSimple.Miss, IsHomeTeam = isHomeTeam,
                Description = sb.ToString(), MainPlayer = mainPlayer, SecondaryPlayer = keeper
            };
        }
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private int PickMinute(HashSet<int> usedMinutes)
    {
        int minute = _random.Next(1, 91);
        if (!usedMinutes.Contains(minute)) return minute;

        for (int i = 0; i < 15; i++)
        {
            int m = _random.Next(1, 91);
            if (!usedMinutes.Contains(m)) return m;
        }
        return minute; // fallback, allow duplicate
    }

    private PlayerSlot? PickPlayer(List<PlayerSlot> players)
    {
        if (players.Count == 0) return null;
        return players[_random.Next(players.Count)];
    }

    private void ApplyDayForm(Team team)
    {
        foreach (var player in team.Players)
        {
            // Small daily fluctuation on Form (0–20 scale)
            int fluctuation = _random.Next(-2, 3);
            player.Form = Math.Clamp(player.Form + fluctuation, 0, 20);
        }
    }

    // -----------------------------------------------------------------------
    // Squad builder — maps formation slots to positional groups
    // -----------------------------------------------------------------------

    private class PlayerSlot
    {
        public Player Player { get; }
        public Position AssignedPosition { get; }

        public PlayerSlot(Player player, Position assignedPosition)
        {
            Player = player;
            AssignedPosition = assignedPosition;
        }
    }

    private class SquadData
    {
        public PlayerSlot? Keeper { get; }
        public List<PlayerSlot> Defenders   { get; } = new();
        public List<PlayerSlot> Midfielders { get; } = new();
        public List<PlayerSlot> Attackers   { get; } = new();

        public SquadData(MatchSquad squad)
        {
            foreach (var slot in squad.Formation.Slots)
            {
                if (slot.AssignedPlayer == null) continue;
                var p   = slot.AssignedPlayer;
                var pos = TacticalZoneMapper.ToPosition(slot.Zone);
                var ps  = new PlayerSlot(p, pos);

                if (slot.Zone == TacticalZone.Goalkeeper)
                    Keeper = ps;
                else if (IsDefender(slot.Zone))
                    Defenders.Add(ps);
                else if (IsMidfielder(slot.Zone))
                    Midfielders.Add(ps);
                else
                    Attackers.Add(ps);
            }
        }

        private static bool IsDefender(TacticalZone z) =>
            z is TacticalZone.Sweeper
             or TacticalZone.LeftFullback  or TacticalZone.RightFullback
             or TacticalZone.LeftCenterBack or TacticalZone.CenterBack or TacticalZone.RightCenterBack;

        private static bool IsMidfielder(TacticalZone z) =>
            z is TacticalZone.DefensiveMidfielder
             or TacticalZone.LeftMidfielder    or TacticalZone.RightMidfielder
             or TacticalZone.CentralMidfielder or TacticalZone.AttackingMidfielder;
    }
}