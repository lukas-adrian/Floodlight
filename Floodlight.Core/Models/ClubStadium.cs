using System.Text.Json.Serialization;
using Floodlight.Core.Models.Stadium;

namespace Floodlight.Core.Models;

public enum StadiumFeature
{
    UndersoilHeating,
    Floodlights,
    VideoWall,
    FanShop,
    Catering,
    VipLounges,
    // The railway station. The name is stored in the saves, the car parks belong to the grounds
    Parking,
    Museum,
    HybridTurf,
    RetractablePitch,
    RetractableRoof
}

public record FanYear(int Year, double Fans);

public enum StadiumProjectKind { Places, Seating, Roof, Heaters, Feature, Turf }

// Shirt = main sponsor. New ones only at the end, the saves contain the numbers
public enum SponsorSlot { Shirt, Boards, StadiumName, Supplier, Stands }

/// <summary>One side or corner of the stadium.</summary>
public class Stand
{
    public SegmentLocation Location { get; set; }
    public int Standing { get; set; }
    public int Seats { get; set; }
    public int Vip { get; set; }
    public bool IsCovered { get; set; }
    public bool HasHeaters { get; set; }

    [JsonIgnore] public int Capacity => Standing + Seats + Vip;
}

/// <summary>Construction work, paid at the start.</summary>
public class StadiumProject
{
    public StadiumProjectKind Kind { get; set; }
    public SegmentLocation? Location { get; set; }
    public StadiumFeature? Feature { get; set; }
    // Change of the places, negative when standing places are turned into seats
    public int Standing { get; set; }
    public int Seats { get; set; }
    public int Vip { get; set; }
    public long Cost { get; set; }
    public DateTime End { get; set; }

    // Half of the stand is closed meanwhile
    [JsonIgnore] public bool ClosesStand => Kind is StadiumProjectKind.Places or StadiumProjectKind.Seating or StadiumProjectKind.Roof;
}

/// <summary>What a sponsor pays. Everything except the first amount depends on the success.</summary>
public class SponsorTerms
{
    public long PerSeason { get; set; }
    // For every win in the league
    public long WinBonus { get; set; }
    // For every home match in the league with enough visitors, see CrowdGoal
    public long CrowdBonus { get; set; }
    // For every round that is won in a cup, home and away counts once
    public long RoundBonus { get; set; }
    // For the national cup
    public long CupBonus { get; set; }
    // For the first place in the league
    public long TitleBonus { get; set; }

    public SponsorTerms CopyTerms() => new()
    {
        PerSeason = PerSeason, WinBonus = WinBonus, CrowdBonus = CrowdBonus, RoundBonus = RoundBonus, CupBonus = CupBonus, TitleBonus = TitleBonus
    };

    public void SetTerms(SponsorTerms other) => (PerSeason, WinBonus, CrowdBonus, RoundBonus, CupBonus, TitleBonus) =
        (other.PerSeason, other.WinBonus, other.CrowdBonus, other.RoundBonus, other.CupBonus, other.TitleBonus);
}

public class SponsorContract : SponsorTerms
{
    public SponsorSlot Slot { get; set; }
    public string Name { get; set; } = "";
    // Number of boards, only for the boards. 0 = all of them, in saves from before the single boards
    public int Boards { get; set; }
    // Visitors for the bonus, 0 = no such bonus. And how many matches usually have so many
    public int CrowdGoal { get; set; }
    public double CrowdMatches { get; set; }
    // Ends on June 30th of this year
    public int Until { get; set; }
    // The most this sponsor would pay for one season with the usual success, the player does not know it
    public long Limit { get; set; }
    // Every demand costs some, at 1 it is the last word. See DealTalk
    public int Patience { get; set; } = 4;
    // The last demand of the player, null before the first talk
    public SponsorTerms? Demanded { get; set; }
    public int DemandedYears { get; set; }
}

public record StadiumMatch(DateTime Date, int OpponentId, int Visitors, int Capacity, long Income, string Weather, bool IsTopMatch = false,
    int Cars = 0, int Spaces = 0);

