using System.Text;
using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using LeagueRulesModel = Floodlight.Core.Models.LeagueRules;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Builds the start database with all countries and leagues: teams and players from the
/// Anstoss files, missing ones from the PlayerGenerator. Never touches an existing database.
/// </summary>
public class WorldDatabaseBuilder
{
    private const int MinSquadSize = 20;
    private const int GeneratedSquadSize = 24;

    private readonly string _anstossPath;
    private readonly WorldSetup _setup;
    private readonly Dictionary<string, NameList> _names;
    private DateTime _startDate;
    // With ClubIds the year of the files, otherwise the given one
    public int StartYear => _startDate.Year;
    private readonly int _seed;

    /// <summary>For the data of a player: known clubs by name. Differences to the usual leagues are noted then and do not stop the import.</summary>
    public Dictionary<string, int>? ClubIds { get; init; }
    private bool IsTolerant => ClubIds != null;
    private Dictionary<Player, int> _ages = new();
    public List<string> Notes { get; } = new();
    public int TeamCount { get; private set; }
    public int PlayerCount { get; private set; }

    public WorldDatabaseBuilder(string anstossPath, WorldSetup setup, Dictionary<string, NameList> names,
        DateTime startDate, int seed = 1)
    {
        _anstossPath = anstossPath;
        _setup = setup;
        _names = names;
        _startDate = startDate;
        _seed = seed;
    }

    public void Build(string dbPath)
    {
        if (File.Exists(dbPath)) throw new IOException($"{dbPath} already exists.");

        CheckPromotions(_setup);

        using var context = new GameDbContext(dbPath);
        context.Database.EnsureCreated();
        context.ChangeTracker.AutoDetectChangesEnabled = false;

        var importer = new Anstoss3Importer(_anstossPath, dbPath, context) { ClubIds = ClubIds };
        importer.ImportCountries();
        _ages = importer.Ages;
        if (IsTolerant) CheckFiles();

        var random = new Random(_seed);
        var generator = new PlayerGenerator(_names, random);

        // All imports first, so the ids of the Anstoss teams do not depend on the generated ones
        var imported = _setup.Countries.ToDictionary(c => c, c => c.File == null
            ? new List<Team>()
            : importer.ImportTeams(c.File, c.CountryId));

        if (IsTolerant && FindYear(imported.Values.SelectMany(t => t)) is { } year) _startDate = WorldYear.GetStart(year);
        foreach (var country in _setup.Countries)
        {
            BuildCountry(context, imported[country], generator, random, country);
        }
        if (importer.SkippedPlayers > 0) Notes.Add(Tr.F($"{importer.SkippedPlayers} players could not be read."));

        context.ChangeTracker.DetectChanges();
        context.SaveChanges();
        int side = SideLeagueService.AddInvented(context, SideCountrySetup.Load(PathService.SideCountriesPath), _names, _startDate, seed: _seed);
        Notes.Add(Tr.F($"{side} clubs from other countries only play in the European cups."));
        TeamCount = context.Teams.Count();
        PlayerCount = context.Players.Count();
    }

    /// <summary>What is not there comes from the generator.</summary>
    private void CheckFiles()
    {
        foreach (var country in _setup.Countries.Where(c => c.File != null))
        {
            if (!File.Exists(Path.Combine(_anstossPath, country.File!)))
            {
                Notes.Add(Tr.F($"{country.File} is missing, {country.Code} gets invented teams."));
                country.File = null;
                foreach (var league in country.Leagues) league.File = null;
                continue;
            }
            foreach (var league in country.Leagues.Where(l => l.File != null && !File.Exists(Path.Combine(_anstossPath, l.File))))
            {
                Notes.Add(Tr.F($"{league.File} is missing, the league {league.Name} gets the teams that are left."));
                league.File = null;
            }
        }
    }

    /// <summary>Birthdays of a country that is older than the others move to the start of the game.</summary>
    private int GetYearShift(List<Team> teams) => FindYear(teams) is { } year ? _startDate.Year - year : _setup.YearShift;

