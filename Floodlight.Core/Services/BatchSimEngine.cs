using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Instantly simulates a single match for all non-player matches on a matchday.
/// Uses MatchSimCore for all math. One instance per match, own Random via MatchSimCore.
/// </summary>
public class BatchSimEngine : IMatchEngineSimple
{
    // Off for the extra time, it is simulated as a second short match
    public bool HasIncidents { get; init; } = true;

    public MatchResultSimple SimulateMatch(
        MatchSquad home, MatchSquad away,
        GameConfig config,
        bool isNeutralGround = false)
    {
        var core   = new MatchSimCore();
        var result = new MatchResultSimple();

        var homeTactics = home.Tactics ?? TacticSettings.CreateDefault();
        var awayTactics = away.Tactics ?? TacticSettings.CreateDefault();

        var homeGroup = SquadGroup.FromMatchSquad(home);
        var awayGroup = SquadGroup.FromMatchSquad(away);

        // Pressing mods applied before possession split
        double homePressingMod = PressingStrength.GetFactor(homeGroup, homeTactics);
        double awayPressingMod = PressingStrength.GetFactor(awayGroup, awayTactics);

        core.ApplyDayForm(home.Team);
        core.ApplyDayForm(away.Team);

        double homePoss = core.CalculatePossession(
            homeGroup.Midfielders, awayGroup.Midfielders,
            isNeutralGround, config,
            homeScale: awayPressingMod * TeamBalance.GetMidfield(homeGroup),   // away pressing hurts home mid
            awayScale: homePressingMod * TeamBalance.GetMidfield(awayGroup));  // home pressing hurts away mid

        result.HomePossession = homePoss;
        result.AwayPossession = 1.0 - homePoss;

        // Chances split
        // Tiredness is left out here: nobody is substituted, so it would cancel out
        var (homeChances, awayChances) = core.SplitChances(
            config.TotalChancesInMatch, homePoss, homeTactics, awayTactics, isNeutralGround);

        double homeOffsideMod = OffsideTrap.GetFactor(homeGroup, homeTactics);
        double awayOffsideMod = OffsideTrap.GetFactor(awayGroup, awayTactics);

        // Cards and injuries first, the attacks have to know who is missing
        if (HasIncidents) result.Incidents = MatchIncidents.RollMatch(home, away);

        SquadGroup GetGroup(bool isHome, int minute)
        {
            var group = isHome ? homeGroup : awayGroup;
            var sentOff = result.Incidents.Where(i => i.IsSentOff && i.IsHomeTeam == isHome && i.Minute < minute)
                .Select(i => i.Player).ToList();
            return sentOff.Count == 0 ? group : group.Without(sentOff);
        }

        var usedMinutes = new HashSet<int>();

        // --- Home attacks ---
        for (int i = 0; i < homeChances; i++)
        {
            int minute = core.PickMinute(usedMinutes);
            var attack = core.SimulateAttack(
                GetGroup(true, minute), GetGroup(false, minute),
                isHomeTeam: true,
                minute, config, isNeutralGround,
                homeTactics, awayTactics,
                defenderOffsideMod: awayOffsideMod);

            if (attack == null) continue;

            result.HomeShots++;
            if (attack.IsOnTarget) result.HomeShotsOnTarget++;
            if (attack.IsGoal)
            {
                result.HomeGoals++;
                result.Events.Add(ToEvent(attack, isHomeTeam: true));
                usedMinutes.Add(minute);
            }
        }

        // --- Away attacks ---
        for (int i = 0; i < awayChances; i++)
        {
            int minute = core.PickMinute(usedMinutes);
            var attack = core.SimulateAttack(
                GetGroup(false, minute), GetGroup(true, minute),
                isHomeTeam: false,
                minute, config, isNeutralGround,
                awayTactics, homeTactics,
                defenderOffsideMod: homeOffsideMod);

            if (attack == null) continue;

            result.AwayShots++;
            if (attack.IsOnTarget) result.AwayShotsOnTarget++;
            if (attack.IsGoal)
            {
                result.AwayGoals++;
                result.Events.Add(ToEvent(attack, isHomeTeam: false));
                usedMinutes.Add(minute);
            }
        }

        result.Events.Sort((a, b) => a.Minute.CompareTo(b.Minute));
        RemoveCautiousGoals(core, result);
        return result;
    }

    /// <summary>The attacks do not know the score yet, so the end of a drawn match is looked at afterwards.</summary>
    private static void RemoveCautiousGoals(MatchSimCore core, MatchResultSimple result)
    {
        int home = 0, away = 0;
        foreach (var goal in result.Events.ToList())
        {
            if (core.IsTooCautious(goal.Minute, home == away))
            {
                result.Events.Remove(goal);
                if (goal.IsHomeTeam) (result.HomeGoals, result.HomeShots, result.HomeShotsOnTarget) = (result.HomeGoals - 1, result.HomeShots - 1, result.HomeShotsOnTarget - 1);
                else (result.AwayGoals, result.AwayShots, result.AwayShotsOnTarget) = (result.AwayGoals - 1, result.AwayShots - 1, result.AwayShotsOnTarget - 1);
                continue;
            }
            if (goal.IsHomeTeam) home++; else away++;
        }
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private static MatchEventSimple ToEvent(AttackResult r, bool isHomeTeam) =>
        new()
        {
            Minute          = r.Minute,
            Type            = MatchEventTypeSimple.Goal,
            IsHomeTeam      = isHomeTeam,
            Description     = r.Description,
            MainPlayer      = r.MainPlayer,
            SecondaryPlayer = r.AssistPlayer,
            IsPenalty       = r.IsPenalty
        };
}