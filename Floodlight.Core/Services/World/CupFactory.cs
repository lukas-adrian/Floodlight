using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Creates the cups of a new season: who takes part, and the first draw.</summary>
public class CupFactory
{
    private readonly GameWorld _gameWorld;
    private readonly int _year;
    private readonly Random _random;
    private readonly Dictionary<string, List<League>> _countries;
    // Clubs from leagues in the background, the best ones first
    private List<Team> _sideTeams = new();

    public CupFactory(GameWorld gameWorld, int year, Random random)
    {
        _gameWorld = gameWorld;
        _year = year;
        _random = random;
        _countries = gameWorld.Leagues.Values.Where(l => l.Country?.Code != null)
            .GroupBy(l => l.Country!.Code!).ToDictionary(g => g.Key, g => g.ToList());
    }

    public List<Cup> CreateAll(CupSetup setup)
    {
        var cups = new List<Cup>();
        var qualified = new HashSet<int>();
        setup = new CupSetup { Cups = setup.GetPlayed() };
        AddSideLeagues(setup);
        foreach (var rules in setup.Cups)
        {
            var cup = rules.Supercup.Count > 0 ? CreateSupercup(rules)
                : rules.Country == null ? CreateEuropean(rules, setup, qualified) : CreateNational(rules);
            if (cup == null) continue;
            cup.IsMain = rules == setup.Cups.First(c => c.Country == rules.Country);
            cups.Add(cup);
        }
        // Without a qualification the league phases can be drawn at once
        EuropeanCups.DrawLeaguePhases(cups, _gameWorld.Teams, _random);
        return cups;
    }

    /// <summary>All European cups get the other places, or none of them if there are not enough clubs.</summary>
    private void AddSideLeagues(CupSetup setup)
    {
        var european = setup.Cups.Where(c => c.Country == null && c.Supercup.Count == 0).ToList();
        var clubs = SideLeagueService.GetEuropeans(_gameWorld, _random);
        if (!setup.HasSideLeagues(clubs.Count)) return;
        _sideTeams = clubs;
        foreach (var rules in european)
        {
            var other = rules.WithSideLeagues!;
            (rules.Places, rules.SideTeams, rules.Rounds) = (other.Places, other.SideTeams, other.Rounds ?? rules.Rounds);
            if (rules.Qualifying != null) (rules.Qualifying.Places, rules.Qualifying.SideTeams) = (other.QualifyingPlaces, other.QualifyingSideTeams);
        }
    }

    /// <summary>Null if the country has not enough leagues, for example in old saves.</summary>
    private Cup? CreateNational(CupRules rules)
    {
        if (!_countries.TryGetValue(rules.Country!, out var leagues)) return null;

        var tiers = leagues.GroupBy(l => l.Tier).ToDictionary(g => g.Key, g => Rank(g.SelectMany(l => l.Teams).Where(t => !IsReserve(t))));
        var cup = CreateCup(rules, rules.Rounds);
        var leagueIds = new List<int>();
        for (int i = 0; i < cup.Rounds.Count; i++)
        {
            // Second teams may not play, the next division gets their places. Otherwise the best clubs would have no first match
            int missing = 0;
            foreach (var entry in rules.Rounds[i].Entries)
            {
                if (!tiers.TryGetValue(entry.Tier, out var teams)) return null;
                int places = entry.To - entry.From + 1 + missing;
                var joining = teams.Skip(entry.From - 1).Take(places).ToList();
                int reserves = leagues.Where(l => l.Tier == entry.Tier).SelectMany(l => l.Teams).Count(IsReserve);
                missing = Math.Min(places - joining.Count, reserves);
                cup.Rounds[i].EntryIds.AddRange(joining.Select(t => t.Id));
                foreach (var team in joining) cup.Tiers[team.Id] = entry.Tier;
                leagueIds.AddRange(leagues.Where(l => l.Tier == entry.Tier).Select(l => l.Id));
            }
            cup.Rounds[i].LeagueIds = leagueIds.Distinct().ToList();
        }

        // Leagues can be bigger than usual, for example in an imported database
        TrimEntries(cup);
        cup.Seeds = tiers.OrderBy(t => t.Key).SelectMany(t => t.Value).Select(t => t.Id)
            .Where(cup.Tiers.ContainsKey).ToList();
        if (!SetPlaces(cup, cup.Rounds.Select(r => r.EntryIds.Count).ToList())) return null;

        cup.Draw(cup.Rounds[0], [], _random);
        return cup;
    }