    /// <summary>The newest year in which many players have the age of the file, null if there is none.</summary>
    private int? FindYear(IEnumerable<Team> teams)
    {
        var years = teams.SelectMany(t => t.Players).Where(p => p.DateOfBirth != DateTime.MinValue && _ages.GetValueOrDefault(p) > 0)
            .GroupBy(p => p.DateOfBirth.Year + _ages[p]).ToList();
        int all = years.Sum(g => g.Count());
        return all == 0 ? null : years.Where(g => g.Count() >= all * 0.1).Select(g => (int?)g.Key).Max();
    }

    /// <summary>Teams of a league file as far as they fit.</summary>
    private List<Team> PickTeams(LeagueSetup league, List<Team> teams, List<Team> unused)
    {
        var numbers = new List<int>();
        try
        {
            numbers = ReadTeamNumbers(league.File!);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or IOException or OverflowException or IndexOutOfRangeException)
        {
            Notes.Add(Tr.F($"{league.File} could not be read."));
        }
        if (numbers.Count != league.Teams) Notes.Add(Tr.F($"{league.Name}: {numbers.Count} teams in the file, {league.Teams} in the game."));
        var members = numbers.Where(n => n >= 1 && n <= teams.Count).Select(n => teams[n - 1]).Distinct().Where(unused.Contains).Take(league.Teams).ToList();
        unused.RemoveAll(members.Contains);
        return members;
    }

    // Average strength of invented teams if nothing else is known
    private static double GetUsualStrength(int tier) => Math.Max(3, 9.5 - tier * 1.5);

    private void BuildCountry(GameDbContext context, List<Team> teams, PlayerGenerator generator,
        Random random, CountrySetup setup)
    {
        var country = context.Countries.Find(setup.CountryId)
            ?? throw new InvalidDataException($"Country {setup.CountryId} is missing.");
        country.Code = setup.Code;

        int yearShift = IsTolerant ? GetYearShift(teams) : _setup.YearShift;
        foreach (var player in teams.SelectMany(t => t.Players))
        {
            // Players without a valid birthday would be 2000 years old
            player.DateOfBirth = player.DateOfBirth == DateTime.MinValue
                ? _startDate.AddYears(-25)
                : player.DateOfBirth.AddYears(yearShift);
        }

        var usedNames = teams.Select(t => t.Name).ToHashSet();
        var unused = teams.ToList();
        var leagueTeams = new Dictionary<LeagueSetup, List<Team>>();

        foreach (var league in setup.Leagues.Where(l => l.File != null))
        {
            if (IsTolerant)
            {
                leagueTeams[league] = PickTeams(league, teams, unused);
                continue;
            }
            var numbers = ReadTeamNumbers(league.File!);
            if (numbers.Count != league.Teams)
                throw new InvalidDataException($"{league.File} has {numbers.Count} teams, expected {league.Teams}.");

            leagueTeams[league] = numbers.Select(n => teams[n - 1]).ToList();
            foreach (var team in leagueTeams[league])
            {
                if (!unused.Remove(team)) throw new InvalidDataException($"{team.Name} is in two leagues.");
            }
        }

        // The gaps of a league that is too small in the file are filled in the same way
        foreach (var league in setup.Leagues.Where(l => l.File == null || leagueTeams[l].Count < l.Teams))
        {
            var members = leagueTeams.GetValueOrDefault(league) ?? new List<Team>();
            var added = unused.Take(league.Teams - members.Count).ToList();
            unused.RemoveAll(added.Contains);
            members.AddRange(added);
            leagueTeams[league] = members;

            double strength = league.Strength
                ?? members.SelectMany(t => t.Players).Select(p => p.MainSkill).DefaultIfEmpty(GetUsualStrength(league.Tier)).Average();
            while (members.Count < league.Teams)
            {
                var team = new Team
                {
                    Name           = generator.CreateTeamName(setup.Code, usedNames),
                    NationalityId  = setup.CountryId,
                    HomeStadium    = "Unknown Stadium",
                    DefensiveStyle = "Balanced",
                    OffensiveStyle = "Balanced"
                };
                double teamSkill = strength + (random.NextDouble() - 0.5) * 1.6;
                generator.FillSquad(team, setup.Code, setup.CountryId, teamSkill, _startDate, GeneratedSquadSize);
                members.Add(team);
                context.Teams.Add(team);
            }
        }

        if (IsTolerant && unused.Count > 0)
        {
            Notes.Add(Tr.F($"{setup.Code}: {unused.Count} teams have no place in a league and are left out."));
            context.Players.RemoveRange(unused.SelectMany(t => t.Players));
            context.Teams.RemoveRange(unused);
            context.SaveChanges();
            unused.Clear();
        }
        if (unused.Count > 0)
            throw new InvalidDataException($"{setup.Code}: {unused.Count} teams have no league.");

        foreach (var league in setup.Leagues)
        {
            foreach (var team in leagueTeams[league])
            {
                double skill = team.Players.Select(p => p.MainSkill).DefaultIfEmpty(GetUsualStrength(league.Tier)).Average();
                generator.FillSquad(team, setup.Code, setup.CountryId, skill - 0.5, _startDate, MinSquadSize);
            }
            AddLeague(context, setup, league, leagueTeams[league]);
        }
    }

