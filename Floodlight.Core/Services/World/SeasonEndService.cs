using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Final table, results and all players of a league, the best scorers first. SaveGameService writes it into the save.</summary>
public record FinishedLeagueSeason(int Year, League League, List<LeagueTableEntry> Table, List<TopScorerEntry> TopScorers,
    LeagueSeason Season)
{
    public Team Champion => Table[0].Team;
}

/// <summary>Everything that happened between two seasons.</summary>
public class SeasonEndReport
{
    public int Year { get; init; }
    public List<FinishedLeagueSeason> Leagues { get; init; } = new();
    public List<Cup> Cups { get; init; } = new();
    // By the id of the cup, the winner can come from a league in the background
    public Dictionary<string, Team> CupWinners { get; init; } = new();
    public List<LeagueMove> Moves { get; init; } = new();
    public List<PlayoffResult> Playoffs { get; init; } = new();
    // Managers of all clubs, also the one of the managed team
    public List<Dismissal> Dismissals { get; init; } = new();
    public List<SkillChange> SkillChanges { get; init; } = new();
    public List<(Player Player, Team Team)> Retired { get; init; } = new();
    // Players of the managed team who want to work for the club after their career
    public List<StaffMember> FormerPlayers { get; } = new();
    public List<(Player Player, Team Team)> Released { get; init; } = new();
    public List<(Player Player, Team Team)> Youth { get; init; } = new();
    // Players of the managed team whose contract was not extended
    public List<Player> ContractsEnded { get; init; } = new();
    // Of the managed team over the whole season
    public List<ClubAccount> Accounts { get; init; } = new();
    public List<Transfer> Transfers { get; init; } = new();
}

/// <summary>
/// Ends a season and prepares the next one, station by station. All matches have to be played.
/// </summary>
public class SeasonEndService
{
    private const int MinSquadSize = 22;
    private const int MaxSquadSize = 28;
    private const int MinYouthPerTeam = 2;
    // Free replacements must not be a reason to let contracts end
    private const double ManagedGap = 3.0;

    private readonly GameWorld _gameWorld;
    private readonly PlayerGenerator _generator;
    private readonly Random _random;

    public SeasonEndService(GameWorld gameWorld, PlayerGenerator generator, Random random)
    {
        _gameWorld = gameWorld;
        _generator = generator;
        _random = random;
    }

    /// <summary>Judges the managers if it is set.</summary>
    public BoardRoom? Boards { get; init; }

    /// <summary>managedTeam = team of the player, it never releases anybody on its own.</summary>
    public SeasonEndReport Run(WorldSeason season, Team? managedTeam = null)
    {
        if (season.Leagues.Any(l => !l.IsFinished) || season.Cups.Any(c => !c.IsFinished))
            throw new InvalidOperationException("The season is not over yet.");

        var today = new DateTime(season.Year + 1, 7, 1);

        // 1. Final tables and champions
        var finished = season.Leagues.Select(l => new FinishedLeagueSeason(season.Year, l.League,
            l.League.Table.GetSortedEntries(), l.Results.TopScorers.Concat(l.Results.AllScorers.Where(s => s.Goals == 0)).ToList(), l)).ToList();

        // The good name follows from places and cups
        ClubReputation.Update(season);
        FanBase.Update(season);

        // 2. Promotion and relegation, applied after the review of the players
        var promotion = new PromotionService(_gameWorld, _random);
        var moves = promotion.GetMoves();
        var dismissals = Boards?.EndSeason(season, moves, today.AddDays(-1)) ?? new();

        // 3. Strength of the players
        var development = new PlayerDevelopment(_random, managedTeam, _gameWorld.TransferState.Career.Skills);
        var skillChanges = development.Review(season, today, PlayerDevelopment.SummerShare);
        if (managedTeam != null) foreach (string text in development.GetLosses(managedTeam)) _gameWorld.TransferState.AddNews(today, text);

        PaySuccessBonuses(season, finished, moves, managedTeam);

        // 4. Loans and contracts end, then the clubs buy for the new season
        var accounts = season.Finances.Accounts.Where(a => a.TeamId == managedTeam?.Id).ToList();
        int transfersBefore = _gameWorld.Transfers.Count;
        var market = new TransferMarket(_gameWorld, season, _random);
        market.EndLoans(managedTeam, today);
        var contractsEnded = market.EndContracts(managedTeam, today);
        market.RunComputerClubs(managedTeam, today, purchases: 2);
        market.InvestSavings(managedTeam);

        var report = new SeasonEndReport
        {
            ContractsEnded = contractsEnded,
            Accounts     = accounts,
            Transfers    = _gameWorld.Transfers.Skip(transfersBefore).ToList(),
            Year         = season.Year,
            Leagues      = finished,
            Cups         = season.Cups.ToList(),
            CupWinners   = season.Cups.Where(c => c.WinnerId != null).ToDictionary(c => c.Id, c => season.GetTeam(c.WinnerId!.Value)),
            Moves        = moves,
            Playoffs     = promotion.Playoffs,
            Dismissals   = dismissals,
            SkillChanges = skillChanges
        };

        // 5. Old players leave, young ones arrive
        foreach (var team in _gameWorld.Leagues.Values.SelectMany(l => l.Teams))
            RenewSquad(team, today, report, isManaged: team.Id == managedTeam?.Id);

        SideLeagueService.Renew(_gameWorld, _generator, _random, today);

        // 6. New season
        PromotionService.Apply(moves);
        if (managedTeam != null && _gameWorld.Youth != null)
            new YouthService(_gameWorld, managedTeam, season, _generator, _random).RunSummer(report, today);
        PrepareNewSeason(today, report, managedTeam);
        return report;
    }

