using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.Core.Services;

/// <summary>
/// How well a team presses, from 0 to 100. Everybody on the pitch takes part: stamina and tackling count,
/// both rise slowly with the training "Pressing". Fast players help a little. What was rehearsed lately counts, too.
/// </summary>
public static class PressingStrength
{
    private const double Base = 30;
    private const double Training = 60;
    private const double Speed = 10;

    private const double UsualFactor = 0.90;
    private const double UsualStrength = 45;
    private const double FactorPerPoint = 0.002;

    private static readonly SkillType[] Skills = [SkillType.Stamina, SkillType.Tackling];

    public static double GetStrength(SquadGroup squad)
    {
        var players = squad.Defenders.Concat(squad.Midfielders).Concat(squad.Attackers).Select(s => s.Player).ToList();
        if (players.Count == 0) return 0;
        double training = players.Average(GetTraining);
        double speed = players.Average(p => p.HasSkill(SkillType.Speed) ? 1.0 : p.HasWeakness(SkillType.Speed) ? -0.5 : 0.0);
        return Math.Clamp(Base + Training * training + Speed * speed + (squad.Drill?.Pressing ?? 0) / 100 * TeamDrill.MaxBonus, 0, 100);
    }

    /// <summary>What is left of the strength of the other midfield, 1 = no pressing.</summary>
    public static double GetFactor(SquadGroup squad, TacticSettings tactics) => tactics.Pressing
        ? UsualFactor - (GetStrength(squad) - UsualStrength) * FactorPerPoint
        : 1.0;

    // Only what the position can learn, half learned is half as good
    private static double GetTraining(Player player) => SkillCatalog.GetSkills(player.Position).Where(Skills.Contains)
        .Select(type => player.HasSkill(type) ? 1
            : player.Skills.FirstOrDefault(s => s.Type == type) is { Level: 0 } skill ? Math.Clamp(skill.Progress / 100, 0, 1) : 0)
        .DefaultIfEmpty(0).Average();
}
