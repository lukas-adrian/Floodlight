using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.Core.Services;

/// <summary>
/// How well a team plays the offside trap, from 0 to 100. The centre-backs give the signal, so most of it comes
/// from their training. An untrained team gains nothing: fewer attackers get through, but who does is alone in front of the goal.
/// </summary>
public static class OffsideTrap
{
    private const double Base = 40;
    private const double Training = 45;
    private const double Speed = 10;
    private const double Keeper = 5;
    private const double PerDisciplineStep = 2;
    private const int NeutralDiscipline = 3;

    private const double UsualFactor = 0.88;
    private const double UsualStrength = 42;
    // Measured in 54,000 matches: untrained no gain, fully trained 0.12 goals less against per match
    private const double FactorPerPoint = 0.004;

    public static double GetStrength(SquadGroup squad, TacticSettings tactics)
    {
        var defenders = squad.Defenders.Select(s => s.Player).ToList();
        if (defenders.Count == 0) return 0;
        // Full-backs cannot learn it, they follow the others
        double training = defenders.Where(p => SkillCatalog.GetSkills(p.Position).Contains(SkillType.BackFour))
            .Select(GetTraining).DefaultIfEmpty(0).Average();
        double speed = defenders.Average(p => p.HasSkill(SkillType.Speed) ? 1.0 : p.HasWeakness(SkillType.Speed) ? -0.5 : 0.0);
        double keeper = squad.Keeper?.Player.HasSkill(SkillType.RushingOut) == true ? Keeper : 0;
        return Math.Clamp(Base + Training * training + Speed * speed + keeper + (squad.Drill?.OffsideTrap ?? 0) / 100 * TeamDrill.MaxBonus
            + (tactics.PositionalDiscipline - NeutralDiscipline) * PerDisciplineStep, 0, 100);
    }

    /// <summary>What is left of the strength of an attacker, 1 = no trap.</summary>
    public static double GetFactor(SquadGroup squad, TacticSettings tactics) => tactics.OffsideTrap
        ? UsualFactor - (GetStrength(squad, tactics) - UsualStrength) * FactorPerPoint
        : 1.0;

    // Half learned is half as good. Who has it as a weakness has to get rid of that first
    private static double GetTraining(Player player) => player.HasSkill(SkillType.BackFour) ? 1
        : player.Skills.FirstOrDefault(s => s.Type == SkillType.BackFour) is { Level: 0 } skill ? Math.Clamp(skill.Progress / 100, 0, 1) : 0;
}
