using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Looks for mistakes in the rules of the cups that would leave out a cup or stop the game. Made for the editor,
/// the rules have to be the same as in CupFactory.
/// </summary>
public class CupChecker
{
    // Of all problems about cups
    public const string Prefix = "cup ";

    // Every weekday is on every date after a few years
    private const int FirstYear = 2025, Years = 12;
    // With fewer teams nobody finds enough opponents for the league phase
    private const int TeamsPerMatchday = 2;

    private readonly CupSetup _setup;
    private readonly Dictionary<string, List<League>> _countries;
    private readonly int _sideClubs;

    public CupChecker(CupSetup setup, IEnumerable<League> leagues)
    {
        _setup = setup;
        var all = leagues.ToList();
        _countries = all.Where(l => l.Rules != null && l.Country?.Code != null).GroupBy(l => l.Country!.Code!).ToDictionary(g => g.Key, g => g.ToList());
        _sideClubs = all.Where(l => l.Rules == null && l.Side != null).Sum(l => Math.Min(l.Side!.Places, l.Teams.Count));
    }

    /// <summary>Clubs from the leagues in the background that can play in Europe.</summary>
    public int SideClubs => _sideClubs;

    /// <summary>True if the European cups use the places for databases with leagues in the background.</summary>
    public bool HasSideLeagues => _setup.HasSideLeagues(_sideClubs);

    /// <summary>Number of teams and matches per round. Teams = 0 if the cup does not work.</summary>
    public List<(int Teams, int Matches)> GetSizes(CupRules rules)
    {
        if (rules.Country == null || rules.Supercup.Count > 0)
        {
            var result = new List<(int, int)>();
            var rounds = rules.GetRounds(HasSideLeagues);
            // Everybody in the playoff plays for a place next to the best ones
            for (int i = 0, teams = GetKnockoutTeams(rounds); i < rounds.Count; i++)
            {
                result.Add((teams, teams / 2));
                teams = rounds[i].Playoff ? teams : teams / 2;
            }
            return result;
        }
        var entries = GetEntries(rules);
        if (entries == null) return rules.Rounds.Select(_ => (0, 0)).ToList();
        CupFactory.Trim(entries);
        return GetRounds(entries).Select(r => (r.Teams, Math.Max(0, r.Teams - r.Left))).ToList();
    }

    public List<(string Place, string Text)> Find()
    {
        var problems = new List<(string, string)>();
        var played = _setup.GetPlayed();
        foreach (var rules in played)
        {
            void Add(string kind, string text) => problems.Add(($"cup {rules.Id} {kind}", $"{rules.Name}: {text}"));
            if (rules.Country != null && !_countries.ContainsKey(rules.Country)) continue;
            if (string.IsNullOrWhiteSpace(rules.Name)) Add("name", Tr.T("The cup needs a name."));
            if (rules.Supercup.Count == 0)
            {
                if (rules.Country == null) CheckPlaces(rules, played, Add);
                else CheckRounds(rules, Add);
            }
            CheckOrder(rules, Add);
        }
        CheckDates(played, problems);
        return problems;
    }

    // --- National cups ---

    /// <summary>Teams that join per round, null if there is no such division.</summary>
    private List<int>? GetEntries(CupRules rules)
    {
        if (!_countries.TryGetValue(rules.Country!, out var leagues)) return null;
        var result = new List<int>();
        foreach (var round in rules.Rounds)
        {
            int count = 0, missing = 0;
            foreach (var entry in round.Entries)
            {
                var teams = leagues.Where(l => l.Tier == entry.Tier).SelectMany(l => l.Teams).ToList();
                if (teams.Count == 0) return null;
                int reserves = teams.Count(CupFactory.IsReserve), places = entry.To - entry.From + 1 + missing;
                int joining = Math.Clamp(teams.Count - reserves - entry.From + 1, 0, Math.Max(0, places));
                missing = Math.Min(places - joining, reserves);
                count += joining;
            }
            result.Add(count);
        }
        return result;
    }

    private static List<(int Teams, int Left)> GetRounds(List<int> entries)
    {
        var left = CupFactory.GetPlaces(entries);
        var result = new List<(int, int)>();
        for (int i = 0, teams = 0; i < entries.Count; i++)
        {
            teams += entries[i];
            result.Add((teams, left[i]));
            teams = left[i];
        }
        return result;
    }