/// <summary>Own prices for one home match, without the surcharge.</summary>
public class MatchTickets
{
    public DateTime Date { get; set; }
    public int OpponentId { get; set; }
    public int Standing { get; set; }
    public int Seat { get; set; }
    public int Vip { get; set; }
}

/// <summary>Season tickets that are sold for one season.</summary>
public record SeasonTickets(int Year, int Count, long Income);

/// <summary>Stadium and sponsors of the managed team. Stored as JSON, the computer clubs have none.</summary>
public class ClubStadium
{
    private const int MaxHistory = 40;
    private const int MaxNews = 20;

    public int TeamId { get; set; }
    public string Name { get; set; } = "";
    public List<Stand> Stands { get; set; } = new();
    public List<StadiumFeature> Features { get; set; } = new();
    public List<StadiumProject> Projects { get; set; } = new();

    // The prices follow the usual ones until the player changes them
    public bool HasOwnPrices { get; set; }
    public int StandingPrice { get; set; }
    public int SeatPrice { get; set; }
    public int VipPrice { get; set; }
    // Percent on all prices when a top club comes
    public int TopMatchSurcharge { get; set; }
    // Percent less than for single tickets, 0 = no season tickets
    public int SeasonTicketDiscount { get; set; } = 10;
    // null before the first sale
    public SeasonTickets? SeasonTickets { get; set; }
    // Matches with prices of their own
    public List<MatchTickets> MatchTickets { get; set; } = new();

    // Places at the start of the game, only for stadiums from club_stadiums.json. The fans are used to this mix
    public int StartCapacity { get; set; }
    public int StartStanding { get; set; }
    // A small stadium of a big club is more expensive, a big one of a small club cheaper
    public double PriceLevel { get; set; } = 1;
    // Fan base at the end of every season, the last one last
    public List<FanYear> FanHistory { get; set; } = new();
    // False in saves from before the fan base
    public bool HasFanPrices { get; set; }

    // Percent more or less visitors after events with the fans, goes back to 0
    public double FanMood { get; set; }

    // 0-100, a bad pitch causes injuries
    public double Pitch { get; set; } = 100;
    // The office accepts requests on its own
    public bool AllowsConcerts { get; set; }
    public List<StadiumEvent> EventRequests { get; set; } = new();
    public List<StadiumEvent> Events { get; set; } = new();

    // null in saves from before the grounds
    public ClubGrounds? Grounds { get; set; }
    // null in saves from before the bank
    public ClubBank? Bank { get; set; }
    // null in saves from before the legal forms
    public ClubCompany? Company { get; set; }
    // null in saves from before the staff
    public ClubStaff? Staff { get; set; }
    // null in saves from before the care for the fans
    public ClubFans? Fans { get; set; }
    // null in saves from before the articles for the fans
    public FanShop? Shop { get; set; }
    // null in saves from before the cooperation
    public ClubPartners? Partners { get; set; }
    // null in saves from before the house rules
    public HouseRules? House { get; set; }

    public List<SponsorContract> Sponsors { get; set; } = new();
    public List<SponsorContract> SponsorOffers { get; set; } = new();
    // Season for which the offers were made
    public int SeasonYear { get; set; }
    // Wins the sponsors have already paid for
    public int PaidWins { get; set; }
    // The same for rounds in the cups, won cups and the championship
    public int PaidRounds { get; set; }
    public int PaidCups { get; set; }
    public bool IsTitlePaid { get; set; }

    // The last one first
    public List<StadiumMatch> History { get; set; } = new();
    public List<TransferNews> News { get; set; } = new();

    [JsonIgnore] public int Capacity => Stands.Sum(s => s.Capacity);

    public bool Has(StadiumFeature feature) => Features.Contains(feature);

    public void AddNews(DateTime date, string text)
    {
        News.Insert(0, new TransferNews(date, text));
        if (News.Count > MaxNews) News.RemoveRange(MaxNews, News.Count - MaxNews);
    }

    public void AddMatch(StadiumMatch match)
    {
        History.Insert(0, match);
        if (History.Count > MaxHistory) History.RemoveRange(MaxHistory, History.Count - MaxHistory);
    }
}

public class ClubStadiumRecord
{
    public int Id { get; set; }
    public string Json { get; set; } = "";
}
