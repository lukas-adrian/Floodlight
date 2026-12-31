using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Popularity and image of the manager. They follow from what he does, nobody has to look after them.</summary>
public class ImageService(GameWorld gameWorld)
{
    // Per week back to neutral
    private const double PopularityDrift = 0.03;
    private const double TraitSpeed = 0.08;
    private const double DrinkerSpeed = 0.08;
    public const double PubNight = 16;
    private const int BuyerPlayers = 10;
    private const int WandererClubs = 4;
    private const int FaithfulYears = 8;

    private ManagerCareer Career => gameWorld.TransferState.Career;
    private ManagerImage Image => Career.Image;

    public static string GetName(ImageTrait trait) => trait switch
    {
        ImageTrait.DrillSergeant => Tr.T("Drill sergeant"), ImageTrait.Buddy => Tr.T("Good buddy"), ImageTrait.Buyer => Tr.T("Shopping king"),
        ImageTrait.YouthFriend => Tr.T("Friend of the youth"), ImageTrait.Wanderer => Tr.T("Bird of passage"), ImageTrait.Faithful => Tr.T("Faithful soul"), _ => Tr.T("Boozer")
    };

    public static string GetReason(ImageTrait trait) => trait switch
    {
        ImageTrait.DrillSergeant => Tr.T("Hard training for many players and strict house rules. The players like you less."),
        ImageTrait.Buddy       => Tr.T("Easy training and a lot of freedom in the house rules. The players like you more."),
        ImageTrait.Buyer       => Tr.F($"About {BuyerPlayers} new players in a year."),
        ImageTrait.YouthFriend => Tr.T("Many minutes for players up to 21. The public likes that."),
        ImageTrait.Wanderer    => Tr.F($"{WandererClubs} clubs in five years."),
        ImageTrait.Faithful    => Tr.F($"{FaithfulYears} years with the same club. The fans like that."),
        _                      => Tr.T("Too many evenings in the pub. Only a joke, it changes nothing.")
    };

    public void AddMatch(int goals, int against)
    {
        double points = goals > against ? 1.5 : goals == against ? -0.1 : -1.5;
        if (Math.Abs(goals - against) >= 4) points *= 1.5;
        Image.Change(points * 0.6, points * 0.8, points * 1.2, points);
    }

    public void EndSeason(int titles, bool isUp, bool isDown)
    {
        double points = titles * 6 + (isUp ? 6 : 0) - (isDown ? 10 : 0);
        Image.Change(points, points, points * 1.5, points);
    }

    /// <summary>team = null without a club. Returns what the papers write.</summary>
    public List<string> RunWeek(Team? team, DateTime today)
    {
        Image.Change(Drift(Image.Public), Drift(Image.Media), Drift(Image.Fans), Drift(Image.Players));
        if (team != null)
        {
            JudgeTransfers(team, today);
            JudgeCare(team, today);
        }
        Image.JudgedUntil = today;

        foreach (var trait in ManagerImage.All)
        {
            double value = Image.Get(trait);
            if (trait == ImageTrait.Drinker) value *= 1 - DrinkerSpeed;
            // Without a club nothing new is added, people only forget
            else value += ((team != null ? GetTarget(trait, team, today) : 0) - value) * TraitSpeed;
            Image.Traits[trait] = Math.Clamp(value, 0, 100);
        }
        // Small, he should do what he thinks is right
        if (Image.Known.Contains(ImageTrait.DrillSergeant)) Image.Change(0, 0, 0, -0.3);
        if (Image.Known.Contains(ImageTrait.Buddy)) Image.Change(0, 0, 0, 0.3);
        if (Image.Known.Contains(ImageTrait.YouthFriend)) Image.Change(0.3, 0.1, 0.2, 0);
        if (Image.Known.Contains(ImageTrait.Faithful)) Image.Change(0, 0, 0.3, 0);

        var news = new List<string>();
        Image.Known.RemoveAll(t => Image.Get(t) < ManagerImage.ForgottenBelow);
        foreach (var trait in ManagerImage.All.Where(t => Image.Get(t) >= ManagerImage.KnownFrom && !Image.Known.Contains(t)))
        {
            Image.Known.Add(trait);
            news.Add(Tr.F($"The papers have a new name for you: {GetName(trait)}."));
        }
        return news;
    }