    private void CheckRounds(CupRules rules, Action<string, string> add)
    {
        if (rules.Rounds.Count == 0)
        {
            add("rounds", Tr.T("The cup needs at least one round."));
            return;
        }
        var tiers = _countries[rules.Country!].Select(l => l.Tier).ToHashSet();
        var entries = rules.Rounds.SelectMany(r => r.Entries).ToList();
        if (entries.FirstOrDefault(e => !tiers.Contains(e.Tier)) is { } unknown)
        {
            add("tier", Tr.F($"There is no division {unknown.Tier} in this country."));
            return;
        }
        if (entries.Any(e => e.From > e.To)) add("from", Tr.T("The first place of a division must not be behind the last one."));
        // Otherwise a club would be drawn twice
        foreach (var tier in entries.GroupBy(e => e.Tier))
        {
            var sorted = tier.OrderBy(e => e.From).ToList();
            if (sorted.Zip(sorted.Skip(1)).Any(p => p.Second.From <= p.First.To)) add($"twice {tier.Key}", Tr.F($"Some teams of division {tier.Key} join twice."));
        }

        var counts = GetEntries(rules)!;
        CupFactory.Trim(counts);
        var rounds = GetRounds(counts);
        for (int i = 0; i < rounds.Count; i++)
        {
            var (teams, left) = rounds[i];
            string name = Tr.T(rules.Rounds[i].Name);
            if (left < 1) add("size", Tr.F($"{name}: The teams that join later already take all places."));
            else if (teams <= left) add("size", Tr.F($"{name}: {teams} teams are too few, {left} have to be left after it."));
            else if (teams > left * 2) add("size", Tr.F($"{name}: {teams} teams are too many, only {left * 2} have a place."));
            else continue;
            return;
        }
    }

    // --- European cups ---

    private static int GetKnockoutTeams(List<CupRoundRules> rounds) => rounds is [{ Playoff: true }, ..] ? 1 << (rounds.Count - 1) : 1 << rounds.Count;

    /// <summary>Teams of the league phase and of the qualification.</summary>
    public (int Phase, int Qualifying) GetTeams(CupRules rules) => GetTeams(rules, _setup.GetPlayed());

    private (int Phase, int Qualifying) GetTeams(CupRules rules, List<CupRules> played)
    {
        bool hasSides = HasSideLeagues;
        var places = rules.GetPlaces(hasSides);
        // The places of missing countries go to the others
        int direct = places.Direct.Where(p => !rules.Optional.Contains(p.Key)).Sum(p => p.Value) + places.SideDirect;
        int qualifying = places.Qualifying.Values.Sum() + places.SideQualifying;
        int losers = played.Where(c => c.Country == null && c.Supercup.Count == 0 && c.Qualifying?.LosersTo == rules.Id).Sum(c =>
        {
            var other = c.GetPlaces(hasSides);
            return (other.Qualifying.Values.Sum() + other.SideQualifying) / 2;
        });
        return (direct + qualifying / 2 + losers, qualifying);
    }

    private void CheckPlaces(CupRules rules, List<CupRules> played, Action<string, string> add)
    {
        var places = rules.GetPlaces(HasSideLeagues);
        // Without one of these countries there is no European cup, that is no mistake
        if (places.Direct.Keys.Concat(places.Qualifying.Keys).Any(c => !rules.Optional.Contains(c) && GetFirstLeague(c) == null)) return;

        var (phase, qualifying) = GetTeams(rules, played);
        if (qualifying % 2 > 0) add("qualifying", Tr.F($"{qualifying} teams in the qualification, it has to be an even number."));
        else if (phase % 2 > 0) add("phase", Tr.F($"{phase} teams in the league phase, it has to be an even number."));
        int least = Math.Max(rules.LeaguePhase.Count * TeamsPerMatchday, GetKnockoutLeast(rules.GetRounds(HasSideLeagues)));
        if (phase < least) add("least", Tr.F($"{phase} teams in the league phase, at least {least} are needed."));

        // All European cups together must not take more teams than there are
        foreach (string code in places.Direct.Keys.Union(places.Qualifying.Keys))
        {
            if (GetFirstLeague(code) is not { } league) continue;
            int used = played.Where(c => c.Country == null && c.Supercup.Count == 0).Sum(c =>
            {
                var other = c.GetPlaces(HasSideLeagues);
                return other.Direct.GetValueOrDefault(code) + other.Qualifying.GetValueOrDefault(code);
            });
            int teams = league.Teams.Count(t => !CupFactory.IsReserve(t));
            if (used > teams) add($"country {code}", Tr.F($"{league.Name}: {used} places in the European cups, but only {teams} teams."));
        }
        if (HasSideLeagues || places.SideDirect + places.SideQualifying == 0) return;
        add("side", Tr.F($"There are only {_sideClubs} clubs from other countries."));
    }

    private static int GetKnockoutLeast(List<CupRoundRules> rounds)
    {
        int teams = GetKnockoutTeams(rounds);
        // Half of the round after the playoff is already there
        return rounds is [{ Playoff: true }, ..] ? teams + teams / 2 : teams;
    }

    private League? GetFirstLeague(string code) => _countries.GetValueOrDefault(code)?.FirstOrDefault(l => l.Tier == 1);

    // --- Dates ---