    internal static League AddLeague(GameDbContext context, CountrySetup country, LeagueSetup setup, List<Team> teams)
    {
        var rules = new LeagueRulesModel
        {
            Name                   = setup.Name,
            StartMonth             = country.StartMonth,
            StartWeekOfMonth       = country.StartWeek,
            EndMonth               = country.EndMonth,
            EndWeekOfMonth         = country.EndWeek,
            WinterBreakStartMonth  = country.WinterBreakStartMonth,
            WinterBreakStartWeek   = country.WinterBreakStartWeek,
            WinterBreakEndMonth    = country.WinterBreakEndMonth,
            WinterBreakEndWeek     = country.WinterBreakEndWeek,
            MatchDay               = DayOfWeek.Saturday,
            RoundsPerSeason        = setup.Rounds,
            RelegationSpots        = setup.RelegationSpots,
            RelegationPlayoffSpots = setup.RelegationPlayoffSpots
        };
        context.LeagueRules.Add(rules);
        // The league refers to the real id
        context.SaveChanges();

        var league = new League
        {
            Name      = setup.Name,
            CountryId = country.CountryId,
            Tier      = setup.Tier,
            RulesId   = rules.Id.ToString(),
            Teams     = teams
        };
        context.Leagues.Add(league);
        context.ChangeTracker.DetectChanges();
        context.SaveChanges();

        context.LeaguePromotions.Add(new LeaguePromotion
        {
            LeagueId                  = league.Id,
            PromotionSpots            = setup.PromotionSpots,
            PlayoffSpots              = setup.PromotionPlayoffSpots,
            PlayoffAgainstUpperLeague = setup.PlayoffAgainstUpperLeague
        });
        if (setup.Split is { } split)
            context.LeagueSplits.Add(new LeagueSplit { LeagueId = league.Id, GroupSize = split.GroupSize, Rounds = split.Rounds, HalvePoints = split.HalvePoints });
        return league;
    }

    /// <summary>As many teams have to go up as go down, otherwise the leagues change their size.</summary>
    internal static void CheckPromotions(WorldSetup setup)
    {
        foreach (var country in setup.Countries)
        {
            var tiers = country.Leagues.GroupBy(l => l.Tier).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
            for (int i = 0; i < tiers.Count; i++)
            {
                int down = tiers[i].Sum(l => l.RelegationSpots);
                var lower = i + 1 < tiers.Count ? tiers[i + 1] : new List<LeagueSetup>();
                bool hasPlayoff = lower.Any(l => l.PromotionPlayoffSpots > 0);
                bool against = lower.Any(l => l.PlayoffAgainstUpperLeague);
                int up = lower.Sum(l => l.PromotionSpots) + (hasPlayoff && !against ? 1 : 0);

                if (down != up)
                    throw new InvalidDataException($"{country.Code} tier {i + 1}: {down} teams go down, {up} go up.");
                if (against != (tiers[i].Sum(l => l.RelegationPlayoffSpots) == 1))
                    throw new InvalidDataException($"{country.Code} tier {i + 1}: the playoff spots do not match.");
            }
        }
    }

    /// <summary>The team numbers of a league file, starting at 1 in the order of the country file.</summary>
    private List<int> ReadTeamNumbers(string fileName)
    {
        // Header, section, long name, short name, number of teams, then the teams
        var lines = File.ReadAllLines(Path.Combine(_anstossPath, fileName), Encoding.GetEncoding("Windows-1252"));
        int count = int.Parse(lines[4]);
        return lines.Skip(5).Take(count).Select(int.Parse).ToList();
    }
}
