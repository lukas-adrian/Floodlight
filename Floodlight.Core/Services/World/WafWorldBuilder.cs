using System.Globalization;
using System.Text.Json;
using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Floodlight.Core.Models.Stadium;
using Floodlight.Core.Resources;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Services.World;

/// <summary>Rules for the import of a We Are Football database, read from waf_import.json.</summary>
public class WafSetup : WorldSetup
{
    public double[] Strengths { get; set; } = [];
    public Dictionary<int, Position> Positions { get; set; } = new();
    public Dictionary<int, SkillType> Skills { get; set; } = new();
    public Dictionary<string, string> CountryNames { get; set; } = new();
    // Name in the file and the name under which the game knows the club
    public Dictionary<string, string> ClubNames { get; set; } = new();
    public HashSet<string> AsianCountries { get; set; } = new();

    public static WafSetup LoadFile(string path) => WorldJson.Load<WafSetup>(path);
}

/// <summary>
/// Builds a start database from a We Are Football database. That file is only read.
/// The leagues have as many teams as in the file.
/// </summary>
public class WafWorldBuilder
{
    private const int MinSquadSize = 20;
    private const int MinTeams = 4;
    // Most contracts of small clubs end in the first summer, that would leave them without a team
    private const double MaxEndingContracts = 0.35;
    // Countries that the game does not know
    // Regional divisions without another one below may change their size within these limits
    internal const int MinRegionalTeams = 14;
    internal const int MaxRegionalTeams = 20;
    private const string OtherCountry = "Sonstige";
    // Above all ids of known clubs
    private const int FirstUnknownId = 100001;
    private const int GermanLanguage = 1;
    // Values of "playerskills": 0 = great weakness, 1 = weakness, 2 = strength, 3 = great strength
    private const int WeakSkill = 1;
    private const int GreatSkill = 3;

    // Parts of club names that say nothing about the club
    private static readonly HashSet<string> CommonWords =
        ["fc", "sc", "sv", "vfl", "vfb", "tsv", "tsg", "fsv", "ssv", "ac", "as", "ss", "us", "cf", "cd", "ud", "rc", "afc", "bk", "spvgg", "1", "de", "calcio"];

    private readonly string _path;
    private readonly WafSetup _setup;
    private readonly Dictionary<string, NameList> _names;
    private readonly Dictionary<int, string> _countries;
    private readonly DateTime _startDate;
    private readonly Random _random;

    /// <summary>Known clubs by name, they get their stadium and their colors with the id.</summary>
    public Dictionary<string, int> ClubIds { get; init; } = new();
    public List<string> Notes { get; } = new();
    public int TeamCount { get; private set; }
    public int PlayerCount { get; private set; }

    /// <summary>countries = all countries of the game with their ids.</summary>
    public WafWorldBuilder(string path, WafSetup setup, Dictionary<string, NameList> names, Dictionary<int, string> countries, DateTime startDate, int seed = 1)
    {
        _path = path;
        _setup = setup;
        _names = names;
        _countries = countries;
        _startDate = startDate;
        _random = new Random(seed);
    }

