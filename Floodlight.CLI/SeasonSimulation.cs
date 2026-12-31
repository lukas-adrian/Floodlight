using System.Diagnostics;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.CLI;

/// <summary>
/// Plays many seasons with all leagues in memory and reports whether the game world stays healthy.
/// The database is only read.
/// </summary>
internal static class SeasonSimulation
{
    public static int Run(int seasons, string database)
    {
        PositionCompatibilityManager.LoadRules(PathService.PositionCompatibilityPath);

        var watch = Stopwatch.StartNew();
        var world = new DbDataProvider(database).LoadGameWorldAsync().Result;
        foreach (var league in world.Leagues.Values) league.InitializeTable();
        Console.WriteLine($"Loaded {world.Leagues.Count} leagues, {world.Teams.Count} teams, "
            + $"{world.Players.Count} players in {watch.ElapsedMilliseconds} ms");

        var errors = new List<string>();
        var sizes = world.Leagues.Values.ToDictionary(l => l.Id, l => l.Teams.Count);
        var service = new SeasonEndService(world,
            new PlayerGenerator(NameList.Load(PathService.WorldNamesPath), Random.Shared), Random.Shared);
        var champions = new Dictionary<int, List<string>>();

        PrintWorld(world, "start");
        for (int i = 0; i < seasons; i++)
        {
            int year = world.PreSeasonStartDate.Year;
            watch.Restart();
            var season = WorldSeason.Start(world, year);
            var newYear = new DateTime(year + 1, 1, 1);
            season.Advance(newYear);
            var players = world.Teams.Values.SelectMany(t => t.Players).ToList();
            double injured = players.Count(p => p.InjuryDaysRemaining > 0) / (double)world.Teams.Count;
            double banned = players.Count(p => !PlayerAvailability.IsAvailable(p, Competition.League) && p.InjuryDaysRemaining == 0) / (double)world.Teams.Count;
            int smallest = world.Teams.Values.Min(t => t.Players.Count(p => PlayerAvailability.IsAvailable(p, Competition.League)));
            new PlayerDevelopment(Random.Shared).Review(season, newYear, PlayerDevelopment.WinterShare);
            int summerTransfers = world.Transfers.Count;
            new TransferMarket(world, season, Random.Shared).RunComputerClubs(null, newYear, purchases: 1);
            int winterTransfers = world.Transfers.Count - summerTransfers;
            season.Finish();
            PrintFinances(world, season, winterTransfers);
            long playTime = watch.ElapsedMilliseconds;

            var matches = season.Leagues.Sum(l => l.Fixtures.Sum(f => f.Length));
            double goals = season.Leagues.Sum(l => l.League.Table.Entries.Sum(e => e.GoalsFor)) / (double)matches;
            foreach (var league in season.Leagues) CheckResults(league, errors);
            CheckCups(world, season, errors);
            var stats = season.Leagues.SelectMany(l => l.Results.AllScorers).ToList();
            Console.WriteLine($"  Cards per match: {stats.Sum(s => s.YellowCards) / (double)matches:F2} yellow, {stats.Sum(s => s.RedCards) / (double)matches:F2} red. "
                + $"January 1st per team: {injured:F2} injured, {banned:F2} banned, smallest squad {smallest} players");
            if (smallest < 11) errors.Add($"only {smallest} players available");
            PrintCups(world, season, i == 0 || i == seasons - 1);

            watch.Restart();
            var stars = world.Teams.Values.SelectMany(t => t.Players).Where(p => p.MainSkill >= 9.5 && p.GetAge(newYear) <= 31).ToList();
            var report = service.Run(season);
            var lost = stars.Where(p => !world.Players.ContainsKey(p.Id)).ToList();
            Console.WriteLine($"  Stars without a club: {lost.Count} of {stars.Count}, best {lost.Select(p => p.MainSkill).DefaultIfEmpty(0).Max():F1}");
            CheckSecondTeams(world, errors);
            // Dominance: champions of the first leagues, per match because the leagues have different sizes
            var tables = report.Leagues.Where(l => l.League.Tier == 1).Select(l => l.Table).ToList();
            Console.WriteLine($"  Champions: {tables.Average(t => (double)t[0].Points / t[0].Played):F2} points, "
                + $"{tables.Average(t => (double)t.Min(e => e.GoalsAgainst) / t[0].Played):F2} goals against for the best defence, "
                + $"last {tables.Average(t => (double)t[^1].Points / t[^1].Played):F2} points per match");
            Console.WriteLine($"{year}/{(year + 1) % 100:00}: {matches} matches in {playTime} ms, end of season {watch.ElapsedMilliseconds} ms, "
                + $"{goals:F2} goals, {report.Moves.Count} moves, {report.Retired.Count} retired, "
                + $"{report.Released.Count} released, {report.Youth.Count} young, best scorer Bundesliga "
                + $"{GetBestScorer(report.Leagues.Where(l => l.League is { Tier: 1, Country.Code: "DE" }))}, "
                + $"all first leagues {GetBestScorer(report.Leagues.Where(l => l.League.Tier == 1))}");

            foreach (var league in report.Leagues.Where(l => l.League.Tier == 1))
            {
                if (!champions.TryGetValue(league.League.Id, out var list)) champions[league.League.Id] = list = new();
                list.Add(league.Champion.Name);
            }
            CheckWorld(world, sizes, errors);
            var paid = report.Transfers.Where(t => t.Fee > 0).ToList();
            Console.WriteLine($"  Summer: {report.Transfers.Count - paid.Count} free, {paid.Count} transfers for {paid.Sum(t => t.Fee) / 1e6:F0} m, top "
                + string.Join(", ", paid.OrderByDescending(t => t.Fee).Take(3).Select(t => $"{t.Player.ShortName} {t.Player.MainSkill:F1} {t.From!.Name} > {t.To.Name} {t.Fee / 1e6:F1} m")));
            if (i % 5 == 4 || i == seasons - 1) PrintWorld(world, $"{year + 1}");
        }

        Console.WriteLine("Champions:");
        foreach (var (leagueId, names) in champions)
            Console.WriteLine($"  {world.Leagues[leagueId].Name}: " + string.Join(", ", names.GroupBy(n => n)
                .OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}x")));

        foreach (var error in errors.Distinct().Take(20)) Console.WriteLine($"ERROR {error}");
        Console.WriteLine($"Errors: {errors.Count}");
        return errors.Count == 0 ? 0 : 1;
    }

    /// <summary>Second teams stay below their first team, only the lowest division has no way out.</summary>
    private static void CheckSecondTeams(GameWorld world, List<string> errors)
    {
        foreach (var second in world.Teams.Values.Where(t => t.FirstTeamId != null))
        {
            var league = second.League;
            int lowest = world.Leagues.Values.Where(l => l.CountryId == league.CountryId).Max(l => l.Tier);
            if (league.Tier < world.ReserveRules.GetHighestTier(league.Country?.Code)) errors.Add($"{second.Name} plays in {league.Name}");
            if (league.Tier < lowest && league.Tier <= world.Teams[second.FirstTeamId!.Value].League.Tier)
                errors.Add($"{second.Name} plays in {league.Name} with or above the first team");
        }
        Console.WriteLine("  Second teams: " + string.Join(", ", world.Teams.Values.Where(t => t.FirstTeamId != null)
            .GroupBy(t => $"{t.League.Country?.Code}{t.League.Tier}").OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}x")));
    }

    /// <summary>Goals of the best scorer, on average over the leagues.</summary>
    private static string GetBestScorer(IEnumerable<FinishedLeagueSeason> leagues) =>
        leagues.Select(l => l.TopScorers[0].Goals).DefaultIfEmpty(0).Average().ToString("F0");

    private static void CheckResults(LeagueSeason season, List<string> errors)
    {
        var league = season.League;
        int expected = (league.Rules?.RoundsPerSeason ?? 2) * (league.Teams.Count - 1);
        int GetExpected(LeagueTableEntry entry) => league.SplitMatchdays == 0 ? expected
            : expected + league.Split!.Rounds * ((entry.IsInLowerGroup ? league.Teams.Count - league.Split.GroupSize : league.Split.GroupSize) - 1);
        if (league.Table.Entries.Any(e => e.Played != GetExpected(e)))
            errors.Add($"{league.Name}: not everybody has {expected} matches");
        if (season.Dates.Distinct().Count() != season.Fixtures.Count)
            errors.Add($"{league.Name}: two matchdays on one date");

        int streak = FixtureGenerator.GetLongestStreak(season.Fixtures);
        if (streak > 2) errors.Add($"{league.Name}: {streak} home or away matches in a row");
    }

    /// <summary>Dates, number of matches and winners of the cups.</summary>
    private static void CheckCups(GameWorld world, WorldSeason season, List<string> errors)
    {
        int expected = CupSetup.Load(InventedWorldBuilder.IsInvented(world), world.CupChanges).GetPlayed().Count(c =>
            c.Country == null ? c.Supercup.All(id => world.FinishedCups.Any(f => f.Id == id && f.Year == season.Year - 1)) : world.Leagues.Values.Any(l => l.Country?.Code == c.Country));
        if (season.Cups.Count != expected) errors.Add($"{season.Cups.Count} cups");
        foreach (var cup in season.Cups)
        {
            if (!cup.IsFinished) errors.Add($"{cup.Name}: no winner");
            foreach (var round in cup.Rounds)
            {
                if (!round.IsFinished) errors.Add($"{cup.Name} {round.Name}: not finished");
                if (round.Legs.Any(l => l.SelectMany(m => new[] { m.HomeId, m.AwayId }).Distinct().Count() != l.Count * 2))
                    errors.Add($"{cup.Name} {round.Name}: a team plays twice");
                foreach (var league in round.LeagueIds.Select(id => world.Leagues[id]))
                {
                    var (start, end) = SeasonCalendar.GetWinterBreak(league.Rules!, season.Year);
                    if (round.Dates.Any(d => d >= start && d <= end)) errors.Add($"{cup.Name} {round.Name}: in the winter break of {league.Name}");
                }
            }
            foreach (int id in cup.Rounds.Any(r => r.IsLeaguePhase) ? cup.Seeds : [])
            {
                var phase = cup.Rounds.Where(r => r.IsLeaguePhase).SelectMany(r => r.Legs[0]).ToList();
                int half = cup.Rounds.Count(r => r.IsLeaguePhase) / 2;
                if (phase.Count(m => m.HomeId == id) != half || phase.Count(m => m.AwayId == id) != half) errors.Add($"{cup.Name}: not {half} home matches");
                if (phase.Any(m => world.Teams[m.HomeId].League.Country == world.Teams[m.AwayId].League.Country)) errors.Add($"{cup.Name}: teams of one country");
            }
        }

        foreach (var cup in season.Cups.Where(c => c.IsSupercup))
            Console.WriteLine($"  {cup.CountryCode} {cup.Name}: " + string.Join(" | ", cup.Fixtures.Select(f =>
                $"{f.Date:dd.MM.} {world.Teams[f.Match.HomeId].Name} - {world.Teams[f.Match.AwayId].Name} {f.Match.ResultText}")));
        var europe = season.Cups.Where(c => c.CountryCode == null && !c.IsSupercup).ToList();
        var phases = europe.SelectMany(c => c.Rounds.First(r => r.IsLeaguePhase).EntryIds).ToList();
        if (phases.Distinct().Count() != phases.Count) errors.Add("a team in two league phases");
        foreach (var cup in europe)
            Console.WriteLine($"  {cup.Name}: {cup.Rounds.First(r => r.IsLeaguePhase).Places} teams, winner {world.Teams[cup.WinnerId ?? phases[0]].Name}, "
                + string.Join(" ", cup.Tiers.Keys.GroupBy(id => world.Teams[id].League.Country?.Code).OrderByDescending(g => g.Count()).Select(g => g.Key + g.Count())));

        // Nobody plays with less than two days in between
        foreach (var league in season.Leagues)
        {
            foreach (var team in league.League.Teams)
            {
                var dates = league.Dates.Where((_, day) => league.Fixtures[day].Any(m => m.Home == team || m.Away == team))
                    .Concat(season.GetCupFixtures(team).Select(f => f.Date)).Order().ToList();
                for (int i = 1; i < dates.Count; i++)
                    if ((dates[i] - dates[i - 1]).Days < 3) errors.Add($"{team.Name}: matches on {dates[i - 1]:dd.MM.} and {dates[i]:dd.MM.yyyy}");
            }
        }
    }

    private static void PrintFinances(GameWorld world, WorldSeason season, int winterTransfers)
    {
        // Profit in percent of the wages: first, middle and last third of the first leagues
        var profits = season.Leagues.Where(l => l.League.Tier == 1).SelectMany(l =>
        {
            var table = l.League.Table.GetSortedEntries();
            return table.Select((e, index) => (Third: index * 3 / table.Count, Share: Enum.GetValues<FinanceCategory>()
                .Where(c => c is not (FinanceCategory.TransferIncome or FinanceCategory.TransferCosts)).Sum(c => season.Finances.Get(e.Team, c))
                / (double)e.Team.Players.Sum(p => p.WageEur)));
        });
        Console.WriteLine("  Profit in % of the wages, first to last third: "
            + string.Join(", ", profits.GroupBy(p => p.Third).OrderBy(g => g.Key).Select(g => $"{g.Average(p => p.Share) * 100:F0}")));
        Console.WriteLine($"  Money per tier (wages, profit without transfers, balance in m): " + string.Join(", ",
            world.Leagues.Values.GroupBy(l => l.Tier).OrderBy(g => g.Key).Select(g =>
            {
                var teams = g.SelectMany(l => l.Teams).ToList();
                double profit = teams.Average(t => Enum.GetValues<FinanceCategory>()
                    .Where(c => c is not (FinanceCategory.TransferIncome or FinanceCategory.TransferCosts)).Sum(c => season.Finances.Get(t, c)));
                return $"{g.Key}: {teams.Average(t => t.Players.Sum(p => p.WageEur)) / 1e6:F2} / {profit / 1e6:F2} / {teams.Average(t => t.TransferBudgetEur) / 1e6:F2}";
            }))
            + $"; in debt {world.Teams.Values.Count(t => t.TransferBudgetEur < 0)}, richest "
            + string.Join(", ", world.Teams.Values.OrderByDescending(t => t.TransferBudgetEur).Take(3).Select(t => $"{t.Name} {t.TransferBudgetEur / 1e6:F0} m"))
            + $", winter transfers {winterTransfers}");
    }

    private static void PrintCups(GameWorld world, WorldSeason season, bool isDetailed)
    {
        var ties = season.Cups.SelectMany(c => c.Fixtures).ToList();
        Console.WriteLine($"  Cups: {ties.Count} matches, {ties.Average(t => t.Match.HomeGoals + t.Match.AwayGoals):F2} goals, "
            + $"extra time {ties.Count(t => t.Match.IsExtraTime)}, penalties {ties.Count(t => t.Match.HomePenalties.HasValue)}, winners: "
            + string.Join(", ", season.Cups.Select(c => $"{c.Name} {world.Teams[c.WinnerId!.Value].Name}")));
        if (!isDetailed) return;

        foreach (var league in season.Leagues.Where(l => l.League.Country?.Code is "EN" or "DE" or "AT"))
            Console.WriteLine($"  {league.League.Country?.Code} {league.League.Name}: {league.Dates[0]:dd.MM.} - {league.Dates[^1]:dd.MM.}, "
                + $"{league.Dates.Count(d => d.DayOfWeek != DayOfWeek.Saturday)} midweek matchdays, "
                + $"most matches of a team {league.League.Teams.Max(t => season.GetCupFixtures(t).Count) + league.Fixtures.Count}");
        foreach (var cup in season.Cups.Where(c => c.Id is "de_cup" or "en_league_cup" or "champions_league"))
            Console.WriteLine($"  {cup.Name}: " + string.Join(" | ", cup.Rounds.Select(r =>
                $"{r.Name} {string.Join("+", r.Dates.Select(d => d.ToString("dd.MM.")))} {r.Legs[0].Count} matches, {r.ByeIds.Count} byes")));
    }

    private static void CheckWorld(GameWorld world, Dictionary<int, int> sizes, List<string> errors)
    {
        foreach (var league in world.Leagues.Values)
        {
            // Regional divisions without another one below may change their size
            bool isFlexible = world.LeagueRegions.TryGetValue(league.Id, out var region)
                && world.Leagues.Values.All(l => l.CountryId != league.CountryId || l.Tier <= league.Tier);
            if (isFlexible ? league.Teams.Count < region!.MinTeams || league.Teams.Count > region.MaxTeams : league.Teams.Count != sizes[league.Id]) errors.Add($"{league.Name}: {league.Teams.Count} teams");
            foreach (var team in league.Teams)
            {
                if (team.LeagueId != league.Id || team.League != league) errors.Add($"{team.Name}: wrong league");
                if (team.Players.Count is < 20 or > 40) errors.Add($"{team.Name}: {team.Players.Count} players");
                if (team.Players.Count(p => p.Position == Position.GK) < 2) errors.Add($"{team.Name}: no second goalkeeper");
            }
        }
        var teams = world.Leagues.Values.SelectMany(l => l.Teams).ToList();
        if (teams.Distinct().Count() != teams.Count) errors.Add("A team plays in two leagues");
        if (teams.Concat(world.SideLeagues.Values.SelectMany(l => l.Teams)).Sum(t => t.Players.Count) != world.Players.Count) errors.Add("Squads and player list do not match");
    }

    // Average of the best player of every team on a position
    private static string Lineup(GameWorld world, Position position) => world.Teams.Values
        .Average(t => t.Players.Where(p => p.Position == position).Select(p => p.MainSkill).DefaultIfEmpty(0).Max()).ToString("F1");

    private static void PrintWorld(GameWorld world, string title)
    {
        static string Strength(IEnumerable<League> leagues)
        {
            // Without the reserve, it never plays
            var teams = leagues.SelectMany(l => l.Teams)
                .Select(t => t.Players.OrderByDescending(p => p.MainSkill).Take(14).Average(p => p.MainSkill)).ToList();
            return $"{teams.Average():F1} ({teams.Min():F1}-{teams.Max():F1})";
        }

        var players = world.Players.Values.ToList();
        Console.WriteLine($"  [{title}] age {players.Average(p => p.GetAge(world.CurrentDate)):F1}, "
            + $"skills {players.Average(p => p.Skills.Count(s => s.Level > 0)):F2}, "
            + $"best per team GK {Lineup(world, Position.GK)} CB {Lineup(world, Position.CB)} DM {Lineup(world, Position.DM)} AM {Lineup(world, Position.AM)} ST {Lineup(world, Position.ST)}, "
            + $"players from 10.0: {players.Count(p => p.MainSkill >= 10)}, best {players.Max(p => p.MainSkill):F1}, squads "
            + $"{world.Teams.Values.Min(t => t.Players.Count)}-{world.Teams.Values.Max(t => t.Players.Count)}, strength per tier: "
            + string.Join(", ", world.Leagues.Values.GroupBy(l => l.Tier).OrderBy(g => g.Key).Select(g => $"{g.Key}: {Strength(g)}"))
            + "; Bundesliga " + Strength(world.Leagues.Values.Where(l => l is { Tier: 1, Country.Code: "DE" })));
    }
}
