using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Services.World;

/// <summary>Changes a start database. Nothing is written before Save.</summary>
public sealed partial class WorldEditor : IDisposable
{
    public const int SmallestSquad = 20;
    public const int Goalkeepers = 2;
    // The scale of Anstoss
    public const double MaxStrength = 13;

    private readonly string _path;
    private GameDbContext _context;

    public List<Country> Countries { get; private set; } = new();
    // With their teams, the players are loaded when a team is opened
    public List<League> Leagues { get; private set; } = new();
    // Also the cups that are not played
    public CupSetup Cups { get; private set; } = new();
    private CupSetup _standardCups = new();
    private Dictionary<int, LeagueSubstitutions> _substitutions = new();

    /// <summary>First day of a new game.</summary>
    public DateTime Start { get; }

    public WorldEditor(string path)
    {
        Start = WorldYear.GetStart(WorldYear.Read(path));
        _path = path;
        _context = new GameDbContext(path);
        Load();
    }

    private void Load()
    {
        Countries = _context.Countries.OrderBy(c => c.Name).ToList();
        Leagues = _context.Leagues.Include(l => l.Teams).ToList().OrderBy(l => l.Country?.Name).ThenBy(l => l.Tier).ThenBy(l => l.Id).ToList();
        var rules = _context.LeagueRules.ToList().ToDictionary(r => r.Id.ToString());
        _promotions = _context.HasTable("LeaguePromotions") ? _context.LeaguePromotions.ToList().ToDictionary(p => p.LeagueId) : new();
        _leagueRegions = _context.HasTable("LeagueRegions") ? _context.LeagueRegions.ToList().ToDictionary(r => r.LeagueId) : new();
        _teamRegions = _context.HasTable("TeamRegions") ? _context.TeamRegions.ToList().ToDictionary(r => r.TeamId) : new();
        var splits = _context.HasTable("LeagueSplits") ? _context.LeagueSplits.ToList().ToDictionary(s => s.LeagueId) : new();
        _substitutions = _context.HasTable(LeagueSubstitutions.TableName) ? _context.LeagueSubstitutions.ToList().ToDictionary(s => s.LeagueId) : new();
        foreach (var league in Leagues)
        {
            league.Rules = rules.GetValueOrDefault(league.RulesId ?? "");
            league.Split = splits.GetValueOrDefault(league.Id);
        }
        var teams = Leagues.SelectMany(l => l.Teams).ToDictionary(t => t.Id);
        if (_context.HasTable(ClubSetup.TableName))
            foreach (var setup in _context.ClubSetups.ToList())
                if (teams.TryGetValue(setup.TeamId, out var team)) team.Setup = setup;
        var sides = _context.HasTable(SideLeague.TableName) ? _context.SideLeagues.ToList().ToDictionary(s => s.LeagueId) : new();
        foreach (var league in Leagues) league.Side = sides.GetValueOrDefault(league.Id);
        var world = new GameWorld { Teams = teams };
        // Second teams do not play in the cups
        ReserveRules.Load(PathService.ReserveTeamsPath).Link(world);
        LoadTies(teams.Values);
        bool isInvented = _isInvented = InventedWorldBuilder.IsInvented(world);
        _names = null;
        LoadNumbers();
        _cupChanges = _context.HasTable(CupChange.TableName) ? _context.CupChanges.ToList() : new();
        _standardCups = CupSetup.Load(isInvented, []);
        Cups = CupSetup.Load(isInvented, _cupChanges);
        // The user cannot be blamed for them
        _oldProblems = FindProblems().Select(p => p.Place).ToHashSet();
        if (Leagues.Count == 0) throw new InvalidDataException("There are no leagues in this database.");
    }

    public List<Player> GetPlayers(Team team)
    {
        // Moved and new players are only known here until they are saved
        _context.Players.Include(p => p.Skills).Where(p => p.TeamId == team.Id).Load();
        return _context.Players.Local.Where(p => p.TeamId == team.Id).ToList();
    }

