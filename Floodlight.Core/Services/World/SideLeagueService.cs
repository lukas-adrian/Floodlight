using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Services.World;

/// <summary>Countries of side_countries.json.</summary>
public class SideCountrySetup
{
    public List<SideCountry> Countries { get; set; } = new();

    public static SideCountrySetup Load(string path) => WorldJson.Load<SideCountrySetup>(path);
}

public class SideCountry
{
    public int CountryId { get; set; }
    public string Code { get; set; } = "";
    public int Places { get; set; }
    public double Strength { get; set; }
    // Number of the league in a We Are Football database
    public int Waf { get; set; }
    public int Teams { get; set; }
    public string[] Clubs { get; set; } = [];
}

/// <summary>
/// Leagues in the background, see SideLeague. Their places are rolled when the cups are made,
/// and once a year their squads change a little.
/// </summary>
public static class SideLeagueService
{
    public const int SquadSize = 22;
    private const int Goalkeepers = 2;
    // Above all clubs of the Anstoss data
    private const int FirstTeamId = 100001;
    // How far the best and the worst club are away from the average
    private const double Spread = 0.8;
    // Generated players lose a bit for their age
    private const double AgeMalus = 0.24;
    // How much luck decides about the places
    private const double PlaceLuck = 0.45;
    // Change of a club per year, and how strong everything returns to the usual values
    private const double YearlyChange = 0.25;
    private const double ReturnShare = 0.3;
    private const double ClubReturnShare = 0.08;

    // --- New databases ---

    /// <summary>Adds the league of a country. The clubs may already be known to the context.</summary>
    public static void Add(GameDbContext context, SideCountry country, List<Team> teams)
    {
        var entry = context.Countries.Find(country.CountryId) ?? throw new InvalidDataException($"Country {country.CountryId} is missing.");
        entry.Code = country.Code;
        // Without rules older versions of the game skip the league
        var league = new League { Name = $"1. Liga {entry.Name}", CountryId = country.CountryId, Tier = 1, Teams = teams };
        context.Leagues.Add(league);
        context.ChangeTracker.DetectChanges();
        context.SaveChanges();
        context.SideLeagues.Add(new SideLeague { LeagueId = league.Id, Places = country.Places, Strength = Math.Round(teams.Average(GetLevel), 2) });
        context.SaveChanges();
    }

    /// <summary>
    /// Adds all countries without leagues with invented clubs. Works for new and for existing databases, forbidden = names of
    /// real players and clubs. Returns the number of new clubs.
    /// </summary>
    public static int AddInvented(GameDbContext context, SideCountrySetup setup, Dictionary<string, NameList> names, DateTime today,
        ISet<string>? forbidden = null, int seed = 1)
    {
        context.Database.ExecuteSqlRaw(SideLeague.TableSql);
        var random = new Random(seed);
        var generator = new PlayerGenerator(names, random);
        var used = context.Leagues.Select(l => l.CountryId).ToHashSet();
        int id = Math.Max(FirstTeamId, (context.Teams.Max(t => (int?)t.Id) ?? 0) + 1), count = 0;
        foreach (var country in setup.Countries.Where(c => !used.Contains(c.CountryId)))
        {
            var teams = new List<Team>();
            for (int i = 0; i < country.Clubs.Length; i++)
            {
                if (forbidden?.Contains(country.Clubs[i]) == true) throw new InvalidDataException($"{country.Clubs[i]} is a real club.");
                double strength = country.Strength + Spread * (1 - 2.0 * i / Math.Max(1, country.Clubs.Length - 1));
                var team = new Team
                {
                    Id = id++, Name = country.Clubs[i], NationalityId = country.CountryId, HomeStadium = "Unknown Stadium",
                    DefensiveStyle = "Balanced", OffensiveStyle = "Balanced"
                };
                generator.FillSquad(team, country.Code, country.CountryId, strength + AgeMalus, today, SquadSize);
                foreach (var player in team.Players.Where(p => forbidden?.Contains(p.FullName) == true)) Rename(player, names[country.Code], forbidden!, random);
                teams.Add(team);
            }
            Add(context, country, teams);
            count += teams.Count;
        }
        return count;
    }

