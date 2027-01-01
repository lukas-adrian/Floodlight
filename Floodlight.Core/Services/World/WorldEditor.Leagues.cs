using System.Globalization;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Microsoft.EntityFrameworkCore;
using LeagueRulesModel = Floodlight.Core.Models.LeagueRules;

namespace Floodlight.Core.Services.World;

/// <summary>Moving = leagues that come one level higher. IsLast = the country has no other league with matches.</summary>
public record LeagueLoss(int Clubs, int Players, List<League> Moving, bool IsLast, bool HasOtherLevels, bool LosesEurope);

/// <summary>New leagues, clubs and cups, and the way back.</summary>
public sealed partial class WorldEditor
{
    public const int BiggestLeague = 24;
    private const int NewSquadSize = 24;
    // How far the best and the worst new club are away from the average
    private const double NewClubSpread = 0.8;
    private const double WeakestLeague = 3;
    // A new level is a bit weaker than the one above
    private const double StrengthPerLevel = 1.2;
    private const int UsualRelegation = 2;
    private const int CupTiers = 3;
    private const int NewEuropeanTeams = 16;
    private const string OwnCupPrefix = "own_";
    private static readonly string[] FirstRounds = ["First Round", "Second Round", "Third Round", "Fourth Round", "Fifth Round"];

    private bool _isInvented;
    // Numbers of deleted clubs are not used again, the files of the game know clubs by their number
    private int _nextLeagueId, _nextRulesId, _nextTeamId;
    private Dictionary<string, NameList>? _names;
    private readonly Random _random = new();

    private void LoadNumbers()
    {
        _nextLeagueId = GetNext("Leagues", _context.Leagues.Max(l => (int?)l.Id));
        _nextRulesId = GetNext("LeagueRules", _context.LeagueRules.Max(r => (int?)r.Id));
        _nextTeamId = GetNext("Teams", _context.Teams.Max(t => (int?)t.Id));
    }

    private int GetNext(string table, int? highest)
    {
        long used = _context.HasTable("sqlite_sequence")
            ? _context.Database.SqlQueryRaw<long>("SELECT seq AS Value FROM sqlite_sequence WHERE name = {0}", table).AsEnumerable().FirstOrDefault() : 0;
        return (int)Math.Max(used, highest ?? 0) + 1;
    }

    // --- Countries ---

    /// <summary>Levels of a country from top to bottom, each with its leagues. Without leagues in the background.</summary>
    public List<List<League>> GetLevels(int? countryId) => Leagues.Where(l => l.CountryId == countryId && l.Rules != null)
        .GroupBy(l => l.Tier).OrderBy(g => g.Key).Select(g => g.OrderBy(l => l.Id).ToList()).ToList();

    private static void SetLevels(List<List<League>> levels)
    {
        for (int i = 0; i < levels.Count; i++)
            foreach (var league in levels[i]) league.Tier = i + 1;
    }

    /// <summary>The cups and the names need a code.</summary>
    private void SetCode(Country country)
    {
        if (!string.IsNullOrEmpty(country.Code)) return;
        var used = Countries.Select(c => c.Code).OfType<string>().ToHashSet();
        country.Code = SideCountrySetup.Load(PathService.SideCountriesPath).Countries.FirstOrDefault(c => c.CountryId == country.Id)?.Code;
        if (country.Code != null && !used.Contains(country.Code)) return;
        string letters = new(country.Name.ToUpperInvariant().Where(char.IsAsciiLetter).ToArray());
        country.Code = letters.Length >= 3 && !used.Contains(letters[..3]) ? letters[..3] : $"C{country.Id}";
    }

    // --- Leagues ---

    /// <summary>Average of all players, the start value for new clubs.</summary>
    public double GetStrength(League league)
    {
        var ids = league.Teams.Select(t => (int?)t.Id).ToList();
        var saved = _context.Players.AsNoTracking().Where(p => ids.Contains(p.TeamId)).Select(p => p.MainSkill).ToList();
        // New clubs are not in the file yet
        if (saved.Count == 0) saved = league.Teams.SelectMany(GetPlayers).Select(p => p.MainSkill).ToList();
        return Math.Round(saved.DefaultIfEmpty(GetUsualStrength(league.Tier)).Average(), 1);
    }

