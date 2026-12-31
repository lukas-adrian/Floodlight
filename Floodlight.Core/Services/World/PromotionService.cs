using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>A team that changes its league after the season.</summary>
public record LeagueMove(Team Team, League From, League To)
{
    public bool IsPromotion => To.Tier < From.Tier;
}

/// <summary>Result of a playoff, the winner plays in the higher league.</summary>
public record PlayoffResult(Team Winner, Team Loser, string Score);

/// <summary>Promotion and relegation of one season. The leagues keep their size, only the lowest regional divisions can change it.</summary>
public class PromotionService
{
    private readonly GameWorld _gameWorld;
    private readonly Random _random;

    public List<PlayoffResult> Playoffs { get; } = new();

    public PromotionService(GameWorld gameWorld, Random random)
    {
        _gameWorld = gameWorld;
        _random = random;
    }

    /// <summary>Finds all moves with the final tables. Nothing is changed yet.</summary>
    public List<LeagueMove> GetMoves()
    {
        var moves = new List<LeagueMove>();
        foreach (var country in _gameWorld.Leagues.Values.GroupBy(l => l.CountryId))
        {
            var tiers = country.GroupBy(l => l.Tier).OrderBy(g => g.Key)
                .Select(g => g.OrderBy(l => l.Id).ToList()).ToList();
            for (int i = 0; i + 1 < tiers.Count; i++)
                AddMoves(moves, tiers[i], tiers[i + 1], isLowest: i + 2 == tiers.Count);
        }
        return moves;
    }

    public static void Apply(List<LeagueMove> moves)
    {
        foreach (var move in moves)
        {
            move.From.Teams.Remove(move.Team);
            move.To.Teams.Add(move.Team);
            move.Team.League = move.To;
            move.Team.LeagueId = move.To.Id;
        }
    }

    private void AddMoves(List<LeagueMove> moves, List<League> upper, List<League> lower, bool isLowest)
    {
        bool isRegional = upper.Concat(lower).Any(l => _gameWorld.LeagueRegions.ContainsKey(l.Id));
        var down = new List<(Team Team, League From)>();
        var up = new List<(Team Team, League From)>();
        (Team Team, League From)? defender = null;

        // How many teams leave a regional division depends on the teams that join it, see below
        foreach (var league in isRegional && upper.Count > 1 ? [] : upper)
        {
            var table = GetRelegationTable(league, moves);
            int relegated = league.Rules?.RelegationSpots ?? 0;
            down.AddRange(table.TakeLast(relegated).Select(e => (e.Team, league)));
            if (league.Rules?.RelegationPlayoffSpots > 0)
                defender = (table[table.Count - relegated - 1].Team, league);
        }

        var candidates = new List<(Team Team, League From, int Place, int Points)>();
        bool isAgainstUpper = false;
        foreach (var league in lower)
        {
            // Databases from before the promotion rules only have one league
            if (!_gameWorld.LeaguePromotions.TryGetValue(league.Id, out var rules)) continue;

            var table = league.Table.GetSortedEntries().Where(e => CanGoUp(e.Team, upper[0], moves)).ToList();
            up.AddRange(table.Take(rules.PromotionSpots).Select(e => (e.Team, league)));
            candidates.AddRange(table.Skip(rules.PromotionSpots).Take(rules.PlayoffSpots)
                .Select((e, place) => (e.Team, league, place, e.Points)));
            isAgainstUpper |= rules.PlayoffAgainstUpperLeague;
        }

        if (candidates.Count > 0)
        {
            var winner = PlayKnockout(candidates
                .OrderBy(c => c.Place).ThenByDescending(c => c.Points)
                .Select(c => (c.Team, c.From)).ToList());

            if (!isAgainstUpper)
            {
                up.Add(winner);
            }
            else if (defender != null && PlayTie(defender.Value.Team, winner.Team) == winner.Team)
            {
                up.Add(winner);
                down.Add(defender.Value);
            }
        }

        if (isRegional)
        {
            AddRegionalMoves(moves, upper, lower, up, down, isLowest);
            return;
        }

        if (up.Count != down.Count)
            throw new InvalidOperationException($"{upper[0].Name}: {down.Count} teams go down, {up.Count} go up.");

        // Every league gets as many teams as it loses, also with parallel divisions
        var freeAbove = down.Select(d => d.From).ToList();
        var freeBelow = up.Select(u => u.From).ToList();
        for (int i = 0; i < up.Count; i++)
        {
            moves.Add(new LeagueMove(up[i].Team, up[i].From, freeAbove[i]));
            moves.Add(new LeagueMove(down[i].Team, down[i].From, freeBelow[i]));
        }
    }

