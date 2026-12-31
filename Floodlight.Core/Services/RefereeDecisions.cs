using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services;

/// <summary>
/// Disputed scenes of a live match. A wrong decision is a scene the engine has rolled anyway:
/// a goal that should not have counted, or a shot without a goal that was in the net. So the number of goals stays the same.
/// </summary>
public static class RefereeDecisions
{
    // Part of the goals and penalties that the video referee looks at
    private const double VideoChecks = 0.15;

    /// <summary>Text to add and whether it was a mistake. Empty text = nothing special.</summary>
    public static (string Text, bool IsWrong) JudgeGoal(MatchReferee referee, bool isPenalty, Random random)
    {
        if (random.NextDouble() < referee.GetErrorChance(isPenalty ? referee.Rules.PenaltyErrors : 1))
            return (isPenalty ? Tr.T("The replay shows: that was never a foul!")
                : random.Next(2) == 0 ? Tr.T("The replay shows: that was offside!") : Tr.T("The replay shows: the ball was at the hand!"), true);
        if (!referee.HasVideo || random.NextDouble() >= VideoChecks) return ("", false);
        return (isPenalty ? Tr.T("The video referee confirms the penalty.") : Tr.T("The video referee has a look... the goal counts."), false);
    }

    /// <summary>A shot without a goal becomes a goal that does not count. Null = it stays an ordinary shot.</summary>
    public static (string Text, bool IsWrong)? CancelGoal(MatchReferee referee, Player scorer, Random random)
    {
        if (random.NextDouble() >= referee.Rules.Cancelled / 100) return null;
        string text = Tr.F($"The ball is in the net, {scorer.ShortName} is cheering! ");
        if (random.NextDouble() < referee.GetErrorChance(referee.Rules.CancelledErrors))
            return (text + Tr.F($"But {referee.Referee.Name} does not give the goal. The replay shows: everything was fine!"), true);
        return (text + (referee.HasVideo && random.Next(2) == 0 ? Tr.T("The video referee has a look... offside, no goal.") : Tr.T("But the flag is up: offside, no goal.")), false);
    }

    /// <summary>Text to add to a red card that was too hard, otherwise empty.</summary>
    public static string JudgeRedCard(MatchReferee referee, Random random) =>
        random.NextDouble() < referee.GetErrorChance(referee.Rules.RedErrors) ? Tr.T("Much too hard, yellow would have been enough!") : "";
}
