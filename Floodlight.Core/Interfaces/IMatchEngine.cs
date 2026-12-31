using Floodlight.Core.Services;
using Floodlight.Core.Models;

namespace Floodlight.Core.Interfaces;

public interface IMatchEngine
{
    void StartMatch(
        MatchSquad home,
        MatchSquad away,
        GameConfig config,
        List<SideMatchState> sideMatches,
        List<TopScorerEntry> topScorers, KnockoutRules? rules = null);

    // Returns all events that happened in this minute (can be empty)
    List<MatchEvent> TickMinute();

    LiveMatchState GetState();

    bool IsFinished { get; }
}