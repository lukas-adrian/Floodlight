using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Free tickets, money for away matches and campaigns of the managed club.</summary>
public class FanManager
{
    public const double MaxFollowing = 25;
    // Half of the additional fans are gone after about a year
    private const double FollowingPerDay = 0.998;

    // Part of the places for one match
    private const double MaxFreeShare = 0.1;
    // So many of the guests would have paid
    private const double LostSales = 0.4;
    private const double FreeMood = 2;
    private const double FreeFollowing = 0.1;

    // Part of the usual visitors who also travel, and how many more with a full subsidy
    private const double Travellers = 0.01;
    private const double MoreTravellers = 1.5;
    // Tickets and bus, compared to the usual ticket at home
    private const double TripPrice = 1.5;
    private const double AwayMood = 2;
    private const double AwayFollowing = 0.05;

    // Part of the usual wages for the first campaign
    private const double CampaignCosts = 0.003;
    private const double CampaignGrowth = 1.25;
    private const double CampaignFollowing = 1.2;

    private readonly StadiumManager _stadium;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public ClubFans Data { get; }

    public FanManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _stadium = stadium;
        _team = team;
        _season = season;
        // Also for saves from before this
        Data = stadium.Stadium.Fans ??= new ClubFans();
    }

    private void Book(double amount) => _season.Finances.Book(_team, FinanceCategory.Fans, amount);

    private void AddFollowing(double percent) => Data.Following = Math.Clamp(Data.Following + percent, 0, MaxFollowing);

    /// <summary>More visitors because of the mood and the additional fans, 1 = usual.</summary>
    public double GetVisitorFactor() => (1 + _stadium.Stadium.FanMood / 100) * (1 + Data.Following / 100);

    // --- Free tickets ---

    public int GetMaxFreeTickets() => (int)(_stadium.Stadium.Capacity * MaxFreeShare);

    /// <summary>For this home match only. 0 takes them back.</summary>
    public void SetFreeTickets(int count, DateTime date)
    {
        Data.FreeTickets = Math.Clamp(count, 0, GetMaxFreeTickets());
        Data.FreeTicketsDate = Data.FreeTickets > 0 ? date.Date : null;
    }

    public int GetFreeTickets(DateTime date) => Data.FreeTicketsDate == date.Date ? Data.FreeTickets : 0;

    /// <summary>Visitors with the guests, and the part of the paying visitors who still come.</summary>
    public (int Visitors, double PayingShare) AddGuests(DateTime date, int sold, int capacity)
    {
        int free = Math.Min(GetFreeTickets(date), capacity);
        if (free == 0 || sold == 0) return (sold + free, 1);
        double paying = Math.Max(0, Math.Min(sold - free * LostSales, capacity - free));
        return ((int)paying + free, paying / sold);
    }

    private double GetFreeEffect(int count) => 1 - Math.Exp(-count / Math.Max(1.0, _stadium.Stadium.Capacity * MaxFreeShare));

    public double GetFreeMood(int count) => FreeMood * GetFreeEffect(count);

    /// <summary>After a home match.</summary>
    public void CloseMatch(DateTime date)
    {
        int free = GetFreeTickets(date);
        if (free == 0) return;
        _stadium.ChangeFanMood(GetFreeMood(free));
        AddFollowing(FreeFollowing * GetFreeEffect(free));
        (Data.FreeTickets, Data.FreeTicketsDate) = (0, null);
    }

    // --- Away matches ---

    /// <summary>Euros that pay for the whole trip.</summary>
    public int GetTripPrice() => Math.Max(1, (int)Math.Round(_stadium.GetUsualPrice() * TripPrice));

    private double GetSubsidyShare() => Math.Clamp(Data.AwaySubsidy / (double)GetTripPrice(), 0, 1);

    public int GetTravellers() =>
        (int)(_stadium.GetUsualVisitors() * Travellers * GetVisitorFactor() * (1 + MoreTravellers * GetSubsidyShare()));

    public long GetAwayCosts() => (long)GetTravellers() * Math.Min(Data.AwaySubsidy, GetTripPrice());

    public double GetAwayMood() => AwayMood * GetSubsidyShare();

    // --- Campaigns ---

    /// <summary>Costs of the next campaign, later = so many more before it.</summary>
    public long GetCampaignCosts(int later = 0) =>
        PlayerMarket.Round(PlayerMarket.GetLevel(_team) * CampaignCosts * Math.Pow(CampaignGrowth, Data.Campaigns + later));

    /// <summary>The more there are, the harder it is to find new ones.</summary>
    public double GetCampaignEffect() => CampaignFollowing * (1 - Data.Following / MaxFollowing);

    private void RunMonth(DateTime day)
    {
        if (Data.Recruiting == FanRecruiting.None || GetCampaignCosts() > _team.TransferBudgetEur)
        {
            if (Data.Recruiting != FanRecruiting.None) _stadium.Stadium.AddNews(day, Resources.Tr.T("There was no money for the campaign for new fans."));
            Data.Campaigns = Math.Max(0, Data.Campaigns - 1);
            return;
        }
        Book(-GetCampaignCosts());
        AddFollowing(GetCampaignEffect());
        Data.Campaigns++;
        if (Data.Recruiting == FanRecruiting.NextMonth) Data.Recruiting = FanRecruiting.None;
    }

    // --- Booking ---

    public void RunDay(DateTime day, bool isAwayMatch)
    {
        Data.Following = Data.Following < 0.01 ? 0 : Data.Following * FollowingPerDay;
        if (day.Day == 1) RunMonth(day);
        if (!isAwayMatch || Data.AwaySubsidy == 0) return;
        Book(-GetAwayCosts());
        _stadium.ChangeFanMood(GetAwayMood());
        AddFollowing(AwayFollowing * GetSubsidyShare());
    }

    /// <summary>Costs with the present plan.</summary>
    public double Forecast(DateTime from, DateTime until, int awayMatches)
    {
        double costs = awayMatches * (double)GetAwayCosts();
        int campaigns = 0;
        for (var month = new DateTime(from.Year, from.Month, 1).AddMonths(1); month <= until.Date; month = month.AddMonths(1))
        {
            if (Data.Recruiting == FanRecruiting.None || Data.Recruiting == FanRecruiting.NextMonth && campaigns > 0) break;
            costs += GetCampaignCosts(campaigns++);
        }
        return -costs;
    }
}
