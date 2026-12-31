using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Legal form, investors and shares of the managed club. Computer clubs stay as they are.</summary>
public class CompanyManager
{
    private const double StartPrice = 10;
    private const int PriceHistory = 53;
    private const double MaxMood = 1.6;
    private const double MinMood = 0.6;
    // Below this an investor sells his part to somebody else, above the other one he gives more money
    private const double SellMood = 20;
    private const double GiftMood = 90;
    private const double GiftShare = 0.05;

    private readonly StadiumManager _stadium;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public CompanyRules Rules { get; } = CompanyRules.Load(PathService.CompanyPath);
    public ClubCompany Data { get; }

    public CompanyManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _stadium = stadium;
        _team = team;
        _season = season;
        // Also for saves from before the companies
        Data = stadium.Stadium.Company ??= new ClubCompany();
    }

    private void Book(FinanceCategory category, double amount) => _season.Finances.Book(_team, category, amount);

    public InvestorType GetType(Investor investor) =>
        Rules.Investors.FirstOrDefault(t => t.Id == investor.TypeId) ?? new InvestorType { Id = investor.TypeId };

    private LegalFormRules? GetRules(LegalForm form) => form switch
    {
        LegalForm.Limited => Rules.Limited,
        LegalForm.Stock   => Rules.Stock,
        _                 => null
    };

    /// <summary>Squad less debts. Money on the account does not count, otherwise every sale would make the next one better.</summary>
    public long GetValue()
    {
        double level = PlayerMarket.GetLevel(_team);
        double debts = Math.Min(0, _team.TransferBudgetEur + _stadium.Bank.GetInvested() - _stadium.Bank.GetDebt());
        return PlayerMarket.Round(Math.Max(level * 0.3, level * Rules.ValueFactor + debts));
    }

    /// <summary>Percent of the club in other hands.</summary>
    public int GetSoldShare() => Data.Investors.Sum(i => i.Share) + Data.FreeFloat;

    public int GetFreeShare() => Math.Max(0, Rules.MaxShare - GetSoldShare());

    // --- Legal form ---

    public LegalForm? GetNextForm() => Data.Form == LegalForm.Stock ? null : Data.Form + 1;

    public long GetConversionCosts() => GetNextForm() is { } next ? PlayerMarket.Round(PlayerMarket.GetLevel(_team) * GetRules(next)!.Costs / 100) : 0;

    /// <summary>Per season, for accounting, auditors and meetings.</summary>
    public long GetYearlyCosts(LegalForm form) => GetRules(form) is { } rules ? PlayerMarket.Round(PlayerMarket.GetLevel(_team) * rules.Yearly / 100) : 0;

    /// <summary>Percent of the members who will probably agree.</summary>
    public double GetExpectedVotes(ClubBoard board) =>
        Math.Clamp(52 + (board.Trust - 65) * 0.6 + _stadium.Stadium.FanMood * 1.2 - (Data.Form == LegalForm.Limited ? 3 : 0), 5, 95);

    /// <summary>Why the members cannot be asked now. Empty = they can.</summary>
    public string GetVoteObstacle(ClubBoard board, DateTime today)
    {
        if (GetNextForm() is not { } next) return Tr.T("There is no other legal form after this one.");
        if (Data.VoteDate != null) return Tr.F($"The members vote on {Data.VoteDate:dd.MM.yyyy}.");
        if (Data.BlockedUntil > today) return Tr.F($"The next vote is possible from {Data.BlockedUntil:dd.MM.yyyy} on.");
        if (board.Trust < GetRules(next)!.Trust) return Tr.F($"The board does not trust you enough for this: {board.Trust:0} of {GetRules(next)!.Trust:0}.");
        return _team.TransferBudgetEur < GetConversionCosts() ? Tr.T("You do not have that much money.") : "";
    }

    public (bool Success, string Text) CallVote(ClubBoard board, DateTime today)
    {
        if (GetVoteObstacle(board, today) is { Length: > 0 } obstacle) return (false, obstacle);
        Data.VoteDate = today.Date.AddDays(7 * Rules.WeeksToVote);
        return (true, Tr.F($"The members vote on {Data.VoteDate:dd.MM.yyyy}."));
    }

    private string Vote(ClubBoard board, DateTime today, Random random)
    {
        Data.VoteDate = null;
        double votes = Math.Clamp(GetExpectedVotes(board) + (random.NextDouble() - 0.5) * 16, 1, 99);
        if (votes <= 50 || GetNextForm() is not { } next)
        {
            Data.BlockedUntil = today.Date.AddDays(Rules.WaitDays);
            return Tr.F($"The members have voted: only {votes:0.0} % for the new legal form. Everything stays as it is.");
        }
        Book(FinanceCategory.Company, -GetConversionCosts());
        _stadium.ChangeFanMood(-GetRules(next)!.Fans);
        Data.Form = next;
        // The new form has to settle first
        Data.BlockedUntil = today.Date.AddDays(365);
        if (next == LegalForm.Stock)
        {
            Data.ShareCount = Math.Max(1000, GetValue() / (long)StartPrice);
            Data.MarketMood = 1;
            Data.Prices = [GetPrice()];
            return Tr.F($"The members have voted: {votes:0.0} % agree. The club is a public company now and can sell shares.");
        }
        return Tr.F($"The members have voted: {votes:0.0} % agree. The team is run by a limited company now and can take in investors.");
    }

    // --- Investors ---

    public string GetSearchObstacle(DateTime today) => Data.Form == LegalForm.Members ? Tr.T("Only a limited or a public company can take in investors.")
        : Data.Investors.Count >= Rules.MaxInvestors ? Tr.F($"Not more than {Rules.MaxInvestors} investors at the same time.")
        : GetFreeShare() == 0 ? Tr.F($"The club has to keep {100 - Rules.MaxShare} %.")
        : Data.NextSearch > today ? Tr.F($"You can search again from {Data.NextSearch:dd.MM.yyyy} on.") : "";

    /// <summary>Up to three offers for a part of the club.</summary>
    public (bool Success, string Text) Search(int share, DateTime today, Random random)
    {
        if (GetSearchObstacle(today) is { Length: > 0 } obstacle) return (false, obstacle);
        if (share < 1 || share > GetFreeShare()) return (false, Tr.F($"Only {GetFreeShare()} % can still be sold."));
        Data.Offers = Rules.Investors.Where(t => Data.Investors.All(i => i.TypeId != t.Id)).OrderBy(_ => random.Next()).Take(3)
            .Select(t => CreateOffer(t, share, today.Date.AddDays(Rules.OfferDays), random)).ToList();
        if (Data.Offers.Count == 0) return (false, Tr.T("Nobody is interested at the moment."));
        Data.NextSearch = today.Date.AddDays(Rules.SearchDays);
        return (true, Tr.F($"{Data.Offers.Count} offers have arrived."));
    }

    private Investor CreateOffer(InvestorType type, int share, DateTime date, Random random) => new()
    {
        TypeId = type.Id, Share = share, Amount = PlayerMarket.Round(GetValue() * share / 100.0 * type.Price * (0.92 + random.NextDouble() * 0.16)),
        Dividend = type.Dividend, Ambition = type.Ambition, Date = date
    };

    public (bool Success, string Text) AskForMore(Investor offer, Random random)
    {
        string name = GetType(offer).Name;
        if (!Data.Offers.Contains(offer)) return (false, "");
        if (offer.IsFinal) return (false, Tr.F($"{name}: That was our last word."));
        offer.IsFinal = true;
        double roll = random.NextDouble();
        if (roll < 0.2)
        {
            Data.Offers.Remove(offer);
            return (false, Tr.F($"{name} is no longer interested."));
        }
        if (roll < 0.5) return (false, Tr.F($"{name}: That was our last word."));
        offer.Amount = PlayerMarket.Round(offer.Amount * (1.05 + random.NextDouble() * 0.07));
        return (true, Tr.F($"{name} raises the offer. This is the last one."));
    }

    public (bool Success, string Text) Accept(Investor offer, DateTime today)
    {
        if (offer.Date.Date < today.Date || offer.Share > GetFreeShare() || !Data.Offers.Remove(offer)) return (false, Tr.T("This offer is no longer valid."));
        // The others have looked for the same part
        Data.Offers.Clear();
        (offer.Date, offer.Mood) = (today.Date, 60);
        Data.Investors.Add(offer);
        Book(FinanceCategory.Shares, offer.Amount);
        _stadium.ChangeFanMood(GetType(offer).Fans * offer.Share / 25);
        return (true, Tr.F($"{GetType(offer).Name} owns {offer.Share} % of the club now and has paid {offer.Amount:N0} €."));
    }

    /// <summary>Never cheaper than it was sold.</summary>
    public long GetBuyBackPrice(Investor investor) =>
        PlayerMarket.Round(Math.Max(investor.Amount, GetValue() * investor.Share / 100.0) * (1 + Rules.BuyBackFee / 100));

    public (bool Success, string Text) BuyBack(Investor investor)
    {
        if (!Data.Investors.Contains(investor)) return (false, "");
        long price = GetBuyBackPrice(investor);
        if (price > _team.TransferBudgetEur) return (false, Tr.T("You do not have that much money."));
        Data.Investors.Remove(investor);
        Book(FinanceCategory.Shares, -price);
        return (true, Tr.F($"The {investor.Share} % of {GetType(investor).Name} belong to the club again."));
    }

    public static int GetGoal(Investor investor, ClubBoard board) => Math.Max(1, board.GoalPlace - investor.Ambition);

    /// <summary>For the part of the season in which he has been an owner.</summary>
    private double GetDividend(Investor investor) =>
        investor.Amount * investor.Dividend / 100 * Math.Clamp((new DateTime(_season.Year + 1, 6, 30) - investor.Date).TotalDays / 365, 0, 1);

    // --- Shares ---

    /// <summary>Price of one share.</summary>
    public double GetPrice() => Data.ShareCount == 0 ? 0 : Math.Max(0.01, Math.Round(GetValue() * Data.MarketMood / Data.ShareCount, 2));

    /// <summary>Money for this part of the club. New shares are a bit cheaper, buying them back is more expensive.</summary>
    public long GetStockAmount(int share, bool isSale) =>
        PlayerMarket.Round(GetPrice() * Data.ShareCount * share / 100 * (1 + (isSale ? -1 : 1) * Rules.StockFee / 100));

    public string GetTradeObstacle(DateTime today) => Data.Form != LegalForm.Stock ? Tr.T("Only a public company has shares.")
        : Data.NextTrade > today ? Tr.F($"The next trade is possible from {Data.NextTrade:dd.MM.yyyy} on.") : "";

    public (bool Success, string Text) SellShares(int share, DateTime today)
    {
        if (GetTradeObstacle(today) is { Length: > 0 } obstacle) return (false, obstacle);
        if (share < 1 || share > GetFreeShare()) return (false, Tr.F($"Only {GetFreeShare()} % can still be sold."));
        long amount = GetStockAmount(share, true);
        Data.FreeFloat += share;
        Data.NextTrade = today.Date.AddDays(Rules.StockTradeDays);
        Book(FinanceCategory.Shares, amount);
        // Many new shares at once press the price
        Data.MarketMood = Math.Max(MinMood, Data.MarketMood * (1 - share / 400.0));
        return (true, Tr.F($"Shares sold for {amount:N0} €."));
    }

    public (bool Success, string Text) BuyShares(int share, DateTime today)
    {
        if (GetTradeObstacle(today) is { Length: > 0 } obstacle) return (false, obstacle);
        if (share < 1 || share > Data.FreeFloat) return (false, Tr.F($"Only {Data.FreeFloat} % are on the market."));
        long amount = GetStockAmount(share, false);
        if (amount > _team.TransferBudgetEur) return (false, Tr.T("You do not have that much money."));
        Data.FreeFloat -= share;
        Data.NextTrade = today.Date.AddDays(Rules.StockTradeDays);
        Book(FinanceCategory.Shares, -amount);
        return (true, Tr.F($"Shares bought back for {amount:N0} €."));
    }

    // --- Booking ---

    public void RunDays(int days) => Book(FinanceCategory.Company, -GetYearlyCosts(Data.Form) * days / 365.0);

    /// <summary>Yearly costs and dividends of the investors. The profit of the shareholders is not known yet.</summary>
    public double Forecast(DateTime from, DateTime until)
    {
        double amount = -GetYearlyCosts(Data.Form) * Math.Max(0, (until.Date - from.Date).Days) / 365.0;
        if (until.Date >= new DateTime(_season.Year + 1, 6, 30)) amount -= Data.Investors.Sum(GetDividend);
        return amount;
    }

    /// <summary>Vote, old offers and the price of the shares. Returns news.</summary>
    public List<string> RunWeek(ClubBoard board, DateTime today, Random random)
    {
        var news = new List<string>();
        if (Data.VoteDate <= today) news.Add(Vote(board, today, random));
        Data.Offers.RemoveAll(o => o.Date.Date < today.Date);
        if (Data.Form != LegalForm.Stock) return news;

        var table = _team.League.Table.GetSortedEntries();
        int index = table.FindIndex(e => e.Team.Id == _team.Id);
        // The table says little before
        double places = index < 0 || table[index].Played < 6 ? 0 : (board.GoalPlace - (index + 1)) * 18.0 / table.Count;
        double target = 1 + Math.Clamp(places * 0.025, -0.25, 0.25) + (board.Trust - 72) * 0.004 + (Data.Payout - 25) * 0.002;
        Data.MarketMood = Math.Clamp(Data.MarketMood + (target - Data.MarketMood) * 0.08 + (random.NextDouble() - 0.5) * 0.06, MinMood, MaxMood);
        Data.Prices.Add(GetPrice());
        if (Data.Prices.Count > PriceHistory) Data.Prices.RemoveAt(0);
        return news;
    }

    /// <summary>
    /// Dividends and the mood of the investors. Call this before the association checks the balance and before the boards get new goals.
    /// Returns news and the change of the trust of the board.
    /// </summary>
    public (List<string> News, double Trust) EndSeason(ClubBoard board, int place, int teams, DateTime today, Random random)
    {
        var news = new List<string>();
        double trust = 0;
        long profit = Enum.GetValues<FinanceCategory>().Where(c => !ClubFinances.Moved.Contains(c)).Sum(c => _season.Finances.Get(_team, c));
        double dividends = Data.Investors.Sum(GetDividend);
        if (dividends >= 1)
        {
            Book(FinanceCategory.Company, -dividends);
            news.Add(Tr.F($"The investors have received {dividends:N0} € as a dividend."));
        }
        long paid = (long)(Math.Max(0, profit - dividends) * Data.Payout / 100 * Data.FreeFloat / 100);
        if (paid > 0)
        {
            Book(FinanceCategory.Company, -paid);
            news.Add(Tr.F($"The shareholders have received {paid:N0} € of the profit."));
        }

        foreach (var investor in Data.Investors.ToList())
        {
            // Who came in spring cannot judge the season
            if ((today - investor.Date).TotalDays < 120) continue;
            var type = GetType(investor);
            double places = (GetGoal(investor, board) - place) * 18.0 / Math.Max(1, teams);
            // One bad season is never enough to lose a satisfied one
            double change = Math.Clamp(places >= 0 ? 8 + places * 3 : places * 5 * type.Patience, -40, 20) + (place == 1 ? 10 : 0);
            investor.Mood = Math.Round(Math.Clamp(investor.Mood + change, 0, 100), 1);
            if (investor.Mood < SellMood)
            {
                trust -= 2 + investor.Share / 10.0;
                var next = Rules.Investors.Where(t => Data.Investors.All(i => i.TypeId != t.Id)).OrderBy(_ => random.Next()).FirstOrDefault();
                if (next == null) continue;
                // The club gets nothing for this
                Data.Investors[Data.Investors.IndexOf(investor)] = CreateOffer(next, investor.Share, today.Date, random);
                news.Add(Tr.F($"{type.Name} has had enough and sells {investor.Share} % of the club to {next.Name}."));
            }
            else if (investor.Mood >= GiftMood)
            {
                long gift = PlayerMarket.Round(GetValue() * investor.Share / 100.0 * GiftShare);
                investor.Mood -= 15;
                trust += 2;
                Book(FinanceCategory.Shares, gift);
                news.Add(Tr.F($"{type.Name} is delighted and gives the club {gift:N0} €."));
            }
            else if (change < -10)
            {
                trust -= 1 + investor.Share / 25.0;
                news.Add(Tr.F($"{type.Name} is disappointed with place {place} and complains to the board."));
            }
        }
        return (news, trust);
    }
}