    /// <summary>The last teams are relegated.</summary>
    private List<LeagueTableEntry> GetRelegationTable(League league, List<LeagueMove> moves)
    {
        var sorted = league.Table.GetSortedEntries();
        // A second team that is not allowed here any more goes down instead of a better placed one
        return sorted.Where(e => !MustGoDown(e.Team, league, moves)).Concat(sorted.Where(e => MustGoDown(e.Team, league, moves))).ToList();
    }

    // --- Regions ---

    /// <summary>
    /// Everybody joins the division of its region. A division that gets many teams from above has to give more teams away,
    /// so its size stays the same.
    /// </summary>
    private void AddRegionalMoves(List<LeagueMove> moves, List<League> upper, List<League> lower,
        List<(Team Team, League From)> up, List<(Team Team, League From)> down, bool isLowest)
    {
        var upMoves = up.Select(u => new LeagueMove(u.Team, u.From, GetHome(u.Team, upper))).ToList();
        if (upper.Count > 1)
        {
            // Moves from and to the division above are already known
            var counts = upper.ToDictionary(l => l, l => Math.Max(0,
                moves.Count(m => m.To == l) - moves.Count(m => m.From == l) + upMoves.Count(m => m.To == l)));
            while (counts.Values.Sum() > up.Count) counts[counts.MaxBy(c => c.Value).Key]--;
            down = upper.SelectMany(l => GetRelegationTable(l, moves).Where(e => moves.All(m => m.Team != e.Team))
                .TakeLast(counts[l]).Select(e => (e.Team, l))).ToList();
        }
        if (up.Count != down.Count)
            throw new InvalidOperationException($"{upper[0].Name}: {down.Count} teams go down, {up.Count} go up.");

        var downMoves = down.Select(d => new LeagueMove(d.Team, d.From, GetHome(d.Team, lower))).ToList();
        // The other divisions balance themselves with the next step
        if (isLowest && lower.Count > 1) Balance(downMoves, upMoves, lower);
        moves.AddRange(upMoves);
        moves.AddRange(downMoves);
    }

    /// <summary>Relegated teams use a neighbouring division if their own one is full or another one is too small.</summary>
    private void Balance(List<LeagueMove> downMoves, List<LeagueMove> upMoves, List<League> leagues)
    {
        int GetSize(League league) => league.Teams.Count - upMoves.Count(m => m.From == league) + downMoves.Count(m => m.To == league);
        int GetMin(League league) => _gameWorld.LeagueRegions.GetValueOrDefault(league.Id)?.MinTeams ?? league.Teams.Count;
        int GetMax(League league) => _gameWorld.LeagueRegions.GetValueOrDefault(league.Id)?.MaxTeams ?? league.Teams.Count;

        for (int step = 0; step < downMoves.Count * leagues.Count; step++)
        {
            bool isTooBig = leagues.Any(l => GetSize(l) > GetMax(l));
            if (!isTooBig && leagues.All(l => GetSize(l) >= GetMin(l))) return;
            var sources = leagues.Where(l => isTooBig ? GetSize(l) > GetMax(l) : GetSize(l) > GetMin(l)).ToList();
            var targets = leagues.Where(l => isTooBig ? GetSize(l) < GetMax(l) : GetSize(l) < GetMin(l)).ToList();
            var best = downMoves.Where(m => sources.Contains(m.To))
                .SelectMany(m => targets.Select(t => (Move: m, Target: t, Detour: GetDistance(m.Team, t) - GetDistance(m.Team, m.To))))
                .OrderBy(c => c.Detour).FirstOrDefault();
            if (best.Move == null) return;
            downMoves[downMoves.IndexOf(best.Move)] = best.Move with { To = best.Target };
        }
    }