    private static double GetUsualStrength(int tier) => Math.Max(WeakestLeague, 9.5 - tier * 1.5);

    /// <summary>Strength for a new league at the bottom of a country.</summary>
    public double GetNewStrength(Country country) => GetLevels(country.Id).LastOrDefault() is { } lowest
        ? Math.Max(WeakestLeague, Math.Round(lowest.Average(GetStrength) - StrengthPerLevel, 1)) : GetUsualStrength(1);

    /// <summary>A new league on its own level below all others, with invented clubs.</summary>
    public League AddLeague(Country country, string name, int teams, double strength, DateTime today)
    {
        SetCode(country);
        if (Leagues.FirstOrDefault(l => l.CountryId == country.Id && l.Side != null) is { } side) PlaySide(side);
        var levels = GetLevels(country.Id);
        var league = new League { Id = _nextLeagueId++, Name = name, CountryId = country.Id, Country = country, Tier = levels.Count + 1 };
        AddRules(league);
        _context.Leagues.Add(league);
        Leagues.Add(league);
        SortLeagues();
        for (int i = 0; i < teams; i++)
            AddTeam(league, strength + NewClubSpread * (1 - 2.0 * i / Math.Max(1, teams - 1)), today);
        if (levels.Count > 0) FixPromotions(country.Id);
        return league;
    }

