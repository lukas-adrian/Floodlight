using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Articles for the fans of the managed club. The office orders and sells on its own, there is no stock to look after.
/// The profit depends on the visitors, the month and the mood. The articles only show where it comes from.
/// </summary>
public class FanShopManager
{
    private const double MoodEffect = 0.02;
    private const double DerbyEffect = 1.1;

    private readonly StadiumManager _stadium;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public FanArticleRules Rules { get; } = FanArticleRules.Load(PathService.FanArticlesPath);
    public FanShop Data { get; }

    public FanShopManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        (_stadium, _team, _season) = (stadium, team, season);
        // Also for saves from before this
        Data = stadium.Stadium.Shop ??= new FanShop { Year = season.Year };
        StartSeason();
    }

    private void StartSeason()
    {
        if (Data.Year == _season.Year) return;
        // The season before a break does not count as the last one
        Data.LastProfit = Data.Year == _season.Year - 1 ? Data.Profit : null;
        (Data.Year, Data.Profit) = (_season.Year, 0);
        Data.Sold.Clear();
        Data.Shirts.Clear();
    }

    /// <summary>Profit of one home match. usualTickets = income with the usual prices.</summary>
    public double GetProfit(DateTime date, Team opponent, double usualTickets)
    {
        double percent = _stadium.Stadium.Has(StadiumFeature.FanShop) ? Rules.WithShop : Rules.WithoutShop;
        double month = Rules.Months.Count == 12 ? Rules.Months[date.Month - 1] : 1;
        double mood = 1 + _stadium.Stadium.FanMood * MoodEffect;
        return usualTickets * percent / 100 * month * mood * Rules.Get(Data.Prices).Profit * (_stadium.GetTie(opponent)?.IsHeated == true ? DerbyEffect : 1);
    }

    /// <summary>Call this for every home match when its money is booked.</summary>
    public void CloseMatch(DateTime date, double profit)
    {
        StartSeason();
        if (profit <= 0) return;
        Data.Profit += profit;
        var level = Rules.Get(Data.Prices);
        _stadium.ChangeFanMood(level.Mood);

        double fans = FanBase.Get(_team);
        var offered = Rules.Articles.Where(a => fans >= a.MinFans && (a.Months.Count == 0 || a.Months.Contains(date.Month))).ToList();
        double shares = offered.Sum(a => a.Share);
        // More pieces with less profit: other prices change both
        foreach (var article in offered)
        {
            double pieces = profit / level.Profit * article.Share / shares / (article.Price * article.Margin) * level.Pieces;
            int count = Round(pieces);
            if (count == 0) continue;
            Data.Sold[article.Id] = Data.Sold.GetValueOrDefault(article.Id) + count;
            if (article.IsShirt) SellShirts(count);
        }
    }

    private static int Round(double value) => (int)value + (Random.Shared.NextDouble() < value % 1 ? 1 : 0);

    /// <summary>Everybody wants the name of a star, most of all of one who scores.</summary>
    private void SellShirts(int count)
    {
        if (_team.Players.Count == 0) return;
        double average = _team.Players.Average(p => p.MainSkill);
        var goals = _season.Get(_team.League).Results.AllScorers.Where(s => s.Team.Id == _team.Id).ToDictionary(s => s.Player.Id, s => s.Goals);
        var weights = _team.Players.Select(p => (Player: p, Weight: Math.Exp((p.MainSkill - average) * 0.7) * GetGlamour(p.Position) * (1 + goals.GetValueOrDefault(p.Id) * 0.05))).ToList();
        double sum = weights.Sum(w => w.Weight);
        foreach (var (player, weight) in weights)
            if (Round(count * weight / sum) is > 0 and var shirts) Data.Shirts[player.Id] = Data.Shirts.GetValueOrDefault(player.Id) + shirts;
    }

    private static double GetGlamour(Position position) => position switch
    {
        Position.GK                                                                                              => 0.6,
        Position.CB or Position.SW or Position.LB or Position.RB or Position.LWB or Position.RWB => 0.7,
        Position.ST or Position.AM or Position.LW or Position.RW                                                 => 1.4,
        _                                                                                                        => 1.0
    };
}
