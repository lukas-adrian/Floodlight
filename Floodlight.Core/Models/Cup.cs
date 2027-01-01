using Floodlight.Core.Resources;
using System.Text.Json.Serialization;

namespace Floodlight.Core.Models;

/// <summary>One match of a cup. Only ids, so the whole cup can be saved as JSON.</summary>
public class CupMatch
{
    public int HomeId { get; set; }
    public int AwayId { get; set; }

    // Null until the match has been played. Includes the extra time, but not the penalties
    public int? HomeGoals { get; set; }
    public int? AwayGoals { get; set; }
    public bool IsExtraTime { get; set; }
    public int? HomePenalties { get; set; }
    public int? AwayPenalties { get; set; }
    // MatchReport as text
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Report { get; set; }

    [JsonIgnore] public bool IsPlayed => HomeGoals.HasValue;

    [JsonIgnore]
    public string ResultText => !IsPlayed ? "- : -"
        : HomePenalties.HasValue ? Tr.F($"{HomeGoals} : {AwayGoals} ({HomePenalties} : {AwayPenalties} pens)")
        : IsExtraTime ? Tr.F($"{HomeGoals} : {AwayGoals} (a.e.t.)")
        : $"{HomeGoals} : {AwayGoals}";

    public bool Involves(int teamId) => HomeId == teamId || AwayId == teamId;
}

public class CupRound
{
    public string Name { get; set; } = "";
    // One date per leg
    public List<DateTime> Dates { get; set; } = new();
    public bool HasExtraTime { get; set; } = true;
    public bool IsNeutral { get; set; }
    // The better half is drawn against the other one
    public bool IsSeeded { get; set; }
    // Matches for a common table, nobody is knocked out
    public bool IsLeaguePhase { get; set; }
    // Before the league phase of a European cup, see EuropeanCups
    public bool IsQualifying { get; set; }

    // Teams that are left after this round
    public int Places { get; set; }
    // Teams that join in this round
    public List<int> EntryIds { get; set; } = new();
    // Teams that go on without a match
    public List<int> ByeIds { get; set; } = new();
    // Leagues that do not play on the dates of this round
    public List<int> LeagueIds { get; set; } = new();

    // Matches per leg in the same order, empty until the draw
    public List<List<CupMatch>> Legs { get; set; } = new();

    [JsonIgnore] public bool IsDrawn => Legs.Count > 0;
    [JsonIgnore] public bool IsFinished => IsDrawn && Legs.All(l => l.All(m => m.IsPlayed));

    public string GetName(int leg)
    {
        // The name contains the number, the translation only knows the text around it
        if (IsLeaguePhase && int.TryParse(Name.Split(' ')[^1], out int matchday)) return Tr.F($"Matchday {matchday}");
        return Dates.Count > 1 ? Tr.F($"{Tr.T(Name)}, leg {leg + 1}") : Tr.T(Name);
    }

    /// <summary>True if this leg needs a winner.</summary>
    public bool IsDecider(int leg) => !IsLeaguePhase && leg == Dates.Count - 1;

    /// <summary>Goals of the first leg, seen from the home team of this match.</summary>
    public (int Home, int Away) GetFirstLeg(int leg, CupMatch match)
    {
        if (leg == 0) return (0, 0);
        var first = Legs[0][Legs[leg].IndexOf(match)];
        return (first.AwayGoals ?? 0, first.HomeGoals ?? 0);
    }

    /// <summary>Winner of the tie, null while it is open.</summary>
    public int? GetWinner(int index)
    {
        var match = Legs[^1][index];
        if (!match.IsPlayed) return null;

        var (home, away) = GetFirstLeg(Legs.Count - 1, match);
        int difference = home + match.HomeGoals!.Value - away - match.AwayGoals!.Value;
        if (difference == 0) difference = (match.HomePenalties ?? 0) - (match.AwayPenalties ?? 0);
        return difference > 0 ? match.HomeId : match.AwayId;
    }
}

/// <summary>A match of a cup together with its round and date.</summary>
public record CupFixture(Cup Cup, CupRound Round, int Leg, CupMatch Match)
{
    public DateTime Date => Round.Dates[Leg];
    public string Title => $"{Cup.Name}, {Round.GetName(Leg)}";
}

