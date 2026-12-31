using Floodlight.Core.Data;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Values of invented_world.json.</summary>
public class InventedWorld
{
    public Dictionary<string, InventedNation> Nations { get; set; } = new();
    public string[] AvoidTowns { get; set; } = [];
    public List<InventedForeigners> Foreigners { get; set; } = new();
    public Dictionary<string, string> Cups { get; set; } = new();
    public Dictionary<int, string> Countries { get; set; } = new();

    public static InventedWorld Load(string path) => WorldJson.Load<InventedWorld>(path);
}

public class InventedNation
{
    public List<InventedLeague> Leagues { get; set; } = new();
    public string[] FirstNames { get; set; } = [];
    public string[] LastNames { get; set; } = [];
    public string[] TownStarts { get; set; } = [];
    public string[] TownEnds { get; set; } = [];
    public string[] ClubPatterns { get; set; } = [];
}

public class InventedLeague
{
    public string Name { get; set; } = "";
    public double Strength { get; set; }
    public double Spread { get; set; }
    public double Foreigners { get; set; }
}

public class InventedForeigners
{
    public int CountryId { get; set; }
    public int Weight { get; set; }
    public string[] FirstNames { get; set; } = [];
    public string[] LastNames { get; set; } = [];
}

/// <summary>Builds a start database without a single real club or player, so it can be delivered.</summary>
public class InventedWorldBuilder
{
    // Far above all other databases, so nobody gets the crest or the stadium of a real club
    public const int FirstTeamId = 200001;
    private const int SquadSize = 25;
    private const int LeagueNationWeight = 5;
    private const int NameAttempts = 200;
    // Generated players lose a bit for their age
    private const double AgeMalus = 0.24;

    private readonly InventedWorld _world;
    private readonly WorldSetup _setup;
    private readonly Dictionary<string, NameList> _names;
    private readonly DateTime _startDate;
    private readonly HashSet<string> _forbidden;
    private readonly HashSet<string> _used = new();
    private readonly Random _random;
    private readonly PlayerGenerator _generator;

    /// <summary>forbidden = names of real clubs and players that must not come up by chance.</summary>
    public InventedWorldBuilder(InventedWorld world, WorldSetup setup, Dictionary<string, NameList> names, DateTime startDate, IEnumerable<string> forbidden, int seed = 1)
    {
        _world = world;
        _setup = setup;
        _names = names;
        _startDate = startDate;
        _forbidden = forbidden.Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _random = new Random(seed);
        _generator = new PlayerGenerator(names, _random);
    }

    public static bool IsInvented(GameWorld gameWorld) => gameWorld.Teams.Count > 0 && gameWorld.Teams.Keys.Min() >= FirstTeamId;

    public void Build(string dbPath)
    {
        if (File.Exists(dbPath)) throw new IOException($"{dbPath} already exists.");

        using var context = new GameDbContext(dbPath);
        context.Database.EnsureCreated();
        context.ChangeTracker.AutoDetectChangesEnabled = false;
        foreach (var (id, name) in _world.Countries)
            context.Countries.Add(new Country { Id = id, Name = name, Code = _setup.Countries.FirstOrDefault(c => c.CountryId == id)?.Code });
        context.SaveChanges();

        int teamId = FirstTeamId;
        foreach (var country in _setup.Countries)
        {
            var nation = _world.Nations.GetValueOrDefault(country.Code) ?? throw new InvalidDataException($"{country.Code} is missing in invented_world.json.");
            if (nation.Leagues.Count != country.Leagues.Count)
                throw new InvalidDataException($"{country.Code} has {nation.Leagues.Count} leagues in invented_world.json, expected {country.Leagues.Count}.");
            var towns = nation.TownStarts.SelectMany(start => nation.TownEnds.Select(end => start + end))
                .Except(_world.AvoidTowns, StringComparer.OrdinalIgnoreCase).OrderBy(_ => _random.Next()).ToList();

            foreach (var (league, values) in country.Leagues.Zip(nation.Leagues))
            {
                var teams = new List<Team>();
                for (int i = 0; i < league.Teams; i++)
                {
                    // Evenly spread like the ranks of a normal distribution, so every league has favourites and outsiders
                    double part = (i + 0.5) / league.Teams;
                    double strength = values.Strength + Math.Log(part / (1 - part)) * 0.55 * values.Spread;
                    teams.Add(CreateTeam(teamId++, country, nation, towns, strength, values.Foreigners));
                }
                context.Teams.AddRange(teams);
                league.Name = values.Name;
                WorldDatabaseBuilder.AddLeague(context, country, league, teams.OrderBy(_ => _random.Next()).ToList());
            }
        }
        context.ChangeTracker.DetectChanges();
        context.SaveChanges();
        SideLeagueService.AddInvented(context, SideCountrySetup.Load(PathService.SideCountriesPath), _names, _startDate, _forbidden);
    }