    /// <summary>The same dates as the other leagues of the country.</summary>
    private void AddRules(League league)
    {
        var other = Leagues.Where(l => l.Rules != null).OrderByDescending(l => l.CountryId == league.CountryId).ThenByDescending(l => l.Country?.Code == "DE").FirstOrDefault()?.Rules;
        var rules = new LeagueRulesModel
        {
            Id = _nextRulesId++, Name = league.Name, RelegationSpots = 0, RelegationPlayoffSpots = 0, RoundsPerSeason = 2, MatchDay = other?.MatchDay ?? DayOfWeek.Saturday,
            StartMonth = other?.StartMonth ?? 8, StartWeekOfMonth = other?.StartWeekOfMonth ?? 2, EndMonth = other?.EndMonth ?? 5, EndWeekOfMonth = other?.EndWeekOfMonth ?? 3,
            WinterBreakStartMonth = other?.WinterBreakStartMonth ?? 0, WinterBreakStartWeek = other?.WinterBreakStartWeek ?? 0,
            WinterBreakEndMonth = other?.WinterBreakEndMonth ?? 0, WinterBreakEndWeek = other?.WinterBreakEndWeek ?? 0
        };
        _context.LeagueRules.Add(rules);
        league.Rules = rules;
        league.RulesId = rules.Id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A league from the background gets matches, a table and transfers.</summary>
    public void PlaySide(League league)
    {
        if (league.Side == null) return;
        _context.SideLeagues.Remove(league.Side);
        league.Side = null;
        league.Tier = 1;
        AddRules(league);
    }

    /// <summary>The league with all its clubs and players. The levels below move up.</summary>
    public void RemoveLeague(League league)
    {
        foreach (var team in league.Teams.ToList()) RemoveTeam(team);
        if (_promotions.Remove(league.Id, out var promotion) && _context.Entry(promotion).State != EntityState.Detached) _context.LeaguePromotions.Remove(promotion);
        if (_substitutions.Remove(league.Id, out var numbers) && _context.Entry(numbers).State != EntityState.Detached) _context.LeagueSubstitutions.Remove(numbers);
        if (league.Split != null) _context.LeagueSplits.Remove(league.Split);
        if (league.Side != null) _context.SideLeagues.Remove(league.Side);
        // Clubs of this region go to the nearest division now
        if (_leagueRegions.Remove(league.Id, out var region)) _context.LeagueRegions.Remove(region);
        foreach (var other in _leagueRegions.Values.Where(r => r.ParentLeagueId == league.Id)) other.ParentLeagueId = null;
        foreach (var home in _teamRegions.Values.Where(r => r.LeagueId == league.Id)) home.LeagueId = 0;
        // Some databases use the same rules for several leagues
        if (league.Rules != null && Leagues.All(l => l == league || l.Rules != league.Rules)) _context.LeagueRules.Remove(league.Rules);
        Leagues.Remove(league);
        _context.Leagues.Remove(league);
        SetLevels(GetLevels(league.CountryId));
    }

    /// <summary>What happens with MoveLeague: null = not possible, true = an own level, false = next to the leagues there.</summary>
    public bool? GetMove(League league, bool isUp)
    {
        var levels = GetLevels(league.CountryId);
        int index = levels.FindIndex(l => l.Contains(league));
        if (index < 0) return null;
        if (levels[index].Count > 1) return true;
        return isUp && index == 0 || !isUp && index == levels.Count - 1 ? null : false;
    }

    /// <summary>One step: out of a shared level to an own one, or from an own level to its neighbour.</summary>
    public void MoveLeague(League league, bool isUp)
    {
        if (GetMove(league, isUp) is not { } isOwn) return;
        var levels = GetLevels(league.CountryId);
        int index = levels.FindIndex(l => l.Contains(league));
        levels[index].Remove(league);
        if (isOwn) levels.Insert(isUp ? index : index + 1, [league]);
        else
        {
            levels[isUp ? index - 1 : index + 1].Add(league);
            levels.RemoveAt(index);
        }
        SetLevels(levels);
        SortLeagues();
    }

    private void SortLeagues() => Leagues = Leagues.OrderBy(l => l.Country?.Name).ThenBy(l => l.Tier).ThenBy(l => l.Id).ToList();

    /// <summary>As many teams go up as go down. Levels that already fit are not touched.</summary>
    public void FixPromotions(int? countryId)
    {
        var levels = GetLevels(countryId);
        if (levels.Count == 0) return;
        foreach (var league in levels[0])
        {
            var top = GetPromotion(league);
            (top.PromotionSpots, top.PlayoffSpots, top.PlayoffAgainstUpperLeague) = (0, 0, false);
        }
        foreach (var league in levels[^1]) league.Rules!.RelegationPlayoffSpots = 0;
        for (int i = 0; i + 1 < levels.Count; i++)
        {
            var (upper, lower) = (levels[i], levels[i + 1]);
            var promotions = lower.Select(GetPromotion).ToList();
            int down = upper.Sum(l => l.Rules!.RelegationSpots);
            bool isFine = GetCountProblem(upper, lower) == null && GetPlayoffProblem(upper, lower) == null;
            // In regional divisions the number of relegated teams is not fixed
            if (isFine && (down > 0 || promotions.Any(p => p.PromotionSpots > 0))) continue;

            foreach (var promotion in promotions) (promotion.PlayoffSpots, promotion.PlayoffAgainstUpperLeague) = (0, false);
            foreach (var league in upper) league.Rules!.RelegationPlayoffSpots = 0;
            // Every league below gets a champion that goes up
            int wanted = Math.Max(down == 0 ? UsualRelegation : down, lower.Count);
            for (int n = 0; n < upper.Count; n++) upper[n].Rules!.RelegationSpots = wanted / upper.Count + (n < wanted % upper.Count ? 1 : 0);
            for (int n = 0; n < lower.Count; n++) promotions[n].PromotionSpots = wanted / lower.Count + (n < wanted % lower.Count ? 1 : 0);
        }
    }

    // --- Clubs ---

    private Dictionary<string, NameList> GetNames()
    {
        if (_names != null) return _names;
        _names = NameList.Load(PathService.WorldNamesPath);
        if (!_isInvented) return _names;
        // Real towns could make a real club
        var world = InventedWorld.Load(PathService.InventedNamesPath);
        foreach (var (code, nation) in world.Nations)
            _names[code] = new NameList
            {
                FirstNames = nation.FirstNames, LastNames = nation.LastNames, ClubPatterns = nation.ClubPatterns,
                Cities = nation.TownStarts.SelectMany(start => nation.TownEnds.Select(end => start + end)).Except(world.AvoidTowns, StringComparer.OrdinalIgnoreCase).ToArray()
            };
        return _names;
    }

    public Team AddTeam(League league, DateTime today) => AddTeam(league, GetStrength(league), today);

    private Team AddTeam(League league, double strength, DateTime today)
    {
        var generator = new PlayerGenerator(GetNames(), _random);
        string code = league.Country?.Code ?? "";
        var used = Leagues.SelectMany(l => l.Teams).Select(t => t.Name).ToHashSet();
        var team = new Team
        {
            Id = _nextTeamId++, Name = generator.CreateTeamName(code, used), NationalityId = league.CountryId, HomeStadium = "Unknown Stadium",
            DefensiveStyle = "Balanced", OffensiveStyle = "Balanced", League = league, LeagueId = league.Id
        };
        generator.FillSquad(team, code, league.CountryId, strength, today, NewSquadSize);
        AddRegion(team, league);
        if (!league.Teams.Contains(team)) league.Teams.Add(team);
        _context.Teams.Add(team);
        return team;
    }

    /// <summary>In the middle of the other clubs of the division.</summary>
    private void AddRegion(Team team, League league)
    {
        if (!IsRegional(league)) return;
        var others = league.Teams.Select(GetRegion).OfType<TeamRegion>().ToList();
        if (others.Count == 0) return;
        var region = CreateRegion(team);
        region.LeagueId = others.GroupBy(r => r.LeagueId).MaxBy(g => g.Count())!.Key;
        var known = others.Where(r => r.IsKnown).ToList();
        if (known.Count > 0) (region.Latitude, region.Longitude) = (known.Average(r => r.Latitude), known.Average(r => r.Longitude));
    }

    // --- Regions ---

    public TeamRegion? GetRegion(Team team) => _teamRegions.GetValueOrDefault(team.Id);

    private TeamRegion CreateRegion(Team team)
    {
        if (GetRegion(team) is { } known) return known;
        var region = new TeamRegion { TeamId = team.Id };
        _context.TeamRegions.Add(region);
        return _teamRegions[team.Id] = region;
    }

    /// <summary>All divisions of the country that have others next to them, the lowest ones first.</summary>
    public List<League> GetParallelLeagues(int? countryId) =>
        GetLevels(countryId).Where(l => l.Count > 1).Reverse().SelectMany(l => l).ToList();

    /// <summary>True if promoted and relegated teams of the country join the division of their region.</summary>
    public bool HasRegions(int? countryId) => GetParallelLeagues(countryId).Any(IsRegional);

    /// <summary>For the whole country, because the divisions balance each other.</summary>
    public void SetRegions(int? countryId, bool isOn)
    {
        var levels = GetLevels(countryId);
        foreach (var league in levels.SelectMany(l => l))
        {
            int index = levels.FindIndex(l => l.Contains(league));
            bool isParallel = levels[index].Count > 1;
            if (!isOn || !isParallel)
            {
                if (_leagueRegions.Remove(league.Id, out var old)) _context.LeagueRegions.Remove(old);
                continue;
            }
            if (IsRegional(league)) continue;
            var above = index > 0 && levels[index - 1].Count > 1 ? levels[index - 1] : null;
            var region = new LeagueRegion
            {
                LeagueId = league.Id, ParentLeagueId = above?[levels[index].IndexOf(league) * above.Count / levels[index].Count].Id,
                MinTeams = Math.Min(WafWorldBuilder.MinRegionalTeams, league.Teams.Count), MaxTeams = Math.Max(WafWorldBuilder.MaxRegionalTeams, league.Teams.Count)
            };
            _context.LeagueRegions.Add(region);
            _leagueRegions[league.Id] = region;
        }
        if (!isOn) return;

        // At first everybody belongs to the lowest division below the own one
        foreach (var league in GetParallelLeagues(countryId))
        {
            var homes = GetLowest(league);
            var open = league.Teams.Where(t => GetRegion(t) == null).ToList();
            for (int i = 0; i < open.Count; i++) CreateRegion(open[i]).LeagueId = homes[i % homes.Count];
        }
    }

    /// <summary>The divisions at the end of the chain of regions, the league itself if there is none below.</summary>
    private List<int> GetLowest(League league)
    {
        var below = Leagues.Where(l => _leagueRegions.GetValueOrDefault(l.Id)?.ParentLeagueId == league.Id).ToList();
        return below.Count == 0 ? [league.Id] : below.SelectMany(GetLowest).ToList();
    }

    /// <summary>League = null: the game takes the nearest division.</summary>
    public void SetRegion(Team team, League? league, double latitude, double longitude)
    {
        var region = CreateRegion(team);
        (region.LeagueId, region.Latitude, region.Longitude) = (league?.Id ?? 0, latitude, longitude);
    }

    /// <summary>The club with all its players.</summary>
    public void RemoveTeam(Team team)
    {
        foreach (var player in GetPlayers(team)) Remove(player);
        ResetSetup(team);
        if (_teamRegions.Remove(team.Id, out var region)) _context.TeamRegions.Remove(region);
        foreach (var rival in Leagues.SelectMany(l => l.Teams).Where(t => t.RivalTeamId == team.Id)) rival.RivalTeamId = null;
        foreach (var tie in Ties.Where(t => t.Has(team.Id)).ToList()) RemoveTie(tie);
        team.League.Teams.Remove(team);
        _context.Teams.Remove(team);
    }

    // --- Cups ---

    /// <summary>False if a country with places in Europe is missing, then nobody plays there.</summary>
    public bool HasEuropeanCups => CanPlayEurope(Leagues.Where(l => l.Rules != null && l.Tier == 1));

    private bool CanPlayEurope(IEnumerable<League> leagues)
    {
        var codes = leagues.Select(l => l.Country?.Code).ToHashSet();
        bool hasSides = CupChecker.HasSideLeagues;
        return Cups.GetPlayed().Where(c => c is { Country: null, Supercup.Count: 0 }).All(c =>
        {
            var places = c.GetPlaces(hasSides);
            return places.Direct.Keys.Concat(places.Qualifying.Keys).All(code => c.Optional.Contains(code) || codes.Contains(code));
        });
    }

    /// <summary>What is lost or changes when this league is deleted.</summary>
    public LeagueLoss GetLoss(League league)
    {
        var levels = GetLevels(league.CountryId);
        int index = levels.FindIndex(l => l.Contains(league));
        // The levels below only move up if no other league stays on this one
        var moving = index >= 0 && levels[index].Count == 1 ? levels.Skip(index + 1).SelectMany(l => l).ToList() : [];
        bool losesEurope = HasEuropeanCups && !CanPlayEurope(Leagues.Where(l => l.Rules != null && l != league));
        return new LeagueLoss(league.Teams.Count, league.Teams.Sum(t => GetPlayers(t).Count), moving, index >= 0 && levels.Sum(l => l.Count) == 1, levels.Count > 1, losesEurope);
    }

    /// <summary>Cups that are only in this database. They can be deleted, all others can only be switched off.</summary>
    public bool IsOwn(CupRules rules) => _standardCups.Cups.All(c => c.Id != rules.Id);

    /// <summary>Country = null: a European cup.</summary>
    public CupRules AddCup(string? country, string name)
    {
        int number = 1;
        while (Cups.Cups.Any(c => c.Id == OwnCupPrefix + number)) number++;
        var rules = new CupRules { Id = OwnCupPrefix + number, Name = name, Country = country, LowerTierHome = country != null };
        if (country == null) FillEuropean(rules);
        Cups.Cups.Add(rules);
        if (country != null) FixCup(rules);
        return rules;
    }

    /// <summary>Dates like the last usual European cup, with the clubs behind those that already play in Europe.</summary>
    private void FillEuropean(CupRules rules)
    {
        // A copy, the usual cups must not change with this one
        var model = CupRules.FromJson(_standardCups.Cups.Last(IsEuropean).ToJson())!;
        (rules.LeaguePhase, rules.Rounds) = (model.LeaguePhase, model.Rounds);
        rules.Places = FindPlaces(false);
        // Without them no cup would have clubs from the background any more
        rules.WithSideLeagues = new CupSidePlaces { Places = FindPlaces(true) };
    }

    private static bool IsEuropean(CupRules rules) => rules is { Country: null, Supercup.Count: 0 };

    /// <summary>One place after the other for the countries with the most places, as long as they have clubs left.</summary>
    private Dictionary<string, int> FindPlaces(bool hasSides)
    {
        var places = Cups.GetPlayed().Where(IsEuropean).Select(c => c.GetPlaces(hasSides)).ToList();
        var countries = Leagues.Where(l => l is { Rules: not null, Tier: 1, Country.Code: not null }).GroupBy(l => l.Country!.Code!)
            .Select(g => (Code: g.Key, Teams: g.First().Teams.Count(t => !CupFactory.IsReserve(t)), Used: places.Sum(p => p.Direct.GetValueOrDefault(g.Key) + p.Qualifying.GetValueOrDefault(g.Key))))
            // The cups of the others may be on the same days
            .Where(c => c.Used > 0).OrderByDescending(c => c.Used).ThenByDescending(c => c.Teams).ToList();
        var result = new Dictionary<string, int>();
        for (int turn = 0, count = 0; turn < NewEuropeanTeams && count < NewEuropeanTeams; turn++)
            foreach (var country in countries.Where(c => c.Used + turn < c.Teams))
            {
                if (count == NewEuropeanTeams) break;
                result[country.Code] = turn + 1;
                count++;
            }
        return result;
    }

    public void RemoveCup(CupRules rules)
    {
        if (IsOwn(rules)) Cups.Cups.Remove(rules);
    }

    /// <summary>All teams start in the first round and there are as many rounds as they need, on days without other cups.</summary>
    public void FixCup(CupRules rules)
    {
        var levels = Leagues.Where(l => l.Rules != null && l.Country?.Code == rules.Country).GroupBy(l => l.Tier).ToDictionary(g => g.Key, g => g.ToList());
        var tiers = rules.Rounds.SelectMany(r => r.Entries).Select(e => e.Tier).Where(levels.ContainsKey).Distinct().Order().ToList();
        if (tiers.Count == 0) tiers = levels.Keys.Order().Take(CupTiers).ToList();
        int teams = tiers.SelectMany(t => levels[t]).SelectMany(l => l.Teams).Count(t => !CupFactory.IsReserve(t)), count = 1;
        while (1 << count < teams) count++;

        // The last rounds stay as they are
        while (rules.Rounds.Count > count) rules.Rounds.RemoveAt(0);
        while (rules.Rounds.Count < count) rules.Rounds.Insert(0, new CupRoundRules());
        foreach (var round in rules.Rounds) round.Entries.Clear();
        rules.Rounds[0].Entries = tiers.Select(t => new CupEntry { Tier = t }).ToList();
        for (int i = 0; i < count; i++)
            if (rules.Rounds[i].Name == "")
                rules.Rounds[i].Name = (count - i) switch { 1 => "Final", 2 => "Semi-final", 3 => "Quarter-final", 4 => "Last 16", _ => FirstRounds[Math.Min(i, FirstRounds.Length - 1)] };
        if (rules.Rounds.All(r => r.Dates.Count > 0)) return;

        var dates = FindDates(rules, tiers.SelectMany(t => levels[t]).ToList());
        for (int i = 0; i < count && dates.Count >= count; i++)
            rules.Rounds[i].Dates = [dates[count == 1 ? dates.Count - 1 : i * (dates.Count - 1) / (count - 1)]];
        foreach (var round in rules.Rounds.Where(r => r.Dates.Count == 0)) round.Dates = [new CupDate { Month = 5, Week = 4 }];
    }

    /// <summary>Days during the week without other cups and outside of the winter break, from September to April.</summary>
    private List<CupDate> FindDates(CupRules rules, List<League> leagues)
    {
        var used = Cups.GetPlayed().Where(c => c != rules && (c.Country == null || c.Country == rules.Country))
            .SelectMany(c => (c.Qualifying?.Dates ?? []).Concat(c.LeaguePhase).Concat(c.Rounds.Concat(c.WithSideLeagues?.Rounds ?? []).SelectMany(r => r.Dates)))
            .Select(d => (d.Month, d.Week, d.Day)).ToHashSet();
        bool IsInBreak(CupDate date) => leagues.Any(l => Enumerable.Range(2025, 12).Any(year =>
        {
            var (start, end) = SeasonCalendar.GetWinterBreak(l.Rules!, year);
            return date.GetDate(year) >= start && date.GetDate(year) <= end;
        }));
        var result = new List<CupDate>();
        foreach (int month in new[] { 9, 10, 11, 12, 1, 2, 3, 4 })
            for (int week = 1; week <= 4; week++)
                foreach (var day in new[] { DayOfWeek.Wednesday, DayOfWeek.Tuesday, DayOfWeek.Thursday })
                {
                    var date = new CupDate { Month = month, Week = week, Day = day.ToString() };
                    if (used.Contains((month, week, date.Day)) || IsInBreak(date)) continue;
                    result.Add(date);
                    break;
                }
        // The first Tuesday can be before the first Wednesday and after it, so the order needs some space
        return result.Where((d, i) => i % 2 == 0).ToList();
    }
}
