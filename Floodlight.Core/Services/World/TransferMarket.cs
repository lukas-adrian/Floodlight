using Floodlight.Core.Resources;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Fee = 0 for a player without a club.</summary>
public record Transfer(DateTime Date, Player Player, Team? From, Team To, long Fee, TransferKind Kind = TransferKind.Sale);

/// <summary>Transfers and contracts of the computer clubs, and the rules for the club of the player.</summary>
public class TransferMarket
{
    public const int MaxSquadSize = 40;
    // What the best manager gives a new player
    private const int MinSquadSize = 22;
    private const int OfferDays = 14;
    private const int DaysToAnswer = 3;
    // The managed team may sell more players
    public const int MinManagedSquad = 16;
    // How much better than its team a player may be who comes to a computer club. With a higher value
    // the weak leagues get stronger from year to year, measured with the season simulation
    private const double MaxAdvantage = 0.4;
    // Share of the players without a contract who leave the leagues of the game
    private const double LeavingShare = 0.6;
    // More money than this share of the usual wages is invested in the summer
    private const double SavedMoney = 0.6;
    private const double MaxStadiumGrowth = 1.6;
    // From this strength on a player always finds a club
    private const double StarSkill = 9.0;
    // Clubs keep a part of their money
    private const double SpendableShare = 0.7;

    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _season;
    private readonly Random _random;
    // Expensive to calculate, one transfer does not change much
    private Dictionary<int, double> _strengths = new();

    public TransferMarket(GameWorld gameWorld, WorldSeason season, Random random)
    {
        _gameWorld = gameWorld;
        _season = season;
        _random = random;
    }

    /// <summary>July and August, then January.</summary>
    public static bool IsOpen(DateTime today) => today.Month is 7 or 8 or 1;

    /// <summary>Last day of the open window, otherwise first day of the next one.</summary>
    public static DateTime GetNextChange(DateTime today)
    {
        var day = today.Date;
        if (!IsOpen(day))
        {
            while (!IsOpen(day)) day = day.AddDays(1);
            return day;
        }
        while (IsOpen(day.AddDays(1))) day = day.AddDays(1);
        return day;
    }

    // -----------------------------------------------------------------------
    // Club of the player
    // -----------------------------------------------------------------------

    /// <summary>What the club wants for the player.</summary>
    public long GetAskingPrice(Player player, Team seller, DateTime today)
    {
        double factor = 1.1;
        if (PlayerMarket.GetStrength(seller) < player.MainSkill) factor += 0.25;
        if (PlayerGenerator.IsNeeded(seller, player)) factor += 0.25;
        return PlayerMarket.Round(PlayerMarket.GetValue(player, today) * factor);
    }

    /// <summary>Wage for a new contract. Somebody who is unhappy or changes to a weaker club wants more.</summary>
    public static long GetWageDemand(Player player, Team team)
    {
        double factor = 1.05;
        if (player.Motivation < 50) factor += 0.15;
        if (player.Character1 == PlayerCharacter.MoneyGrubber || player.Character2 == PlayerCharacter.MoneyGrubber) factor += 0.2;
        factor += Math.Clamp((player.MainSkill - ClubReputation.GetAttraction(team)) * 0.1, 0, 0.3);
        return PlayerMarket.Round(PlayerMarket.GetWage(player) * factor);
    }

    /// <summary>Top players do not play for a much weaker club, but titles help.</summary>
    public static bool IsInterested(Player player, Team team) =>
        player.MainSkill <= ClubReputation.GetAttraction(team) + 2.0;

