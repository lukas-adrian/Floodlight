namespace Floodlight.Core.Models;

public enum MatchEventType
{
    Goal,
    OwnGoal,
    Miss,
    YellowCard,
    RedCard,
    YellowRedCard,
    Substitution,
    Injury,
    PenaltyMissed,
    Commentary,
    // The ball was in the net, but it did not count
    GoalCancelled
}
