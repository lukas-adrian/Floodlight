using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Which special skills players have. Follows the shares in the Anstoss data.</summary>
public static class SkillCatalog
{
    // Whoever learns another one forgets one of them
    public const int MaxStrengths = 3;
    // Goalkeepers are at their best for longer
    public const int FirstAge = 31;
    public const int FirstKeeperAge = 34;
    private const double AgeChance = 0.10;
    private const double AgeChancePerYear = 0.03;
    private const double WeaknessChance = 0.5;

    /// <summary>The skills that go with the age.</summary>
    private static SkillType[] GetAgeSkills(Position position) =>
        position == Position.GK ? [SkillType.Reflexes, SkillType.RushingOut] : [SkillType.Speed, SkillType.Stamina];

    /// <summary>
    /// Old players sometimes lose a skill of their body. Who has none of them gets a weakness, but never more than one.
    /// Returns the skill, null if nothing happens. share = part of the year.
    /// </summary>
    public static PlayerSkill? GrowOld(Player player, int age, double share, Random random)
    {
        int years = age - (player.Position == Position.GK ? FirstKeeperAge : FirstAge);
        if (years < 0 || random.NextDouble() >= (AgeChance + years * AgeChancePerYear) * share) return null;
        var types = GetAgeSkills(player.Position);
        if (player.Skills.Where(s => s.Level > 0 && types.Contains(s.Type)).ToList() is { Count: > 0 } strengths)
        {
            var lost = strengths[random.Next(strengths.Count)];
            (lost.Level, lost.Progress) = (0, 0);
            return lost;
        }
        if (player.Skills.Any(s => s.Level < 0) || random.NextDouble() >= WeaknessChance) return null;
        var type = types[random.Next(types.Length)];
        var skill = player.Skills.FirstOrDefault(s => s.Type == type);
        if (skill == null) player.Skills.Add(skill = new PlayerSkill { PlayerId = player.Id, Type = type });
        (skill.Level, skill.Progress) = (-1, 0);
        return skill;
    }

    /// <summary>Good players have more special skills: 0.25 on average up to strength 5, 1.7 at 11.</summary>
    public static double GetExpectedCount(double mainSkill) =>
        mainSkill <= 5.0 ? 0.25 : 0.25 + Math.Pow((mainSkill - 5.0) / 6.0, 1.5) * 1.5;

    /// <summary>Adds a skill that fits the position. Does nothing if the player has them all.</summary>
    public static void AddSkill(Player player, Random random)
    {
        var free = GetSkills(player.Position).Where(s => player.Skills.All(owned => owned.Type != s)).ToList();
        if (free.Count == 0 || player.Skills.Count(s => s.Level > 0) >= MaxStrengths) return;

        // The first skills of a position are the most common ones
        int index = Math.Min(random.Next(free.Count), random.Next(free.Count));
        player.Skills.Add(new PlayerSkill { PlayerId = player.Id, Type = free[index], Level = 1 });
    }

    /// <summary>The skills a player of this position can learn.</summary>
    public static SkillType[] GetSkills(Position position) => position switch
    {
        Position.GK                 => [SkillType.Reflexes, SkillType.Punching, SkillType.PenaltyKiller,
                                        SkillType.Crossing, SkillType.RushingOut, SkillType.BallSecurity],
        Position.CB or Position.SW  => [SkillType.Heading, SkillType.Tackling, SkillType.BackFour, SkillType.Speed],
        Position.LB or Position.RB
            or Position.LWB or Position.RWB
                                    => [SkillType.Tackling, SkillType.Crossing, SkillType.Speed, SkillType.Stamina],
        Position.DM or Position.CM  => [SkillType.Tackling, SkillType.Vision, SkillType.Stamina,
                                        SkillType.BallHolding, SkillType.Playmaker, SkillType.Heading],
        Position.AM                 => [SkillType.Technique, SkillType.Playmaker, SkillType.Stamina,
                                        SkillType.Speed, SkillType.BallWizard, SkillType.Vision, SkillType.ShotPower],
        Position.ST                 => [SkillType.GoalInstinct, SkillType.Heading, SkillType.Speed,
                                        SkillType.Tackling, SkillType.ShotPower, SkillType.Technique],
        _                           => [SkillType.Speed, SkillType.Crossing, SkillType.Technique,
                                        SkillType.Dribbling, SkillType.Stamina, SkillType.ShotPower]
    };
}