    /// <summary>
    /// Why there can be no appointment on this day. Empty text = it is possible. Somebody who is not interested
    /// comes too, but only to laugh, see Negotiation.
    /// </summary>
    public string GetObstacle(Player player, Team team, AppointmentKind kind, DateTime date)
    {
        var club = _gameWorld.Teams[player.TeamId!.Value];
        if (club.League?.Side != null) return Tr.F($"{club.Name} does not take part in the transfer market.");
        if (IsBlocked(player, date))
            return Tr.F($"{(club.Id == team.Id ? player.ShortName : club.Name)} does not want to talk before {State.Blocked[player.Id]:dd.MM.yyyy}.");
        if (player.Terms.NextTeamId is { } next) return Tr.F($"{player.ShortName} has already signed with {_gameWorld.Teams[next].Name}.");
        if (player.Terms.IsOnLoan) return Tr.F($"{player.ShortName} is on loan.");

        if (kind == AppointmentKind.Extend)
            return CanExtend(player, date) ? "" : Tr.F($"{player.ShortName} does not want to talk about a new contract yet.");

        if (club.FirstTeamId == team.Id) return Tr.F($"{player.ShortName} already plays for your second team.");
        if (team.Players.Count >= MaxSquadSize) return Tr.T("The squad is full.");
        if (kind == AppointmentKind.Free)
            return date.Month <= 6 && PlayerMarket.GetContractYears(player, date) <= 1 ? ""
                : Tr.T("Only from January on, and only if the contract ends in the summer.");

        if (!IsOpen(date)) return Tr.T("The transfer window is closed on this day.");
        if (club.Players.Count <= MinSquadSize) return Tr.F($"{club.Name} does not have enough players.");
        if (kind == AppointmentKind.Loan && !CanBeBorrowed(player, club, team, date)) return Tr.F($"{club.Name} does not lend {player.ShortName}.");
        return "";
    }

    /// <summary>Clubs lend young players and those who do not play, but nobody whose contract ends.</summary>
    public static bool CanBeLoaned(Player player, Team club, DateTime today) =>
        PlayerMarket.GetContractYears(player, today) >= 2 && !PlayerGenerator.IsNeeded(club, player)
        && player.MainSkill < PlayerMarket.GetStrength(club) - (player.GetAge(today) <= 22 ? 0 : 0.5);

    /// <summary>With the contracts of the managed club.</summary>
    public bool CanBeBorrowed(Player player, Team club, Team team, DateTime today) =>
        CanBeLoaned(player, club, today) || GetPartners(team)?.CanBorrow(player, club, today) == true;

    /// <summary>1 without a contract between the clubs.</summary>
    public double GetPartnerPrice(Team club, Team team, bool isLoan) => GetPartners(team)?.GetPriceFactor(club, isLoan) ?? 1;

    private PartnerManager? GetPartners(Team team) => _season.Finances.Stadium is { } stadium && stadium.Stadium.TeamId == team.Id ? stadium.Partners : null;

    private TransferState State => _gameWorld.TransferState;

    public bool IsBlocked(Player player, DateTime today) =>
        State.Blocked.TryGetValue(player.Id, out var until) && today < until;

    public void Block(Player player, DateTime today, int days) => State.Blocked[player.Id] = today.AddDays(days);

    /// <summary>Nobody signs for more than five seasons.</summary>
    public static bool CanExtend(Player player, DateTime today) => PlayerMarket.GetContractYears(player, today) <= 2;

    /// <summary>A club that also wants the player, null for most of them.</summary>
    public Team? FindRival(Player player, Team team, AppointmentKind kind)
    {
        if (_random.NextDouble() > (kind == AppointmentKind.Loan ? 0.1 : 0.35)) return null;
        ReadStrengths();
        double value = PlayerMarket.GetValue(player, _gameWorld.CurrentDate);
        var clubs = Clubs().Where(t => t.Id != team.Id && t.Id != player.TeamId && CanUse(t, player)
            && t.TransferBudgetEur * SpendableShare >= value).ToList();
        return clubs.Count > 0 ? clubs[_random.Next(clubs.Count)] : null;
    }

    /// <summary>The managed team buys a player with a negotiated contract.</summary>
    public void CompleteTransfer(Player player, Team seller, Team buyer, long fee, ContractOffer contract, DateTime today)
    {
        Move(player, seller, buyer, fee, today);
        ApplyContract(player, contract, PlayerMarket.GetSeasonEnd(today) + contract.Years - 1);
    }

    /// <summary>The years of the contract count from the end of the running season.</summary>
    public void Extend(Player player, Team team, ContractOffer contract, DateTime today)
    {
        // The old bonuses count until today
        _season.Finances.PayBonuses(team, player, _season);
        ApplyContract(player, contract, Math.Max(player.ContractValidUntil, PlayerMarket.GetSeasonEnd(today) + contract.Years));
    }