    /// <summary>
    /// Champion against cup winner. With two rounds also the second of the league and the other finalist play.
    /// Null if a winner of the European cups is not known, for example in a new game.
    /// </summary>
    private Cup? CreateSupercup(CupRules rules)
    {
        int size = 1 << rules.Rounds.Count;
        var winners = rules.Supercup.Select(GetLastWinner).OfType<Team>().ToList();
        var teams = winners;
        if (rules.Country != null)
        {
            var clubs = Rank(_countries.GetValueOrDefault(rules.Country, []).Where(l => l.Tier == 1).SelectMany(l => l.Teams).Where(t => !IsReserve(t)));
            if (clubs.Count < size) return null;
            // A club that won both leaves its place to the next one of the league
            teams = clubs.Take(1).Concat(winners).Append(clubs[1]).Concat(rules.Supercup.Select(GetLastFinalist).OfType<Team>())
                .Concat(clubs).Distinct().Take(size).ToList();
        }
        if (teams.Count != size) return null;

        var cup = CreateCup(rules, rules.Rounds);
        cup.IsSupercup = true;
        cup.Seeds = teams.Select(t => t.Id).ToList();
        cup.Tiers = teams.ToDictionary(t => t.Id, t => t.League.Tier);
        cup.Rounds[0].EntryIds = cup.Seeds.ToList();
        foreach (var round in cup.Rounds) round.LeagueIds = teams.Where(t => t.League.Side == null).Select(t => t.League.Id).Distinct().ToList();
        if (!SetPlaces(cup, cup.Rounds.Select(r => r.EntryIds.Count).ToList())) return null;
        cup.Draw(cup.Rounds[0], [], _random);
        return cup;
    }

    /// <summary>
    /// Null if a country is missing. qualified = teams that already play in a better cup. Only the qualification is drawn here,
    /// the league phase follows when all losers are known.
    /// </summary>
    private Cup? CreateEuropean(CupRules rules, CupSetup setup, HashSet<int> qualified)
    {
        var direct = new List<Team>();
        var others = new List<Team>();
        var open = new List<Team>();
        int size = rules.Places.Where(p => !rules.Optional.Contains(p.Key)).Sum(p => p.Value) + rules.SideTeams;
        var holders = rules.Holders.Select(GetLastWinner).OfType<Team>().ToList();
        foreach (string code in rules.Places.Keys.Union(rules.Qualifying?.Places.Keys ?? Enumerable.Empty<string>()))
        {
            var league = _countries.GetValueOrDefault(code)?.FirstOrDefault(l => l.Tier == 1);
            if (league == null)
            {
                if (rules.Optional.Contains(code)) continue;
                return null;
            }

            var candidates = Rank(league.Teams).Where(t => !qualified.Contains(t.Id) && !IsReserve(t)).ToList();
            // The second European cup starts with the winner of the national one
            if (qualified.Count > 0 && GetLastWinner(setup.Cups.FirstOrDefault(c => c.Country == code)?.Id) is { } winner && candidates.Remove(winner))
                candidates.Insert(0, winner);
            // The holder takes a place of the own country
            foreach (var holder in holders.Where(candidates.Remove).ToList()) candidates.Insert(0, holder);
            int places = rules.Places.GetValueOrDefault(code), more = rules.Qualifying?.Places.GetValueOrDefault(code) ?? 0;
            direct.AddRange(candidates.Take(places));
            others.AddRange(candidates.Skip(places).Take(more));
            open.AddRange(candidates.Skip(places + more).Take(1));
        }
        var sides = _sideTeams.Where(t => !qualified.Contains(t.Id)).ToList();
        foreach (var holder in holders.Where(sides.Remove).ToList()) sides.Insert(0, holder);
        direct.AddRange(sides.Take(rules.SideTeams));
        others.AddRange(sides.Skip(rules.SideTeams).Take(rules.Qualifying?.SideTeams ?? 0));
        // Optional countries push out the last ones, small leagues leave places over
        if (direct.Count > size) direct.RemoveRange(size, direct.Count - size);
        direct.AddRange(open.Take(size - direct.Count));
        if (direct.Count < size || others.Count % 2 > 0) return null;
        foreach (var team in direct.Concat(others)) qualified.Add(team.Id);

        var phase = rules.LeaguePhase.Select((date, i) => new CupRoundRules { Name = $"Matchday {i + 1}", Dates = [date] });
        var first = others.Count == 0 ? [] : new List<CupRoundRules> { new() { Name = rules.Qualifying!.Name, Dates = rules.Qualifying.Dates } };
        var cup = CreateCup(rules, first.Concat(phase).Concat(rules.Rounds).ToList());
        cup.LosersTo = rules.Qualifying?.LosersTo;
        cup.Seeds = direct.Concat(others).OrderByDescending(EuropeanCups.GetStrength).Select(t => t.Id).ToList();
        cup.Tiers = cup.Seeds.ToDictionary(id => id, _ => 1);
        // The losers of one cup can come from every country
        var leagueIds = setup.Cups.Where(c => c.Country == null).SelectMany(c => c.Places.Keys).Distinct()
            .SelectMany(c => _countries.GetValueOrDefault(c) ?? []).Where(l => l.Tier == 1).Select(l => l.Id).ToList();
        foreach (var round in cup.Rounds) round.LeagueIds = leagueIds;

        // Teams per knockout round: with a playoff half of the next round is already there
        var knockout = cup.Rounds.TakeLast(rules.Rounds.Count).ToList();
        int teams = 1;
        foreach (var round in Enumerable.Reverse(knockout))
        {
            round.Places = teams;
            teams *= rules.Rounds[0].Playoff && round == knockout[1] ? 1 : 2;
        }

        foreach (var round in cup.Rounds.Skip(first.Count).Take(rules.LeaguePhase.Count)) round.IsLeaguePhase = true;
        cup.Rounds[first.Count].EntryIds = direct.Select(t => t.Id).ToList();
        if (others.Count > 0)
        {
            cup.Rounds[0].IsQualifying = true;
            cup.Rounds[0].Places = others.Count / 2;
            cup.Rounds[0].EntryIds = others.Select(t => t.Id).ToList();
            EuropeanCups.DrawQualifying(cup.Rounds[0], others, _random);
        }
        return cup;
    }

