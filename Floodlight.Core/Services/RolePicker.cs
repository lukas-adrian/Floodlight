using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Who is suited for captain, penalties, free kicks and corners.</summary>
public static class RolePicker
{
    public const double MaxLeadership = 0.015;

    private static bool Is(Player player, PlayerCharacter character) => player.Character1 == character || player.Character2 == character;

    /// <summary>Plus or minus for a special skill, the level can be negative.</summary>
    private static double Skill(Player player, SkillType type, double points)
    {
        int level = player.Skills.FirstOrDefault(s => s.Type == type)?.Level ?? 0;
        return level > 0 ? points : level < 0 ? -points : 0;
    }

    /// <summary>Strength the captain adds to the whole team or takes away from it.</summary>
    public static double GetLeadership(Player player, DateTime? today = null)
    {
        double value = 0;
        foreach (var (character, points) in Characters)
            if (Is(player, character)) value += points;
        if (today is { } date)
        {
            int age = player.GetAge(date);
            if (age >= 28) value += 0.002;
            else if (age <= 21) value -= 0.003;
        }
        return Math.Clamp(value, -MaxLeadership, MaxLeadership);
    }

    private static readonly (PlayerCharacter Character, double Points)[] Characters =
    [
        (PlayerCharacter.Leader, 0.012), (PlayerCharacter.Figurehead, 0.010), (PlayerCharacter.ModelProfessional, 0.006),
        (PlayerCharacter.NervesOfSteel, 0.006), (PlayerCharacter.Cheerful, 0.003), (PlayerCharacter.ClubFan, 0.003),
        (PlayerCharacter.Troublemaker, -0.010), (PlayerCharacter.ScandalMonger, -0.006), (PlayerCharacter.BundleOfNerves, -0.006),
        (PlayerCharacter.Sulky, -0.006), (PlayerCharacter.TeenStar, -0.006), (PlayerCharacter.Hothead, -0.004)
    ];

    public static double GetPenaltySkill(Player player) => player.MainSkill * 0.5 + Skill(player, SkillType.Penalties, 4)
        + (Is(player, PlayerCharacter.NervesOfSteel) ? 1.5 : 0) - (Is(player, PlayerCharacter.BundleOfNerves) ? 2 : 0);

    public static double GetFreeKickSkill(Player player) => player.MainSkill * 0.5 + Skill(player, SkillType.FreeKicks, 4)
        + Skill(player, SkillType.ShotPower, 1) + Skill(player, SkillType.Technique, 1);

    public static double GetCornerSkill(Player player) => player.MainSkill * 0.3 + Skill(player, SkillType.Crossing, 4)
        + Skill(player, SkillType.FreeKicks, 1) + Skill(player, SkillType.Passing, 1);

    /// <summary>The higher the better, only comparable within one role.</summary>
    public static double GetSkill(TeamRole role, Player player, DateTime? today = null) => role switch
    {
        TeamRole.Captain   => GetLeadership(player, today) * 200 + player.MainSkill,
        TeamRole.Penalties => GetPenaltySkill(player),
        TeamRole.FreeKicks => GetFreeKickSkill(player),
        _                  => GetCornerSkill(player)
    };

    /// <summary>The chosen player if he is there, otherwise the best one. A goalkeeper only takes a set piece if he was chosen.</summary>
    public static Player? Pick(TeamRole role, int? chosenId, IEnumerable<Player> players, DateTime? today = null)
    {
        var all = players.ToList();
        return all.FirstOrDefault(p => p.Id == chosenId)
            ?? all.Where(p => role == TeamRole.Captain || p.Position != Position.GK).MaxBy(p => GetSkill(role, p, today))
            ?? all.FirstOrDefault();
    }
}