    private void ApplyContract(Player player, ContractOffer contract, int validUntil)
    {
        var (matches, goals, cleanSheets) = _season.GetTotals(player);
        player.WageEur = contract.Wage;
        player.ContractValidUntil = validUntil;
        player.Terms = new PlayerTerms
        {
            AppearanceBonus = contract.AppearanceBonus, GoalBonus = contract.GoalBonus, CleanSheetBonus = contract.CleanSheetBonus,
            SuccessBonus = contract.SuccessBonus, ReleaseClause = contract.ReleaseClause,
            PaidMatches = matches, PaidGoals = goals, PaidCleanSheets = cleanSheets
        };
    }

    /// <summary>Loan until the end of the season. option = null without a buy option.</summary>
    public void Loan(Player player, Team owner, Team borrower, long fee, int wageShare, long? option, DateTime today)
    {
        Move(player, owner, borrower, fee, today, TransferKind.Loan);
        // The contract with the owner goes on
        player.Terms.IsForSale = player.Terms.IsForLoan = false;
        player.Terms.LoanOwnerId = owner.Id;
        player.Terms.LoanWageShare = wageShare;
        player.Terms.BuyOption = option;
    }

    /// <summary>The managed team keeps a player on loan. Empty text = done.</summary>
    public string UseOption(Player player, Team team, DateTime today)
    {
        if (player.Terms is not { LoanOwnerId: { } ownerId, BuyOption: { } fee }) return Tr.T("There is no buy option.");
        if (fee > team.TransferBudgetEur) return Tr.T("Not enough money.");
        BuyAfterLoan(player, _gameWorld.Teams[ownerId], team, fee, today);
        var contract = ContractValue.Create(GetWageDemand(player, team), player, team, today);
        ApplyContract(player, contract, PlayerMarket.GetSeasonEnd(today) + contract.Years - 1);
        return "";
    }

    private void BuyAfterLoan(Player player, Team owner, Team borrower, long fee, DateTime today)
    {
        _season.Finances.Book(owner, FinanceCategory.TransferIncome, fee);
        _season.Finances.Book(borrower, FinanceCategory.TransferCosts, -fee);
        player.Terms = new PlayerTerms();
        _gameWorld.Transfers.Add(new Transfer(today, player, owner, borrower, fee));
    }

    /// <summary>All loans end on June 30th. Computer clubs can use their buy option.</summary>
    public void EndLoans(Team? managedTeam, DateTime today)
    {
        foreach (var borrower in Clubs().ToList())
        {
            foreach (var player in borrower.Players.Where(p => p.Terms.IsOnLoan).ToList())
            {
                var owner = _gameWorld.Teams[player.Terms.LoanOwnerId!.Value];
                bool isUsed = borrower.Id != managedTeam?.Id && player.Terms.BuyOption is { } fee && fee <= borrower.TransferBudgetEur
                    && player.MainSkill >= PlayerMarket.GetStrength(borrower) - 0.5 && _random.NextDouble() < 0.6;
                if (isUsed)
                {
                    BuyAfterLoan(player, owner, borrower, player.Terms.BuyOption!.Value, today);
                    Sign(player, today);
                    if (owner.Id == managedTeam?.Id) State.AddNews(today, Tr.F($"{borrower.Name} uses the buy option for {player.ShortName}."));
                    continue;
                }
                borrower.Players.Remove(player);
                Add(player, owner);
                (player.Terms.LoanOwnerId, player.Terms.BuyOption, player.Terms.LoanWageShare) = (null, null, 100);
                _gameWorld.Transfers.Add(new Transfer(today, player, borrower, owner, 0, TransferKind.LoanEnd));
                if (owner.Id == managedTeam?.Id) State.AddNews(today, Tr.F($"{player.ShortName} comes back from {borrower.Name}."));
                if (borrower.Id == managedTeam?.Id) State.AddNews(today, Tr.F($"The loan of {player.ShortName} is over, back to {owner.Name}."));
            }
        }
    }

    /// <summary>The other club was faster. The rival had the money when it was found, but may have spent it.</summary>
    public void SellToRival(Player player, Team seller, Team rival, DateTime today) =>
        MoveToComputer(player, seller, rival, Math.Min(GetAskingPrice(player, seller, today), Math.Max(0, rival.TransferBudgetEur)), today);

    /// <summary>For the time after the running contract, only possible from January on. False if it does not end yet.</summary>
    public bool SignWithRival(Player player, Team rival, DateTime today)
    {
        if (today.Month > 6 || PlayerMarket.GetContractYears(player, today) > 1) return false;
        player.Terms.NextTeamId = rival.Id;
        player.Terms.NextContract = null;
        return true;
    }

