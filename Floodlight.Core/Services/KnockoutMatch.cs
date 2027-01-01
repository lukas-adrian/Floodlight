using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>What is special about a cup match compared to a league match.</summary>
public record KnockoutRules(bool IsDecider = false, bool HasExtraTime = true, bool IsNeutral = false,
    int FirstLegHomeGoals = 0, int FirstLegAwayGoals = 0)
{
    public static KnockoutRules For(CupFixture fixture)
    {
        var (home, away) = fixture.Round.GetFirstLeg(fixture.Leg, fixture.Match);
        return new KnockoutRules(fixture.Round.IsDecider(fixture.Leg), fixture.Round.HasExtraTime,
            fixture.Round.IsNeutral, home, away);
    }

    /// <summary>True if nobody has won yet, together with the first leg.</summary>
    public bool IsOpen(int homeGoals, int awayGoals) =>
        IsDecider && homeGoals + FirstLegHomeGoals == awayGoals + FirstLegAwayGoals;
}

/// <summary>One shot of a penalty shootout.</summary>
public record PenaltyShot(bool IsHomeTeam, Player Player, bool IsGoal);

/// <summary>Extra time and penalties.</summary>
public static class KnockoutMatch
{
    public const int Shots = 5;

    /// <summary>Extra time takes a third of a normal match, so it has a third of the chances.</summary>
    public static int GetExtraTimeChances(GameConfig config) => (int)Math.Round(config.TotalChancesInMatch / 3.0);

    /// <summary>Plays a cup match to the end and enters the result.</summary>
    public static MatchResultSimple Play(CupFixture fixture, MatchSquad home, MatchSquad away, string? countryCode)
    {
        var rules = KnockoutRules.For(fixture);
        var engine = new BatchSimEngine();
        var config = GameConfigResolver.Resolve(countryCode, null);
        var result = engine.SimulateMatch(home, away, config, rules.IsNeutral);
        var match = fixture.Match;

        if (rules.IsOpen(result.HomeGoals, result.AwayGoals) && rules.HasExtraTime)
        {
            config.TotalChancesInMatch = GetExtraTimeChances(config);
            var extra = new BatchSimEngine { HasIncidents = false }.SimulateMatch(home, away, config, rules.IsNeutral);
            foreach (var goal in extra.Events)
            {
                // Minutes 1-90 become 91-120
                goal.Minute = 90 + (goal.Minute + 2) / 3;
                result.Events.Add(goal);
            }
            result.HomeGoals += extra.HomeGoals;
            result.AwayGoals += extra.AwayGoals;
            match.IsExtraTime = true;
        }
        if (rules.IsOpen(result.HomeGoals, result.AwayGoals))
        {
            SquadGroup GetGroup(MatchSquad squad, bool isHome) => SquadGroup.FromMatchSquad(squad)
                .Without(result.Incidents.Where(i => i.IsSentOff && i.IsHomeTeam == isHome).Select(i => i.Player).ToList());
            (match.HomePenalties, match.AwayPenalties) = ShootPenalties(GetGroup(home, true), GetGroup(away, false), Random.Shared);
        }

        match.HomeGoals = result.HomeGoals;
        match.AwayGoals = result.AwayGoals;
        return result;
    }

    /// <summary>
    /// Five shots each, stops as soon as it is decided. Then one each until somebody misses.
    /// The best shooters start, the goalkeeper is the last one. Then it begins again.
    /// The single shots are only written down if there is a list for them.
    /// </summary>
    public static (int Home, int Away) ShootPenalties(SquadGroup homeSquad, SquadGroup awaySquad, Random random, List<PenaltyShot>? shots = null)
    {
        var homeShots = GetPenaltyChances(homeSquad, awaySquad.Keeper);
        var awayShots = GetPenaltyChances(awaySquad, homeSquad.Keeper);
        int home = 0, away = 0;
        for (int shot = 1; ; shot++)
        {
            if (Shoot(homeShots, true)) home++;
            if (IsDecided(home, away, shot, shot - 1)) return (home, away);
            if (Shoot(awayShots, false)) away++;
            if (IsDecided(home, away, shot, shot)) return (home, away);

            bool Shoot(List<(Player Player, double Chance)> takers, bool isHomeTeam)
            {
                var (player, chance) = takers[(shot - 1) % takers.Count];
                bool isGoal = random.NextDouble() < chance;
                shots?.Add(new PenaltyShot(isHomeTeam, player, isGoal));
                return isGoal;
            }
        }
    }

    /// <summary>True if the other team cannot catch up any more, with the shots both have taken so far.</summary>
    public static bool IsDecided(int home, int away, int homeShots, int awayShots)
    {
        // After five shots both have one more each time
        int shots = Math.Max(Shots, Math.Max(homeShots, awayShots));
        return home > away + shots - awayShots || away > home + shots - homeShots;
    }

    private static List<(Player Player, double Chance)> GetPenaltyChances(SquadGroup squad, SquadSlot? keeper) =>
        squad.Attackers.Concat(squad.Midfielders).Concat(squad.Defenders)
            .OrderByDescending(s => RolePicker.GetPenaltySkill(s.Player))
            .Concat(squad.Keeper == null ? [] : [squad.Keeper])
            .Select(s => (s.Player, MatchSimCore.GetPenaltyChance(s, keeper))).ToList();
}
