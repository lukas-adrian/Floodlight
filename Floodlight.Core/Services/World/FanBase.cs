using System.Text.Json;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>fan_base.json</summary>
public class FanBaseRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public double[] Loyalty { get; set; } = [1.0, 0.8, 0.5, 0.25, 0.15, 0.1];
    public Dictionary<string, double[]> Visitors { get; set; } = new();
    public double GrowUp { get; set; } = 0.05;
    public double GrowDown { get; set; } = 0.02;
    public double Best { get; set; } = 1.7;
    public double Worst { get; set; } = 0.6;
    public double Title { get; set; } = 0.25;
    public double Cup { get; set; } = 0.1;
    public double Europe { get; set; } = 0.35;

    /// <summary>A mistake in the file must not stop the game.</summary>
    public static FanBaseRules Load(string path)
    {
        try
        {
            var rules = JsonSerializer.Deserialize<FanBaseRules>(File.ReadAllText(path), Options) ?? new();
            if (rules.Loyalty.Length == 0 || rules.Loyalty.Any(l => l <= 0)) rules.Loyalty = new FanBaseRules().Loyalty;
            return rules;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
            return new();
        }
    }
}

/// <summary>
/// How many people like a club, independent of its players. A traditional club keeps most of them in a lower division,
/// and a small club can become a big one, but that takes many good seasons.
/// </summary>
public static class FanBase
{
    private const double Smallest = 150;
    private const double Biggest = 110_000;
    // Second teams play for a few friends
    private const double SecondTeamShare = 0.25;
    // Usual part of the places that is sold, for the guess from the stadium
    private const double UsualFill = 0.75;
    private static readonly double[] DefaultVisitors = [20_000, 7_000, 2_500, 800, 400];

    private static readonly Lazy<FanBaseRules> Known = new(() => FanBaseRules.Load(PathService.FanBasePath));
    private static FanBaseRules Rules => Known.Value;

    private static int GetTier(League league) => Math.Max(1, league.Tier);
    private static double At(double[] values, int tier) => values[Math.Min(tier, values.Length) - 1];

    /// <summary>Part of the fan base that comes in this division.</summary>
    public static double GetLoyalty(League league) => At(Rules.Loyalty, GetTier(league));

    /// <summary>Usual visitors of an average club in this division.</summary>
    public static double GetUsualVisitors(League league)
    {
        int tier = GetTier(league);
        if (league.Country?.Code is { } code && Rules.Visitors.GetValueOrDefault(code) is { Length: > 0 } own) return At(own, tier);
        double visitors = At(Rules.Visitors.GetValueOrDefault("DE") is { Length: > 0 } german ? german : DefaultVisitors, tier);
        return visitors * (Rules.Visitors.GetValueOrDefault("default") is { Length: > 0 } share ? At(share, tier) : 0.2);
    }

    public static double Get(Team team)
    {
        if (team.FanBase <= 0) team.FanBase = Math.Round(Math.Clamp(StadiumStarts.Get(team)?.Fans ?? Estimate(team), Smallest, Biggest));
        return team.FanBase;
    }

    /// <summary>Usual visitors of a home match in the present division.</summary>
    public static double GetVisitors(Team team)
    {
        // Good players bring a few more people
        double average = team.League.Teams.Select(PlayerMarket.GetLevel).DefaultIfEmpty(1).Average();
        double stars = Math.Clamp(Math.Pow(Math.Max(1, PlayerMarket.GetLevel(team)) / Math.Max(1, average), 0.1), 0.85, 1.15);
        return Get(team) * GetLoyalty(team.League) * stars;
    }

    /// <summary>From the division, the strength in it and the stadium, because a big old stadium tells of better times.</summary>
    public static double Estimate(Team team)
    {
        var league = team.League;
        double average = league.Teams.Select(PlayerMarket.GetLevel).DefaultIfEmpty(1).Average();
        double visitors = GetUsualVisitors(league) * Math.Clamp(Math.Sqrt(Math.Max(1, PlayerMarket.GetLevel(team)) / Math.Max(1, average)), 0.4, 2);
        if (team.FirstTeamId != null) visitors *= SecondTeamShare;
        else if (StadiumStarts.Get(team) is { } stadium && stadium.CountPlaces() is var places and > 0)
        {
            double weight = GetTier(league) <= 3 ? 0.5 : 0.3;
            // In a lower division such a stadium is never full
            double guess = places * UsualFill * Math.Min(1, GetLoyalty(league) * 1.2);
            visitors = Math.Min(places * 1.05, Math.Pow(visitors, 1 - weight) * Math.Pow(guess, weight));
        }
        return visitors / GetLoyalty(league);
    }

    /// <summary>Call this at the end of the season, before the teams change their leagues.</summary>
    public static void Update(WorldSeason season)
    {
        foreach (var country in season.Leagues.Select(l => l.League).GroupBy(l => l.CountryId))
        {
            double before = 0, after = 0;
            var teams = new List<Team>();
            foreach (var league in country)
            {
                var table = league.Table.GetSortedEntries();
                for (int place = 0; place < table.Count; place++)
                {
                    var team = table[place].Team;
                    double old = Get(team);
                    before += old;
                    if (season.Finances.Stadium?.Stadium is { FanHistory.Count: 0 } own && own.TeamId == team.Id) own.FanHistory.Add(new FanYear(season.Year, old));
                    if (team.FirstTeamId == null)
                    {
                        double success = Rules.Best - (Rules.Best - Rules.Worst) * place / Math.Max(1, table.Count - 1);
                        if (place == 0 && league.Tier == 1) success += Rules.Title;
                        foreach (var cup in season.Cups.Where(c => c.WinnerId == team.Id && !c.IsSupercup)) success += cup.CountryCode == null ? Rules.Europe : cup.IsMain ? Rules.Cup : 0;
                        double target = GetUsualVisitors(league) / GetLoyalty(league) * success;
                        team.FanBase = old + (target - old) * (target > old ? Rules.GrowUp : Rules.GrowDown);
                    }
                    after += team.FanBase;
                    teams.Add(team);
                }
            }
            // Nobody invents new people: what one club wins, others lose
            double share = after > 0 ? Math.Clamp(before / after, 0.97, 1.03) : 1;
            foreach (var team in teams)
            {
                double fans = Math.Round(Math.Clamp(team.FanBase * share, Smallest, Biggest));
                // The managed club remembers the way it has gone
                if (season.Finances.Stadium?.Stadium is { } stadium && stadium.TeamId == team.Id) stadium.FanHistory.Add(new FanYear(season.Year + 1, fans));
                team.FanBase = fans;
            }
        }
    }
}
