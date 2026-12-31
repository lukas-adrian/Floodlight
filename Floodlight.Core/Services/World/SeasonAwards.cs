using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

public enum AwardKind { TopScorer, TopAssister, Goalkeeper, FairestPlayer, FairestTeam, PlayerOfTheSeason }

/// <summary>Player is null for an award of a team. Value: goals, assists, matches, penalty points or the average note.</summary>
public record AwardPlace(Player? Player, Team Team, double Value, int Matches);

/// <summary>The winner first, at most three places.</summary>
public record SeasonAward(AwardKind Kind, List<AwardPlace> Places);

/// <summary>Awards of one league at the end of the season.</summary>
public static class SeasonAwards
{
    private const int Places = 3;
    // Share of the match days a player needs for the fairness award
    private const double MinMatchShare = 0.6;
    // Notes only exist for live matches. Players of the opponents never get so many
    private const int MinNotes = 8;
    private const int RedCardPoints = 3;

    /// <summary>An award nobody has earned is left out.</summary>
    public static List<SeasonAward> Create(FinishedLeagueSeason season) => Create(season.Table, season.TopScorers);

    public static List<SeasonAward> Create(List<LeagueTableEntry> table, List<TopScorerEntry> all)
    {
        int matchDays = table.Max(e => e.Played);
        AwardPlace Place(TopScorerEntry s, double value) => new(s.Player, s.Team, value, s.Matches);

        // The same amount in fewer matches is better
        List<AwardPlace> Most(Func<TopScorerEntry, int> value) => all.Where(s => value(s) > 0)
            .OrderByDescending(value).ThenBy(s => s.Matches).ThenBy(s => s.Player.ShortName)
            .Take(Places).Select(s => Place(s, value(s))).ToList();

        // Goalkeepers hardly ever get cards, they would always win
        var fair = all.Where(s => s.Player.Position != Position.GK && s.Matches >= matchDays * MinMatchShare)
            .OrderBy(s => (double)GetPenaltyPoints(s) / s.Matches).ThenByDescending(s => s.Matches).ThenBy(s => s.Player.ShortName)
            .Take(Places).Select(s => Place(s, GetPenaltyPoints(s))).ToList();

        var points = all.GroupBy(s => s.Team.Id).ToDictionary(g => g.Key, g => g.Sum(GetPenaltyPoints));
        var fairTeams = table.OrderBy(e => points.GetValueOrDefault(e.Team.Id))
            .Take(Places).Select(e => new AwardPlace(null, e.Team, points.GetValueOrDefault(e.Team.Id), e.Played)).ToList();

        // 10.0 is the best note
        var best = all.Where(s => s.RatingCount >= MinNotes).OrderByDescending(s => s.AverageRating)
            .Take(Places).Select(s => new AwardPlace(s.Player, s.Team, s.AverageRating!.Value, s.RatingCount)).ToList();

        return new List<SeasonAward>
        {
            new(AwardKind.TopScorer, Most(s => s.Goals)),
            new(AwardKind.TopAssister, Most(s => s.Assists)),
            new(AwardKind.Goalkeeper, Most(s => s.CleanSheets)),
            new(AwardKind.FairestPlayer, fair),
            new(AwardKind.FairestTeam, fairTeams),
            new(AwardKind.PlayerOfTheSeason, best)
        }.Where(a => a.Places.Count > 0).ToList();
    }

    private static int GetPenaltyPoints(TopScorerEntry stats) => stats.YellowCards + stats.RedCards * RedCardPoints;
}