    // -----------------------------------------------------------------------
    // Offers for players of the managed team
    // -----------------------------------------------------------------------

    /// <summary>New offers, clauses and contracts with other clubs. Called once per week.</summary>
    public void RunWeek(Team team, DateTime today)
    {
        RemoveOldOffers(team, today);
        State.Appointments.RemoveAll(a => a.Date < today);
        foreach (int id in State.Blocked.Where(b => b.Value <= today).Select(b => b.Key).ToList()) State.Blocked.Remove(id);
        ReadStrengths();
        Remind(team, today);

        foreach (var player in team.Players.Where(p => !p.Terms.IsOnLoan && p.Terms.NextTeamId == null).ToList())
        {
            // Somebody without a new contract looks around from January on
            if (today.Month <= 6 && PlayerMarket.GetContractYears(player, today) <= 1 && _random.NextDouble() < 0.03
                && FindClub(player, team, 0) is { } next)
            {
                SignWithRival(player, next, today);
                State.AddNews(today, Tr.F($"{player.ShortName} has signed with {next.Name} and leaves in the summer."));
                continue;
            }
            if (!IsOpen(today)) continue;

            long value = PlayerMarket.GetValue(player, today);
            long clause = player.Terms.ReleaseClause;
            if (clause > 0 && clause <= value * 1.3 && _random.NextDouble() < 0.1 && FindClub(player, team, clause) is { } rich)
            {
                MoveToComputer(player, team, rich, clause, today);
                State.AddNews(today, Tr.F($"{rich.Name} pays the release clause of {clause:N0} euros. {player.ShortName} leaves."));
                continue;
            }
            // There has to be time for the answer
            if (!IsOpen(today.AddDays(DaysToAnswer)) || State.Offers.Any(o => o.PlayerId == player.Id)) continue;

            if (_random.NextDouble() < (player.Terms.IsForSale ? 0.5 : 0.02) && FindClub(player, team, value) is { } buyer)
                AddOffer(player, buyer, PlayerMarket.Round(value * (0.8 + _random.NextDouble() * (player.Terms.IsForSale ? 0.3 : 0.5))), today);
            else if (player.Terms.IsForLoan && _random.NextDouble() < 0.5 && FindClub(player, team, 0) is { } borrower
                     && PlayerMarket.GetContractYears(player, today) >= 2)
                AddOffer(player, borrower, PlayerMarket.Round(value * 0.06), today, isLoan: true,
                    _random.NextDouble() < 0.4 ? PlayerMarket.Round(value * 1.1) : null);
        }
    }

    /// <summary>Nothing can be sold outside the transfer window, so the offers end with it.</summary>
    public void RemoveOldOffers(Team team, DateTime today) =>
        State.Offers.RemoveAll(o => o.ValidUntil < today || !IsOpen(today) || team.Players.All(p => p.Id != o.PlayerId));

    private static DateTime GetLastDay(DateTime today)
    {
        var day = today.Date.AddDays(OfferDays);
        while (day > today && !IsOpen(day)) day = day.AddDays(-1);
        return day;
    }

    private void AddOffer(Player player, Team buyer, long fee, DateTime today, bool isLoan = false, long? option = null)
    {
        fee = PlayerMarket.Round(Math.Min(fee, Math.Max(0, buyer.TransferBudgetEur) * SpendableShare));
        State.Offers.Add(new TransferOffer
        {
            PlayerId = player.Id, TeamId = buyer.Id, Fee = fee, IsLoan = isLoan, BuyOption = option, ValidUntil = GetLastDay(today)
        });
        State.AddNews(today, Tr.F($"{buyer.Name} wants {(isLoan ? Tr.T("to loan ") : "")}{player.ShortName} and offers {fee:N0} euros."));
    }

