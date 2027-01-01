using Floodlight.Core.Resources;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Applies manager decisions to LiveMatchState mid-match.
/// All methods mutate state directly — LiveMatchEngine reads the updated
/// SquadMatchState on the next TickMinute() call automatically.
/// </summary>
public class ManagerInterventionHandler
{
    // -----------------------------------------------------------------------
    // Substitution
    // -----------------------------------------------------------------------

    /// <summary>
    /// Substitutes a player off and brings one on from the bench.
    /// Returns false with a reason string if the sub is not allowed.
    /// </summary>
    public (bool Success, string? Reason) MakeSubstitution(
        LiveMatchState state,
        bool isHome,
        Player playerOff,
        Player playerOn,
        Position? overridePosition = null)
    {
        var squad = isHome ? state.Home : state.Away;

        if (squad.SubstitutionsUsed >= squad.MaxSubstitutions)
            return (false, Tr.T("Maximum substitutions already used."));
        if (squad.GetSubstitutionsLeft(state) == 0)
            return (false, Tr.F($"All {squad.MaxWindows} substitution windows are used, only the breaks are free."));

        var slotOff = squad.PitchPlayers.FirstOrDefault(p =>
            p.Player.Id == playerOff.Id && p.IsOnPitch);
        if (slotOff == null)
            return (false, Tr.F($"{playerOff.ShortName} is not currently on the pitch."));

        var slotOn = squad.BenchPlayers.FirstOrDefault(p =>
            p.Player.Id == playerOn.Id && !p.IsOnPitch && !p.WasSubstituted);
        if (slotOn == null)
            return (false, Tr.F($"{playerOn.ShortName} is not available on the bench."));

        if (slotOff.RedCard)
            return (false, Tr.T("Cannot substitute a player who has been sent off."));

        // Execute substitution
        slotOff.IsOnPitch        = false;
        slotOff.WasSubstituted   = true;
        slotOff.SubstitutedAtMinute = state.CurrentMinute;

        slotOn.IsOnPitch         = true;
        slotOn.CameOn            = true;
        slotOn.AssignedPosition  = overridePosition ?? slotOff.AssignedPosition;
        slotOn.Zone              = slotOff.Zone;
        slotOn.PitchPosition     = slotOff.PitchPosition;
        slotOn.Fatigue           = 0.0; // fresh legs

        // Move from bench list to pitch list
        squad.BenchPlayers.Remove(slotOn);
        squad.PitchPlayers.Add(slotOn);

        squad.SubstitutionsUsed++;
        if (!state.IsBreak && squad.LastWindowMinute != state.CurrentMinute)
        {
            squad.WindowsUsed++;
            squad.LastWindowMinute = state.CurrentMinute;
        }

        // Log event
        state.Events.Add(new MatchEvent
        {
            Minute          = state.CurrentMinute,
            Type            = MatchEventType.Substitution,
            IsHomeTeam      = isHome,
            IsManagerAction = true,
            MainPlayer      = playerOff,
            PlayerIn        = playerOn,
            Description     = Tr.F($"{playerOn.ShortName} comes on for {playerOff.ShortName}.")
        });

        return (true, null);
    }

    // -----------------------------------------------------------------------
    // Tactics change
    // -----------------------------------------------------------------------

    /// <summary>
    /// Replaces the full tactic settings for one side.
    /// Takes effect from the next TickMinute() call.
    /// </summary>
    public void ChangeTactics(LiveMatchState state, bool isHome, TacticSettings newTactics, string? description = null)
    {
        var squad = isHome ? state.Home : state.Away;
        squad.Tactics = newTactics;

        state.Events.Add(new MatchEvent
        {
            Minute          = state.CurrentMinute,
            Type            = MatchEventType.Commentary,
            IsHomeTeam      = isHome,
            IsManagerAction = true,
            Description     = description ?? Tr.F($"Tactics changed to {Tr.Name(newTactics.PlayStyle)}.")
        });
    }

    /// <summary>
    /// Changes only the play style, leaving all other tactic settings intact.
    /// </summary>
    public void ChangePlayStyle(LiveMatchState state, bool isHome, PlayStyle style)
    {
        var squad = isHome ? state.Home : state.Away;
        squad.Tactics.PlayStyle = style;

        state.Events.Add(new MatchEvent
        {
            Minute          = state.CurrentMinute,
            Type            = MatchEventType.Commentary,
            IsHomeTeam      = isHome,
            IsManagerAction = true,
            Description     = Tr.F($"Play style changed to {Tr.Name(style)}.")
        });
    }