    private static void Rename(Player player, NameList names, ISet<string> forbidden, Random random)
    {
        for (int i = 0; i < 1000; i++)
        {
            player.ShortName = names.LastNames[random.Next(names.LastNames.Length)];
            player.FullName = $"{names.FirstNames[random.Next(names.FirstNames.Length)]} {player.ShortName}";
            if (!forbidden.Contains(player.FullName)) return;
        }
        throw new InvalidDataException("No free name for a player.");
    }

    /// <summary>The best players of a squad that is too big, with enough goalkeepers.</summary>
    public static List<Player> PickSquad(List<Player> players)
    {
        var keepers = players.Where(p => p.Position == Position.GK).OrderByDescending(p => p.MainSkill).Take(Goalkeepers).ToList();
        return keepers.Concat(players.Where(p => p.Position != Position.GK).OrderByDescending(p => p.MainSkill).Take(SquadSize - keepers.Count)).ToList();
    }

    // --- Running game ---

    /// <summary>
    /// Clubs for the European cups, the champions of the strongest countries first, then the second ones.
    /// There is no table, so the places come from the strength and a bit of luck.
    /// </summary>
    public static List<Team> GetEuropeans(GameWorld gameWorld, Random random) => gameWorld.SideLeagues.Values
        .Select(l => (Strength: l.Teams.Select(EuropeanCups.GetStrength).DefaultIfEmpty(0).Average(),
            Teams: l.Teams.OrderByDescending(t => EuropeanCups.GetStrength(t) + NextGaussian(random) * PlaceLuck).Take(l.Side!.Places).ToList()))
        .SelectMany(l => l.Teams.Select((team, place) => (Team: team, Place: place, l.Strength)))
        .OrderBy(t => t.Place).ThenByDescending(t => t.Strength).Select(t => t.Team).ToList();

    /// <summary>Old players stop, new ones come, and every club gets a bit better or worse.</summary>
    public static void Renew(GameWorld gameWorld, PlayerGenerator generator, Random random, DateTime today)
    {
        int seasonEnd = PlayerMarket.GetSeasonEnd(today);
        foreach (var league in gameWorld.SideLeagues.Values.Where(l => l.Teams.Count > 0))
        {
            double average = league.Teams.Average(GetLevel);
            foreach (var team in league.Teams)
            {
                double level = GetLevel(team);
                double change = NextGaussian(random) * YearlyChange + (league.Side!.Strength - average) * ReturnShare + (average - level) * ClubReturnShare;
                foreach (var player in team.Players.ToList())
                {
                    int age = player.GetAge(today);
                    if (age >= 34 && random.NextDouble() < (age - 32) * 0.2)
                    {
                        team.Players.Remove(player);
                        player.TeamId = null;
                        gameWorld.Players.Remove(player.Id);
                        continue;
                    }
                    double growth = age < 22 ? 0.35 : age > 32 ? -0.3 : 0;
                    player.MainSkill = Math.Round(Math.Clamp(player.MainSkill + change + growth, 1, 13), 1);
                    if (player.ContractValidUntil < seasonEnd) player.ContractValidUntil = seasonEnd + random.Next(1, 4);
                }
                foreach (var player in generator.FillSquad(team, league.Country?.Code ?? "", team.NationalityId, level + change + AgeMalus, today, SquadSize))
                {
                    player.Id = gameWorld.NextPlayerId++;
                    player.TeamId = team.Id;
                    foreach (var skill in player.Skills) skill.PlayerId = player.Id;
                    gameWorld.Players.Add(player.Id, player);
                }
            }
        }
    }

    private static double GetLevel(Team team) => team.Players.Select(p => p.MainSkill).DefaultIfEmpty(5).Average();

    private static double NextGaussian(Random random) =>
        Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(2.0 * Math.PI * random.NextDouble());
}
