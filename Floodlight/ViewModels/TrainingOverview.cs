using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>One value of the team, how good it is and which training helps.</summary>
public record TrainingValue(string Name, double Value, string Details, string Training)
{
    public string ValueText => $"{Value:0} %";
    public string Color => Value < 40 ? StyleTheme.Bad : Value < 65 ? StyleTheme.Warn : StyleTheme.Good;
}

/// <summary>Shows what the present lineup is able to do, so the player knows what to train.</summary>
public static class TrainingOverview
{
    // Below that the body comes first
    private const double Tired = 60;
    private const double Unfit = 60;
    private const double Usable = 60;
    private const int Trainings = 2;
    // Such a hard training is no good advice
    private const double Dangerous = 5;
    // Smaller effects on the body are not worth mentioning
    private const double Noticeable = 1;

    public static List<TrainingValue> GetTeamValues(MatchSquad lineup, IReadOnlyList<TrainingTypeDefinition> types)
    {
        var players = GetPlayers(lineup);
        if (players.Count == 0) return [];
        var group = SquadGroup.FromMatchSquad(lineup);
        return
        [
            new(Tr.T("Condition"), players.Average(p => p.Condition), "", GetBest(types, t => t.BaseEffects.Condition)),
            new(Tr.T("Freshness"), players.Average(p => p.Freshness), "", GetBest(types, t => t.BaseEffects.Freshness)),
            new(Tr.T("Motivation"), players.Average(p => p.Motivation), "", GetBest(types, t => t.BaseEffects.Motivation)),
            new(Tr.T("Pressing"), PressingStrength.GetStrength(group), "", GetDrill(types, "Pressing", group.Drill?.Pressing)),
            new(Tr.T("Offside trap"), OffsideTrap.GetStrength(group, lineup.Tactics), "", GetDrill(types, "OffsideTrap", group.Drill?.OffsideTrap))
        ];
    }

    /// <summary>The skills of the lineup, the weakest first. Half learned counts half.</summary>
    public static List<TrainingValue> GetSkillValues(MatchSquad lineup, IReadOnlyList<TrainingTypeDefinition> types)
    {
        var players = GetPlayers(lineup).Where(p => p.Position != Position.GK).ToList();
        return players.SelectMany(p => SkillCatalog.GetSkills(p.Position)).Distinct()
            .Select(skill =>
            {
                var able = players.Where(p => SkillCatalog.GetSkills(p.Position).Contains(skill)).ToList();
                string training = GetBest(types, t => t.SkillGains.GetValueOrDefault(skill));
                return new TrainingValue(Tr.Name(skill), able.Average(p => GetProgress(p, skill)) * 100,
                    Tr.F($"{able.Count(p => p.HasSkill(skill))} of {able.Count}"), training == "" ? Tr.T("only individual training") : training);
            })
            .OrderBy(v => v.Value).ThenBy(v => v.Name).ToList();
    }

    /// <summary>One sentence: the body first, then the tactics in use, then the weakest skill.</summary>
    public static string GetAdvice(MatchSquad lineup, IReadOnlyList<TrainingTypeDefinition> types)
    {
        var players = GetPlayers(lineup);
        if (players.Count == 0) return "";
        var group = SquadGroup.FromMatchSquad(lineup);
        if (players.Average(p => p.Freshness) < Tired) return Tr.T("The team is tired. Plan some rest first.");
        if (players.Average(p => p.Condition) < Unfit) return Tr.T("The condition is low. Work on it first.");
        if (lineup.Tactics.OffsideTrap && OffsideTrap.GetStrength(group, lineup.Tactics) < Usable)
            return Tr.T("You play with the offside trap, but the team does not know it well. Train it.");
        if (lineup.Tactics.Pressing && PressingStrength.GetStrength(group) < Usable)
            return Tr.T("You play with pressing, but the team is not good at it. Train it.");
        return GetSkillValues(lineup, types).FirstOrDefault(v => v.Training != Tr.T("only individual training")) is { } weakest
            ? Tr.F($"The team is fit. The weakest skill is {weakest.Name}: {weakest.Training}.") : "";
    }

    /// <summary>What a training is good for, only skills that players can really learn.</summary>
    public static string GetEffect(TrainingTypeDefinition type)
    {
        var learnable = Enum.GetValues<Position>().SelectMany(SkillCatalog.GetSkills).ToHashSet();
        var parts = new List<string>();
        if (type.BaseEffects.Condition >= Noticeable) parts.Add(Tr.T("Condition"));
        if (type.BaseEffects.Freshness >= Noticeable) parts.Add(Tr.T("Freshness"));
        if (type.BaseEffects.Motivation > Noticeable) parts.Add(Tr.T("Motivation"));
        parts.AddRange(type.SkillGains.Where(g => g.Value > 0 && learnable.Contains(g.Key)).OrderByDescending(g => g.Value).Select(g => Tr.Name(g.Key)));
        return string.Join(", ", parts.Take(4));
    }

    public static string GetName(TrainingTypeDefinition type) =>
        new[] { Strings.Culture?.TwoLetterISOLanguageName == "de" ? type.NameDE : type.NameEN, type.DisplayName, type.Type }.First(n => !string.IsNullOrEmpty(n));

    private static string GetName(IEnumerable<TrainingTypeDefinition> types, string type) => types.FirstOrDefault(t => t.Type == type) is { } found ? GetName(found) : "";

    // The training and how much of it the team still has in mind
    private static string GetDrill(IEnumerable<TrainingTypeDefinition> types, string type, double? drill) =>
        $"{GetName(types, type)}, {Tr.F($"rehearsed {drill ?? 0:0} %")}";

    // Matches are in the list, too, but cannot be chosen as a training
    private static string GetBest(IEnumerable<TrainingTypeDefinition> types, Func<TrainingTypeDefinition, double> getGain) =>
        string.Join(", ", types.Where(t => t.Type != "Game" && t.BaseEffects.InjuryRisk < Dangerous && getGain(t) > 0).OrderByDescending(getGain).Take(Trainings).Select(GetName));

    private static List<Player> GetPlayers(MatchSquad lineup) => lineup.Formation.Slots.Select(s => s.AssignedPlayer).OfType<Player>().ToList();

    private static double GetProgress(Player player, SkillType skill) => player.HasSkill(skill) ? 1
        : player.Skills.FirstOrDefault(s => s.Type == skill) is { Level: 0 } learning ? Math.Clamp(learning.Progress / 100, 0, 1) : 0;
}
