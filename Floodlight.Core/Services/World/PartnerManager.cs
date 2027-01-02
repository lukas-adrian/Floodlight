using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Cooperation of the managed club with other clubs.</summary>
public class PartnerManager
{
    // A club that is this much better does not need us
    private const double MaxGap = 4;
    // Weaker players would only sit on the bench of the partner
    private const double PlayGap = 1.5;

    private readonly Team _team;
    private readonly WorldSeason _season;
    private readonly StadiumManager _stadium;

    public PartnerRules Rules { get; } = PartnerRules.Load(PathService.PartnersPath);
    public ClubPartners Data { get; }

    public PartnerManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _stadium = stadium;
        _team = team;
        _season = season;
        // Also for saves from before this
        Data = stadium.Stadium.Partners ??= new ClubPartners();
    }

    private ClubPartner? Get(Team? club, PartnerTopics topic) =>
        club == null ? null : Data.Items.FirstOrDefault(p => p.TeamId == club.Id && p.Topics.HasFlag(topic));

    // --- Contract ---

    /// <summary>Per season for these topics.</summary>
    public long GetCosts(Team club, PartnerTopics topics)
    {
        double percent = (topics.HasFlag(PartnerTopics.Loans) ? Rules.LoanCosts : 0) + (topics.HasFlag(PartnerTopics.Prices) ? Rules.PriceCosts : 0)
            + (topics.HasFlag(PartnerTopics.Youth) ? Rules.YouthCosts : 0);
        double size = Math.Clamp(PlayerMarket.GetLevel(club) / (double)Math.Max(1, PlayerMarket.GetLevel(_team)), 0.5, 2);
        return PlayerMarket.Round(PlayerMarket.GetLevel(_team) * percent / 100 * size);
    }

    /// <summary>Why there can be no contract. Empty text = the club listens.</summary>
    public string GetObstacle(Team club, DateTime today)
    {
        if (Data.Items.Any(p => p.TeamId == club.Id)) return Tr.F($"{club.Name} is already a partner.");
        if (Data.Items.Count >= Rules.MaxPartners) return Tr.F($"More than {Rules.MaxPartners} partners are not possible.");
        if (club.FirstTeamId != null) return Tr.T("A second team cannot sign a contract.");
        if (club.League.Id == _team.League.Id) return Tr.T("Nobody works together with a rival from the same league.");
        if (Data.Refusals.TryGetValue(club.Id, out var until) && today < until) return Tr.F($"{club.Name} does not want to talk before {until:dd.MM.yyyy}.");
        return "";
    }

    /// <summary>0 to 1. A better club has less use for us, every topic is one more reason to think about it.</summary>
    public double GetChance(Team club, PartnerTopics topics)
    {
        double gap = ClubReputation.GetAttraction(club) - ClubReputation.GetAttraction(_team);
        if (topics == PartnerTopics.None || gap >= MaxGap) return 0;
        int count = new[] { PartnerTopics.Loans, PartnerTopics.Prices, PartnerTopics.Youth }.Count(t => topics.HasFlag(t));
        double tie = _season.Ties.Get(_team, club) switch { { Kind: TieKind.Friend } => 0.2, { IsHeated: true } => -0.4, _ => 0 };
        return Math.Clamp(1.05 - Math.Max(0, gap) * 0.22 - count * 0.08 + tie, 0.05, 0.95);
    }

    private int GetUntil(DateTime today) => PlayerMarket.GetSeasonEnd(today) + Math.Max(1, Rules.Years) - 1;

    public (bool Success, string Text) Propose(Team club, PartnerTopics topics, DateTime today, Random random)
    {
        if (GetObstacle(club, today) is { Length: > 0 } obstacle) return (false, obstacle);
        if (topics == PartnerTopics.None) return (false, Tr.T("What should the contract be about?"));
        if (random.NextDouble() >= GetChance(club, topics))
        {
            Data.Refusals[club.Id] = today.Date.AddDays(Rules.WaitingDays);
            return (false, ClubReputation.GetAttraction(club) - ClubReputation.GetAttraction(_team) >= MaxGap
                ? Tr.F($"{club.Name}: You want to help us? That is sweet.") : Tr.F($"{club.Name}: Thank you, but we have other plans."));
        }
        var partner = new ClubPartner { TeamId = club.Id, Topics = topics, Until = GetUntil(today), Costs = GetCosts(club, topics) };
        Data.Items.Add(partner);
        return (true, Tr.F($"{club.Name} is your partner until June 30th, {partner.Until}."));
    }

    public bool CanExtend(ClubPartner partner, DateTime today) => partner.Until <= PlayerMarket.GetSeasonEnd(today);

    /// <summary>On the same terms with the prices of today.</summary>
    public void Extend(ClubPartner partner, DateTime today)
    {
        if (!CanExtend(partner, today) || _season.GetTeam(partner.TeamId) is not { } club) return;
        partner.Until += Math.Max(1, Rules.Years);
        partner.Costs = GetCosts(club, partner.Topics);
    }

    public long GetSeverance(ClubPartner partner, DateTime today) =>
        PlayerMarket.Round(partner.Costs * Math.Max(0, (new DateTime(partner.Until, 6, 30) - today.Date).TotalDays) / 365 * Rules.Severance / 100);

    /// <summary>Loans that are already running go on.</summary>
    public string End(ClubPartner partner, DateTime today)
    {
        long severance = GetSeverance(partner, today);
        if (severance > _team.TransferBudgetEur) return Tr.T("Not enough money.");
        if (!Data.Items.Remove(partner)) return "";
        Book(-severance);
        Data.Refusals[partner.TeamId] = today.Date.AddDays(Rules.WaitingDays);
        return Tr.F($"The contract is over. Severance: {severance:N0} euros.");
    }

    // --- What it is good for ---

    /// <summary>Price for a player of this club compared to the usual one.</summary>
    public double GetPriceFactor(Team club, bool isLoan) =>
        isLoan ? Get(club, PartnerTopics.Loans) != null ? Rules.LoanFee / 100 : 1
        : Get(club, PartnerTopics.Prices) != null ? Rules.Price / 100 : 1;

    /// <summary>A partner also lends players it would keep otherwise, but not those it needs.</summary>
    public bool CanBorrow(Player player, Team club, DateTime today) =>
        Get(club, PartnerTopics.Loans) != null && PlayerMarket.GetContractYears(player, today) >= 2 && !PlayerGenerator.IsNeeded(club, player)
        && player.MainSkill < PlayerMarket.GetStrength(club) + Rules.LoanStronger - 0.5;

    /// <summary>Why this own player cannot go to the partner. Empty text = possible.</summary>
    public string GetLendingObstacle(Player player, Team club, DateTime today)
    {
        if (Get(club, PartnerTopics.Loans) == null) return Tr.T("The contract does not include loans.");
        if (!TransferMarket.IsOpen(today)) return Tr.T("The transfer window is closed.");
        if (player.Terms.IsOnLoan) return Tr.F($"{player.ShortName} is on loan.");
        if (player.Terms.NextTeamId != null || PlayerMarket.GetContractYears(player, today) < 2) return Tr.F($"The contract of {player.ShortName} ends too soon.");
        if (_team.Players.Count <= TransferMarket.MinManagedSquad) return Tr.T("You do not have enough players.");
        if (club.Players.Count >= TransferMarket.MaxSquadSize) return Tr.F($"The squad of {club.Name} is full.");
        return player.MainSkill < GetMinStrength(club) ? GetWeakText(player, club) : "";
    }

    /// <summary>Who is weaker would never play for the club.</summary>
    public static double GetMinStrength(Team club) => PlayerMarket.GetStrength(club) - PlayGap;

    /// <summary>Own players who could go to the partner if they were better.</summary>
    public List<Player> GetTooWeak(Team club, DateTime today) =>
        _team.Players.Where(p => GetLendingObstacle(p, club, today) == GetWeakText(p, club)).ToList();

    private static string GetWeakText(Player player, Team club) => Tr.F($"{player.ShortName} is not good enough for {club.Name} and would never play.");

    public string Lend(TransferMarket market, Player player, Team club, DateTime today)
    {
        if (GetLendingObstacle(player, club, today) is { Length: > 0 } obstacle) return obstacle;
        market.Loan(player, _team, club, 0, Rules.WageShare, null, today);
        return "";
    }

    /// <summary>Part of the matches for the development. A partner lets our players play.</summary>
    public double GetMatchTime(Player player, Team club) =>
        player.Terms.LoanOwnerId == _team.Id && Get(club, PartnerTopics.Loans) != null ? Rules.MatchTime / 100 : 0;

    public List<Team> GetYouthPartners() =>
        Data.Items.Where(p => p.Topics.HasFlag(PartnerTopics.Youth)).Select(p => _season.GetTeam(p.TeamId)).ToList();

    // --- Booking ---

    private void Book(double amount) => _season.Finances.Book(_team, FinanceCategory.Partners, amount);

    public void RunDay(DateTime day)
    {
        if (day.Day == 1 && Data.Items.Count > 0) Book(-Data.Items.Sum(p => p.Costs) / 12.0);
        if (day.Month != 7 && Data.Items.All(p => p.Until >= day.Year)) return;
        foreach (var partner in Data.Items.ToList())
        {
            var club = _season.GetTeam(partner.TeamId);
            bool isRival = club.League.Id == _team.League.Id, isOver = day > new DateTime(partner.Until, 6, 30);
            if (!isRival && !isOver && club.FirstTeamId == null) continue;
            Data.Items.Remove(partner);
            _stadium.Stadium.AddNews(day, isRival && !isOver ? Tr.F($"{club.Name} plays in your league now. The cooperation is over.")
                : Tr.F($"The cooperation with {club.Name} has ended."));
        }
    }

    public double Forecast(DateTime from, DateTime until)
    {
        double costs = 0;
        for (var month = new DateTime(from.Year, from.Month, 1).AddMonths(1); month <= until.Date; month = month.AddMonths(1))
            costs += Data.Items.Where(p => month <= new DateTime(p.Until, 6, 30)).Sum(p => p.Costs) / 12.0;
        return -costs;
    }
}