    /// <summary>Only the managed team agrees bonuses.</summary>
    private static void PaySuccessBonuses(WorldSeason season, List<FinishedLeagueSeason> finished, List<LeagueMove> moves, Team? team)
    {
        if (team == null) return;
        bool hasSuccess = finished.Any(l => l.Champion.Id == team.Id) || moves.Any(m => m.IsPromotion && m.Team.Id == team.Id);
        long sum = hasSuccess ? team.Players.Sum(p => p.Terms.SuccessBonus) : 0;
        if (sum > 0) season.Finances.Book(team, FinanceCategory.Bonuses, -sum);
    }

    private void RenewSquad(Team team, DateTime today, SeasonEndReport report, bool isManaged)
    {
        // Before the oldest leave, so the level of the club does not drop with them
        // Nobody is left if a manager lets all contracts end, then the club starts again on the level of its league
        var known = team.Players.Count > 0 ? team.Players : team.League.Teams.SelectMany(t => t.Players).ToList();
        double level = known.OrderByDescending(p => p.MainSkill).Take(team.Players.Count > 0 ? 16 : known.Count)
            .Select(p => p.MainSkill).DefaultIfEmpty(3).Average();

        foreach (var player in team.Players.Where(p => IsRetiring(p, today)).ToList())
        {
            Remove(team, player);
            report.Retired.Add((player, team));
        }

        string countryCode = team.League.Country?.Code ?? "DE";
        var newPlayers = new List<Player>();
        // The managed team has its own academy
        int youth = isManaged && _gameWorld.Youth != null ? 0 : MinYouthPerTeam;
        for (int i = 0; i < youth || team.Players.Count < MinSquadSize; i++)
        {
            var player = _generator.CreateYouthPlayer(team, countryCode, team.NationalityId, level, today);
            newPlayers.Add(player);
            Add(team, player);
        }
        // Fills positions without enough players
        foreach (var player in _generator.FillSquad(team, countryCode, team.NationalityId,
                     level - (isManaged ? ManagedGap : 1.0), today, 0))
        {
            newPlayers.Add(player);
            Register(team, player);
        }
        report.Youth.AddRange(newPlayers.Select(p => (p, team)));

        if (isManaged) return;

        while (team.Players.Count > MaxSquadSize)
        {
            // The weakest player who is not needed on his position and had his chance
            var weakest = team.Players
                .Where(p => p.GetAge(today) >= 22 && !PlayerGenerator.IsNeeded(team, p))
                .MinBy(p => p.MainSkill);
            if (weakest == null) break;
            Remove(team, weakest);
            report.Released.Add((weakest, team));
        }
    }

    private bool IsRetiring(Player player, DateTime today)
    {
        int age = player.GetAge(today);
        if (player.Position == Position.GK) age -= 3;
        return age >= 33 && _random.NextDouble() < (age - 32) * 0.2;
    }

    private void Remove(Team team, Player player)
    {
        team.Players.Remove(player);
        player.TeamId = null;
        _gameWorld.Players.Remove(player.Id);
    }

    private void Add(Team team, Player player)
    {
        team.Players.Add(player);
        Register(team, player);
    }

    private void Register(Team team, Player player)
    {
        player.Id = _gameWorld.NextPlayerId++;
        player.TeamId = team.Id;
        foreach (var skill in player.Skills) skill.PlayerId = player.Id;
        _gameWorld.Players.Add(player.Id, player);
    }

    private void PrepareNewSeason(DateTime today, SeasonEndReport report, Team? managedTeam)
    {
        _gameWorld.TransferState.PointsDeductions.Clear();
        LicenceService.ApplyDeductions(_gameWorld);
        foreach (var league in _gameWorld.Leagues.Values) league.InitializeTable();
        foreach (var player in _gameWorld.Players.Values)
        {
            PlayerFitness.Reset(player);
            PlayerAvailability.Reset(player);
            var terms = player.Terms;
            (terms.PaidMatches, terms.PaidGoals, terms.PaidCleanSheets) = (0, 0, 0);
        }

        _gameWorld.FinishedSeasons.AddRange(report.Leagues);
        _gameWorld.FinishedCups.AddRange(report.Cups);
        _gameWorld.SetSeason(today.Year);
        _gameWorld.CurrentDate = today;
        _gameWorld.ScheduledEvents.Clear();
        _gameWorld.TransferState.Appointments.Clear();
        _gameWorld.TransferState.Offers.Clear();
        _gameWorld.TransferState.Blocked.Clear();
        _gameWorld.TransferState.CupBonuses.Clear();
        _gameWorld.EventLog.ResetForNewSeason();
        _gameWorld.CurrentSeasonAchievements = new SeasonAchievements
        {
            WonLeague    = managedTeam != null && report.Leagues.Any(l => l.Champion.Id == managedTeam.Id),
            WonCup       = managedTeam != null && report.Cups.Any(c => c.WinnerId == managedTeam.Id && !c.IsSupercup),
            WonPromotion = managedTeam != null && report.Moves.Any(m => m.IsPromotion && m.Team.Id == managedTeam.Id),
            IsRelegated  = managedTeam != null && report.Moves.Any(m => !m.IsPromotion && m.Team.Id == managedTeam.Id)
        };
    }
}