    /// <summary>Teams and players with this part of the name, the best known players first.</summary>
    public (List<Team> Teams, List<Player> Players) Find(string text, int count)
    {
        text = text.Trim();
        if (text == "") return ([], []);
        var teams = Leagues.SelectMany(l => l.Teams).Where(t => t.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)).OrderBy(t => t.Name).Take(count).ToList();
        // Lower case letters of SQLite only know a to z, that is enough for a search
        var players = _context.Players.Include(p => p.Skills).Where(p => p.TeamId != null && EF.Functions.Like(p.FullName, $"%{text.Replace("%", "")}%"))
            .OrderByDescending(p => p.MainSkill).Take(count).ToList();
        return (teams, players);
    }

    public Player AddPlayer(Team team, DateTime today)
    {
        var player = new Player
        {
            FullName = "?", ShortName = "?", TeamId = team.Id, NationalityId = team.NationalityId, Position = Position.CM, AssignedPosition = Position.CM,
            SidePosition = SidePositionFlags.None, StrongFoot = StrongFoot.Right, DateOfBirth = today.AddYears(-22), IsDomesticPlayer = true,
            MainSkill = Math.Round(GetPlayers(team).Select(p => p.MainSkill).DefaultIfEmpty(5).Average(), 1),
            Condition = 70, Freshness = 100, Motivation = 70, Form = 10
        };
        var used = GetPlayers(team).Select(p => p.ClubJerseyNumber).ToHashSet();
        player.ClubJerseyNumber = Enumerable.Range(1, 200).First(n => !used.Contains(n));
        _context.Players.Add(player);
        return player;
    }

    public void Remove(Player player) => _context.Players.Remove(player);

    public void Move(Player player, Team team)
    {
        var used = GetPlayers(team).Select(p => p.ClubJerseyNumber).ToHashSet();
        player.TeamId = team.Id;
        if (used.Contains(player.ClubJerseyNumber)) player.ClubJerseyNumber = Enumerable.Range(1, 200).First(n => !used.Contains(n));
    }

    public void SetSkill(Player player, SkillType type, int level)
    {
        var skill = player.Skills.FirstOrDefault(s => s.Type == type);
        if (level == 0)
        {
            if (skill != null) player.Skills.Remove(skill);
        }
        else if (skill != null) skill.Level = level;
        else player.Skills.Add(new PlayerSkill { Type = type, Level = level });
    }

    // --- Clubs ---

    private ClubSetup GetSetup(Team team)
    {
        if (team.Setup != null) return team.Setup;
        var setup = new ClubSetup { TeamId = team.Id };
        _context.ClubSetups.Add(setup);
        return team.Setup = setup;
    }

    public void ChangeLook(Team team, Action<ClubLook> change)
    {
        var look = ClubSetup.Copy(ClubLooks.Get(team));
        change(look);
        GetSetup(team).Look = look;
    }

    /// <summary>The stadium of the file, or an estimated one. The squad has to be loaded.</summary>
    public StadiumStart GetStadium(Team team)
    {
        if (StadiumStarts.Get(team) is { } known) return ClubSetup.Copy(known);
        var estimated = StadiumManager.Create(team, Start.Year);
        var stadium = new StadiumStart { Features = estimated.Features.ToList() };
        foreach (var stand in estimated.Stands)
        {
            stadium.SetPlaces(stand.Location, stand.Standing, stand.Seats, stand.Vip);
            if (stand.IsCovered) stadium.Roof.Add(stand.Location);
            if (stand.HasHeaters) stadium.Heaters.Add(stand.Location);
        }
        return stadium;
    }

    public void SetStadium(Team team, StadiumStart stadium) => GetSetup(team).Stadium = stadium;

    public void SetBoard(Team team, double calm) => GetSetup(team).Board = calm;

    /// <summary>Colours, stadium and board as in the files of the game.</summary>
    public void ResetSetup(Team team)
    {
        if (team.Setup == null) return;
        _context.ClubSetups.Remove(team.Setup);
        team.Setup = null;
    }

    // --- Leagues ---

    private Dictionary<int, LeaguePromotion> _promotions = new();
    private Dictionary<int, LeagueRegion> _leagueRegions = new();
    private Dictionary<int, TeamRegion> _teamRegions = new();
    private HashSet<string> _oldProblems = new();

    // In a parallel division with a region the number of relegated teams follows from the others
    public bool IsRegional(League league) => _leagueRegions.ContainsKey(league.Id);

    public LeaguePromotion GetPromotion(League league)
    {
        if (_promotions.TryGetValue(league.Id, out var promotion)) return promotion;
        // Looking at it is not a change, so it only gets into the database with a value, see Save
        return _promotions[league.Id] = new LeaguePromotion { LeagueId = league.Id };
    }

    public LeagueSubstitutions GetSubstitutions(League league)
    {
        if (_substitutions.TryGetValue(league.Id, out var numbers)) return numbers;
        // The same as with the promotion: only other numbers get into the database
        return _substitutions[league.Id] = new LeagueSubstitutions { LeagueId = league.Id };
    }

    public void SetSplit(League league, bool isDivided)
    {
        if (isDivided == (league.Split != null)) return;
        if (isDivided)
        {
            league.Split = new LeagueSplit { LeagueId = league.Id, GroupSize = Math.Max(2, league.Teams.Count / 2), Rounds = 1 };
            _context.LeagueSplits.Add(league.Split);
        }
        else
        {
            _context.LeagueSplits.Remove(league.Split!);
            league.Split = null;
        }
    }

    public void MoveTeam(Team team, League league)
    {
        team.League.Teams.Remove(team);
        if (!league.Teams.Contains(team)) league.Teams.Add(team);
        team.League = league;
        team.LeagueId = league.Id;
    }

    public void SwapTeams(Team first, Team second)
    {
        var (from, to) = (first.League, second.League);
        MoveTeam(first, to);
        MoveTeam(second, from);
    }

    private const int SmallestLeague = 4;

    /// <summary>Mistakes that would stop the game at the start or at the end of a season. Those the database already had are left out.</summary>
    public List<string> GetProblems() => GetNewProblems().Select(p => p.Text).ToList();

    /// <summary>True if one of them is about a cup and not about a league.</summary>
    public bool HasCupProblems => GetNewProblems().Any(p => p.Place.StartsWith(CupChecker.Prefix));

    private List<(string Place, string Text)> GetNewProblems() => FindProblems().Where(p => !_oldProblems.Contains(p.Place)).ToList();

    // --- Cups ---

    private List<CupChange> _cupChanges = new();

    public CupChecker CupChecker => new(Cups, Leagues);

    public bool IsStandard(CupRules rules) => _standardCups.Cups.FirstOrDefault(c => c.Id == rules.Id)?.ToJson() == rules.ToJson();

    /// <summary>The cup as in cups.json.</summary>
    public CupRules ResetCup(CupRules rules)
    {
        var standard = CupRules.FromJson(_standardCups.Cups.First(c => c.Id == rules.Id).ToJson())!;
        return Cups.Cups[Cups.Cups.IndexOf(rules)] = standard;
    }

    /// <summary>Only cups that are not like in cups.json get into the database.</summary>
    private void StoreCups()
    {
        foreach (var removed in _cupChanges.Where(c => Cups.Cups.All(r => r.Id != c.CupId)).ToList())
        {
            _context.CupChanges.Remove(removed);
            _cupChanges.Remove(removed);
        }
        foreach (var rules in Cups.Cups)
        {
            var change = _cupChanges.FirstOrDefault(c => c.CupId == rules.Id);
            if (IsStandard(rules))
            {
                if (change == null) continue;
                _context.CupChanges.Remove(change);
                _cupChanges.Remove(change);
            }
            else if (change != null) change.Json = rules.ToJson();
            else
            {
                // Taken away and changed again before it was saved
                change = _context.CupChanges.Local.FirstOrDefault(c => c.CupId == rules.Id)
                         ?? _context.ChangeTracker.Entries<CupChange>().FirstOrDefault(e => e.Entity.CupId == rules.Id)?.Entity;
                if (change == null) _context.CupChanges.Add(change = new CupChange { CupId = rules.Id });
                else if (_context.Entry(change).State == EntityState.Deleted) _context.Entry(change).State = EntityState.Unchanged;
                change.Json = rules.ToJson();
                _cupChanges.Add(change);
            }
        }
    }

    private List<LeaguePromotion> GetPromotions(List<League> leagues) => leagues.Select(l => _promotions.GetValueOrDefault(l.Id)).OfType<LeaguePromotion>().ToList();
    private static string GetNames(List<League> leagues) => string.Join(", ", leagues.Select(l => l.Name));

    private string? GetCountProblem(List<League> upper, List<League> lower)
    {
        var promotions = GetPromotions(lower);
        int down = upper.Sum(l => l.Rules!.RelegationSpots);
        int up = promotions.Sum(p => p.PromotionSpots) + (promotions.Any(p => p.PlayoffSpots > 0) && !promotions.Any(p => p.PlayoffAgainstUpperLeague) ? 1 : 0);
        bool isAutomatic = upper.Count > 1 && upper.Concat(lower).Any(IsRegional);
        return down == up || isAutomatic ? null : Tr.F($"{GetNames(upper)}: {down} teams go down, but {up} come up from below.");
    }

    private string? GetPlayoffProblem(List<League> upper, List<League> lower)
    {
        var promotions = GetPromotions(lower);
        bool isAgainst = promotions.Any(p => p.PlayoffAgainstUpperLeague);
        bool isWrong = isAgainst && promotions.All(p => p.PlayoffSpots == 0) || upper.Sum(l => l.Rules!.RelegationPlayoffSpots) != (isAgainst ? 1 : 0);
        return isWrong ? Tr.F($"{GetNames(upper)}: A relegation playoff needs exactly one place here and a playoff against this league below.") : null;
    }

    private List<(string Place, string Text)> FindProblems()
    {
        var problems = new List<(string, string)>();
        foreach (var league in Leagues.Where(l => l.Rules != null))
        {
            void Add(string kind, string text) => problems.Add(($"{league.Id} {kind}", $"{league.Name}: {text}"));
            int count = league.Teams.Count;
            var promotion = _promotions.GetValueOrDefault(league.Id);
            if (count < SmallestLeague) Add("size", Tr.F($"A league needs at least {SmallestLeague} teams."));
            if (league.Rules!.RelegationSpots + league.Rules.RelegationPlayoffSpots + (promotion?.PromotionSpots ?? 0) + (promotion?.PlayoffSpots ?? 0) > count)
                Add("spots", Tr.T("There are more places for promotion and relegation than teams."));
            if (league.Split is { } split && (split.GroupSize < 2 || count - split.GroupSize < 2))
                Add("split", Tr.T("Both groups after the division need at least 2 teams."));
        }

        // The same rules as in PromotionService
        foreach (var country in Leagues.Where(l => l.Rules != null).GroupBy(l => l.CountryId))
        {
            var tiers = country.GroupBy(l => l.Tier).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
            for (int i = 0; i + 1 < tiers.Count; i++)
            {
                if (GetCountProblem(tiers[i], tiers[i + 1]) is { } count) problems.Add(($"{country.Key} {i} count", count));
                if (GetPlayoffProblem(tiers[i], tiers[i + 1]) is { } playoff) problems.Add(($"{country.Key} {i} playoff", playoff));
            }
        }
        return problems.Concat(CupChecker.Find()).ToList();
    }

    public bool HasChanges
    {
        get
        {
            foreach (var promotion in _promotions.Values.Where(p => p.Id == 0 && (p.PromotionSpots > 0 || p.PlayoffSpots > 0)))
                if (_context.Entry(promotion).State == EntityState.Detached) _context.LeaguePromotions.Add(promotion);
            foreach (var numbers in _substitutions.Values.Where(s => s.MaxSubstitutions != LeagueSubstitutions.UsualSubstitutions || s.MaxWindows != LeagueSubstitutions.UsualWindows))
                if (_context.Entry(numbers).State == EntityState.Detached) _context.LeagueSubstitutions.Add(numbers);
            StoreCups();
            return _context.ChangeTracker.HasChanges();
        }
    }

    public void Save()
    {
        // Older databases do not have these tables
        _context.Database.ExecuteSqlRaw(ClubSetup.TableSql);
        _context.Database.ExecuteSqlRaw(CupChange.TableSql);
        _context.Database.ExecuteSqlRaw(ClubTie.TableSql);
        _context.Database.ExecuteSqlRaw(LeagueSubstitutions.TableSql);
        _context.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"LeagueSplits\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_LeagueSplits\" PRIMARY KEY AUTOINCREMENT, " +
            "\"LeagueId\" INTEGER NOT NULL, \"GroupSize\" INTEGER NOT NULL, \"Rounds\" INTEGER NOT NULL, \"HalvePoints\" INTEGER NOT NULL)");
        _context.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"LeagueRegions\" (\"LeagueId\" INTEGER NOT NULL CONSTRAINT \"PK_LeagueRegions\" PRIMARY KEY, " +
            "\"ParentLeagueId\" INTEGER NULL, \"MinTeams\" INTEGER NOT NULL, \"MaxTeams\" INTEGER NOT NULL)");
        _context.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"TeamRegions\" (\"TeamId\" INTEGER NOT NULL CONSTRAINT \"PK_TeamRegions\" PRIMARY KEY, " +
            "\"LeagueId\" INTEGER NOT NULL, \"Latitude\" REAL NOT NULL, \"Longitude\" REAL NOT NULL)");
        // Also adds new rules of promotion
        if (HasChanges) _context.SaveChanges();
    }

    // --- Derbies, rivals and friends ---

    /// <summary>Those of the database, or the known ones as long as nothing has been changed.</summary>
    public List<ClubTie> Ties { get; private set; } = new();
    private bool _hasOwnTies;

    private void LoadTies(IEnumerable<Team> teams)
    {
        Ties = _context.HasTable(ClubTie.TableName) ? _context.ClubTies.ToList() : [];
        _hasOwnTies = Ties.Count > 0;
        if (!_hasOwnTies) Ties = ClubTies.LoadKnown(PathService.ClubTiesPath, teams);
        Ties.RemoveAll(t => t.IsMark);
    }

    /// <summary>From the first change on, the database has its own list.</summary>
    private void OwnTies()
    {
        if (_hasOwnTies) return;
        _hasOwnTies = true;
        _context.ClubTies.Add(new ClubTie());
        _context.ClubTies.AddRange(Ties);
    }

    public ClubTie AddTie(Team first, Team second, TieKind kind)
    {
        OwnTies();
        var tie = new ClubTie { FirstId = first.Id, SecondId = second.Id, Kind = kind };
        Ties.Add(tie);
        _context.ClubTies.Add(tie);
        return tie;
    }

    public void ChangeTie(ClubTie tie, TieKind kind, string name)
    {
        OwnTies();
        (tie.Kind, tie.Name) = (kind, name);
    }

    public void RemoveTie(ClubTie tie)
    {
        OwnTies();
        Ties.Remove(tie);
        _context.ClubTies.Remove(tie);
    }

    /// <summary>Everything as in the file.</summary>
    public void Discard()
    {
        _context.Dispose();
        _context = new GameDbContext(_path);
        Load();
    }

    public void Dispose()
    {
        _context.Dispose();
        // Otherwise the file cannot be copied or deleted
        SqliteConnection.ClearAllPools();
    }
}
