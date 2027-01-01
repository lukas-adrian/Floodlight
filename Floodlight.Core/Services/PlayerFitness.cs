using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// How form, motivation, condition and freshness change from day to day and through matches.
/// The training of the player's team is added by TrainingViewModel, all other teams train on average.
/// </summary>
public static class PlayerFitness
{
    // Form runs from 0 to 20, 10 is normal
    public const double NeutralForm = 10.0;
    public const double MaxForm = 20.0;
    public const double NeutralMotivation = 70.0;
    public const double NeutralCondition = 70.0;

    // Share of the distance to the normal value that is lost every day
    private const double FormDrift = 0.05;
    private const double MotivationDrift = 0.10;

    // Effects of a full match
    private const double MatchFreshness = 20.0;
    private const double MatchCondition = 1.5;
    private const double ResultForm = 0.8;
    private const double ResultMotivation = 4.0;

    // Night and average training of a computer team together
    private const double ComputerRecovery = 4.0;

    /// <summary>Freshness, form and motivation after a match. goalDifference is seen from the own team.</summary>
    public static void ApplyMatch(Player player, int minutes, int goalDifference, double tacticEffort = 1.0)
    {
        if (minutes <= 0) return;

        double share = Math.Min(minutes, 120) / 90.0;
        double effort = (player.HasSkill(SkillType.Stamina) ? 0.85 : player.HasWeakness(SkillType.Stamina) ? 1.15 : 1.0) * tacticEffort;
        int result = Math.Sign(goalDifference);

        player.Freshness  = Limit(player.Freshness - MatchFreshness * share * effort);
        player.Condition  = Limit(player.Condition + MatchCondition * share);
        player.Form       = Limit(player.Form + ResultForm * result * share, MaxForm);
        player.Motivation = Limit(player.Motivation + ResultMotivation * result * share * GetTemper(player, result));
    }

    /// <summary>Both live teams with their minutes and the side matches with full time.</summary>
    public static void ApplyMatchDay(LiveMatchState state)
    {
        ApplyLiveMatch(state);
        foreach (var side in state.SideMatches)
            ApplyMatch(side.HomeLineup, side.AwayLineup, side.HomeGoals - side.AwayGoals);
    }

    /// <summary>Only the live match. The other matches of a cup round are complete before it starts.</summary>
    public static void ApplyLiveMatch(LiveMatchState state)
    {
        int difference = state.HomeGoals - state.AwayGoals;
        foreach (var slot in state.Home.PitchPlayers) ApplyMatch(slot.Player, slot.MinutesPlayed, difference, GetEffort(slot));
        foreach (var slot in state.Away.PitchPlayers) ApplyMatch(slot.Player, slot.MinutesPlayed, -difference, GetEffort(slot));
    }

    private static double GetEffort(PlayerMatchSlot slot) => slot.MinutesPlayed == 0 ? 1.0 : slot.Effort / slot.MinutesPlayed;

    /// <summary>Match without substitutions.</summary>
    public static void ApplyMatch(IEnumerable<Player> home, IEnumerable<Player> away, int difference,
        double homeEffort = 1.0, double awayEffort = 1.0)
    {
        foreach (var player in home) ApplyMatch(player, 90, difference, homeEffort);
        foreach (var player in away) ApplyMatch(player, 90, -difference, awayEffort);
    }

    /// <summary>Form and motivation slowly return to normal.</summary>
    public static void ApplyDrift(Player player, int days = 1, double normalForm = NeutralForm, double normalMotivation = NeutralMotivation)
    {
        player.Form = Limit(normalForm + (player.Form - normalForm) * Math.Pow(1 - FormDrift, days), MaxForm);
        player.Motivation = Limit(normalMotivation
            + (player.Motivation - normalMotivation) * Math.Pow(1 - MotivationDrift, days));
    }

    /// <summary>Days without a match for a computer team.</summary>
    public static void Rest(Team team, int days)
    {
        double form = Difficulty.GetForm(team), motivation = Difficulty.GetMotivation();
        foreach (var player in team.Players)
        {
            player.Freshness = Limit(player.Freshness + ComputerRecovery * days);
            player.Condition += (NeutralCondition - player.Condition) * Math.Min(1.0, 0.03 * days);
            ApplyDrift(player, days, form, motivation);
        }
    }

    /// <summary>Values after the summer.</summary>
    public static void Reset(Player player)
    {
        player.Form = NeutralForm;
        player.Motivation = NeutralMotivation;
        player.Condition = NeutralCondition;
        player.Freshness = 100;
    }

    private static double GetTemper(Player player, int result)
    {
        bool Is(PlayerCharacter character) => player.Character1 == character || player.Character2 == character;

        double factor = 1.0;
        if (Is(PlayerCharacter.Hothead)) factor *= 1.5;
        if (Is(PlayerCharacter.Sensitive)) factor *= 1.3;
        // Fighters do not let a defeat get them down
        if (result < 0 && (player.Property1 == PlayerProperty.Fighter || player.Property2 == PlayerProperty.Fighter))
            factor *= 0.5;
        return factor;
    }

    private static double Limit(double value, double max = 100) => Math.Round(Math.Clamp(value, 0, max), 2);
}