    /// <summary>True for a database with the tables that are needed.</summary>
    public static bool IsDatabase(string path)
    {
        try
        {
            using var source = Open(path);
            using var command = source.CreateCommand();
            command.CommandText = "select count(*) from sqlite_master where type = 'table' and name in ('club', 'players', 'playerskills', 'linkteamplayer', 'competitionentryteamlink', 'locavaluesclub', 'locavaluescountry')";
            return Convert.ToInt32(command.ExecuteScalar()) == 7;
        }
        // Any other file
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>The first contracts end one year after the start. Few single ones may be wrong.</summary>
    public static int FindYear(string path)
    {
        using var source = Open(path);
        var ends = Read(source, "select contractuntil, count(*) from players group by contractuntil").Select(r => (Year: GetNumber(r, 0), Count: GetNumber(r, 1)))
            .Where(e => e.Year is > WorldYear.First and <= WorldYear.Last).ToList();
        return ends.Count == 0 ? WorldYear.Usual : ends.Where(e => e.Count >= ends.Sum(o => o.Count) * 0.05).Min(e => e.Year) - 1;
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static IEnumerable<SqliteDataReader> Read(SqliteConnection source, string sql)
    {
        using var command = source.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        while (reader.Read()) yield return reader;
    }

    // The columns are not always filled with the type they are declared with
    private static string GetText(SqliteDataReader row, int column) => row.IsDBNull(column) ? "" : Convert.ToString(row.GetValue(column), CultureInfo.InvariantCulture)!.Trim().Replace("''", "'");
    private static int GetNumber(SqliteDataReader row, int column) => int.TryParse(GetText(row, column), out int number) ? number : 0;

    private static double GetDecimal(SqliteDataReader row, int column) => double.TryParse(GetText(row, column), CultureInfo.InvariantCulture, out double number) ? number : 0;

    public void Build(string dbPath)
    {
        if (File.Exists(dbPath)) throw new IOException($"{dbPath} already exists.");
        WorldDatabaseBuilder.CheckPromotions(_setup);

        using var source = Open(_path);
        var members = ReadMembers(source);
        // Not the countries whose leagues are complete
        var sides = SideCountrySetup.Load(PathService.SideCountriesPath).Countries
            .Where(s => _setup.Countries.All(c => c.CountryId != s.CountryId || c.Leagues.Count == 0) && members.GetValueOrDefault(s.Waf, []).Count >= MinTeams).ToList();
        var teams = CreateTeams(source, members, sides);
        AddPlayers(source, teams);
        var stadiums = ReadStadiums(source, teams);

        using var context = new GameDbContext(dbPath);
        context.Database.EnsureCreated();
        context.ChangeTracker.AutoDetectChangesEnabled = false;
        foreach (var (id, name) in _countries)
            context.Countries.Add(new Country { Id = id, Name = name, Code = _setup.Countries.FirstOrDefault(c => c.CountryId == id)?.Code });
        context.SaveChanges();

        var generator = new PlayerGenerator(_names, _random);
        int invented = 0;
        var clubs = Read(source, "select id, lowestleagueentryid, latitude, longitude from club")
            .Select(r => (Id: GetNumber(r, 0), Lowest: GetNumber(r, 1), Latitude: GetDecimal(r, 2), Longitude: GetDecimal(r, 3))).ToList()
            .ToDictionary(c => c.Id);
        foreach (var country in _setup.Countries.Where(c => c.Leagues.Count > 0))
        {
            var leagues = new Dictionary<LeagueSetup, League>();
            foreach (var league in country.Leagues)
            {
                var leagueTeams = members[league.Source].Select(m => teams[m]).ToList();
                var known = leagueTeams.SelectMany(t => t.Players).Select(p => p.MainSkill).DefaultIfEmpty(3).Average();
                foreach (var team in leagueTeams)
                {
                    double strength = team.Players.Select(p => p.MainSkill).DefaultIfEmpty(known).Average();
                    invented += generator.FillSquad(team, country.Code, country.CountryId, strength - 0.5, _startDate, MinSquadSize).Count;
                    FixNumbers(team);
                    SpreadContracts(team);
                }
                context.Teams.AddRange(leagueTeams);
                leagues[league] = WorldDatabaseBuilder.AddLeague(context, country, league, leagueTeams);
            }
            AddRegions(context, leagues, members, teams, clubs);
        }
        int sideClubs = 0;
        foreach (var side in sides)
        {
            var best = members[side.Waf].Select(m => teams[m]).OrderByDescending(EuropeanCups.GetStrength).Take(side.Teams).ToList();
            foreach (var team in best)
            {
                double strength = team.Players.Select(p => p.MainSkill).DefaultIfEmpty(side.Strength).Average();
                team.Players = SideLeagueService.PickSquad(team.Players);
                invented += generator.FillSquad(team, side.Code, side.CountryId, strength - 0.5, _startDate, MinSquadSize).Count;
                FixNumbers(team);
                SpreadContracts(team);
            }
            context.Teams.AddRange(best);
            SideLeagueService.Add(context, side, best);
            sideClubs += best.Count;
        }
        // Only the clubs that are in a league
        context.ChangeTracker.DetectChanges();
        int built = 0;
        foreach (var (team, stadium) in stadiums.Where(s => context.Entry(s.Key).State != EntityState.Detached))
        {
            context.ClubSetups.Add(new ClubSetup { TeamId = team.Id, Stadium = stadium });
            built++;
        }
        if (built > 0) Notes.Add(Tr.F($"{built} stadiums with stands and corners as in the database."));
        if (sideClubs > 0) Notes.Add(Tr.F($"{sideClubs} clubs from other countries only play in the European cups."));
        if (invented > 0) Notes.Add(Tr.F($"{invented} invented players, because positions were not covered."));

        context.ChangeTracker.DetectChanges();
        context.SaveChanges();
        TeamCount = context.Teams.Count();
        PlayerCount = context.Players.Count();
    }

    /// <summary>The teams of every league. A country with a gap loses the leagues from there on, because nobody could go up or down.</summary>
    private Dictionary<int, List<(int Club, int Team)>> ReadMembers(SqliteConnection source)
    {
        var members = Read(source, "select competitionentryid, clubid, teamno from competitionentryteamlink order by ordervalue, id")
            .Select(r => (League: GetNumber(r, 0), Team: (Club: GetNumber(r, 1), Team: GetNumber(r, 2)))).ToList()
            .GroupBy(r => r.League).ToDictionary(g => g.Key, g => g.Select(r => r.Team).Distinct().ToList());

        var used = new HashSet<(int, int)>();
        foreach (var country in _setup.Countries)
        {
            foreach (var league in country.Leagues)
                members[league.Source] = members.GetValueOrDefault(league.Source, []).Where(used.Add).ToList();

            int? gap = country.Leagues.Where(l => members[l.Source].Count < MinTeams).Select(l => (int?)l.Tier).Min();
            if (gap == null) continue;
            Notes.Add(gap == 1 ? Tr.F($"{country.Code} is missing in this database.") : Tr.F($"{country.Code}: no complete leagues from division {gap} on."));
            country.Leagues.RemoveAll(l => l.Tier >= gap);
            foreach (var league in country.Leagues.Where(l => l.Tier == gap - 1)) league.RelegationSpots = league.RelegationPlayoffSpots = 0;
        }
        if (_setup.Countries.All(c => c.Leagues.Count == 0)) throw new InvalidDataException(Tr.T("There are no known leagues in this database."));
        return members;
    }

    private Dictionary<(int Club, int Team), Team> CreateTeams(SqliteConnection source, Dictionary<int, List<(int Club, int Team)>> members, List<SideCountry> sides)
    {
        var names = Read(source, $"select frgnKeyId, fieldname, value from locavaluesclub where languageid = {GermanLanguage} and fieldname in ('clubname', 'clubname2')")
            .Select(r => (Key: (GetNumber(r, 0), GetText(r, 1) == "clubname2"), Name: GetText(r, 2))).ToList()
            .GroupBy(n => n.Key).ToDictionary(g => g.Key, g => g.First().Name);
        var stadiums = Read(source, "select c.clubid, c.teamno, s.name from clubstadium c join stadiumsetup s on s.id = c.stadiumid")
            .Select(r => (Key: (GetNumber(r, 0), GetNumber(r, 1)), Name: GetText(r, 2))).ToList()
            .GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.First().Name);

        var teams = new Dictionary<(int, int), Team>();
        foreach (var (countryId, keys) in _setup.Countries.Select(c => (c.CountryId, Keys: c.Leagues.SelectMany(l => members[l.Source])))
                     .Concat(sides.Select(s => (s.CountryId, Keys: members[s.Waf].AsEnumerable()))))
            foreach (var key in keys)
            {
                string first = names.GetValueOrDefault((key.Club, false), "");
                string stadium = stadiums.GetValueOrDefault(key, "");
                teams[key] = new Team
                {
                    // The rules for second teams look for this ending
                    Name = first == "" ? Tr.F($"Club {key.Club}") : key.Team == 0 ? first : $"{first} II",
                    NationalityId = countryId, HomeStadium = stadium == "" ? "Unknown Stadium" : stadium,
                    DefensiveStyle = "Balanced", OffensiveStyle = "Balanced"
                };
            }
        SetIds(teams.Values.ToList());
        return teams;
    }

    /// <summary>
    /// Stands and corners of the clubs that the game does not know. The database only has rows, in a circle that begins with the main stand.
    /// Compared with the known stadiums about 840 places belong to a row on all four sides.
    /// </summary>
    private static Dictionary<Team, StadiumStart> ReadStadiums(SqliteConnection source, Dictionary<(int Club, int Team), Team> teams)
    {
        (SegmentLocation Location, double PerRow)[] parts =
        [
            (SegmentLocation.West, 1100), (SegmentLocation.NorthWest, 250), (SegmentLocation.North, 700), (SegmentLocation.NorthEast, 250),
            (SegmentLocation.East, 1100), (SegmentLocation.SouthEast, 250), (SegmentLocation.South, 700), (SegmentLocation.SouthWest, 250)
        ];
        // Values of a row: 1 = nothing, 2 = standing, 7 = the upper end
        const int nothing = 1, standing = 2, end = 7;

        var result = new Dictionary<Team, StadiumStart>();
        foreach (var row in Read(source, "select c.clubid, c.teamno, s.structure, s.heating, s.floodlights, s.videowall1, s.closeableroof from clubstadium c join stadiumsetup s on s.id = c.stadiumid"))
        {
            if (!teams.TryGetValue((GetNumber(row, 0), GetNumber(row, 1)), out var team) || team.Id < FirstUnknownId || result.ContainsKey(team)) continue;
            List<List<int>> blocks;
            try
            {
                using var json = JsonDocument.Parse(GetText(row, 2));
                blocks = json.RootElement.GetProperty("b").EnumerateArray()
                    .Select(b => b.GetProperty("s").EnumerateArray().Select(r => r.GetProperty("t").GetInt32()).ToList()).ToList();
            }
            // Then the club gets an estimated stadium
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                continue;
            }
            if (blocks.Count != parts.Length) continue;

            var stadium = new StadiumStart { Club = team.Name };
            for (int i = 0; i < parts.Length; i++)
            {
                var (location, perRow) = parts[i];
                int places = Math.Min((int)(blocks[i].Count(t => t is not (nothing or end)) * perRow), StadiumManager.GetMaxCapacity(location));
                int all = blocks[i].Count(t => t is not (nothing or end));
                int stand = all == 0 ? 0 : places * blocks[i].Count(t => t == standing) / all / 10 * 10;
                stadium.SetPlaces(location, stand, places - stand, 0);
            }
            int capacity = stadium.CountPlaces();
            if (capacity == 0) continue;
            // The kind of roof does not say which stands have one
            stadium.Roof = parts.Select(p => p.Location).Where(l => capacity > 15_000 || capacity > 6_000 && StadiumManager.IsMain(l) || l == SegmentLocation.West).ToList();
            if (GetNumber(row, 4) > 0) stadium.Features.Add(StadiumFeature.Floodlights);
            if (GetNumber(row, 3) > 0) stadium.Features.Add(StadiumFeature.UndersoilHeating);
            if (GetNumber(row, 5) > 0 && capacity > 15_000) stadium.Features.Add(StadiumFeature.VideoWall);
            if (GetNumber(row, 6) > 0) stadium.Features.Add(StadiumFeature.RetractableRoof);
            result[team] = stadium;
        }
        return result;
    }