    private Team CreateTeam(int id, CountrySetup country, InventedNation nation, List<string> towns, double strength, double foreigners)
    {
        var team = new Team
        {
            Id = id, Name = CreateClubName(nation, towns, country.Code), NationalityId = country.CountryId, HomeStadium = "Unknown Stadium",
            DefensiveStyle = "Balanced", OffensiveStyle = "Balanced"
        };
        _generator.FillSquad(team, country.Code, country.CountryId, strength + AgeMalus, _startDate, SquadSize);
        foreach (var player in team.Players)
        {
            if (_random.NextDouble() < foreigners) MakeForeigner(player, country);
            else SetName(player, _names[country.Code].FirstNames, nation.FirstNames, _names[country.Code].LastNames, nation.LastNames);
            AddPersonality(player);
        }
        return team;
    }

    private string CreateClubName(InventedNation nation, List<string> towns, string code)
    {
        while (towns.Count > 0)
        {
            string town = towns[^1];
            towns.RemoveAt(towns.Count - 1);
            // "Zwickau" and "FC Zwickau" are both out
            if (_forbidden.Any(n => n.Contains(town, StringComparison.OrdinalIgnoreCase))) continue;
            string name = string.Format(Pick(nation.ClubPatterns), town);
            if (_used.Add(name)) return name;
        }
        throw new InvalidDataException($"Not enough towns for {code} in invented_world.json.");
    }

    private void MakeForeigner(Player player, CountrySetup home)
    {
        var nations = _setup.Countries.Where(c => c != home).ToList();
        int roll = _random.Next(nations.Count * LeagueNationWeight + _world.Foreigners.Sum(f => f.Weight));
        player.IsDomesticPlayer = false;
        if (roll < nations.Count * LeagueNationWeight)
        {
            var nation = nations[roll / LeagueNationWeight];
            player.NationalityId = nation.CountryId;
            SetName(player, _names[nation.Code].FirstNames, _world.Nations[nation.Code].FirstNames, _names[nation.Code].LastNames, _world.Nations[nation.Code].LastNames);
            return;
        }
        roll -= nations.Count * LeagueNationWeight;
        var foreigners = _world.Foreigners.First(f => (roll -= f.Weight) < 0);
        player.NationalityId = foreigners.CountryId;
        SetName(player, foreigners.FirstNames, [], foreigners.LastNames, []);
    }

    private void SetName(Player player, string[] firstNames, string[] moreFirstNames, string[] lastNames, string[] moreLastNames)
    {
        string first = "", last = "";
        for (int i = 0; i < NameAttempts; i++)
        {
            first = Pick(firstNames, moreFirstNames);
            last = Pick(lastNames, moreLastNames);
            if (_forbidden.Contains($"{first} {last}")) continue;
            // Two players with the same name are possible, but only when there is hardly anything left
            if (_used.Add($"{first} {last}") || i > NameAttempts / 2) break;
        }
        if (_forbidden.Contains($"{first} {last}")) throw new InvalidDataException($"No free name for {first} {last}.");
        player.ShortName = last;
        player.FullName = $"{first} {last}";
    }

