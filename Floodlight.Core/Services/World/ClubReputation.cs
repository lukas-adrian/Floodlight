using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Good name of a club, on the same scale as the strength of the players. A small club that wins titles
/// becomes attractive for better players, and it does not lose its name after one bad season.
/// </summary>
public static class ClubReputation
{
    // Part of the last seasons that stays
    private const double Memory = 0.5;
    private const double ChampionBonus = 0.5;
    private const double CupBonus = 0.3;
    private const double EuropaLeagueBonus = 0.6;
    private const double ConferenceLeagueBonus = 0.4;
    private const double ChampionsLeagueBonus = 1.0;

    /// <summary>What players look at: a strong team or a good name, whatever is better.</summary>
    public static double GetAttraction(Team team) => Math.Max(PlayerMarket.GetStrength(team), team.Reputation) + team.GroundsAttraction;

    /// <summary>Call this at the end of the season, before the teams change their leagues.</summary>
    public static void Update(WorldSeason season)
    {
        foreach (var league in season.Leagues.Select(l => l.League))
        {
            // The place says how strong a team really was: the champion was as good as the strongest squad
            var strengths = league.Teams.Select(PlayerMarket.GetStrength).OrderDescending().ToList();
            var table = league.Table.GetSortedEntries();
            for (int place = 0; place < table.Count; place++)
            {
                var team = table[place].Team;
                double result = strengths[place];
                if (place == 0) result += league.Tier == 1 ? ChampionBonus : 0;
                foreach (var cup in season.Cups.Where(c => c.WinnerId == team.Id && !c.IsSupercup))
                    result += cup.CountryCode != null ? cup.IsMain ? CupBonus : 0
                        : cup.Id == "champions_league" ? ChampionsLeagueBonus : cup.Id == "europa_league" ? EuropaLeagueBonus : ConferenceLeagueBonus;

                double before = team.Reputation > 0 ? team.Reputation : PlayerMarket.GetStrength(team);
                team.Reputation = Math.Round(before * Memory + result * (1 - Memory), 2);
            }
        }
    }
}