    private static IEnumerable<(string Name, CupDate Date)> GetDates(CupRules rules, bool hasSides) =>
        (rules.Qualifying?.Dates.Select(d => (rules.Qualifying.Name, d)) ?? [])
        .Concat(rules.LeaguePhase.Select((d, i) => (Tr.F($"Matchday {i + 1}"), d)))
        .Concat(rules.GetRounds(hasSides).SelectMany(r => r.Dates.Select(d => (r.Name, d))));

    private void CheckOrder(CupRules rules, Action<string, string> add)
    {
        var dates = GetDates(rules, HasSideLeagues).ToList();
        for (int i = 1; i < dates.Count; i++)
        {
            var (before, date) = (dates[i - 1], dates[i]);
            if (Enumerable.Range(FirstYear, Years).All(y => date.Date.GetDate(y) > before.Date.GetDate(y))) continue;
            add("order", before.Name == date.Name ? Tr.F($"{Tr.T(date.Name)}: The second match has to be later than the first one.")
                : Tr.F($"{Tr.T(date.Name)} has to be later than {Tr.T(before.Name)}."));
            return;
        }
    }

    /// <summary>Leagues whose teams can play on the dates of a round, see CupRound.LeagueIds.</summary>
    private List<(CupRules Cup, string Name, CupDate Date, HashSet<League> Leagues)> GetDays(List<CupRules> played)
    {
        var result = new List<(CupRules, string, CupDate, HashSet<League>)>();
        var european = played.Where(c => c.Country == null && c.Supercup.Count == 0)
            .SelectMany(c => c.GetPlaces(HasSideLeagues).Direct.Keys).Select(GetFirstLeague).OfType<League>().ToHashSet();
        foreach (var rules in played)
        {
            if (rules.Country == null)
            {
                result.AddRange(GetDates(rules, HasSideLeagues).Select(d => (rules, d.Name, d.Date, european)));
                continue;
            }
            if (!_countries.TryGetValue(rules.Country, out var leagues)) continue;
            var joined = rules.Supercup.Count > 0 ? leagues.Where(l => l.Tier == 1).ToHashSet() : new HashSet<League>();
            foreach (var round in rules.Rounds)
            {
                foreach (var entry in round.Entries) joined.UnionWith(leagues.Where(l => l.Tier == entry.Tier));
                result.AddRange(round.Dates.Select(d => (rules, round.Name, d, joined.ToHashSet())));
            }
        }
        return result;
    }

    private void CheckDates(List<CupRules> played, List<(string, string)> problems)
    {
        var days = GetDays(played);
        var known = new HashSet<string>();
        // The European cups share their dates, no club plays in two of them. So one message is enough for all of them
        foreach (var group in days.GroupBy(d => (d.Date.Month, d.Date.Week, d.Date.Day)))
        {
            var same = group.ToList();
            for (int i = 0; i < same.Count; i++)
            {
                foreach (var other in same.Skip(i + 1))
                {
                    if (same[i].Cup == other.Cup || same[i].Cup.Country == null && other.Cup.Country == null || !same[i].Leagues.Overlaps(other.Leagues)) continue;
                    string place = $"cup {GetKey(same[i].Cup)} {GetKey(other.Cup)} date";
                    if (known.Add($"{place} {group.Key}"))
                        problems.Add((place, Tr.F($"{same[i].Cup.Name}, {Tr.T(same[i].Name)} and {other.Cup.Name}, {Tr.T(other.Name)} are on the same day.")));
                }
            }
        }

        static string GetKey(CupRules rules) => rules.Country == null && rules.Supercup.Count == 0 ? "europe" : rules.Id;

        foreach (var league in _countries.Values.SelectMany(l => l))
        {
            var own = days.Where(d => d.Leagues.Contains(league)).ToList();
            var breaking = own.Where(d => d.Cup.Country != null).FirstOrDefault(d => Enumerable.Range(FirstYear, Years).Any(year =>
            {
                var (start, end) = SeasonCalendar.GetWinterBreak(league.Rules!, year);
                var date = d.Date.GetDate(year);
                return date >= start && date <= end;
            }));
            if (breaking.Cup != null) problems.Add(($"cup {breaking.Cup.Id} break {league.Id}", Tr.F($"{breaking.Cup.Name}, {Tr.T(breaking.Name)} is in the winter break of {league.Name}.")));
            try
            {
                foreach (int year in Enumerable.Range(FirstYear, Years))
                    SeasonCalendar.GetMatchDates(league.Rules!, year, league.RegularMatchdays + league.SplitMatchdays, own.Select(d => d.Date.GetDate(year)).ToHashSet());
            }
            catch (InvalidOperationException)
            {
                problems.Add(($"{league.Id} days", Tr.F($"{league.Name}: {league.RegularMatchdays + league.SplitMatchdays} matchdays do not fit into the season next to the cups.")));
            }
        }
    }
}
