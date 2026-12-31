using Floodlight.Services;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Large colored line for something the own team has reached or lost.</summary>
public record AwardBanner(string Title, string Text, string Color);

/// <summary>One award with the winner and the next places. IsOwn: the winner plays for the own team.</summary>
public record AwardCard(string Title, string Winner, string TeamName, string Value, List<ReviewRow> Others, bool IsOwn, string Hint, Team Team);

/// <summary>Honours at the end of the season, shown before the review.</summary>
public class SeasonAwardsViewModel : ViewModelBase
{
    private const string Gold = "#B7791F";
    private static string Green => StyleTheme.Good;
    private static string Red => StyleTheme.Bad;
    private const string Blue = "#1F4E79";

    public string Title { get; }
    public List<AwardBanner> Banners { get; }
    public List<AwardCard> Cards { get; }

    /// <summary>league and place = where the team played, it may be in another league by now.</summary>
    public SeasonAwardsViewModel(Team team, League league, int place, SeasonEndReport report)
    {
        Title = Tr.F($"Honours of the season {report.Year}/{(report.Year + 1) % 100:00} - {league.Name}");
        var season = report.Leagues.First(l => l.League.Id == league.Id);
        var awards = SeasonAwards.Create(season);
        Banners = GetBanners(team, league, place, report, awards);
        Cards = awards.Select(a => CreateCard(a, team)).ToList();
    }

    private static List<AwardBanner> GetBanners(Team team, League league, int place, SeasonEndReport report, List<SeasonAward> awards)
    {
        var banners = new List<AwardBanner>();
        if (place == 1) banners.Add(new(Tr.T("CHAMPION!"), Tr.F($"{team.Name} wins the {league.Name}."), Gold));
        foreach (var cup in report.Cups.Where(c => c.WinnerId == team.Id).OrderBy(c => c.IsSupercup))
            banners.Add(new(cup.IsSupercup ? Tr.T("SUPERCUP!") : Tr.T("CUP WINNER!"), Tr.F($"{team.Name} wins the {cup.Name}."), Gold));
        if (report.Moves.FirstOrDefault(m => m.Team.Id == team.Id) is { } move)
            banners.Add(move.IsPromotion
                ? new(Tr.T("PROMOTED!"), Tr.F($"{team.Name} plays in the {move.To.Name} next season."), Green)
                : new(Tr.T("RELEGATED"), Tr.F($"{team.Name} has to go down to the {move.To.Name}."), Red));
        if (awards.FirstOrDefault(a => a.Kind == AwardKind.TopScorer)?.Places[0] is { } scorer && scorer.Team.Id == team.Id)
            banners.Add(new(Tr.T("TOP SCORER!"), Tr.F($"{scorer.Player!.FullName} has scored {scorer.Value:0} goals for {team.Name}."), Gold));

        // Nothing special: at least the champion
        if (banners.Count == 0)
            banners.Add(new(Tr.F($"Place {place}"), Tr.F($"The champion is {report.Leagues.First(l => l.League.Id == league.Id).Champion.Name}."), Blue));
        return banners;
    }

    internal static AwardCard CreateCard(SeasonAward award, Team team)
    {
        string Name(AwardPlace p) => p.Player?.FullName ?? p.Team.Name;
        string Value(AwardPlace p) => award.Kind switch
        {
            AwardKind.TopScorer         => Tr.F($"{p.Value:0} goals"),
            AwardKind.TopAssister       => Tr.F($"{p.Value:0} assists"),
            AwardKind.Goalkeeper        => Tr.F($"{p.Value:0} clean sheets"),
            AwardKind.PlayerOfTheSeason => Tr.F($"Note {MatchNoteText.Get(p.Value, "0.00")} in {p.Matches} matches"),
            _                           => Tr.F($"{p.Value:0} points in {p.Matches} matches")
        };
        string title = award.Kind switch
        {
            AwardKind.TopScorer     => Tr.T("Golden boot"),
            AwardKind.TopAssister   => Tr.T("Best assister"),
            AwardKind.Goalkeeper    => Tr.T("Best goalkeeper"),
            AwardKind.FairestPlayer => Tr.T("Fairest player"),
            AwardKind.FairestTeam   => Tr.T("Fairest team"),
            _                       => Tr.T("Your player of the season")
        };
        string hint = award.Kind switch
        {
            AwardKind.FairestPlayer     => Tr.T("Yellow 1 point, red 3 points. Field players with at least 60% of the matches."),
            AwardKind.FairestTeam       => Tr.T("Yellow 1 point, red 3 points."),
            AwardKind.PlayerOfTheSeason => Tr.T("Only from the matches you have watched, there are no notes for the others."),
            _                           => ""
        };
        var winner = award.Places[0];
        return new AwardCard(title, Name(winner), winner.Player == null ? "" : winner.Team.Name, Value(winner),
            award.Places.Skip(1).Select((p, i) => new ReviewRow($"{i + 2}. {Name(p)}", Value(p))).ToList(),
            winner.Team.Id == team.Id, hint, winner.Team);
    }
}