    // Shares like in the Anstoss data

    private void AddPersonality(Player player)
    {
        if (_random.NextDouble() < 0.15) player.Property1 = (PlayerProperty)_random.Next(1, 17);
        if (player.Property1 != PlayerProperty.None && _random.NextDouble() < 0.17) player.Property2 = PickOther(player.Property1);
        if (_random.NextDouble() < 0.15) player.Character1 = _random.NextDouble() < 0.15 ? PlayerCharacter.Leader : (PlayerCharacter)_random.Next(1, 17);
        if (player.Character1 != PlayerCharacter.None && _random.NextDouble() < 0.18) player.Character2 = PickOther(player.Character1);
        player.StrongFoot = GetFoot(player.Position);
        player.SidePosition = GetSidePosition(player.Position);
        if (_random.NextDouble() < 0.06 && SkillCatalog.GetSkills(player.Position).Where(t => player.Skills.All(s => s.Type != t)).ToList() is { Count: > 0 } free)
            player.Skills.Add(new PlayerSkill { Type = free[_random.Next(free.Count)], Level = -1 });
    }

    private T PickOther<T>(T first) where T : struct, Enum
    {
        T other;
        do other = (T)Enum.ToObject(typeof(T), _random.Next(1, 17)); while (other.Equals(first));
        return other;
    }

    private StrongFoot GetFoot(Position position)
    {
        double roll = _random.NextDouble();
        if (position != Position.GK && roll < 0.1) return StrongFoot.Both;
        double left = position switch
        {
            Position.LB or Position.LWB => 0.9,
            Position.LM or Position.LW  => 0.6,
            Position.RB or Position.RWB => 0.02,
            _                           => 0.15
        };
        return _random.NextDouble() < left ? StrongFoot.Left : StrongFoot.Right;
    }

    private SidePositionFlags GetSidePosition(Position position)
    {
        if (position == Position.GK || _random.NextDouble() < 0.4) return SidePositionFlags.None;
        SidePositionFlags[] choices = position switch
        {
            Position.CB                 => [SidePositionFlags.Right, SidePositionFlags.Left, SidePositionFlags.DM],
            Position.LB                 => [SidePositionFlags.Left, SidePositionFlags.Center, SidePositionFlags.Left | SidePositionFlags.DM],
            Position.RB                 => [SidePositionFlags.Right, SidePositionFlags.Center, SidePositionFlags.Right | SidePositionFlags.DM],
            Position.DM or Position.CM  => [SidePositionFlags.CAM, SidePositionFlags.Center, SidePositionFlags.Right, SidePositionFlags.Left],
            Position.AM                 => [SidePositionFlags.Left | SidePositionFlags.Right, SidePositionFlags.DM, SidePositionFlags.Right, SidePositionFlags.Left, SidePositionFlags.STR],
            Position.LM or Position.LW  => [SidePositionFlags.Right | SidePositionFlags.CAM, SidePositionFlags.Right | SidePositionFlags.STR, SidePositionFlags.Right, SidePositionFlags.CAM],
            Position.RM or Position.RW  => [SidePositionFlags.Left | SidePositionFlags.STR, SidePositionFlags.Left | SidePositionFlags.CAM, SidePositionFlags.Left, SidePositionFlags.CAM],
            _                           => [SidePositionFlags.Left | SidePositionFlags.Right, SidePositionFlags.CAM, SidePositionFlags.Right, SidePositionFlags.Left]
        };
        return Pick(choices);
    }

    private T Pick<T>(T[] items) => items[_random.Next(items.Length)];

    private string Pick(string[] items, string[] more)
    {
        int index = _random.Next(items.Length + more.Length);
        return index < items.Length ? items[index] : more[index - items.Length];
    }
}