    /// <summary>Contracts and loans that end in the summer.</summary>
    private void Remind(Team team, DateTime today)
    {
        if (today.Month is not (1 or 5) || today.Day > 7) return;
        var ending = team.Players.Where(p => !p.Terms.IsOnLoan && p.Terms.NextTeamId == null && PlayerMarket.GetContractYears(p, today) <= 1).ToList();
        if (ending.Count > 0) State.AddNews(today, Tr.F($"Contracts end on June 30th: {string.Join(", ", ending.Select(p => p.ShortName))}."));
        foreach (var player in team.Players.Where(p => p.Terms.IsOnLoan && today.Month == 5))
            State.AddNews(today, Tr.F($"The loan of {player.ShortName} ends on June 30th")
                + (player.Terms.BuyOption is { } fee ? Tr.F($", you can keep the player for {fee:N0} euros.") : "."));
    }

    private Team? FindClub(Player player, Team seller, long fee)
    {
        var clubs = Clubs().Where(t => t.Id != seller.Id && CanUse(t, player) && t.TransferBudgetEur * SpendableShare >= fee).ToList();
        return clubs.Count > 0 ? clubs[_random.Next(clubs.Count)] : null;
    }

    /// <summary>Accepts an offer. Empty text = done.</summary>
    public string Accept(TransferOffer offer, Team team, DateTime today)
    {
        var player = _gameWorld.Players[offer.PlayerId];
        var buyer = _gameWorld.Teams[offer.TeamId];
        if (!IsOpen(today)) return Tr.T("The transfer window is closed.");
        if (team.Players.Count <= MinManagedSquad) return Tr.T("You do not have enough players.");
        State.Offers.Remove(offer);
        if (offer.IsLoan) Loan(player, team, buyer, offer.Fee, 100, offer.BuyOption, today);
        else MoveToComputer(player, team, buyer, offer.Fee, today);
        return "";
    }

    /// <summary>Asks for more money. The club pays more, says it is the last offer, or leaves.</summary>
    public string AskForMore(TransferOffer offer, DateTime today)
    {
        var buyer = _gameWorld.Teams[offer.TeamId];
        var player = _gameWorld.Players[offer.PlayerId];
        double share = offer.Fee / (double)Math.Max(1, PlayerMarket.GetValue(player, today) * (offer.IsLoan ? 0.06 : 1.0));
        if (offer.IsFinal || _random.NextDouble() < 0.1 + Math.Max(0, share - 0.9))
        {
            State.Offers.Remove(offer);
            return Tr.F($"{buyer.Name} is no longer interested in {player.ShortName}.");
        }
        offer.IsFinal = true;
        long higher = PlayerMarket.Round(offer.Fee * (1.05 + _random.NextDouble() * 0.15));
        if (higher > buyer.TransferBudgetEur * SpendableShare) return Tr.F($"{buyer.Name}: We cannot pay more.");
        offer.Fee = higher;
        return Tr.F($"{buyer.Name} raises the offer for {player.ShortName}. This is the last one.");
    }

    // -----------------------------------------------------------------------
    // Computer clubs
    // -----------------------------------------------------------------------

    /// <summary>
    /// Contracts that end in this summer. Computer clubs extend most of them, the others look for a new club.
    /// Returns who has left the club of the player.
    /// </summary>
    public List<Player> EndContracts(Team? managedTeam, DateTime today)
    {
        ReadStrengths();
        var free = new List<(Player Player, Team From)>();
        var left = new List<Player>();
        foreach (var team in Clubs())
        {
            double strength = _strengths[team.Id];
            foreach (var player in team.Players.Where(p => p.ContractValidUntil <= today.Year).ToList())
            {
                bool isManaged = team.Id == managedTeam?.Id;
                bool isOwnSecondTeam = managedTeam != null && team.FirstTeamId == managedTeam.Id;
                if (player.Terms.NextTeamId is { } nextId)
                {
                    SignNext(player, team, _gameWorld.Teams[nextId], today);
                    if (isManaged) left.Add(player);
                    continue;
                }
                bool isWanted = PlayerGenerator.IsNeeded(team, player) || player.MainSkill >= strength - 2.0;
                if (!isManaged && isWanted && (isOwnSecondTeam || _random.NextDouble() < 0.85))
                {
                    Sign(player, today);
                    continue;
                }
                team.Players.Remove(player);
                player.TeamId = null;
                free.Add((player, team));
            }
        }

        foreach (var (player, from) in free.OrderByDescending(f => f.Player.MainSkill))
        {
            // Not above the level of the new club, only transfers make a club stronger
            var clubs = _random.NextDouble() < LeavingShare ? [] : Clubs().Where(t => t.Id != managedTeam?.Id && t.Id != from.Id
                && t.Players.Count < 25 && CanUse(t, player) && player.MainSkill <= _strengths[t.Id]).ToList();
            if (clubs.Count == 0 && IsStar(player, today)) clubs = FindTopClubs(player, from, managedTeam);
            if (clubs.Count == 0)
            {
                _gameWorld.Players.Remove(player.Id);
                continue;
            }
            var club = clubs[_random.Next(clubs.Count)];
            Add(player, club);
            Sign(player, today);
            if (club.Id != from.Id) _gameWorld.Transfers.Add(new Transfer(today, player, from, club, 0));
        }
        return left.Concat(free.Where(f => f.From.Id == managedTeam?.Id).Select(f => f.Player)).ToList();
    }

