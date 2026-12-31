using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.LeagueRules;

/// <summary>
/// Handles a standard league format (double round-robin, top promotes, bottom relegates).
/// </summary>
public class StandardLeagueRules : ILeagueRules
{
    public string RuleSetId => "Standard";

    public List<MatchFixture> GenerateFixtures(League league)
    {
        var fixtures = new List<MatchFixture>();
        var teams = new List<Team>(league.Teams); // Create a copy to avoid modifying the original list
        if (teams.Count % 2 != 0)
        {
            teams.Add(new Team { Name = "BYE" });
        }

        int numTeams = teams.Count;
        int numMatchDays = (numTeams - 1) * 2;

        for (int matchDay = 0; matchDay < numMatchDays / 2; matchDay++)
        {
            for (int i = 0; i < numTeams / 2; i++)
            {
                var home = teams[i];
                var away = teams[numTeams - 1 - i];

                if (home.Name != "BYE" && away.Name != "BYE")
                {
                    fixtures.Add(new MatchFixture { MatchDay = matchDay + 1, Home = home, Away = away });
                    fixtures.Add(new MatchFixture { MatchDay = matchDay + 1 + (numMatchDays / 2), Home = away, Away = home });
                }
            }

            // Rotate teams in the copied list
            var temp = teams[1];
            teams.RemoveAt(1);
            teams.Add(temp);
        }

        return fixtures;
    }

    public SeasonResult ResolveSeason(League league)
    {
        var result = new SeasonResult();
        var sortedTable = league.Table.Entries.OrderBy(e => e.Points).ThenBy(e => e.GoalDifference).ThenBy(e => e.GoalsFor).ToList();
        sortedTable.Reverse();

        // Promotions
        for (int i = 0; i < league.PromotionSpots; i++)
        {
            if (i < sortedTable.Count)
            {
                result.PromotedTeams.Add(sortedTable[i].Team);
            }
        }

        // Relegations
        for (int i = 0; i < league.RelegationSpots; i++)
        {
            int index = sortedTable.Count - 1 - i;
            if (index >= 0)
            {
                result.RelegatedTeams.Add(sortedTable[index].Team);
            }
        }
        
        return result;
    }
}