    private Cup CreateCup(CupRules rules, List<CupRoundRules> rounds) => new()
    {
        Id = rules.Id,
        Name = rules.Name,
        Year = _year,
        CountryCode = rules.Country,
        IsLowerTierHome = rules.LowerTierHome,
        Rounds = rounds.Select(r => new CupRound
        {
            Name = r.Name,
            Dates = r.Dates.Select(d => d.GetDate(_year)).ToList(),
            HasExtraTime = r.ExtraTime ?? rules.ExtraTime,
            IsNeutral = r.Neutral,
            IsSeeded = r.Seeded
        }).ToList()
    };

    /// <summary>The worst teams of the lowest division stay out if the first round is too small for all.</summary>
    private static void TrimEntries(Cup cup)
    {
        var counts = cup.Rounds.Select(r => r.EntryIds.Count).ToList();
        Trim(counts);
        var entries = cup.Rounds[0].EntryIds;
        while (entries.Count > counts[0])
        {
            int lowest = entries.Max(id => cup.Tiers[id]);
            int last = entries.FindLastIndex(id => cup.Tiers[id] == lowest);
            cup.Tiers.Remove(entries[last]);
            entries.RemoveAt(last);
        }
    }

    /// <summary>Lowers the entries of the first round to those with a place.</summary>
    public static void Trim(List<int> entries)
    {
        // Winners that are needed besides the teams that join later
        int winners = GetPlaces(entries).FirstOrDefault();
        if (winners >= 1) entries[0] = Math.Min(entries[0], winners * 2);
    }

    /// <summary>Calculates back from the final how many teams each round leaves over.</summary>
    public static List<int> GetPlaces(List<int> entries)
    {
        var result = new List<int>();
        int places = 1;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            result.Insert(0, places);
            places = places * 2 - entries[i];
        }
        return result;
    }

    /// <summary>False if a round would have no match.</summary>
    private static bool SetPlaces(Cup cup, List<int> entries)
    {
        var places = GetPlaces(entries);
        for (int i = 0; i < cup.Rounds.Count; i++) cup.Rounds[i].Places = places[i];

        int teams = 0;
        for (int i = 0; i < cup.Rounds.Count; i++)
        {
            teams += entries[i];
            int left = cup.Rounds[i].Places;
            if (left < 1 || teams <= left || teams > left * 2) return false;
            teams = left;
        }
        return true;
    }

    /// <summary>Second teams of a club are not allowed in cups.</summary>
    public static bool IsReserve(Team team) => team.FirstTeamId != null || team.Name.EndsWith(" II") || team.Name.EndsWith(" B");

    private Team? GetLastWinner(string? cupId)
    {
        int? winnerId = _gameWorld.FinishedCups.FirstOrDefault(c => c.Year == _year - 1 && c.Id == cupId)?.WinnerId;
        return winnerId.HasValue ? _gameWorld.Teams.GetValueOrDefault(winnerId.Value) : null;
    }

    /// <summary>The loser of the last final.</summary>
    private Team? GetLastFinalist(string cupId)
    {
        var cup = _gameWorld.FinishedCups.FirstOrDefault(c => c.Year == _year - 1 && c.Id == cupId);
        if (cup?.WinnerId == null || cup.Rounds.LastOrDefault()?.Legs.LastOrDefault()?.FirstOrDefault() is not { } final) return null;
        return _gameWorld.Teams.GetValueOrDefault(final.HomeId + final.AwayId - cup.WinnerId.Value);
    }

    /// <summary>By the last season, without one (new game) by strength.</summary>
    private List<Team> Rank(IEnumerable<Team> teams)
    {
        var last = _gameWorld.FinishedSeasons.Where(s => s.Year == _year - 1)
            .SelectMany(s => s.Table.Select((entry, place) => (entry.Team.Id, Rank: (s.League.Tier, place, -entry.Points))))
            .ToDictionary(e => e.Id, e => e.Rank);
        return teams.OrderBy(t => last.GetValueOrDefault(t.Id, (99, 0, 0)))
            .ThenByDescending(EuropeanCups.GetStrength).ToList();
    }
}
