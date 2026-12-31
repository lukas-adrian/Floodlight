using Floodlight.Core.Models;

namespace Floodlight.Core.Interfaces;

public interface ILeagueRules
{
    /// <summary>
    /// The unique ID of this rule set (e.g., "Austria_Bundesliga").
    /// </summary>
    string RuleSetId { get; }

    /// <summary>
    /// Determines the final standings, promotions, and relegations.
    /// This handles complex logic like "Split Points" or "Head-to-Head" rules.
    /// </summary>
    SeasonResult ResolveSeason(League league);

    /// <summary>
    /// Generates the match schedule for the season.
    /// </summary>
    List<MatchFixture> GenerateFixtures(League league);
}

public class SeasonResult
{
    public List<Team> PromotedTeams { get; set; } = new();
    public List<Team> RelegatedTeams { get; set; } = new();
    public List<Team> PlayoffTeams { get; set; } = new();
}

public class MatchFixture
{
    public int MatchDay { get; set; }
    public Team Home { get; set; }
    public Team Away { get; set; }
    public bool IsPlayed { get; set; }
}
