using Floodlight.Core.Services.World;

namespace Floodlight.Core.Models;

public enum AppointmentKind
{
    Buy,
    Loan,
    // The player comes when his contract has ended
    Free,
    // New contract for an own player
    Extend
}

/// <summary>Date for a negotiation.</summary>
public class Appointment
{
    public int PlayerId { get; set; }
    public AppointmentKind Kind { get; set; }
    public DateTime Date { get; set; }
    // Another club that wants the player too
    public int? RivalTeamId { get; set; }
}

/// <summary>Offer of a computer club for a player of the managed team.</summary>
public class TransferOffer
{
    public int PlayerId { get; set; }
    public int TeamId { get; set; }
    public long Fee { get; set; }
    public bool IsLoan { get; set; }
    // Only for a loan, null = the player comes back in any case
    public long? BuyOption { get; set; }
    public DateTime ValidUntil { get; set; }
    // A club raises its offer only once
    public bool IsFinal { get; set; }
}

public record TransferNews(DateTime Date, string Text);
public record PlayerNews(DateTime Date, int PlayerId, string Text, bool IsGood);

/// <summary>Open business of the managed team on the transfer market. Stored as JSON.</summary>
public class TransferState
{
    public List<Appointment> Appointments { get; set; } = new();
    public List<TransferOffer> Offers { get; set; } = new();
    // The last one first
    public List<TransferNews> News { get; set; } = new();
    // Thrown away by the manager. They only disappear from the news beside the lineup
    public HashSet<TransferNews> HiddenNews { get; set; } = new();
    // Injuries, bans and players who are back, the last one first
    public List<PlayerNews> TeamNews { get; set; } = new();
    // Promised to the team for the next cup rounds
    public List<CupBonus> CupBonuses { get; set; } = new();
    // Talks before the last matches and days with a bonus for a win, both wear off
    public List<PastTalk> KickoffTalks { get; set; } = new();
    public List<ShownQuote> ShownQuotes { get; set; } = new();
    public List<DateTime> WinBonuses { get; set; } = new();
    // Captain and takers of set pieces
    public TeamRoles Roles { get; set; } = new();
    public IndividualPlan Training { get; set; } = new();
    public RefereeState Referees { get; set; } = new();
    // Talks, bonuses and fines for single players in the last months
    public List<PastCare> PlayerCare { get; set; } = new();
    // Player id: nobody negotiates about this player before this date
    public Dictionary<int, DateTime> Blocked { get; set; } = new();

    // Ids of the players the manager wants to keep an eye on, the last one last
    public List<int> Watchlist { get; set; } = new();

    public bool IsWatched(Player player) => Watchlist.Contains(player.Id);

    public void ToggleWatched(Player player)
    {
        if (!Watchlist.Remove(player.Id)) Watchlist.Add(player.Id);
    }

    public ManagerCareer Career { get; set; } = new();
    // Stadiums and academies of former clubs, in case the manager returns
    public Dictionary<int, ClubStadium> FormerGrounds { get; set; } = new();
    public Dictionary<int, YouthState> FormerYouth { get; set; } = new();
    // Team id and board, for all clubs
    public Dictionary<int, ClubBoard> Boards { get; set; } = new();
    // Team id and good name of the club, only filled for the save
    public Dictionary<int, double> Reputations { get; set; } = new();
    // Team id and fan base, only filled for the save
    public Dictionary<int, double> FanBases { get; set; } = new();
    // Player id, only filled for the save
    public Dictionary<int, SetPieceRecord> SetPieces { get; set; } = new();
    // Player id, then position and progress in percent
    public Dictionary<int, Dictionary<Position, double>> LearnedPositions { get; set; } = new();
    // Player id, then matches on other positions
    public Dictionary<int, Dictionary<Position, double>> PositionMatches { get; set; } = new();

    // Budget of the managed team for the running season
    public FinancePlan? FinancePlan { get; set; }
    // What really happened in the season before, to compare and to copy
    public FinancePlan? LastSeason { get; set; }
    public Licence Licence { get; set; } = new();
    public TvContract? TvContract { get; set; }
    public List<TvContract> TvOffers { get; set; } = new();
    // Season of the last offers
    public int TvYear { get; set; }
    // Team id and points in the running season
    public Dictionary<int, int> PointsDeductions { get; set; } = new();

    public PressState Press { get; set; } = new();

    private const int MaxNews = 30;

    /// <summary>Everything that belongs to the club and not to the manager.</summary>
    public void LeaveClub()
    {
        Appointments.Clear();
        Offers.Clear();
        News.Clear();
        TeamNews.Clear();
        HiddenNews.Clear();
        CupBonuses.Clear();
        KickoffTalks.Clear();
        WinBonuses.Clear();
        PlayerCare.Clear();
        Blocked.Clear();
        (Roles, Training, FinancePlan) = (new TeamRoles(), new IndividualPlan(), null);
        (LastSeason, Licence) = (null, new Licence());
        (TvContract, TvOffers, TvYear) = (null, new(), 0);
        Press = new PressState();
    }

    public void AddNews(DateTime date, string text)
    {
        News.Insert(0, new TransferNews(date, text));
        if (News.Count > MaxNews) News.RemoveRange(MaxNews, News.Count - MaxNews);
    }
}

/// <summary>Bonus for the whole team if it survives this cup round.</summary>
public class CupBonus
{
    public string CupId { get; set; } = "";
    public string RoundName { get; set; } = "";
    public long Amount { get; set; }
    // Added to the motivation before every match of the round
    public double Motivation { get; set; }
    // Day of the last match with this bonus, so it only counts once
    public DateTime? LastMatch { get; set; }
}

public class TransferStateRecord
{
    public int Id { get; set; }
    public string Json { get; set; } = "";
}