    /// <summary>Good enough for the best clubs, somebody always wants him.</summary>
    private static bool IsStar(Player player, DateTime today) => player.MainSkill >= StarSkill && player.GetAge(today) <= 32;

    /// <summary>
    /// The old club, if it is a computer club and he fits there. Otherwise the clubs that are closest to his level,
    /// so a star never ends up with a small one.
    /// </summary>
    private List<Team> FindTopClubs(Player player, Team from, Team? managedTeam)
    {
        if (from.Id != managedTeam?.Id && player.MainSkill <= _strengths[from.Id] + 1.5) return [from];
        return Clubs().Where(t => t.Id != managedTeam?.Id && t.FirstTeamId == null && t.Players.Count < 30)
            .OrderBy(t => Math.Abs(_strengths[t.Id] - player.MainSkill)).Take(5).ToList();
    }

    /// <summary>The contract that was signed before the old one ended.</summary>
    private void SignNext(Player player, Team from, Team to, DateTime today)
    {
        var contract = player.Terms.NextContract;
        Move(player, from, to, 0, today);
        if (contract != null) ApplyContract(player, contract, PlayerMarket.GetSeasonEnd(today) + contract.Years - 1);
        else Sign(player, today);
        // The bonuses count from the new season on, see SeasonEndService
    }

