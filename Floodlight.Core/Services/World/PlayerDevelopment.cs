using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Strength of a player before and after a review.</summary>
public record SkillChange(Player Player, Team Team, double Before, double After)
{
    public double Difference => Math.Round(After - Before, 1);
}

/// <summary>
/// Changes the strength in the winter break and after the season. It depends on age, talent,
/// matches and match notes. Young players grow, old ones lose strength.
/// </summary>
public class PlayerDevelopment
{
    // Shares of the change of a whole year
    public const double WinterShare = 0.35;
    public const double SummerShare = 0.65;

    private const double MinSkill = 1.0;
    private const double MaxSkill = 13.0;
    // Goalkeepers grow like all others, but stay at their best for longer
    private const int PeakAge = 28;
    private const int KeeperAgeBonus = 3;

    // The best manager makes young players grow so much faster
    private const double YoungShare = 0.25;
    public const int YoungAge = 21;

    private readonly Random _random;
    private readonly Team? _managedTeam;
    private readonly double _youngFactor = 1;

    /// <summary>The managed team grows with the skills of its manager, all others like with a usual one.</summary>
    public PlayerDevelopment(Random random, Team? managedTeam = null, ManagerSkills? skills = null)
    {
        _random = random;
        _managedTeam = managedTeam;
        if (skills != null) _youngFactor = 1 + YoungShare * skills.GetEffect(ManagerSkill.Integration);
    }

    private readonly List<(Player Player, Team Team, PlayerSkill Skill)> _losses = new();

    /// <summary>What the age has taken from the players of a team in the last review.</summary>
    public List<string> GetLosses(Team team) => _losses.Where(l => l.Team == team).Select(l => l.Skill.Level < 0
        ? Resources.Tr.F($"{l.Player.ShortName} feels his age. New weakness: {Resources.Tr.Name(l.Skill.Type)}.")
        : Resources.Tr.F($"{l.Player.ShortName} feels his age. No longer a strength: {Resources.Tr.Name(l.Skill.Type)}.")).ToList();

    /// <summary>Reviews all teams. share = part of the year since the last review.</summary>
    public List<SkillChange> Review(WorldSeason season, DateTime today, double share)
    {
        var changes = new List<SkillChange>();
        foreach (var league in season.Leagues)
        {
            var stats = league.Results.AllScorers.ToDictionary(s => s.Player.Id);
            int matchdays = Math.Max(1, league.Results.LastMatchday);

            foreach (var team in league.League.Teams)
            {
                foreach (var player in team.Players)
                {
                    var stat = stats.GetValueOrDefault(player.Id);
                    double played = Math.Min(1.0, (stat?.Matches ?? 0) / (double)matchdays);
                    if (player.Terms.IsOnLoan) played = Math.Max(played, season.Finances.Stadium?.Partners.GetMatchTime(player, team) ?? 0);
                    double before = player.MainSkill;
                    player.MainSkill = GetNewSkill(player, player.GetAge(today), played, stat?.AverageRating, share, team == _managedTeam ? _youngFactor : 1);
                    // Whoever gets better also learns new skills, so their number keeps up with the strength
                    if (_random.NextDouble() < SkillCatalog.GetExpectedCount(player.MainSkill) - SkillCatalog.GetExpectedCount(before))
                        SkillCatalog.AddSkill(player, _random);
                    if (SkillCatalog.GrowOld(player, player.GetAge(today), share, _random) is { } lost) _losses.Add((player, team, lost));
                    if (player.MainSkill != before)
                        changes.Add(new SkillChange(player, team, before, player.MainSkill));
                }
            }
        }
        season.ResetSquads();
        return changes;
    }

    private double GetNewSkill(Player player, int age, double played, double? averageNote, double share, double youngFactor)
    {
        if (player.Position == Position.GK && age > PeakAge) age = Math.Max(PeakAge, age - KeeperAgeBonus);

        double change = GetYearlyChange(age);
        if (change > 0)
        {
            // Talent 0 (none) to 4 (mega talent)
            change *= 0.5 + player.Talent * 0.3;
            change *= 0.6 + played * 0.8;
            // The better a player is, the harder it gets
            if (age <= YoungAge) change *= youngFactor;
            change *= Math.Clamp((MaxSkill - player.MainSkill) / 6.0, 0.1, 1.0);
        }
        else
        {
            // Match practice slows down the decline
            change *= 1.2 - played * 0.4;
        }

        // Only matches of the player have notes, 6.0 is average
        if (averageNote.HasValue) change += Math.Clamp((averageNote.Value - 6.0) * 0.3, -0.4, 0.4);

        change += (_random.NextDouble() + _random.NextDouble() - 1.0) * 0.5;
        return Math.Round(Math.Clamp(player.MainSkill + change * share, MinSkill, MaxSkill), 1);
    }

    private static double GetYearlyChange(int age) => age switch
    {
        <= 19 => 0.90,
        <= 21 => 0.65,
        <= 23 => 0.40,
        <= 25 => 0.20,
        <= 28 => 0.00,
        <= 30 => -0.15,
        <= 32 => -0.40,
        <= 34 => -0.70,
        _     => -1.00
    };
}