    /// <summary>The division of the region, or the nearest one for clubs without a known region.</summary>
    private League GetHome(Team team, List<League> leagues)
    {
        if (leagues.Count == 1) return leagues[0];
        int? id = _gameWorld.TeamRegions.GetValueOrDefault(team.Id)?.LeagueId;
        while (id is { } leagueId)
        {
            if (leagues.FirstOrDefault(l => l.Id == leagueId) is { } home) return home;
            id = _gameWorld.LeagueRegions.GetValueOrDefault(leagueId)?.ParentLeagueId;
        }
        return leagues.OrderBy(l => GetDistance(team, l)).ThenBy(l => l.Teams.Count).First();
    }

    /// <summary>Distance to the middle of a division, 0 if it is not known.</summary>
    private double GetDistance(Team team, League league)
    {
        var places = league.Teams.Select(t => _gameWorld.TeamRegions.GetValueOrDefault(t.Id)).OfType<TeamRegion>().Where(r => r.IsKnown).ToList();
        return places.Count == 0 || !_gameWorld.TeamRegions.TryGetValue(team.Id, out var place) || !place.IsKnown ? 0
            : place.GetDistance(places.Average(p => p.Latitude), places.Average(p => p.Longitude));
    }

    /// <summary>Second teams have a highest division and stay below their first team.</summary>
    private bool CanGoUp(Team team, League upper, List<LeagueMove> moves)
    {
        if (team.FirstTeamId == null) return true;
        int highest = _gameWorld.ReserveRules.GetHighestTier(upper.Country?.Code);
        return highest > 0 && upper.Tier >= highest && GetFirstTeamTier(team, moves) < upper.Tier;
    }

    /// <summary>The first team was relegated to this division, or the rules have changed.</summary>
    private bool MustGoDown(Team team, League league, List<LeagueMove> moves)
    {
        if (team.FirstTeamId == null) return false;
        return league.Tier < _gameWorld.ReserveRules.GetHighestTier(league.Country?.Code) || GetFirstTeamTier(team, moves) >= league.Tier;
    }

    /// <summary>The moves of the higher divisions are already known.</summary>
    private int GetFirstTeamTier(Team team, List<LeagueMove> moves) =>
        _gameWorld.Teams.TryGetValue(team.FirstTeamId!.Value, out var first)
            ? moves.FirstOrDefault(m => m.Team == first)?.To.Tier ?? first.League.Tier : 0;

    /// <summary>The best against the worst, the best has a bye with an odd number.</summary>
    private (Team Team, League From) PlayKnockout(List<(Team Team, League From)> teams)
    {
        while (teams.Count > 1)
        {
            var next = new List<(Team Team, League From)>();
            if (teams.Count % 2 != 0)
            {
                next.Add(teams[0]);
                teams.RemoveAt(0);
            }
            for (int i = 0; i < teams.Count / 2; i++)
            {
                var better = teams[i];
                var worse = teams[teams.Count - 1 - i];
                next.Add(PlayTie(better.Team, worse.Team) == better.Team ? better : worse);
            }
            teams = next;
        }
        return teams[0];
    }

    /// <summary>First and second leg, a draw is decided on penalties.</summary>
    private Team PlayTie(Team first, Team second)
    {
        var engine = new BatchSimEngine();
        var config = GameConfig.LoadGameGeneralConfig();
        var firstSquad = MatchDayOrchestrator.BuildMinimalSquad(first);
        var secondSquad = MatchDayOrchestrator.BuildMinimalSquad(second);

        var leg1 = engine.SimulateMatch(secondSquad, firstSquad, config);
        var leg2 = engine.SimulateMatch(firstSquad, secondSquad, config);
        int firstGoals = leg1.AwayGoals + leg2.HomeGoals;
        int secondGoals = leg1.HomeGoals + leg2.AwayGoals;

        bool isDraw = firstGoals == secondGoals;
        bool isFirstWinner = isDraw ? _random.Next(2) == 0 : firstGoals > secondGoals;
        string score = isFirstWinner ? $"{firstGoals} : {secondGoals}" : $"{secondGoals} : {firstGoals}";
        var result = new PlayoffResult(isFirstWinner ? first : second, isFirstWinner ? second : first,
            isDraw ? $"{score} (pens)" : score);
        Playoffs.Add(result);
        return result.Winner;
    }
}