/// <summary>Line of the table of a league phase.</summary>
public record CupTableEntry(int TeamId, int Played, int Won, int Drawn, int Lost, int GoalsFor, int GoalsAgainst)
{
    public int Points => Won * 3 + Drawn;
    public int GoalDifference => GoalsFor - GoalsAgainst;
}

/// <summary>A national or European cup in one season. The rules are in cups.json.</summary>
public class Cup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Year { get; set; }
    // Null = European
    public string? CountryCode { get; set; }
    // First cup of a country, the winner plays in the Europa League
    public bool IsMain { get; set; }
    // Only the winners of the last season play
    public bool IsSupercup { get; set; }
    // Teams of a lower league play at home
    public bool IsLowerTierHome { get; set; }
    // Cup in which the losers of the qualification go on
    public string? LosersTo { get; set; }
    public List<CupRound> Rounds { get; set; } = new();
    // All teams from the best to the weakest. After a league phase in the order of its table
    public List<int> Seeds { get; set; } = new();
    // League tier per team at the start of the season
    public Dictionary<int, int> Tiers { get; set; } = new();
    public int? WinnerId { get; set; }
    // Goals, cards and matches of the players. After the season only the best scorers
    public List<CupPlayerStat> PlayerStats { get; set; } = new();
    private Dictionary<int, CupPlayerStat>? _statsById;

    [JsonIgnore] public bool IsFinished => WinnerId.HasValue;

    /// <summary>True if the team has lost or never was in the cup.</summary>
    public bool IsOut(int teamId)
    {
        var last = Rounds.LastOrDefault(r => r.IsDrawn && !r.IsLeaguePhase);
        // Teams that join later are not out
        return last != null && !last.ByeIds.Contains(teamId)
            && Rounds.Skip(Rounds.IndexOf(last) + 1).All(r => !r.EntryIds.Contains(teamId))
            && Enumerable.Range(0, last.Legs[0].Count).All(i => !last.Legs[0][i].Involves(teamId)
                || last.GetWinner(i) is { } winner && winner != teamId);
    }

    /// <summary>The only match of a supercup is known without a draw.</summary>
    public bool HasDraw(CupRound round) => !round.IsLeaguePhase && !(IsSupercup && round.Places == 1);

    /// <summary>All drawn matches in the order of their dates.</summary>
    [JsonIgnore]
    public IEnumerable<CupFixture> Fixtures => Rounds.SelectMany(round => round.Legs
        .SelectMany((matches, leg) => matches.Select(match => new CupFixture(this, round, leg, match))));

    public CupPlayerStat? GetStats(int playerId)
    {
        _statsById ??= PlayerStats.ToDictionary(s => s.PlayerId);
        return _statsById.GetValueOrDefault(playerId);
    }

    /// <summary>Entry of a player, made on the first match. teamId = club of this match.</summary>
    public CupPlayerStat GetOrAddStats(int playerId, int teamId)
    {
        var stats = GetStats(playerId);
        if (stats == null)
        {
            stats = new CupPlayerStat { PlayerId = playerId };
            PlayerStats.Add(stats);
            _statsById![playerId] = stats;
        }
        stats.TeamId = teamId;
        return stats;
    }

    /// <summary>Next leg with open matches, null at the end.</summary>
    public (CupRound Round, int Leg)? GetNextLeg()
    {
        foreach (var round in Rounds.Where(r => r.IsDrawn))
        {
            int leg = round.Legs.FindIndex(l => l.Any(m => !m.IsPlayed));
            if (leg >= 0) return (round, leg);
        }
        return null;
    }

    /// <summary>Call this when all matches of a leg are played. Draws the next round.</summary>
    public void OnLegFinished(CupRound round, Random random)
    {
        // The league phase needs the losers of other cups, see EuropeanCups
        if (!round.IsFinished || round.IsQualifying) return;

        int next = Rounds.IndexOf(round) + 1;
        if (next == Rounds.Count)
        {
            WinnerId = round.GetWinner(0);
            return;
        }
        // The matches of the league phase are known from the start
        if (Rounds[next].IsDrawn) return;

        var teams = new List<int>();
        if (round.IsLeaguePhase)
        {
            Seeds = GetTable().Select(e => e.TeamId).ToList();
            // The best skip the playoff
            int direct = Rounds[next + 1].Places * 2 - Rounds[next].Places;
            Rounds[next + 1].EntryIds = Seeds.Take(direct).ToList();
            teams.AddRange(Seeds.Skip(direct).Take(Rounds[next].Places * 2));
        }
        else
        {
            teams.AddRange(round.ByeIds);
            teams.AddRange(Enumerable.Range(0, round.Legs[0].Count).Select(i => round.GetWinner(i)!.Value));
        }
        Draw(Rounds[next], teams, random);
    }

    /// <summary>Draws the matches of a round. teams = without those that join in this round.</summary>
    public void Draw(CupRound round, IEnumerable<int> teams, Random random)
    {
        var order = Seeds.Select((id, index) => (id, index)).ToDictionary(s => s.id, s => s.index);
        var all = teams.Concat(round.EntryIds).OrderBy(id => order[id]).ToList();

        // Not enough teams for a full round: the best have a bye
        int byes = all.Count - 2 * (all.Count - round.Places);
        round.ByeIds = all.Take(byes).ToList();
        var players = all.Skip(byes).ToList();
        int ties = players.Count / 2;
        if (!round.IsSeeded) Shuffle(players, random);

        var strong = players.Take(ties).ToList();
        var weak = players.Skip(ties).ToList();
        Shuffle(weak, random);

        var matches = new List<CupMatch>();
        for (int i = 0; i < ties; i++)
        {
            bool isStrongHome = random.Next(2) == 0;
            // The better team plays the second leg at home
            if (round.IsSeeded && round.Dates.Count > 1) isStrongHome = false;
            if (IsLowerTierHome && round.Dates.Count == 1 && Tiers[strong[i]] != Tiers[weak[i]])
                isStrongHome = Tiers[strong[i]] > Tiers[weak[i]];
            matches.Add(new CupMatch
            {
                HomeId = isStrongHome ? strong[i] : weak[i],
                AwayId = isStrongHome ? weak[i] : strong[i]
            });
        }

        round.Legs = [matches];
        if (round.Dates.Count > 1)
            round.Legs.Add(matches.Select(m => new CupMatch { HomeId = m.AwayId, AwayId = m.HomeId }).ToList());
    }

    /// <summary>
    /// Table of the league phase, empty for other cups and before its draw. For the round that is being played the scores
    /// of this minute count instead of the results, by home and away club.
    /// </summary>
    public List<CupTableEntry> GetTable(CupRound? liveRound = null, IReadOnlyDictionary<(int Home, int Away), (int Home, int Away)>? scores = null)
    {
        var live = liveRound?.Legs.SelectMany(l => l).ToHashSet() ?? [];
        (int Home, int Away)? GetScore(CupMatch match) => live.Contains(match)
            ? scores != null && scores.TryGetValue((match.HomeId, match.AwayId), out var score) ? score : null
            : match.IsPlayed ? (match.HomeGoals!.Value, match.AwayGoals!.Value) : null;

        // The league phase has no matches before the qualification is over
        var matches = Rounds.Where(r => r.IsLeaguePhase && r.IsDrawn).SelectMany(r => r.Legs[0]).ToList();
        return matches.SelectMany(m => new[] { m.HomeId, m.AwayId }).Distinct().Select(id =>
        {
            var own = matches.Where(m => m.Involves(id)).Select(m => (Match: m, Score: GetScore(m))).Where(m => m.Score != null)
                .Select(m => m.Match.HomeId == id ? (For: m.Score!.Value.Home, Against: m.Score.Value.Away)
                    : (For: m.Score!.Value.Away, Against: m.Score.Value.Home)).ToList();
            return new CupTableEntry(id, own.Count, own.Count(g => g.For > g.Against), own.Count(g => g.For == g.Against),
                own.Count(g => g.For < g.Against), own.Sum(g => g.For), own.Sum(g => g.Against));
        }).OrderByDescending(e => e.Points).ThenByDescending(e => e.GoalDifference)
            .ThenByDescending(e => e.GoalsFor).ThenBy(e => e.TeamId).ToList();
    }

    private static void Shuffle(List<int> list, Random random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}

/// <summary>Statistics of a player in one cup.</summary>
public class CupPlayerStat
{
    public int PlayerId { get; set; }
    public int TeamId { get; set; }
    public int Matches { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int CleanSheets { get; set; }
    public int YellowCards { get; set; }
    public int RedCards { get; set; }
}

/// <summary>A cup of one season in the save, stored as JSON.</summary>
public class CupRecord
{
    public int Id { get; set; }
    public int Year { get; set; }
    public string CupId { get; set; } = "";
    public string Json { get; set; } = "";
}