    /// <summary>Clubs in debt sell, then the others strengthen their weakest position.</summary>
    public void RunComputerClubs(Team? managedTeam, DateTime today, int purchases)
    {
        ReadStrengths();
        // The second team of the player only changes when he wants it
        var clubs = Clubs().Where(t => t.Id != managedTeam?.Id && !IsOwnSecondTeam(t)).ToArray();
        _random.Shuffle(clubs);

        foreach (var seller in clubs.Where(t => t.TransferBudgetEur < 0))
        {
            for (int i = 0; i < 3 && seller.TransferBudgetEur < 0 && seller.Players.Count > MinSquadSize; i++)
            {
                var player = seller.Players.Where(p => IsAvailable(p) && !PlayerGenerator.IsNeeded(seller, p))
                    .MaxBy(p => PlayerMarket.GetValue(p, today));
                if (player == null) break;
                long fee = PlayerMarket.Round(PlayerMarket.GetValue(player, today) * 0.9);
                var buyers = clubs.Where(t => t != seller && t.TransferBudgetEur * SpendableShare >= fee && CanUse(t, player)).ToList();
                if (buyers.Count == 0) break;
                MoveToComputer(player, seller, buyers[_random.Next(buyers.Count)], fee, today);
            }
        }

        var byPosition = clubs.SelectMany(t => t.Players).GroupBy(p => PlayerGenerator.GetGroup(p.Position))
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.MainSkill).ToList());
        for (int round = 0; round < purchases; round++)
        {
            foreach (var buyer in clubs)
            {
                // Not every club is active
                if (_random.NextDouble() < 0.4 || buyer.Players.Count >= 28) continue;
                double strength = _strengths[buyer.Id];
                var position = PlayerGenerator.Positions
                    .MinBy(p => buyer.Players.Where(o => PlayerGenerator.GetGroup(o.Position) == p).Select(o => o.MainSkill).DefaultIfEmpty(0).Max());
                double best = buyer.Players.Where(p => PlayerGenerator.GetGroup(p.Position) == position).Select(p => p.MainSkill).DefaultIfEmpty(0).Max();
                double money = buyer.TransferBudgetEur * SpendableShare;

                // Better than the own best one, but not out of reach
                var candidates = byPosition.GetValueOrDefault(position, []).Where(p => IsAvailable(p) && p.MainSkill > best + 0.3
                    && p.MainSkill <= strength + MaxAdvantage && p.TeamId != buyer.Id && p.GetAge(today) <= 31
                    && PlayerMarket.GetValue(p, today) * 1.35 <= money).TakeLast(15).ToList();
                if (candidates.Count == 0) continue;

                var player = candidates[_random.Next(candidates.Count)];
                var seller = _gameWorld.Teams[player.TeamId!.Value];
                if (seller.Players.Count <= MinSquadSize || PlayerGenerator.IsNeeded(seller, player)) continue;
                // A stronger club does not give away its best players
                if (_strengths[seller.Id] > strength && player.MainSkill > _strengths[seller.Id]) continue;
                MoveToComputer(player, seller, buyer, GetAskingPrice(player, seller, today), today);
            }
        }
        _season.ResetSquads();
    }

    /// <summary>Stadium, youth and debts of computer clubs, otherwise the rich ones get richer every year.</summary>
    public void InvestSavings(Team? managedTeam)
    {
        foreach (var team in Clubs().Where(t => t.Id != managedTeam?.Id))
        {
            double level = PlayerMarket.GetLevel(team);
            long limit = PlayerMarket.Round(level * SavedMoney);
            // A part becomes new places, the bigger the surplus the more
            if (team.TransferBudgetEur > limit && State.Boards.TryGetValue(team.Id, out var board))
                board.StadiumGrowth = Math.Round(Math.Min(MaxStadiumGrowth, board.StadiumGrowth + Math.Min(0.03, (team.TransferBudgetEur - limit) / Math.Max(1, level) * 0.05)), 3);
            team.TransferBudgetEur = Math.Min(team.TransferBudgetEur, limit);
        }
    }

    private static bool IsAvailable(Player player) => !player.Terms.IsOnLoan && player.Terms.NextTeamId == null;

    private void ReadStrengths() => _strengths = _gameWorld.Teams.Values.ToDictionary(t => t.Id, PlayerMarket.GetStrength);

    private IEnumerable<Team> Clubs() => _gameWorld.Leagues.Values.SelectMany(l => l.Teams);

    private bool IsOwnSecondTeam(Team team) => team.FirstTeamId != null && team.FirstTeamId == _gameWorld.Youth?.TeamId;

    /// <summary>True if the player fits to the strength of the club and to its squad.</summary>
    private bool CanUse(Team team, Player player)
    {
        if (team.Players.Count >= 30 || IsOwnSecondTeam(team)) return false;
        double difference = player.MainSkill - _strengths.GetValueOrDefault(team.Id);
        return difference is > -1.5 and < MaxAdvantage;
    }

    private void Sign(Player player, DateTime today)
    {
        player.WageEur = PlayerMarket.Round(PlayerMarket.GetWage(player) * (0.9 + _random.NextDouble() * 0.2));
        // On July 1st the new season has begun
        player.ContractValidUntil = PlayerMarket.GetSeasonEnd(today) + (player.GetAge(today) >= 32 ? 0 : _random.Next(1, 4));
    }

    private void MoveToComputer(Player player, Team seller, Team buyer, long fee, DateTime today)
    {
        Move(player, seller, buyer, fee, today);
        Sign(player, today);
    }

    private void Move(Player player, Team seller, Team buyer, long fee, DateTime today, TransferKind kind = TransferKind.Sale)
    {
        // Bonuses of the old club until today
        if (player.Terms.HasBonuses) _season.Finances.PayBonuses(seller, player, _season);
        if (kind == TransferKind.Sale) player.Terms = new PlayerTerms();
        seller.Players.Remove(player);
        Add(player, buyer);
        _season.Finances.Book(seller, FinanceCategory.TransferIncome, fee);
        _season.Finances.Book(buyer, FinanceCategory.TransferCosts, -fee);
        _season.ResetSquads();
        _gameWorld.Transfers.Add(new Transfer(today, player, seller, buyer, fee, kind));
    }

    private static void Add(Player player, Team team)
    {
        player.TeamId = team.Id;
        if (team.Players.Any(p => p.ClubJerseyNumber == player.ClubJerseyNumber))
            player.ClubJerseyNumber = PlayerGenerator.GetFreeNumber(team);
        team.Players.Add(player);
    }
}
