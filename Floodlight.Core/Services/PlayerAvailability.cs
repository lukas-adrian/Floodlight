using Floodlight.Core.Resources;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Who may play: injuries count everywhere, bans only in their competition.</summary>
public static class PlayerAvailability
{
    // Computer teams do not simulate their training, chance per player and day
    private const double TrainingInjury = 0.0012;
    // Part of an injury that passes between two seasons
    private const int SummerDays = 30;

    public static bool IsAvailable(Player player, Competition competition) =>
        player.InjuryDaysRemaining == 0 && !player.Bans.Any(b => b.Matches > 0 && b.Competition == competition.Name);

    /// <summary>Matches the player misses in this competition.</summary>
    public static int GetBanned(Player player, Competition competition) => player.Bans.Where(b => b.Competition == competition.Name).Sum(b => b.Matches);

    /// <summary>What keeps the player out of a match of this competition.</summary>
    public static string GetText(Player player, Competition competition) => GetText(player, b => b.Competition == competition.Name);

    /// <summary>Empty for a player without injury and ban.</summary>
    public static string GetText(Player player, Func<PlayerBan, bool> counts)
    {
        var parts = player.Bans.Where(b => b.Matches > 0 && counts(b)).Select(b => Tr.F($"Banned for {b.Matches} ({Tr.T(b.Competition)})"));
        if (player.InjuryDaysRemaining > 0) parts = parts.Prepend(Tr.F($"Injured, {player.InjuryDaysRemaining} days"));
        return string.Join(", ", parts);
    }

    /// <summary>Both live teams and the side matches of a league matchday.</summary>
    public static void ApplyMatchDay(LiveMatchState state)
    {
        ApplyLiveMatch(state, Competition.League);
        foreach (var side in state.SideMatches)
            ApplyMatch(side.HomeTeam, side.AwayTeam, Competition.League, side.Incidents);
    }

    public static void ApplyLiveMatch(LiveMatchState state, Competition competition) =>
        ApplyMatch(state.Home.Team, state.Away.Team, competition, state.Incidents);

    /// <summary>Counts down the bans of both teams, then adds the new cards and injuries.</summary>
    public static void ApplyMatch(Team home, Team away, Competition competition, List<MatchIncident> incidents)
    {
        foreach (var ban in home.Players.Concat(away.Players).SelectMany(p => p.Bans)
                     .Where(b => b.Matches > 0 && b.Competition == competition.Name))
            ban.Matches--;

        foreach (var incident in incidents)
        {
            if (incident.Type == MatchEventType.Injury)
            {
                incident.Player.InjuryDaysRemaining = Math.Max(incident.Player.InjuryDaysRemaining, incident.Length);
                continue;
            }

            var ban = GetBan(incident.Player, competition);
            if (incident.IsSentOff)
                ban.Matches += incident.Length;
            // The first card does not count after a second one in the same match
            else if (!incidents.Any(i => i.Player == incident.Player && i.Type == MatchEventType.YellowRedCard)
                     && ++ban.YellowCards % competition.YellowLimit == 0)
                ban.Matches++;
        }
    }

    /// <summary>By the own club, served like a ban.</summary>
    public static void Suspend(Player player, Competition competition, int matches) => GetBan(player, competition).Matches += matches;

    /// <summary>Days without a match.</summary>
    public static void Heal(Team team, int days)
    {
        foreach (var player in team.Players)
            player.InjuryDaysRemaining = Math.Max(0, player.InjuryDaysRemaining - days);
    }

    /// <summary>Injuries in the training of a computer team.</summary>
    public static void Train(Team team, int days)
    {
        foreach (var player in team.Players)
        {
            if (player.InjuryDaysRemaining == 0 && Random.Shared.NextDouble() < TrainingInjury * days)
                player.InjuryDaysRemaining = MatchIncidents.RollInjury().Days;
        }
    }

    /// <summary>All cards are deleted in the summer.</summary>
    public static void Reset(Player player)
    {
        player.Bans.Clear();
        player.InjuryDaysRemaining = Math.Max(0, player.InjuryDaysRemaining - SummerDays);
    }

    private static PlayerBan GetBan(Player player, Competition competition)
    {
        var ban = player.Bans.FirstOrDefault(b => b.Competition == competition.Name);
        if (ban == null)
        {
            ban = new PlayerBan { PlayerId = player.Id, Competition = competition.Name };
            player.Bans.Add(ban);
        }
        return ban;
    }
}