    private void SetIds(List<Team> teams)
    {
        var used = new HashSet<int>();
        // First the same name, then the same words that count. Only if there is no doubt
        foreach (var getKey in new Func<string, string>[] { GetLetters, GetWords })
        {
            var known = ClubIds.Where(c => !used.Contains(c.Value)).GroupBy(c => getKey(c.Key)).Where(g => g.Key != "" && g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Value);
            foreach (var group in teams.Where(t => t.Id == 0).GroupBy(t => getKey(_setup.ClubNames.GetValueOrDefault(t.Name, t.Name))).Where(g => g.Count() == 1).ToList())
                if (known.TryGetValue(group.Key, out int id) && used.Add(id)) group.First().Id = id;
        }
        int next = FirstUnknownId;
        foreach (var team in teams.Where(t => t.Id == 0)) team.Id = next++;
        Notes.Add(Tr.F($"{used.Count} clubs are known to the game and have their stadium and their colours, the others get their stadium from the database or estimated values."));
    }

    private static string GetLetters(string name) => string.Concat(name.ToLowerInvariant().Where(char.IsLetterOrDigit));

    private static string GetWords(string name)
    {
        var words = string.Concat(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c == '\'' ? c : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // "II" has to stay, the second team is another team. Years and other numbers do not
        return string.Join(" ", words.Where(w => !CommonWords.Contains(w) && !w.All(char.IsDigit)).Order());
    }

    private void AddPlayers(SqliteConnection source, Dictionary<(int Club, int Team), Team> teams)
    {
        var idsByName = _countries.GroupBy(c => c.Value.Trim()).ToDictionary(g => g.Key, g => g.First().Key);
        var nations = new Dictionary<int, (int? Id, bool IsAsian)>();
        foreach (var row in Read(source, $"select frgnKeyId, value from locavaluescountry where languageid = {GermanLanguage} and fieldname = 'countryname'"))
        {
            string name = GetText(row, 1);
            name = _setup.CountryNames.GetValueOrDefault(name, name);
            nations[GetNumber(row, 0)] = (idsByName.TryGetValue(name, out int id) ? id : null, _setup.AsianCountries.Contains(name));
        }

        var skills = Read(source, "select playerid, skill, value from playerskills order by id")
            .Select(r => (Player: GetNumber(r, 0), Skill: GetNumber(r, 1), Value: GetNumber(r, 2))).ToLookup(s => s.Player);

        int skipped = 0;
        var used = new HashSet<int>();
        foreach (var row in Read(source, """
            select l.clubid, l.teamno, p.id, p.firstname, p.lastname, p.pseudonym, p.dayofbirth, p.rating, p.talent, p.mainpos, p.secondpos1, p.secondpos2,
                   p.foot, p.nationality, p.skin, p.hair, p.contractuntil, p.shirtno
            from linkteamplayer l join players p on p.id = l.playerid order by l.id
            """))
        {
            if (!teams.TryGetValue((GetNumber(row, 0), GetNumber(row, 1)), out var team) || !used.Add(GetNumber(row, 2))) continue;
            int rating = GetNumber(row, 7);
            if (!_setup.Positions.TryGetValue(GetNumber(row, 9), out var position) || rating < 1)
            {
                skipped++;
                continue;
            }

            string first = GetText(row, 3), last = GetText(row, 4), artist = GetText(row, 5);
            var (nation, isAsian) = nations.GetValueOrDefault(GetNumber(row, 13));
            nation ??= idsByName.TryGetValue(OtherCountry, out int other) ? other : null;
            var player = new Player
            {
                FullName = artist != "" ? artist : $"{first} {last}".Trim(),
                // "Nani Ferreira" is called Ferreira, "Jefferson" only has one name
                ShortName = artist == "" ? last != "" ? last : first : artist.Contains(' ') ? artist[(artist.IndexOf(' ') + 1)..] : artist,
                NationalityId = nation, IsDomesticPlayer = nation == team.NationalityId,
                DateOfBirth = DateTime.TryParse(GetText(row, 6), CultureInfo.InvariantCulture, DateTimeStyles.None, out var birth) && birth.Year > _startDate.Year - 75 && birth < _startDate.AddYears(-14)
                    ? birth.Date : _startDate.AddYears(-25),
                MainSkill = _setup.Strengths[Math.Min(rating, _setup.Strengths.Length) - 1],
                // 5 stands for the very best, the game ends with 4
                Talent = Math.Clamp(GetNumber(row, 8), 0, 4),
                Position = position, AssignedPosition = position,
                SidePosition = GetSide(GetNumber(row, 10)) | GetSide(GetNumber(row, 11)),
                StrongFoot = GetNumber(row, 12) switch { <= 1 => StrongFoot.Left, 2 => StrongFoot.Both, _ => StrongFoot.Right },
                SkinColor = isAsian ? SkinColor.Asian : GetNumber(row, 14) switch { <= 2 => SkinColor.Light, <= 5 => SkinColor.Dark, _ => SkinColor.Black },
                HairColor = GetNumber(row, 15) switch { 0 or 2 => HairColor.LightBlond, 1 or 4 => HairColor.Blond, 3 => HairColor.Red, 7 => HairColor.Grey, 10 => HairColor.Black, _ => HairColor.Brown },
                HairStyle = (HairStyle)_random.Next(3),
                ContractValidUntil = GetNumber(row, 16), ClubJerseyNumber = GetNumber(row, 17),
                Condition = 70, Freshness = 100, Motivation = 70, Form = 10
            };
            AddSkills(player, skills[GetNumber(row, 2)].Select(s => (s.Skill, s.Value)).ToList());
            team.Players.Add(player);
        }
        // Some second teams have the whole academy in their squad
        foreach (var team in teams.Values.Where(t => t.Players.Count > TransferMarket.MaxSquadSize))
        {
            var best = team.Players.OrderByDescending(p => p.MainSkill + p.Talent).Take(TransferMarket.MaxSquadSize).ToHashSet();
            skipped += team.Players.Count - best.Count;
            team.Players.RemoveAll(p => !best.Contains(p));
        }
        if (skipped > 0) Notes.Add(Tr.F($"{skipped} players were left out, because their data was incomplete or their squad was full."));
    }

    private SidePositionFlags GetSide(int number) => !_setup.Positions.TryGetValue(number, out var position) ? SidePositionFlags.None : position switch
    {
        Position.GK                             => SidePositionFlags.GK,
        Position.CB                             => SidePositionFlags.Center,
        Position.LB or Position.LM or Position.LW => SidePositionFlags.Left,
        Position.RB or Position.RM or Position.RW => SidePositionFlags.Right,
        Position.DM or Position.CM              => SidePositionFlags.DM,
        Position.AM                             => SidePositionFlags.CAM,
        _                                       => SidePositionFlags.STR
    };

    /// <summary>The file has more special skills than the game, so only the best ones up to the usual number count.</summary>
    private void AddSkills(Player player, List<(int Skill, int Value)> skills)
    {
        double expected = SkillCatalog.GetExpectedCount(player.MainSkill);
        int count = (int)expected + (_random.NextDouble() < expected % 1 ? 1 : 0);
        var known = skills.Where(s => _setup.Skills.ContainsKey(s.Skill)).ToList();
        foreach (var (skill, value) in known.Where(s => s.Value > WeakSkill).OrderByDescending(s => s.Value).ThenBy(_ => _random.Next()).ToList())
        {
            if (player.Skills.Count >= count && value < GreatSkill) break;
            // Short and long passes are one skill in the game
            if (player.Skills.Any(s => s.Type == _setup.Skills[skill])) continue;
            player.Skills.Add(new PlayerSkill { Type = _setup.Skills[skill], Level = 1 });
        }
        // The game only has one kind of weakness, the greatest one counts
        if (known.Where(s => s.Value <= WeakSkill).OrderBy(s => s.Value).FirstOrDefault() is { Skill: > 0 } weak && player.Skills.All(s => s.Type != _setup.Skills[weak.Skill]))
            player.Skills.Add(new PlayerSkill { Type = _setup.Skills[weak.Skill], Level = -1 });
    }

    /// <summary>
    /// Clubs with the same lowest league belong to the same region. The file only knows leagues far below the ones of the game,
    /// so the clubs that play in the lowest division of the game show to which of them they belong.
    /// </summary>
    private static void AddRegions(GameDbContext context, Dictionary<LeagueSetup, League> leagues, Dictionary<int, List<(int Club, int Team)>> members,
        Dictionary<(int Club, int Team), Team> teams, Dictionary<int, (int Id, int Lowest, double Latitude, double Longitude)> clubs)
    {
        int tier = leagues.Keys.Max(l => l.Tier);
        var lowest = leagues.Keys.Where(l => l.Tier == tier).ToList();
        if (lowest.Count < 2) return;

        foreach (var (setup, league) in leagues.Where(l => leagues.Keys.Count(o => o.Tier == l.Key.Tier) > 1))
            context.LeagueRegions.Add(new LeagueRegion
            {
                LeagueId = league.Id, ParentLeagueId = leagues.FirstOrDefault(l => l.Key.Tier == setup.Tier - 1 && l.Key.Name == setup.Parent).Value?.Id,
                MinTeams = Math.Min(MinRegionalTeams, league.Teams.Count), MaxTeams = Math.Max(MaxRegionalTeams, league.Teams.Count)
            });

        var regions = lowest.SelectMany(l => members[l.Source].Select(m => (clubs[m.Club].Lowest, League: l))).Where(r => r.Lowest != 0)
            .GroupBy(r => r.Lowest).ToDictionary(g => g.Key, g => g.GroupBy(r => r.League).MaxBy(l => l.Count())!.Key);
        foreach (var setup in leagues.Keys)
            foreach (var member in members[setup.Source])
            {
                var club = clubs[member.Club];
                // Without an entry the game takes the nearest division
                var home = setup.Tier == tier ? setup : regions.GetValueOrDefault(club.Lowest);
                context.TeamRegions.Add(new TeamRegion
                {
                    TeamId = teams[member].Id, LeagueId = home == null ? 0 : leagues[home].Id, Latitude = club.Latitude, Longitude = club.Longitude
                });
            }
    }

    private void SpreadContracts(Team team)
    {
        int end = PlayerMarket.GetSeasonEnd(_startDate);
        var ending = team.Players.Where(p => p.ContractValidUntil <= end).OrderBy(_ => _random.Next()).ToList();
        foreach (var player in ending.Take((int)(team.Players.Count * MaxEndingContracts))) player.ContractValidUntil = end;
        foreach (var player in ending.Skip((int)(team.Players.Count * MaxEndingContracts))) player.ContractValidUntil = end + _random.Next(1, 4);
    }

    private static void FixNumbers(Team team)
    {
        var used = new HashSet<int>();
        var open = team.Players.Where(p => p.ClubJerseyNumber is < 1 or > 99 || !used.Add(p.ClubJerseyNumber)).ToList();
        foreach (var player in open) player.ClubJerseyNumber = 0;
        foreach (var player in open) player.ClubJerseyNumber = PlayerGenerator.GetFreeNumber(team);
    }
}