    /// <summary>
    /// Changes only the special tactic, leaving all other settings intact.
    /// </summary>
    public void ChangeSpecialTactic(LiveMatchState state, bool isHome, SpecialTactic tactic)
    {
        var squad = isHome ? state.Home : state.Away;
        squad.Tactics.SpecialTactic = tactic;

        state.Events.Add(new MatchEvent
        {
            Minute          = state.CurrentMinute,
            Type            = MatchEventType.Commentary,
            IsHomeTeam      = isHome,
            IsManagerAction = true,
            Description     = Tr.F($"Special tactic changed to {Tr.Name(tactic)}.")
        });
    }

    // -----------------------------------------------------------------------
    // Positional reassignment
    // -----------------------------------------------------------------------

    /// <summary>
    /// Moves a player to a different position without substituting.
    /// Useful for tactical reshuffles (e.g. pushing a midfielder forward).
    /// </summary>
    public (bool Success, string? Reason) ReassignPosition(
        LiveMatchState state,
        bool isHome,
        Player player,
        Position newPosition,
        TacticalZone newZone,
        System.Numerics.Vector2? pitchPosition = null)
    {
        var squad = isHome ? state.Home : state.Away;

        var slot = squad.PitchPlayers.FirstOrDefault(p =>
            p.Player.Id == player.Id && p.IsOnPitch);
        if (slot == null)
            return (false, Tr.F($"{player.ShortName} is not on the pitch."));

        slot.AssignedPosition = newPosition;
        slot.Zone             = newZone;
        slot.PitchPosition    = pitchPosition ?? slot.PitchPosition;

        return (true, null);
    }

    // -----------------------------------------------------------------------
    // Team talk / momentum
    // -----------------------------------------------------------------------

    /// <summary>
    /// 1 = exactly the right words, -1 = completely wrong. Lead = own goals minus theirs,
    /// play = -1 to 1 by the chances so far, leadership = the best leader on the pitch, -1 to 1.
    /// </summary>
    public static double GetTalkFit(TeamTalkType talk, int lead, double play, double leadership) => Math.Clamp(talk switch
    {
        TeamTalkType.Encourage     => lead <= -3 ? 0.4 : lead < 0 ? 0.7 : lead == 0 ? 0.35 : 0,
        TeamTalkType.Praise        => lead > 0 ? 0.5 + play * 0.4 : lead == 0 ? play : -0.5 + play * 0.4,
        TeamTalkType.Motivate      => lead == 0 ? 0.6 : lead == -1 ? 0.5 : 0.1,
        TeamTalkType.Calm          => (lead == 1 ? 0.5 : lead <= -2 ? -0.3 : 0.15) - play * 0.4,
        TeamTalkType.Criticize     => lead > 0 ? -0.8 : (lead == 0 ? -0.1 : 0.2) - play * 0.7,
        TeamTalkType.Demand        => lead is 0 or -1 ? 0.35 + play * 0.5 : lead < -1 ? 0 : -0.3,
        // Never brilliant and never wrong
        TeamTalkType.Explain       => 0.35 - Math.Min(0, play) * 0.2,
        TeamTalkType.WakeUp        => lead > 1 ? -0.4 : play < -0.2 ? 0.8 : play < 0 ? 0.2 : -0.6,
        TeamTalkType.Warn          => lead >= 2 ? 0.7 : lead == 1 ? 0.4 : -0.4,
        TeamTalkType.Honour        => lead <= -2 ? 0.8 : lead == -1 ? 0.3 : -0.3,
        TeamTalkType.Joke          => lead >= 2 ? 0.5 : lead == 1 ? 0.3 : lead == 0 ? 0 : -0.9,
        TeamTalkType.CaptainSpeaks => leadership * 0.8,
        _                          => 0
    }, -1.0, 1.0);

    // What a perfect talk is worth: at once and as confidence for the rest of the match
    private const double TalkMomentum = 0.11;
    private const double TalkMorale = 0.05;