    private static double Drift(double value) => (ManagerImage.Neutral - value) * PopularityDrift;

    private double GetTarget(ImageTrait trait, Team team, DateTime today)
    {
        var state = gameWorld.TransferState;
        // Food and curfew, 0 = as usual, 4 = as strict or as free as possible
        int freedom = gameWorld.HomeGround is { House: { } house } ground && ground.TeamId == team.Id ? house.Food + house.Curfew - 2 * HouseRules.UsualLevel : 0;
        return trait switch
        {
            ImageTrait.DrillSergeant => GetShare(team, TrainingIntensity.Hard) * 90 + Math.Max(0, -freedom) * 15,
            ImageTrait.Buddy       => GetShare(team, TrainingIntensity.Easy) * 90 + Math.Max(0, freedom) * 15,
            // Loans that end and own youth do not count
            ImageTrait.Buyer       => 80.0 / BuyerPlayers * gameWorld.Transfers.Count(t => t.To == team && t.From != team && t.Kind != TransferKind.LoanEnd && (today - t.Date).TotalDays < 365
                && Career.Station?.From <= t.Date),
            ImageTrait.YouthFriend => GetYouthShare(state.Training, team, today) * 250,
            ImageTrait.Wanderer    => 80.0 / WandererClubs * Career.Stations.Where(s => (today - s.From).TotalDays < 5 * 365).Select(s => s.TeamId).Distinct().Count() is var clubs and > 20 ? clubs : 0,
            ImageTrait.Faithful    => Career.Station is { } station && (today - station.From).TotalDays >= FaithfulYears * 365 ? 90 : 0,
            _                      => 0
        };
    }

    private double GetShare(Team team, TrainingIntensity intensity) => team.Players.Count == 0 ? 0
        : (double)team.Players.Count(p => gameWorld.TransferState.Training.Players.GetValueOrDefault(p.Id)?.Intensity == intensity) / team.Players.Count;

    private static double GetYouthShare(IndividualPlan plan, Team team, DateTime today)
    {
        double minutes = plan.LastMinutes.Values.Sum();
        return minutes == 0 ? 0 : team.Players.Where(p => p.GetAge(today) <= 21).Sum(p => plan.LastMinutes.GetValueOrDefault(p.Id)) / minutes;
    }

    /// <summary>The fans like new stars, and they do not like it if theirs are sold.</summary>
    private void JudgeTransfers(Team team, DateTime today)
    {
        if (Image.JudgedUntil is not { } last || team.Players.Count < 11) return;
        double level = PlayerMarket.GetStrength(team);
        foreach (var transfer in gameWorld.Transfers.Where(t => t.Kind == TransferKind.Sale && t.Date > last && t.Date <= today && (t.To == team || t.From == team)))
        {
            double points = Math.Clamp(transfer.Player.MainSkill - level, 0, 3) * 2;
            if (transfer.To == team) Image.Change(points * 0.3, points * 0.5, points, 0);
            else Image.Change(0, 0, -points * 1.5, -points * 0.5);
        }
    }

    private void JudgeCare(Team team, DateTime today)
    {
        if (Image.JudgedUntil is not { } last) return;
        foreach (var care in gameWorld.TransferState.PlayerCare.Where(c => c.Date > last && c.Date <= today))
            Image.Change(0, 0, 0, care.Kind switch { PlayerCareKind.Fine => -0.8, PlayerCareKind.Criticise => -0.2, PlayerCareKind.Substitution => 0, _ => 0.4 });
    }
}