    /// <summary>
    /// Applies a halftime or in-match team talk. The score and the chances so far decide how the team takes it.
    /// Adjusts Momentum and MoraleMod on the squad. Only one talk per half is allowed.
    /// </summary>
    public (bool Success, string? Reason) ApplyTeamTalk(LiveMatchState state, bool isHome, TeamTalkType talk)
    {
        var squad = isHome ? state.Home : state.Away;

        if (squad.LastTeamTalkHalf == state.CurrentHalf)
            return (false, Tr.T("Only one team talk per half."));
        squad.LastTeamTalkHalf = state.CurrentHalf;

        int lead = isHome ? state.HomeGoals - state.AwayGoals : state.AwayGoals - state.HomeGoals;
        int shots = isHome ? state.HomeShots : state.AwayShots, against = isHome ? state.AwayShots : state.HomeShots;
        // A single chance does not say much
        double play = (shots - against) / (double)Math.Max(6, shots + against);
        double leadership = squad.PitchPlayers.Where(p => p.IsOnPitch).Select(p => RolePicker.GetLeadership(p.Player)).DefaultIfEmpty(0).Max() / RolePicker.MaxLeadership;
        double fit = Math.Clamp(GetTalkFit(talk, lead, play, leadership) + (Random.Shared.NextDouble() - 0.5) * 0.3, -1, 1);

        squad.Momentum  = Math.Clamp(squad.Momentum  + fit * TalkMomentum, 0.5, 1.5);
        squad.MoraleMod = Math.Clamp(squad.MoraleMod + fit * TalkMorale,   0.5, 1.5);
        string reaction = fit switch
        {
            > 0.5   => Tr.T("The team jumps up and wants to go on at once."),
            > 0.15  => Tr.T("The team nods."),
            > -0.15 => Tr.T("Hardly any reaction."),
            > -0.5  => Tr.T("Some shake their heads."),
            _       => Tr.T("Icy silence. These were the wrong words.")
        };

        state.Events.Add(new MatchEvent
        {
            Minute          = state.CurrentMinute,
            Type            = MatchEventType.Commentary,
            IsHomeTeam      = isHome,
            IsManagerAction = true,
            Description     = Tr.F($"Team talk ({Tr.Name(talk)}): {reaction}")
        });

        return (true, reaction);
    }

    public const int PlayerTalksPerHalf = 3;

    /// <summary>
    /// Words to a single player, once per half and to three players at most. The note decides how he takes them:
    /// praise needs a good performance, criticism a bad one. Returns his reaction or the reason why it is not possible.
    /// </summary>
    public (bool Success, string Text) ApplyPlayerTalk(
        LiveMatchState state, bool isHome, Player player, PlayerTalkType talk, Random random)
    {
        var squad = isHome ? state.Home : state.Away;
        var slot = squad.PitchPlayers.FirstOrDefault(p => p.Player.Id == player.Id && p.IsOnPitch);
        if (slot == null) return (false, Tr.F($"{player.ShortName} is not on the pitch."));
        if (slot.LastTalkHalf == state.CurrentHalf) return (false, Tr.F($"You have already talked to {player.ShortName}."));
        if (squad.PitchPlayers.Count(p => p.LastTalkHalf == state.CurrentHalf) >= PlayerTalksPerHalf)
            return (false, Tr.F($"Only {PlayerTalksPerHalf} talks per half."));

        double note = MatchNoteCalculator.Calculate(state, squad, slot);
        double roll = random.NextDouble();
        (double factor, double motivation, string text) = talk switch
        {
            PlayerTalkType.Praise when note >= 7    => (0.04, 3, Tr.F($"{player.ShortName} is proud of the praise.")),
            PlayerTalkType.Praise when note >= 6    => (0.02, 1, Tr.F($"{player.ShortName} is pleased.")),
            PlayerTalkType.Praise                   => (0.0, 0, Tr.F($"{player.ShortName} knows that he is playing badly and does not believe you.")),
            PlayerTalkType.Criticize when note >= 7 => (-0.04, -4, Tr.F($"{player.ShortName} feels treated unfairly.")),
            PlayerTalkType.Criticize when roll < (note < 6 ? 0.65 : 0.45)
                                                    => (0.06, 0, Tr.F($"{player.ShortName} wants to prove you wrong.")),
            PlayerTalkType.Criticize                => (-0.05, -3, Tr.F($"{player.ShortName} hangs his head.")),
            _ when roll < 0.75                      => (0.03, 2, Tr.F($"{player.ShortName} is burning for the next minutes.")),
            _                                       => (0.0, 0, Tr.F($"{player.ShortName} nods, but nothing changes."))
        };

        slot.LastTalkHalf = state.CurrentHalf;
        slot.TalkFactor = Math.Clamp(slot.TalkFactor + factor, 0.85, 1.15);
        player.Motivation = Math.Clamp(player.Motivation + motivation, 0, 100);
        state.Events.Add(new MatchEvent
        {
            Minute          = state.CurrentMinute,
            Type            = MatchEventType.Commentary,
            IsHomeTeam      = isHome,
            IsManagerAction = true,
            MainPlayer      = player,
            Description     = text
        });
        return (true, text);
    }
}

/// <summary>What the manager can say to a single player.</summary>
public enum PlayerTalkType
{
    Praise,
    Motivate,
    Criticize
}

/// <summary>Types of team talk available to the manager.</summary>
public enum TeamTalkType
{
    Encourage,
    Praise,
    Motivate,
    Calm,
    Criticize,
    Demand,
    Explain,
    WakeUp,
    Warn,
    Honour,
    Joke,
    CaptainSpeaks
}