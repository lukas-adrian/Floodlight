using Floodlight.Core.Resources;
using Floodlight.Core.Models;
using Floodlight.Core.Models.Stadium;

namespace Floodlight.Core.Services.World;

public record TicketPrices(int Standing, int Seat, int Vip);

/// <summary>Home match that is still to be played. IsOwnPrice: the player has set prices only for this match.</summary>
public record HomeMatch(DateTime Date, Team Opponent, bool IsLeague, bool IsTopMatch, TicketPrices Prices, bool IsOwnPrice, MatchVisitors Visitors);

/// <summary>Everything about one home match. Income without the sales of shop and catering.</summary>
public record MatchVisitors(int Visitors, int Capacity, long Income, string Weather, bool IsTopMatch, int Cars = 0, int Spaces = 0);

/// <summary>Money of one home match. Visitors is null on neutral ground. Shop = part of the sales. Around = stands and parking on the club grounds.</summary>
public record MatchMoney(DateTime Date, MatchVisitors? Visitors, double Tickets, double Sales, double Around, double Shop = 0);

/// <summary>
/// Stadium of the managed team: visitors, construction, pitch and sponsors. With the usual prices and without
/// any construction a club earns about as much as the computer clubs do in ClubFinances.
/// </summary>
public class StadiumManager
{
    public const int MaxMainStand = 25_000;
    public const int MaxCorner = 7_000;
    private const int MinCapacity = 1_000;

    // Share of the places that is filled in a usual match
    private const double UsualFill = 0.85;
    private const double MaxComputerGrowth = 6;
    // Balances the weather, the opponents and the limited places
    private const double InterestLevel = 1.11;
    private const double PriceElasticity = 1.5;
    // A bigger stadium than usual attracts more people, 30 % more places about 10 %
    private const double SizeAttraction = 0.35;
    private const double MaxSizeFactor = 1.5;
    private const double RainChance = 0.35;
    private const double RainLoss = 0.15;
    private const double ColdLoss = 0.12;

    private const double StandingWeight = 0.6;
    private const double SeatWeight = 1.2;
    private const double VipWeight = 5.0;
    // A stadium that is much too big makes the tickets at most this much cheaper
    private const double MinPriceLevel = 0.75;
    private const double MaxPriceLevel = 2.0;

    // Per visitor, as share of the usual ticket price
    private const double CateringSales = 0.12;
    // Per season, as share of the usual tickets of a home match
    private const double MuseumIncome = 1.0;
    private const double UpkeepShare = 0.03;

    // Strongest clubs of the league, and the first places of the table after some matches
    private const int TopClubs = 3;
    private const int TableCountsAfter = 5;
    public const int MaxSurcharge = 50;
    // Half of the mood is gone after three weeks
    private const double FanMoodPerDay = 0.967;
    public const double MaxFanMood = 10;
    private const double DerbyMood = 2;

    // Requests come this many days before the event
    private const int MinNotice = 21;
    private const int MaxNotice = 56;
    private const int DaysToAnswer = 14;
    private const int MaxRequests = 5;
    // Nobody rents a stadium that would be almost empty
    private const double MinFill = 0.2;
    private const int DaysBetweenEvents = 3;
    // The office books at most one event in this time
    private const int DaysBetweenOfficeEvents = 28;
    // Days the workers need before the next home match
    private const int DaysBeforeMatch = 2;

    public const int MaxSponsorYears = 5;
    private const int AutoSignMonth = 8;
    private const int AutoSignDay = 15;

    // Without the names in income.json
    private static readonly List<string> DefaultSponsors = ["Nordlinga", "Vantello", "Kupferhof", "Brauberg", "Solmarin", "Tecvia", "Haldenbau", "Rivanto", "Mobilorn", "Frischora", "Aquavena", "Luminast"];
    private static List<string> SponsorNames => ClubFinances.Rules.Sponsors is { Count: > 0 } names ? names : DefaultSponsors;

    private readonly ClubStadium _stadium;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public ClubStadium Stadium => _stadium;
    public GroundsManager Grounds { get; }
    public BankManager Bank { get; }
    public CompanyManager Company { get; }
    public StaffManager Staff { get; }
    public FanManager Fans { get; }
    public FanShopManager Shop { get; }
    public PartnerManager Partners { get; }
    public HouseManager House { get; }
    public StadiumEventCatalog Catalog { get; } = StadiumEventCatalog.Load(PathService.StadiumEventsFilePath);

    public StadiumManager(ClubStadium stadium, Team team, WorldSeason season)
    {
        _stadium = stadium;
        _team = team;
        _season = season;
        Grounds = new GroundsManager(this, team, season);
        Bank = new BankManager(this, team, season);
        Company = new CompanyManager(this, team, season);
        Staff = new StaffManager(this, team, season);
        Fans = new FanManager(this, team, season);
        Shop = new FanShopManager(this, team, season);
        Partners = new PartnerManager(this, team, season);
        House = new HouseManager(this, team, season);
    }

    /// <summary>Gives the managed team its stadium, also in saves from before the stadiums.</summary>
    public static StadiumManager Attach(GameWorld gameWorld, Team team, WorldSeason season, Random random)
    {
        if (gameWorld.HomeGround?.TeamId != team.Id)
        {
            gameWorld.HomeGround = Create(team, season.Year, gameWorld.TransferState.Boards.GetValueOrDefault(team.Id)?.StadiumGrowth ?? 1);
            // In the summer the new manager chooses the sponsors
            if (gameWorld.CurrentDate.Date < new DateTime(season.Year, AutoSignMonth, AutoSignDay)) gameWorld.HomeGround.Sponsors.Clear();
        }
        else if (!gameWorld.HomeGround.HasFanPrices)
        {
            (gameWorld.HomeGround.PriceLevel, gameWorld.HomeGround.HasFanPrices) = (GetStartPriceLevel(team), true);
        }
        AddCorners(gameWorld.HomeGround!, team);
        var manager = new StadiumManager(gameWorld.HomeGround!, team, season);
        season.Finances.Stadium = manager;
        manager.StartSeason(random);
        return manager;
    }

    /// <summary>
    /// Saves from before the corners in club_stadiums.json: the places are spread over the stands and the corners, their number stays the same.
    /// Not while a stand is being built, then the next loading does it.
    /// </summary>
    public static void AddCorners(ClubStadium stadium, Team team)
    {
        if (StadiumStarts.Get(team) is not { } start || stadium.Projects.Any(p => p.Location != null)
            || stadium.Stands.Any(s => !IsMain(s.Location) && s.Capacity > 0)) return;

        (SegmentLocation Corner, SegmentLocation First, SegmentLocation Second)[] corners =
        [
            (SegmentLocation.NorthWest, SegmentLocation.North, SegmentLocation.West), (SegmentLocation.NorthEast, SegmentLocation.North, SegmentLocation.East),
            (SegmentLocation.SouthWest, SegmentLocation.South, SegmentLocation.West), (SegmentLocation.SouthEast, SegmentLocation.South, SegmentLocation.East)
        ];
        int CountStart(SegmentLocation location) => start.GetPlaces(location) is var p ? p.Standing + p.Seats + p.Vip : 0;
        // Every corner takes its part from the stands as they were before
        var before = stadium.Stands.ToDictionary(s => s.Location, s => (s.Standing, s.Seats));
        foreach (var (location, first, second) in corners)
        {
            int places = CountStart(location);
            var corner = stadium.Stands.FirstOrDefault(s => s.Location == location);
            var neighbours = stadium.Stands.Where(s => s.Location == first || s.Location == second).ToList();
            if (places == 0 || corner == null || neighbours.Count < 2 || neighbours.Any(n => n.Capacity == 0)) continue;

            double share = places / (double)(CountStart(first) + CountStart(second) + 2 * places);
            foreach (var stand in neighbours)
            {
                // The VIP places stay on the main stand
                int standing = (int)(before[stand.Location].Standing * share), seats = Math.Min((int)(before[stand.Location].Seats * share), stand.Seats);
                (stand.Standing, stand.Seats) = (stand.Standing - standing, stand.Seats - seats);
                (corner.Standing, corner.Seats) = (corner.Standing + standing, corner.Seats + seats);
            }
            corner.IsCovered = neighbours.All(n => n.IsCovered);
            corner.HasHeaters = neighbours.All(n => n.HasHeaters);
        }
    }

    // --- Size and prices ---

    /// <summary>Usual income of a home match, the same amount computer clubs get.</summary>
    private static double GetUsualIncome(Team team) => PlayerMarket.GetLevel(team) * ClubFinances.Tickets;

    /// <summary>Average ticket price, higher for bigger clubs.</summary>
    private static double GetUsualPrice(Team team) =>
        6 * Math.Pow(Math.Max(1, PlayerMarket.GetLevel(team)) / 200_000, 0.25);

    private static double GetUsualPrice(Team team, ClubStadium stadium) => GetUsualPrice(team) * stadium.PriceLevel;

    public double GetUsualPrice() => GetUsualPrice(_team, _stadium);

    public double GetUsualVisitors() => FanBase.GetVisitors(_team);
    public double GetFanBase() => FanBase.Get(_team);

    /// <summary>The prices follow the fans, so the club earns about the usual amount at the start. Many fans are an advantage all the same.</summary>
    private static double GetStartPriceLevel(Team team) =>
        Math.Clamp(GetUsualIncome(team) / (Math.Max(1, FanBase.GetVisitors(team)) * GetUsualPrice(team)), MinPriceLevel, MaxPriceLevel);

    /// <summary>Size that fits the club. A stadium that has always been bigger is nothing special for the fans.</summary>
    private static double GetUsualCapacity(Team team, ClubStadium stadium) =>
        Math.Max(stadium.StartCapacity, Math.Max(MinCapacity, FanBase.GetVisitors(team) / UsualFill));

    /// <summary>What the fans of this club ask for: standing places, seats and VIP places, 1 in total.</summary>
    private static (double Standing, double Seats, double Vip) GetMix(Team team)
    {
        double size = GetSize(team);
        double standing = 0.6 - 0.35 * size, vip = 0.01 + 0.04 * size;
        return (standing, 1 - standing - vip, vip);
    }

    private (double Standing, double Seats, double Vip) GetMix()
    {
        var usual = GetMix(_team);
        if (_stadium.StartCapacity == 0) return usual;
        double standing = (1 - usual.Vip) * _stadium.StartStanding / _stadium.StartCapacity;
        return (standing, 1 - standing - usual.Vip, usual.Vip);
    }

    /// <summary>0 = amateurs, 1 = top club.</summary>
    private static double GetSize(Team team) => Math.Clamp((PlayerMarket.GetStrength(team) - 3) / 8, 0, 1);

    public TicketPrices GetUsualPrices()
    {
        var mix = GetMix();
        double unit = GetUsualPrice() / (mix.Standing * StandingWeight + mix.Seats * SeatWeight + mix.Vip * VipWeight);
        int Price(double weight) => Math.Max(1, (int)Math.Round(unit * weight));
        return new TicketPrices(Price(StandingWeight), Price(SeatWeight), Price(VipWeight));
    }

    public TicketPrices GetPrices() => _stadium.HasOwnPrices
        ? new TicketPrices(_stadium.StandingPrice, _stadium.SeatPrice, _stadium.VipPrice)
        : GetUsualPrices();

    /// <summary>null = back to the usual prices.</summary>
    public void SetPrices(TicketPrices? prices)
    {
        _stadium.HasOwnPrices = prices != null;
        if (prices != null) (_stadium.StandingPrice, _stadium.SeatPrice, _stadium.VipPrice) = prices;
    }

    /// <summary>Own prices for one match, null = the prices of all matches again.</summary>
    public void SetMatchPrices(DateTime date, int opponentId, TicketPrices? prices)
    {
        _stadium.MatchTickets.RemoveAll(t => t.Date.Date == date.Date && t.OpponentId == opponentId);
        if (prices != null)
            _stadium.MatchTickets.Add(new MatchTickets
            {
                Date = date.Date, OpponentId = opponentId, Standing = Math.Max(1, prices.Standing), Seat = Math.Max(1, prices.Seat), Vip = Math.Max(1, prices.Vip)
            });
    }

    private MatchTickets? GetMatchTickets(DateTime date, Team opponent) =>
        _stadium.MatchTickets.FirstOrDefault(t => t.Date.Date == date.Date && t.OpponentId == opponent.Id);

    /// <summary>What the visitors of this match really pay.</summary>
    public TicketPrices GetPrices(DateTime date, Team opponent, bool isLeague)
    {
        if (GetMatchTickets(date, opponent) is { } own) return new TicketPrices(own.Standing, own.Seat, own.Vip);
        var prices = GetPrices();
        double factor = 1 + (IsTopMatch(opponent, isLeague) ? _stadium.TopMatchSurcharge / 100.0 : 0);
        int Raise(int price) => (int)Math.Round(price * factor);
        return new TicketPrices(Raise(prices.Standing), Raise(prices.Seat), Raise(prices.Vip));
    }

    /// <summary>All home matches of the season that are still to come, without finals in other stadiums.</summary>
    public List<HomeMatch> GetNextHomeMatches(DateTime today, double? expectedPlace = null) =>
        GetHomeMatches(today.Date.AddDays(-1), new DateTime(_season.Year + 1, 6, 30)).Where(m => !m.IsNeutral && m.Date.Date > _season.Finances.BookedUntil.Date)
            .OrderBy(m => m.Date).Select(m => new HomeMatch(m.Date, m.Opponent, m.IsLeague, IsTopMatch(m.Opponent, m.IsLeague),
                GetPrices(m.Date, m.Opponent, m.IsLeague), GetMatchTickets(m.Date, m.Opponent) != null, GetVisitors(m.Date, m.Opponent, m.IsLeague, expectedPlace))).ToList();

    public const string UnknownStadium = "Unknown Stadium";

    /// <summary>The name without a sponsor, only imported databases know the real one.</summary>
    private static string GetUsualName(Team team) =>
        string.IsNullOrWhiteSpace(team.HomeStadium) || team.HomeStadium == UnknownStadium ? Tr.F($"{team.Name} Stadium") : team.HomeStadium;

    /// <summary>growth = what the club has built since the start of the game as a computer club.</summary>
    public static ClubStadium Create(Team team, int year, double growth = 1)
    {
        var stadium = new ClubStadium { TeamId = team.Id, Name = GetUsualName(team) };
        double capacity = Math.Max(MinCapacity, FanBase.GetVisitors(team) / UsualFill);
        (stadium.PriceLevel, stadium.HasFanPrices) = (GetStartPriceLevel(team), true);
        if (StadiumStarts.Get(team) is { } start) UseStart(stadium, start, team, capacity);
        else Estimate(stadium, team, capacity);
        // Clubs of the computer build when their fans no longer find a place
        double needed = capacity / Math.Max(MinCapacity, stadium.Capacity);
        if (needed > 1.25) growth = Math.Max(growth, Math.Min(needed, MaxComputerGrowth));
        foreach (var stand in stadium.Stands.Where(_ => growth > 1))
        {
            // Only seats are added
            int places = Math.Min((int)(stand.Capacity * growth) / 10 * 10, GetMaxCapacity(stand.Location));
            stand.Seats += Math.Max(0, places - stand.Capacity);
        }

        // The contracts of the sponsors are already running
        foreach (var slot in Enum.GetValues<SponsorSlot>().Where(s => s is not (SponsorSlot.StadiumName or SponsorSlot.Boards)))
            stadium.Sponsors.Add(new SponsorContract
            {
                Slot = slot, Name = SponsorNames[(team.Id + (int)slot * 5) % SponsorNames.Count],
                PerSeason = PlayerMarket.Round(GetSponsorValue(team, stadium, slot)), Until = year + 1
            });
        // Boards: some of them end later, so there is something to do every summer
        int boardPlaces = GetBoardPlaces(stadium);
        double perBoard = GetSponsorValue(team, stadium, SponsorSlot.Boards) / boardPlaces;
        for (int free = boardPlaces, i = 0; free > 0; i++)
        {
            int boards = Math.Min(free, 1 + (team.Id + i) % MaxBoardsPerSponsor);
            stadium.Sponsors.Add(new SponsorContract
            {
                Slot = SponsorSlot.Boards, Name = SponsorNames[(team.Id + 20 + i) % SponsorNames.Count], Boards = boards,
                PerSeason = PlayerMarket.Round(perBoard * boards), Until = year + 1 + i % 2
            });
            free -= boards;
        }
        return stadium;
    }

    /// <summary>Stands of the file. The prices follow the size, so the club earns about the usual amount.</summary>
    private static void UseStart(ClubStadium stadium, StadiumStart start, Team team, double usualCapacity)
    {
        foreach (var location in Enum.GetValues<SegmentLocation>())
        {
            var (standing, seats, vip) = start.GetPlaces(location);
            stadium.Stands.Add(new Stand
            {
                Location = location, Standing = standing, Seats = seats, Vip = vip,
                IsCovered = start.Roof.Contains(location) && standing + seats + vip > 0, HasHeaters = start.Heaters.Contains(location)
            });
        }
        foreach (var feature in start.Features.Distinct()) stadium.Features.Add(feature);

        // The file often has no VIP places, they take the best seats of the main stand
        var main = stadium.Stands.First(s => s.Location == SegmentLocation.West);
        int missing = (int)(Math.Min(stadium.Capacity, usualCapacity) * GetMix(team).Vip) - stadium.Stands.Sum(s => s.Vip);
        missing = Math.Clamp(missing / 10 * 10, 0, main.Seats / 2);
        main.Seats -= missing;
        main.Vip += missing;

        stadium.StartCapacity = stadium.Capacity;
        stadium.StartStanding = stadium.Stands.Sum(s => s.Standing);
    }

    private static void Estimate(ClubStadium stadium, Team team, double capacity)
    {
        double size = GetSize(team);
        var mix = GetMix(team);

        // Small grounds only have places along the pitch
        bool isSmall = capacity < 6000;
        foreach (var location in Enum.GetValues<SegmentLocation>())
        {
            double share = location switch
            {
                SegmentLocation.West => isSmall ? 0.6 : 0.28,
                SegmentLocation.East => isSmall ? 0.4 : 0.28,
                SegmentLocation.North or SegmentLocation.South => isSmall ? 0 : 0.17,
                _ => isSmall ? 0 : 0.025
            };
            double places = Math.Min(capacity * share, GetMaxCapacity(location) * 0.9);
            // The VIP places are on the main stand
            double vip = location == SegmentLocation.West ? capacity * mix.Vip : 0;
            double standing = places * mix.Standing;
            stadium.Stands.Add(new Stand
            {
                Location = location, Standing = Round(standing), Vip = Round(vip), Seats = Round(places - standing - vip),
                IsCovered = places > 0 && (location == SegmentLocation.West || size > 0.6 || size > 0.35 && IsMain(location))
            });
        }
        if (size > 0.35) stadium.Features.Add(StadiumFeature.Floodlights);
        if (size > 0.6) stadium.Features.Add(StadiumFeature.UndersoilHeating);

        static int Round(double places) => (int)Math.Round(places / 10) * 10;
    }

    public static bool IsMain(SegmentLocation location) =>
        location is SegmentLocation.North or SegmentLocation.South or SegmentLocation.East or SegmentLocation.West;

    public static int GetMaxCapacity(SegmentLocation location) => IsMain(location) ? MaxMainStand : MaxCorner;

    // --- Visitors ---

    /// <summary>
    /// The same result however often it is asked, only the table and the stadium change it.
    /// expectedPlace = 1 for the first and 0 for the last, null for the present table.
    /// </summary>
    public MatchVisitors GetVisitors(DateTime date, Team opponent, bool isLeague, double? expectedPlace = null)
    {
        var random = new Random(date.DayOfYear * 1009 + date.Year * 31 + opponent.Id);
        bool isRainy = random.NextDouble() < RainChance;
        bool isCold = date.Month is 11 or 12 or 1 or 2;
        double noise = 0.95 + random.NextDouble() * 0.1;

        var table = _team.League.Table.GetSortedEntries();
        int index = table.FindIndex(e => e.Team.Id == _team.Id);
        double place = expectedPlace ?? (index < 0 || table.All(e => e.Played == 0) ? 0.5 : 1.0 - index / Math.Max(1.0, table.Count - 1.0));
        double average = _team.League.Teams.Average(PlayerMarket.GetLevel);
        double attraction = Math.Clamp(0.75 + 0.25 * Math.Sqrt(PlayerMarket.GetLevel(opponent) / Math.Max(1, average)), 0.8, 1.3);

        double interest = GetUsualVisitors() * InterestLevel * noise * attraction * (0.85 + place * 0.3);
        if (_stadium.Has(StadiumFeature.VideoWall)) interest *= 1.03;
        if (_stadium.Has(StadiumFeature.Parking)) interest *= 1.06;
        // Cup matches are in the evening
        if (!isLeague && !_stadium.Has(StadiumFeature.Floodlights)) interest *= 0.85;
        if (_stadium.Sponsors.Any(s => s.Slot == SponsorSlot.StadiumName)) interest *= 0.96;
        interest *= Math.Clamp(Math.Pow(_stadium.Capacity / GetUsualCapacity(_team, _stadium), SizeAttraction), 1.0, MaxSizeFactor);
        interest *= GetTie(opponent)?.Kind switch { TieKind.Derby => 1.15, TieKind.Rival => 1.12, TieKind.Special => 1.08, TieKind.Friend => 1.04, _ => 1.0 };
        interest *= GetWeatherFactor(isRainy, isCold) * Grounds.GetVisitorFactor() * Fans.GetVisitorFactor();
        // A small surcharge keeps few away, a big one many: 10 % cost 2 % of the visitors, 50 % cost half of them
        bool isTopMatch = IsTopMatch(opponent, isLeague);
        double Accept(double surcharge) => surcharge <= MaxSurcharge / 100.0 ? 1 - 2 * surcharge * surcharge : 0.5 * Math.Pow((1 + surcharge) / 1.5, -4);

        var mix = GetMix();
        var usual = GetUsualPrices();
        var general = GetPrices();
        var prices = GetPrices(date, opponent, isLeague);
        // More than usual is only accepted for a top match, a lower price always helps
        double Demand(double share, int price, int generalPrice, int usualPrice)
        {
            bool isSurcharge = isTopMatch && price > generalPrice;
            return interest * share * (isSurcharge ? Accept((double)price / generalPrice - 1) : 1)
                   * Math.Pow(Math.Max(1, isSurcharge ? generalPrice : price) / (double)usualPrice, -PriceElasticity);
        }
        double standing = Demand(mix.Standing, prices.Standing, general.Standing, usual.Standing);
        double seats = Demand(mix.Seats, prices.Seat, general.Seat, usual.Seat);
        double vip = Demand(mix.Vip, prices.Vip, general.Vip, usual.Vip) * (_stadium.Has(StadiumFeature.VipLounges) ? 1.4 : 1.0);
        double parking = Grounds.GetParkingFactor(standing + seats + vip);
        (standing, seats, vip) = (standing * parking, seats * parking, vip * parking);

        var open = GetOpenPlaces();
        // Some take the other kind of place if theirs is sold out
        double toStanding = Math.Max(0, seats - open.Seats) * 0.5, toSeats = Math.Max(0, standing - open.Standing) * 0.3;
        int soldStanding = (int)Math.Min(open.Standing, standing + toStanding);
        int soldSeats = (int)Math.Min(open.Seats, seats + toSeats);
        int soldVip = (int)Math.Min(open.Vip, vip);
        long income = (long)soldStanding * prices.Standing + (long)soldSeats * prices.Seat + (long)soldVip * prices.Vip;
        int capacity = open.Standing + open.Seats + open.Vip;
        // Whoever has a season ticket has already paid
        if (isLeague && GetSeasonTickets() is { } tickets)
        {
            int singles = soldStanding + soldSeats + soldVip, regulars = (int)(tickets.Count * (1 - NewRegulars));
            int others = Math.Max(0, singles - regulars);
            income = singles == 0 ? 0 : (long)((double)income * others / singles);
            soldStanding = Math.Min(capacity, others + (int)(tickets.Count * RegularsPresent));
            (soldSeats, soldVip) = (0, 0);
        }
        var (sold, paying) = Fans.AddGuests(date, soldStanding + soldSeats + soldVip, capacity);
        return new MatchVisitors(sold, capacity, (long)(income * paying),
            GetWeatherText(date, isRainy, random), isTopMatch, Grounds.GetCars(sold), Grounds.GetSpaces());
    }

    public void ChangeFanMood(double percent) => _stadium.FanMood = Math.Clamp(_stadium.FanMood + percent, -MaxFanMood, MaxFanMood);

    /// <summary>Visitors and places for the match of another club, only a guess.</summary>
    public static (int Visitors, int Capacity) Guess(Team home, DateTime date)
    {
        var stadium = Create(home, date.Year);
        double noise = 0.9 + new Random(date.DayOfYear * 1009 + home.Id).NextDouble() * 0.2;
        return ((int)Math.Min(stadium.Capacity, FanBase.GetVisitors(home) * noise), stadium.Capacity);
    }

    public ClubTie? GetTie(Team opponent) => _season.Ties.Get(_team, opponent);

    /// <summary>The fans do not forget a derby or a match against the rival so soon.</summary>
    public void JudgeMatch(Team opponent, int goals, int against)
    {
        if (GetTie(opponent)?.IsHeated == true && goals != against) ChangeFanMood(goals > against ? DerbyMood : -DerbyMood);
    }

    /// <summary>A derby or another big match, one of the strongest clubs of the own league or a cup opponent of that class, later also the top of the table.</summary>
    public bool IsTopMatch(Team opponent, bool isLeague)
    {
        if (GetTie(opponent) is { Kind: not TieKind.Friend }) return true;
        var levels = _team.League.Teams.Where(t => t.Id != _team.Id).Select(PlayerMarket.GetLevel).OrderDescending().ToList();
        if (PlayerMarket.GetLevel(opponent) >= levels[Math.Min(TopClubs, levels.Count) - 1]) return true;
        if (!isLeague) return false;
        var entry = _team.League.Table.GetSortedEntries().Take(TopClubs).FirstOrDefault(e => e.Team.Id == opponent.Id);
        return entry?.Played >= TableCountsAfter;
    }

    /// <summary>The next top matches at home, as far as the opponents are known.</summary>
    public List<(DateTime Date, Team Opponent)> GetNextTopMatches(DateTime today, int count) =>
        GetHomeMatches(today, today.AddYears(1)).Where(m => !m.IsNeutral && IsTopMatch(m.Opponent, m.IsLeague))
            .OrderBy(m => m.Date).Take(count).Select(m => (m.Date, m.Opponent)).ToList();

    // Usual degrees at noon, January to December
    private static readonly int[] Temperatures = [2, 4, 8, 13, 17, 21, 23, 23, 18, 13, 7, 3];
    private const int MaxTemperatureChange = 8;

    /// <summary>Only for the eye, the visitors depend on rain and season.</summary>
    private static string GetWeatherText(DateTime date, bool isRainy, Random random)
    {
        // Two rolls make extreme days rare
        double change = (random.NextDouble() + random.NextDouble() - 1) * MaxTemperatureChange;
        int degrees = (int)Math.Round(Temperatures[date.Month - 1] + change - (isRainy && date.Month is >= 4 and <= 10 ? 3 : 0));
        string sky = !isRainy ? Tr.T("dry") : degrees <= 0 ? Tr.T("snow") : Tr.T("rain");
        return $"{sky}, {degrees} °C";
    }

    private double GetWeatherFactor(bool isRainy, bool isCold)
    {
        if (_stadium.Has(StadiumFeature.RetractableRoof)) return 1.0;
        double all = Math.Max(1, _stadium.Capacity);
        double covered = _stadium.Stands.Where(s => s.IsCovered).Sum(s => s.Capacity) / all;
        double heated = _stadium.Stands.Where(s => s.HasHeaters).Sum(s => s.Capacity) / all;
        return 1.0 - (isRainy ? RainLoss * (1 - covered) : 0) - (isCold ? ColdLoss * (1 - heated) : 0);
    }

    private (int Standing, int Seats, int Vip) GetOpenPlaces()
    {
        int standing = 0, seats = 0, vip = 0;
        foreach (var stand in _stadium.Stands)
        {
            int divisor = _stadium.Projects.Any(p => p.Location == stand.Location && p.ClosesStand) ? 2 : 1;
            standing += stand.Standing / divisor;
            seats += stand.Seats / divisor;
            vip += stand.Vip / divisor;
        }
        return (standing, seats, vip);
    }

    /// <summary>1 = usual danger of injuries in a home match, up to 2 on a very bad pitch.</summary>
    public double GetInjuryFactor() => 1.0 + Math.Max(0, 80 - _stadium.Pitch) / 80;

    // --- Construction ---

    /// <summary>Smaller clubs build simpler and cheaper.</summary>
    public double GetCostLevel() => Math.Clamp(GetUsualPrice(_team) / 20, 0.3, 1.6);

    /// <summary>Places without those that have always been empty in a stadium that is too big. They cost nothing and nobody parks there.</summary>
    public double GetUsedCapacity()
    {
        double empty = Math.Max(0, _stadium.StartCapacity - Math.Max(MinCapacity, GetUsualVisitors() / UsualFill));
        return Math.Max(MinCapacity, _stadium.Capacity - empty);
    }

    private double GetFeatureBase() => (3000 + GetUsedCapacity()) * GetCostLevel();

    public long GetPlacesCost(Stand stand, int standing, int seats, int vip)
    {
        double extras = (stand.IsCovered ? RoofCost : 0) + (stand.HasHeaters ? HeaterCost : 0);
        return PlayerMarket.Round((standing * (400 + extras) + seats * (900 + extras) + vip * (6000 + extras)) * GetCostLevel());
    }

    private const double RoofCost = 250;
    private const double HeaterCost = 60;
    // Two standing places give one seat
    public const int StandingPerSeat = 2;

    public long GetSeatingCost(Stand stand) => PlayerMarket.Round(stand.Standing / StandingPerSeat * 500 * GetCostLevel());
    public long GetRoofCost(Stand stand) => PlayerMarket.Round(stand.Capacity * RoofCost * GetCostLevel());
    public long GetHeaterCost(Stand stand) => PlayerMarket.Round(stand.Capacity * HeaterCost * GetCostLevel());
    public long GetTurfCost() => PlayerMarket.Round(GetFeatureBase() * 4);

    public long GetCost(StadiumFeature feature) => PlayerMarket.Round(GetFeatureBase() * feature switch
    {
        StadiumFeature.UndersoilHeating => 40,
        StadiumFeature.Floodlights      => 35,
        StadiumFeature.VideoWall        => 45,
        StadiumFeature.FanShop          => 80,
        StadiumFeature.Catering         => 110,
        StadiumFeature.VipLounges       => 60,
        StadiumFeature.Parking          => 80,
        StadiumFeature.Museum           => 40,
        StadiumFeature.HybridTurf       => 25,
        StadiumFeature.RetractablePitch => 180,
        _                               => 150
    });

    public static int GetWeeks(StadiumFeature feature) => feature switch
    {
        StadiumFeature.RetractablePitch or StadiumFeature.RetractableRoof => 24,
        StadiumFeature.VipLounges or StadiumFeature.Parking or StadiumFeature.Museum => 10,
        StadiumFeature.HybridTurf => 2,
        _ => 5
    };

    public static int GetPlacesWeeks(int places) => Math.Min(30, 4 + places / 800);

    /// <summary>Running costs per season.</summary>
    public long GetUpkeep() => PlayerMarket.Round(_stadium.Features.Sum(GetCost) * UpkeepShare
        + _stadium.Stands.Where(s => s.HasHeaters).Sum(GetHeaterCost) * 0.1);

    public string BuildPlaces(Stand stand, int standing, int seats, int vip, DateTime today)
    {
        if (standing < 0 || seats < 0 || vip < 0 || standing + seats + vip == 0) return Tr.T("How many places do you want to build?");
        int max = GetMaxCapacity(stand.Location);
        if (stand.Capacity + standing + seats + vip > max) return Tr.F($"There is only room for {max:N0} places here.");
        return Start(new StadiumProject
        {
            Kind = StadiumProjectKind.Places, Location = stand.Location, Standing = standing, Seats = seats, Vip = vip,
            Cost = GetPlacesCost(stand, standing, seats, vip)
        }, GetPlacesWeeks(standing + seats + vip), today);
    }

    public string ConvertToSeats(Stand stand, DateTime today) => stand.Standing < StandingPerSeat
        ? Tr.T("There are no standing places here.")
        : Start(new StadiumProject
        {
            Kind = StadiumProjectKind.Seating, Location = stand.Location, Standing = -stand.Standing,
            Seats = stand.Standing / StandingPerSeat, Cost = GetSeatingCost(stand)
        }, GetPlacesWeeks(stand.Standing / StandingPerSeat), today);

    public string BuildRoof(Stand stand, DateTime today) => stand.IsCovered || stand.Capacity == 0
        ? Tr.T("There is nothing to cover here.")
        : Start(new StadiumProject { Kind = StadiumProjectKind.Roof, Location = stand.Location, Cost = GetRoofCost(stand) }, 6, today);

    /// <summary>The heaters hang under the roof.</summary>
    public string BuildHeaters(Stand stand, DateTime today) => stand.HasHeaters || !stand.IsCovered
        ? Tr.T("Only a covered stand can get heaters.")
        : Start(new StadiumProject { Kind = StadiumProjectKind.Heaters, Location = stand.Location, Cost = GetHeaterCost(stand) }, 2, today);

    public string BuildFeature(StadiumFeature feature, DateTime today)
    {
        if (_stadium.Has(feature) || _stadium.Projects.Any(p => p.Feature == feature)) return Tr.T("You already have this.");
        if (feature == StadiumFeature.RetractableRoof && _stadium.Stands.Any(s => s.Capacity > 0 && !s.IsCovered))
            return Tr.T("All stands have to be covered first.");
        return Start(new StadiumProject { Kind = StadiumProjectKind.Feature, Feature = feature, Cost = GetCost(feature) }, GetWeeks(feature), today);
    }

    public string RenewTurf(DateTime today) => _stadium.Projects.Any(p => p.Kind == StadiumProjectKind.Turf)
        ? Tr.T("The new turf is already ordered.")
        : Start(new StadiumProject { Kind = StadiumProjectKind.Turf, Cost = GetTurfCost() }, 1, today);

    /// <summary>Returns the reason if it is not possible, otherwise an empty text.</summary>
    private string Start(StadiumProject project, int weeks, DateTime today)
    {
        if (project.Location != null && _stadium.Projects.Any(p => p.Location == project.Location))
            return Tr.T("The builders are still working on this stand.");
        if (project.Cost > _team.TransferBudgetEur) return Tr.T("You do not have that much money.");
        project.End = today.Date.AddDays(weeks * 7);
        _season.Finances.Book(_team, FinanceCategory.Construction, -project.Cost);
        _stadium.Projects.Add(project);
        return "";
    }

    private void Finish(StadiumProject project, DateTime date)
    {
        _stadium.Projects.Remove(project);
        var stand = _stadium.Stands.FirstOrDefault(s => s.Location == project.Location);
        switch (project.Kind)
        {
            case StadiumProjectKind.Places:
            case StadiumProjectKind.Seating:
                stand!.Standing += project.Standing;
                stand.Seats += project.Seats;
                stand.Vip += project.Vip;
                break;
            case StadiumProjectKind.Roof:
                stand!.IsCovered = true;
                break;
            case StadiumProjectKind.Heaters:
                stand!.HasHeaters = true;
                break;
            case StadiumProjectKind.Feature:
                _stadium.Features.Add(project.Feature!.Value);
                break;
            case StadiumProjectKind.Turf:
                _stadium.Pitch = 100;
                break;
        }
        _stadium.AddNews(date, Tr.F($"Finished: {GetName(project)}"));
    }

    public static string GetName(StadiumProject project) => project.Kind switch
    {
        StadiumProjectKind.Places  => Tr.F($"{Tr.Name(project.Location)}: {project.Standing + project.Seats + project.Vip:N0} new places"),
        StadiumProjectKind.Seating => Tr.F($"{Tr.Name(project.Location)}: {project.Seats:N0} seats instead of standing places"),
        StadiumProjectKind.Roof    => Tr.F($"{Tr.Name(project.Location)}: roof"),
        StadiumProjectKind.Heaters => Tr.F($"{Tr.Name(project.Location)}: radiant heaters"),
        StadiumProjectKind.Turf    => Tr.T("New turf"),
        _                          => GetName(project.Feature!.Value)
    };

    public static string GetName(StadiumFeature feature) => feature switch
    {
        StadiumFeature.UndersoilHeating => Tr.T("Undersoil heating"),
        StadiumFeature.VideoWall        => Tr.T("Video wall"),
        StadiumFeature.FanShop          => Tr.T("Fan shop"),
        StadiumFeature.VipLounges       => Tr.T("VIP lounges"),
        StadiumFeature.Parking          => Tr.T("Railway station"),
        StadiumFeature.HybridTurf       => Tr.T("Hybrid turf"),
        StadiumFeature.RetractablePitch => Tr.T("Retractable pitch"),
        StadiumFeature.RetractableRoof  => Tr.T("Retractable roof"),
        _                               => Tr.Name(feature)
    };

    public static string GetEffect(StadiumFeature feature) => feature switch
    {
        StadiumFeature.UndersoilHeating => Tr.T("The pitch suffers less in the winter"),
        StadiumFeature.Floodlights      => Tr.T("More visitors at cup matches in the evening"),
        StadiumFeature.VideoWall        => Tr.T("A few more visitors, boards are worth 10 % more"),
        StadiumFeature.FanShop          => Tr.T("Sales to every visitor"),
        StadiumFeature.Catering         => Tr.T("Sales to every visitor"),
        StadiumFeature.VipLounges       => Tr.T("40 % more VIP guests, if there are places"),
        StadiumFeature.Parking          => Tr.T("6 % more visitors, fewer of them by car"),
        StadiumFeature.Museum           => Tr.T("Income all year round"),
        StadiumFeature.HybridTurf       => Tr.T("A match damages the pitch only half as much"),
        StadiumFeature.RetractablePitch => Tr.T("Grows outside, concerts do no harm to the pitch"),
        _                               => Tr.T("Bad weather keeps nobody away, concerts in the winter")
    };

    // --- Season tickets ---

    public static readonly int[] SeasonTicketDiscounts = [0, 10, 20, 30];
    private const int SeasonTicketMonth = 7, SeasonTicketDay = 15;
    // Share of the usual visitors who buy one: without a discount and more for every percent
    private const double SeasonTicketShare = 0.3, SeasonTicketSharePerPercent = 0.01;
    private const double MaxSeasonTicketShare = 0.6;
    // Part of them who would have come less often
    private const double NewRegulars = 0.15;
    private const double RegularsPresent = 0.95;

    /// <summary>Season tickets of the running season, null if none are sold.</summary>
    public SeasonTickets? GetSeasonTickets() => _stadium.SeasonTickets is { } tickets && tickets.Year == _season.Year ? tickets : null;

    /// <summary>What would be sold with the present prices.</summary>
    public SeasonTickets GetSeasonTicketPlan()
    {
        int discount = _stadium.SeasonTicketDiscount;
        if (discount == 0) return new SeasonTickets(_season.Year, 0, 0);
        double GetAverage(TicketPrices p)
        {
            var mix = GetMix();
            return p.Standing * mix.Standing + p.Seat * mix.Seats + p.Vip * mix.Vip;
        }
        double price = GetAverage(GetPrices());
        double interest = GetUsualVisitors() * Math.Pow(Math.Max(1, price) / GetAverage(GetUsualPrices()), -PriceElasticity);
        int count = (int)Math.Min(interest * (SeasonTicketShare + discount * SeasonTicketSharePerPercent), _stadium.Capacity * MaxSeasonTicketShare);
        int matches = _season.Get(_team.League).Fixtures.Sum(d => d.Count(m => m.Home.Id == _team.Id));
        return new SeasonTickets(_season.Year, count, PlayerMarket.Round(count * price * matches * (1 - discount / 100.0)));
    }

    /// <summary>Once in the summer. Not in a season that is already running, as in older saves.</summary>
    private void SellSeasonTickets(DateTime day)
    {
        if (_stadium.SeasonTickets?.Year == _season.Year || day < new DateTime(_season.Year, SeasonTicketMonth, SeasonTicketDay)) return;
        var league = _season.Get(_team.League);
        if (league.Dates.Count > 0 && league.Dates.Min().Date <= day) return;
        var tickets = _stadium.SeasonTickets = GetSeasonTicketPlan();
        if (tickets.Count == 0) return;
        _season.Finances.Book(_team, FinanceCategory.Tickets, tickets.Income);
        _stadium.AddNews(day, Tr.F($"{tickets.Count:N0} season tickets sold for {tickets.Income:N0} euros."));
    }

    // --- Sponsors ---

    private const double LeagueAttention = 0.35;
    // The contracts have a clause for another league. More for more attention, but not in full
    private const double LeagueClause = 0.7;
    private const double MinLeagueFactor = 0.4, MaxLeagueFactor = 3.0;

    /// <summary>After a promotion or relegation all running contracts pay more or less. Returns the news, null if nothing changes.</summary>
    public string? ChangeLeague(League from, League to)
    {
        // Contracts that end now are not affected
        var contracts = _stadium.Sponsors.Where(s => s.Until > _season.Year + 1).ToList();
        if (from.Id == to.Id || from.Tier == to.Tier || contracts.Count == 0) return null;
        double GetLevel(League league) => Math.Max(1, league.Teams.Where(t => t.Id != _team.Id).Select(PlayerMarket.GetLevel).DefaultIfEmpty(1).Average());
        double factor = Math.Clamp(Math.Pow(GetLevel(to) / GetLevel(from), LeagueClause), MinLeagueFactor, MaxLeagueFactor);
        // Never less after a promotion and never more after a relegation
        factor = to.Tier < from.Tier ? Math.Max(1, factor) : Math.Min(1, factor);
        long before = contracts.Sum(s => s.PerSeason);
        long Change(long amount) => amount == 0 ? 0 : PlayerMarket.Round(amount * factor);
        foreach (var s in contracts)
        {
            s.SetTerms(new SponsorTerms
            {
                PerSeason = Change(s.PerSeason), WinBonus = Change(s.WinBonus), CrowdBonus = Change(s.CrowdBonus),
                RoundBonus = Change(s.RoundBonus), CupBonus = Change(s.CupBonus), TitleBonus = Change(s.TitleBonus)
            });
        }
        long after = contracts.Sum(s => s.PerSeason);
        return to.Tier < from.Tier
            ? Tr.F($"The sponsors pay more in the higher league: {after:N0} instead of {before:N0} euros per season.")
            : Tr.F($"The sponsors pay less in the lower league: {after:N0} instead of {before:N0} euros per season.");
    }

    private static double GetSponsorValue(Team team, ClubStadium stadium, SponsorSlot slot)
    {
        // A small club is worth more to a sponsor in a big league, a big club is worth the same everywhere
        double own = PlayerMarket.GetLevel(team), league = team.League.Teams.Average(PlayerMarket.GetLevel);
        double value = (own < league ? own + (league - own) * LeagueAttention : own) * ClubFinances.Sponsors;
        double usualCapacity = GetUsualCapacity(team, stadium);
        return slot switch
        {
            SponsorSlot.Shirt    => value * 0.55,
            SponsorSlot.Supplier => value * 0.12,
            SponsorSlot.Stands   => value * 0.11 * Math.Clamp(stadium.Capacity / usualCapacity, 0.8, 1.3),
            // More people see the boards in a bigger stadium
            SponsorSlot.Boards => value * 0.22 * Math.Clamp(stadium.Capacity / usualCapacity, 0.8, 1.3)
                                        * (stadium.Has(StadiumFeature.VideoWall) ? 1.1 : 1.0),
            _                  => value * 0.15
        };
    }

    /// <summary>Old contracts end and new sponsors make their offers. Does nothing if that has already happened.</summary>
    public void StartSeason(Random random)
    {
        // Also for offers of older saves that want more boards than there are
        FitBoardOffers();
        if (_stadium.SeasonYear == _season.Year) return;
        _stadium.SeasonYear = _season.Year;
        (_stadium.PaidWins, _stadium.PaidRounds, _stadium.PaidCups, _stadium.IsTitlePaid) = (0, 0, 0, false);
        _stadium.MatchTickets.Clear();
        _stadium.Pitch = Math.Min(100, _stadium.Pitch + 40);
        _stadium.Sponsors.RemoveAll(s => s.Until <= _season.Year);
        _stadium.SponsorOffers.Clear();
        foreach (var slot in Enum.GetValues<SponsorSlot>())
            if (slot == SponsorSlot.Boards ? FreeBoards > 0 : _stadium.Sponsors.All(s => s.Slot != slot)) AddOffers(slot, random);
        if (_stadium.Sponsors.All(s => s.Slot != SponsorSlot.StadiumName)) _stadium.Name = GetUsualName(_team);
    }

    /// <summary>Boards around the pitch. A small ground has fewer, a video wall brings two more.</summary>
    public int BoardPlaces => GetBoardPlaces(_stadium);

    private static int GetBoardPlaces(ClubStadium stadium) =>
        (stadium.Capacity < 5_000 ? 6 : stadium.Capacity < 20_000 ? 8 : 10) + (stadium.Has(StadiumFeature.VideoWall) ? 2 : 0);

    public int FreeBoards => Math.Max(0, BoardPlaces - _stadium.Sponsors.Where(s => s.Slot == SponsorSlot.Boards).Sum(s => s.Boards == 0 ? BoardPlaces : s.Boards));

    /// <summary>False if there are not enough free boards for this sponsor.</summary>
    public bool CanSign(SponsorContract offer) => _stadium.SponsorOffers.Contains(offer) && (offer.Slot != SponsorSlot.Boards || offer.Boards <= FreeBoards);

    // Share of the money for: safe, wins, visitors, cup rounds, cup, championship. And the years
    private static readonly (double Fixed, double Wins, double Crowd, double Rounds, double Cup, double Title, int Years)[] SponsorKinds =
        [(1.0, 0, 0, 0, 0, 0, 1), (0.75, 0.32, 0, 0, 0, 0, 2), (0.94, 0, 0, 0, 0, 0, 3), (0.70, 0.12, 0.12, 0.07, 0.03, 0.05, 2)];
    private const int MaxBoardOffers = 8;
    private const int MaxBoardsPerSponsor = 3;

    private void AddOffers(SponsorSlot slot, Random random)
    {
        var names = new Queue<string>(SponsorNames.Where(n => _stadium.Sponsors.All(s => s.Name != n) && _stadium.SponsorOffers.All(s => s.Name != n))
            .OrderBy(_ => random.Next()));
        double value = GetSponsorValue(_team, _stadium, slot);
        var (goal, matches) = GetCrowdGoal();
        if (slot != SponsorSlot.Boards)
        {
            foreach (var kind in SponsorKinds.Take(names.Count)) _stadium.SponsorOffers.Add(CreateOffer(slot, names.Dequeue(), value, kind, goal, matches, random));
            return;
        }
        // More of them than places, so there is something to choose. At least enough for all places
        int free = FreeBoards, asked = 0;
        for (int i = 0; (i < MaxBoardOffers || asked < free) && asked < free * 1.7 && names.Count > 0; i++)
        {
            int boards = Math.Min(free, random.Next(1, MaxBoardsPerSponsor + 1));
            var offer = CreateOffer(slot, names.Dequeue(), value * boards / BoardPlaces, SponsorKinds[random.Next(SponsorKinds.Length)], goal, matches, random);
            offer.Boards = boards;
            asked += boards;
            _stadium.SponsorOffers.Add(offer);
        }
    }

    private SponsorContract CreateOffer(SponsorSlot slot, string name, double value,
        (double Fixed, double Wins, double Crowd, double Rounds, double Cup, double Title, int Years) kind, int goal, double matches, Random random)
    {
        double mood = 0.93 + random.NextDouble() * 0.14;
        value *= mood;
        // For a small club the cup is only a dream, but it costs the sponsor nothing
        long Get(double share, double count) => share == 0 ? 0 : PlayerMarket.Round(Math.Min(value, value * share / count));
        var offer = new SponsorContract
        {
            Slot = slot, Name = name, CrowdGoal = goal, CrowdMatches = matches, Until = _season.Year + kind.Years, Patience = DealTalk.GetPatience(random),
            PerSeason = PlayerMarket.Round(value * kind.Fixed), WinBonus = Get(kind.Wins, GetUsualWins()), CrowdBonus = goal == 0 ? 0 : Get(kind.Crowd, matches),
            RoundBonus = Get(kind.Rounds, GetUsualRounds()), CupBonus = Get(kind.Cup, GetCupChance()), TitleBonus = Get(kind.Title, GetTitleChance())
        };
        // Every sponsor can pay a bit more than in the first offer
        offer.Limit = (long)(GetWorth(offer) / GetYearsFactor(kind.Years) * (1.03 + random.NextDouble() * 0.12));
        return offer;
    }

    /// <summary>A number of visitors that about half of the home matches reach, and how many these are.</summary>
    private (int Goal, double Matches) GetCrowdGoal()
    {
        var visitors = GetHomeMatches(new DateTime(_season.Year, 6, 30), new DateTime(_season.Year + 1, 6, 30)).Where(m => m.IsLeague)
            .Select(m => GetVisitors(m.Date, m.Opponent, true).Visitors).Order().ToList();
        if (visitors.Count == 0) return (0, 0);
        int step = visitors[^1] < 5_000 ? 100 : visitors[^1] < 20_000 ? 500 : 1_000;
        int goal = Math.Max(step, visitors[visitors.Count / 2] / step * step);
        return (goal, Math.Max(1, visitors.Count(v => v >= goal)));
    }

    /// <summary>Who wanted more boards than are left takes the last ones, for the same money per board. Nobody stays if all are sold.</summary>
    private void FitBoardOffers()
    {
        int free = FreeBoards;
        if (free == 0) _stadium.SponsorOffers.RemoveAll(o => o.Slot == SponsorSlot.Boards);
        foreach (var offer in _stadium.SponsorOffers.Where(o => o.Slot == SponsorSlot.Boards && o.Boards > free))
        {
            double share = free / (double)offer.Boards;
            SponsorTerms Scale(SponsorTerms terms) => new()
            {
                PerSeason = PlayerMarket.Round(terms.PerSeason * share), WinBonus = PlayerMarket.Round(terms.WinBonus * share),
                CrowdBonus = PlayerMarket.Round(terms.CrowdBonus * share), RoundBonus = PlayerMarket.Round(terms.RoundBonus * share),
                CupBonus = PlayerMarket.Round(terms.CupBonus * share), TitleBonus = PlayerMarket.Round(terms.TitleBonus * share)
            };
            offer.SetTerms(Scale(offer));
            if (offer.Demanded != null) offer.Demanded = Scale(offer.Demanded);
            (offer.Limit, offer.Boards) = ((long)(offer.Limit * share), free);
        }
    }

    public void Sign(SponsorContract offer)
    {
        if (!CanSign(offer)) return;
        if (offer.Slot == SponsorSlot.Boards) _stadium.SponsorOffers.Remove(offer);
        else _stadium.SponsorOffers.RemoveAll(o => o.Slot == offer.Slot);
        _stadium.Sponsors.Add(offer);
        if (offer.Slot == SponsorSlot.Boards) FitBoardOffers();
        if (offer.Slot == SponsorSlot.StadiumName) _stadium.Name = Tr.F($"{offer.Name} Arena");
        // Whoever signs in the summer pays for the whole season, wins count from now on
        var start = new DateTime(_season.Year, 7, 1);
        var booked = _season.Finances.BookedUntil.Date;
        if (booked > start && booked <= new DateTime(_season.Year, 8, 31))
            _season.Finances.Book(_team, FinanceCategory.Sponsors, offer.PerSeason * (booked - start).Days / 365.0);
    }

    /// <summary>About 40 % of the matches are won.</summary>
    public double GetUsualWins() => Math.Max(1, (_team.League.Teams.Count - 1) * (_team.League.Rules?.RoundsPerSeason ?? 2) * 0.4);

    /// <summary>Chance of the first place, by the strength of the club in its league.</summary>
    private double GetTitleChance()
    {
        double Square(Team team) => Math.Pow(PlayerMarket.GetLevel(team), 2);
        return Math.Clamp(Square(_team) / Math.Max(1, _team.League.Teams.Sum(Square)), 0.03, 0.6);
    }

    // Many cups are decided by one bad day
    private double GetCupChance() => Math.Max(0.02, GetTitleChance() * 0.6 / Math.Pow(5, _team.League.Tier - 1));

    /// <summary>Rounds that a club like this one usually wins in the cups.</summary>
    private double GetUsualRounds()
    {
        double level = PlayerMarket.GetLevel(_team);
        double place = _team.League.Teams.Count(t => PlayerMarket.GetLevel(t) < level) / (double)Math.Max(1, _team.League.Teams.Count - 1);
        double chance = (0.35 + 0.35 * place) * Math.Pow(0.75, _team.League.Tier - 1);
        return Math.Max(0.2, chance / (1 - chance));
    }

    private static double GetYearsFactor(int years) => 1 - (years - 1) * 0.025;

    /// <summary>Money of a season with the usual success of this club.</summary>
    public double GetWorth(SponsorContract contract) => GetWorth(contract, contract.CrowdMatches);

    public double GetWorth(SponsorTerms terms, double crowdMatches) => terms.PerSeason + terms.WinBonus * GetUsualWins() + terms.CrowdBonus * crowdMatches
        + terms.RoundBonus * GetUsualRounds() + terms.CupBonus * GetCupChance() + terms.TitleBonus * GetTitleChance();

    // A very good season must not cost the sponsor more than this part of the limit, or a bit more than in the present offer
    private const double MaxRisk = 3;

    private double GetMost(SponsorTerms terms) => terms.PerSeason + terms.WinBonus * GetUsualWins() / 0.4 + terms.CrowdBonus * GetUsualWins() / 0.8
        + terms.RoundBonus * 6.0 + terms.CupBonus + terms.TitleBonus;

    /// <summary>
    /// The player demands other terms. The sponsor takes them, comes a bit closer or leaves. Nothing is signed here, so the player
    /// can talk with everybody first. For a longer contract the sponsor pays a bit less per season, because the price cannot rise with the club.
    /// </summary>
    public (DealAnswer Answer, string Text) Negotiate(SponsorContract offer, SponsorTerms demand, int years)
    {
        if (!_stadium.SponsorOffers.Contains(offer)) return (DealAnswer.Left, "");
        years = Math.Clamp(years, 1, MaxSponsorYears);
        // Also for offers from older saves
        if (offer.Limit <= 0) offer.Limit = (long)(GetWorth(offer) * 1.08);
        double limit = offer.Limit * GetYearsFactor(years), asked = GetWorth(demand, offer.CrowdMatches), present = GetWorth(offer);
        // Other years are a new offer, also for less money
        if (_season.Year + years != offer.Until) present = Math.Min(present, limit * 0.97);
        var (answer, target, patience) = DealTalk.Demand(asked, present, limit, offer.Patience, GetMost(demand) > Math.Max(limit * MaxRisk, GetMost(offer) * 1.15));
        (offer.Patience, offer.Demanded, offer.DemandedYears) = (patience, demand.CopyTerms(), years);
        switch (answer)
        {
            case DealAnswer.Agreed:
                offer.SetTerms(demand);
                offer.Until = _season.Year + years;
                return (answer, patience <= DealTalk.LastWord ? Tr.F($"{offer.Name}: Agreed. But that is all we can do.") : Tr.F($"{offer.Name}: Agreed, we can sign that."));
            case DealAnswer.LastWord:
                return (answer, Tr.F($"{offer.Name}: You have our last word. Take it or leave it."));
            case DealAnswer.Left:
                _stadium.SponsorOffers.Remove(offer);
                return (answer, Tr.F($"{offer.Name} stands up and leaves. This sponsor is gone."));
        }
        // In the way the player wants it, only with less money
        double factor = target / Math.Max(1, asked);
        long Scale(long amount) => PlayerMarket.Round(amount * factor);
        offer.SetTerms(new SponsorTerms
        {
            PerSeason = Scale(demand.PerSeason), WinBonus = Scale(demand.WinBonus), CrowdBonus = Scale(demand.CrowdBonus),
            RoundBonus = Scale(demand.RoundBonus), CupBonus = Scale(demand.CupBonus), TitleBonus = Scale(demand.TitleBonus)
        });
        offer.Until = _season.Year + years;
        return (answer, patience <= DealTalk.LastWord ? Tr.F($"{offer.Name}: This is our last word.") : asked > limit * 1.3
            ? Tr.F($"{offer.Name}: That is far too much. But we have a new offer.") : Tr.F($"{offer.Name}: That is too much. But we have a new offer."));
    }

    // --- Booking ---

    // Shown after the match, so exactly this amount has to be booked
    private MatchMoney? _lastMatch;

    /// <summary>Money of the home match that has just ended.</summary>
    public MatchMoney CloseMatch(DateTime date, Team opponent, bool isLeague, bool isNeutral) =>
        _lastMatch = GetMatchMoney(date, opponent, isLeague, isNeutral);

    private MatchMoney GetMatchMoney(DateTime date, Team opponent, bool isLeague, bool isNeutral)
    {
        if (isNeutral) return new MatchMoney(date.Date, null, GetUsualIncome(_team), 0, 0);
        var visitors = GetVisitors(date, opponent, isLeague);
        double usualTickets = visitors.Visitors * GetUsualPrice(), shop = Shop.GetProfit(date, opponent, usualTickets);
        double sales = shop + (_stadium.Has(StadiumFeature.Catering) ? usualTickets * CateringSales : 0);
        return new MatchMoney(date.Date, visitors, visitors.Income, sales, Grounds.GetMatchIncome(visitors), shop);
    }

    /// <summary>Books the days after from up to until: matches, sales, sponsors, upkeep, concerts and construction.</summary>
    public void Book(DateTime from, DateTime until)
    {
        var finances = _season.Finances;
        var matches = GetHomeMatches(from, until);
        var awayDates = GetAwayDates(from, until);
        double usualIncome = GetUsualIncome(_team), grounds = 0;

        for (var day = from.Date.AddDays(1); day <= until.Date; day = day.AddDays(1))
        {
            foreach (var project in _stadium.Projects.Where(p => p.End.Date <= day).ToList()) Finish(project, day);
            if (day >= new DateTime(_season.Year, AutoSignMonth, AutoSignDay)) SignMissingSponsors(day);
            SellSeasonTickets(day);
            foreach (var sponsor in _stadium.Sponsors) finances.Book(_team, FinanceCategory.Sponsors, sponsor.PerSeason / 365.0);
            RecoverPitch(day);
            _stadium.FanMood = Math.Abs(_stadium.FanMood) < 0.1 ? 0 : _stadium.FanMood * FanMoodPerDay;
            grounds += Grounds.RunDay(day, Random.Shared);
            Bank.RunDay(day, Random.Shared);
            Fans.RunDay(day, awayDates.Contains(day));
            Partners.RunDay(day);
            House.Book(day);

            foreach (var match in matches.Where(m => m.Date.Date == day))
            {
                var money = _lastMatch?.Date == day ? _lastMatch : GetMatchMoney(match.Date, match.Opponent, match.IsLeague, match.IsNeutral);
                finances.Book(_team, FinanceCategory.Tickets, money.Tickets);
                if (money.Visitors is not { } visitors) continue;
                if (match.IsLeague && GetCrowdBonus(visitors) is > 0 and var crowdBonus) finances.Book(_team, FinanceCategory.Sponsors, crowdBonus);
                if (money.Sales > 0) finances.Book(_team, FinanceCategory.Sales, money.Sales);
                grounds += money.Around;
                _stadium.AddMatch(new StadiumMatch(match.Date, match.Opponent.Id, visitors.Visitors, visitors.Capacity,
                    visitors.Income + (long)(money.Sales + money.Around), visitors.Weather, visitors.IsTopMatch, visitors.Cars, visitors.Spaces));
                DamagePitch(day);
                Fans.CloseMatch(day);
                Grounds.CloseMatch(day, Random.Shared);
                Shop.CloseMatch(day, money.Shop);
            }
            foreach (var show in _stadium.Events.Where(e => e.Date.Date <= day).ToList()) Hold(show, day);
            UpdateRequests(day, Random.Shared);
        }
        PostponeEvents(until);
        Company.RunDays((until.Date - from.Date).Days);
        Staff.RunDays((until.Date - from.Date).Days);
        finances.Book(_team, FinanceCategory.Grounds, grounds);

        double share = (until.Date - from.Date).Days / 365.0;
        finances.Book(_team, FinanceCategory.Operation, -GetUpkeep() * share);
        if (_stadium.Has(StadiumFeature.Museum)) finances.Book(_team, FinanceCategory.Sales, usualIncome * MuseumIncome * share);
        PayBonuses();
    }

    /// <summary>Expected amounts for these days with the present stadium, prices and sponsors.</summary>
    public List<(FinanceCategory Category, double Amount)> Forecast(DateTime from, DateTime until, double? place = null)
    {
        double usualIncome = GetUsualIncome(_team), usualPrice = GetUsualPrice();
        double share = Math.Max(0, (until.Date - from.Date).Days) / 365.0, tickets = 0, sales = 0, grounds = Grounds.Forecast(from, until);
        foreach (var match in GetHomeMatches(from, until))
        {
            var visitors = match.IsNeutral ? null : GetVisitors(match.Date, match.Opponent, match.IsLeague, place);
            tickets += visitors?.Income ?? usualIncome;
            if (visitors != null)
            {
                double usualTickets = visitors.Visitors * usualPrice;
                sales += Shop.GetProfit(match.Date, match.Opponent, usualTickets) + (_stadium.Has(StadiumFeature.Catering) ? usualTickets * CateringSales : 0);
            }
            if (visitors != null) grounds += Grounds.GetMatchIncome(visitors);
        }
        if (_stadium.Has(StadiumFeature.Museum)) sales += usualIncome * MuseumIncome * share;
        sales += _stadium.Events.Where(e => e.Date.Date <= until.Date).Sum(e => e.Fee);
        // About 40 % of the matches are won
        double wins = _season.Get(_team.League).Dates.Count(d => d.Date > from.Date && d.Date <= until.Date) * 0.4;
        return
        [
            (FinanceCategory.Tickets, tickets), (FinanceCategory.Grounds, grounds), (FinanceCategory.Sales, sales), (FinanceCategory.Operation, -GetUpkeep() * share),
            (FinanceCategory.Sponsors, _stadium.Sponsors.Sum(s => s.PerSeason * share + s.WinBonus * wins + s.CrowdBonus * s.CrowdMatches * wins / GetUsualWins())),
            (FinanceCategory.Company, Company.Forecast(from, until)),
            .. Staff.Forecast(from, until),
            (FinanceCategory.Staff, House.Forecast(from, until)),
            (FinanceCategory.Partners, Partners.Forecast(from, until)),
            (FinanceCategory.Fans, Fans.Forecast(from, until, GetAwayDates(from, until).Count)),
            .. Bank.Forecast(until)
        ];
    }

    /// <summary>Rounds and cups that the club has won so far, a match without an opponent does not count.</summary>
    private (int Rounds, int Cups) CountCups()
    {
        var cups = _season.Cups.Where(c => !c.IsSupercup).ToList();
        int rounds = cups.SelectMany(c => c.Rounds).Where(r => r is { IsLeaguePhase: false, IsDrawn: true })
            .Sum(r => Enumerable.Range(0, r.Legs[^1].Count).Count(i => r.Legs[^1][i].Involves(_team.Id) && r.GetWinner(i) == _team.Id));
        return (rounds, cups.Count(c => c.CountryCode != null && c.IsMain && c.WinnerId == _team.Id));
    }

    /// <summary>Bonuses for everything that has happened since the last time.</summary>
    private void PayBonuses()
    {
        var table = _team.League.Table.GetSortedEntries();
        int wins = table.FirstOrDefault(e => e.Team.Id == _team.Id)?.Won ?? 0;
        var (rounds, cups) = CountCups();
        bool isChampion = _season.Get(_team.League).IsFinished && table.FirstOrDefault()?.Team.Id == _team.Id;
        long bonus = _stadium.Sponsors.Sum(s => (wins - _stadium.PaidWins) * s.WinBonus + (rounds - _stadium.PaidRounds) * s.RoundBonus
            + (cups - _stadium.PaidCups) * s.CupBonus + (isChampion && !_stadium.IsTitlePaid ? s.TitleBonus : 0));
        (_stadium.PaidWins, _stadium.PaidRounds, _stadium.PaidCups) = (wins, rounds, cups);
        _stadium.IsTitlePaid |= isChampion;
        if (bonus > 0) _season.Finances.Book(_team, FinanceCategory.Sponsors, bonus);
    }

    private long GetCrowdBonus(MatchVisitors visitors) => _stadium.Sponsors.Where(s => s.CrowdGoal > 0 && visitors.Visitors >= s.CrowdGoal).Sum(s => s.CrowdBonus);

    /// <summary>What the sponsors pay for a match that has just ended. The championship is only known at the end of the season.</summary>
    public long GetSponsorBonus(bool isWon, CupFixture? cupFixture, MatchVisitors? visitors)
    {
        if (cupFixture == null) return (isWon ? _stadium.Sponsors.Sum(s => s.WinBonus) : 0) + (visitors == null ? 0 : GetCrowdBonus(visitors));
        int index = cupFixture.Round.Legs[cupFixture.Leg].IndexOf(cupFixture.Match);
        if (cupFixture.Cup.IsSupercup || !cupFixture.Round.IsDecider(cupFixture.Leg) || index < 0 || cupFixture.Round.GetWinner(index) != _team.Id) return 0;
        bool isCup = cupFixture.Round.Places == 1 && cupFixture.Cup is { CountryCode: not null, IsMain: true };
        return _stadium.Sponsors.Sum(s => s.RoundBonus + (isCup ? s.CupBonus : 0));
    }

    /// <summary>The office signs if the player does not decide. The name of the stadium is never sold like that.</summary>
    private void SignMissingSponsors(DateTime day)
    {
        foreach (var slot in Enum.GetValues<SponsorSlot>().Where(s => s is not (SponsorSlot.StadiumName or SponsorSlot.Boards)))
        {
            if (_stadium.Sponsors.Any(s => s.Slot == slot)) continue;
            var best = _stadium.SponsorOffers.Where(o => o.Slot == slot).MaxBy(o => o.PerSeason);
            if (best == null) continue;
            Sign(best);
            _stadium.AddNews(day, Tr.F($"The office has signed with {best.Name}, because the season is starting."));
        }
        var boards = new List<string>();
        while (_stadium.SponsorOffers.Where(o => o.Slot == SponsorSlot.Boards && CanSign(o)).MaxBy(o => o.PerSeason / Math.Max(1, o.Boards)) is { } offer)
        {
            Sign(offer);
            boards.Add(offer.Name);
        }
        if (boards.Count > 0) _stadium.AddNews(day, Tr.F($"The office has sold the free boards to {string.Join(", ", boards)}, because the season is starting."));
        _stadium.SponsorOffers.RemoveAll(o => o.Slot == SponsorSlot.Boards);
    }

    private List<(DateTime Date, Team Opponent, bool IsLeague, bool IsNeutral)> GetHomeMatches(DateTime from, DateTime until)
    {
        bool IsIncluded(DateTime date) => date.Date > from.Date && date.Date <= until.Date;
        var league = _season.Get(_team.League);
        var matches = league.Fixtures.SelectMany((day, index) => day.Where(m => m.Home.Id == _team.Id)
            .Select(m => (Date: league.Dates[index], Opponent: m.Away, IsLeague: true, IsNeutral: false)));
        var cups = _season.GetCupFixtures(_team).Where(f => f.Match.HomeId == _team.Id)
            .Select(f => (f.Date, Opponent: _season.GetTeam(f.Match.AwayId), IsLeague: false, f.Round.IsNeutral));
        return matches.Concat(cups).Where(m => IsIncluded(m.Item1)).ToList();
    }

    private HashSet<DateTime> GetAwayDates(DateTime from, DateTime until)
    {
        var league = _season.Get(_team.League);
        return league.Fixtures.SelectMany((day, index) => day.Where(m => m.Away.Id == _team.Id).Select(_ => league.Dates[index].Date))
            .Concat(_season.GetCupFixtures(_team).Where(f => f.Match.AwayId == _team.Id).Select(f => f.Date.Date))
            .Where(d => d > from.Date && d <= until.Date).ToHashSet();
    }

    private void RecoverPitch(DateTime day)
    {
        bool isWinter = day.Month is 11 or 12 or 1 or 2;
        double perWeek = isWinter ? _stadium.Has(StadiumFeature.UndersoilHeating) ? 2.5 : 1.0 : 3.5;
        if (_stadium.Has(StadiumFeature.RetractablePitch)) perWeek *= 2;
        _stadium.Pitch = Math.Min(100, _stadium.Pitch + perWeek / 7);
    }

    private void DamagePitch(DateTime day)
    {
        double damage = day.Month is 11 or 12 or 1 or 2 && !_stadium.Has(StadiumFeature.UndersoilHeating) ? 11 : 7;
        if (_stadium.Has(StadiumFeature.HybridTurf)) damage *= 0.5;
        _stadium.Pitch = Math.Max(0, _stadium.Pitch - damage);
    }

    // --- Events ---

    /// <summary>Old requests disappear, sometimes a new one comes.</summary>
    private void UpdateRequests(DateTime day, Random random)
    {
        foreach (var request in _stadium.EventRequests.Where(r => r.AnswerUntil.Date < day).ToList())
        {
            _stadium.EventRequests.Remove(request);
            _stadium.AddNews(day, Tr.F($"{request.Name} got no answer and goes to another stadium."));
        }

        var date = day.AddDays(random.Next(MinNotice, MaxNotice + 1));
        double perMonth = Catalog.RequestsPerMonth.ElementAtOrDefault(date.Month - 1);
        if (random.NextDouble() >= perMonth / DateTime.DaysInMonth(date.Year, date.Month)) return;
        // From April to October, with a retractable roof all year round
        if (date.Month is < 4 or > 10 && !_stadium.Has(StadiumFeature.RetractableRoof)) return;
        if (_stadium.EventRequests.Count >= MaxRequests || GetEventObstacle(date) != "") return;

        int capacity = _stadium.Capacity;
        var acts = Catalog.Acts.Where(a => a.Visitors <= capacity && a.Visitors >= capacity * MinFill
            && _stadium.EventRequests.Concat(_stadium.Events).All(e => e.Name != a.Name)).ToList();
        if (acts.Count == 0) return;
        var act = acts[random.Next(acts.Count)];
        var show = new StadiumEvent
        {
            Name = act.Name, Kind = act.Kind, Date = date, AnswerUntil = day.AddDays(DaysToAnswer),
            Visitors = Math.Min(capacity, (int)Math.Round(act.Visitors * (0.9 + random.NextDouble() * 0.2) / 10) * 10),
            Fee = PlayerMarket.Round(act.Fee * (0.85 + random.NextDouble() * 0.3)),
            PitchDamage = Math.Clamp(Catalog.Kinds.FirstOrDefault(k => k.Id == act.Kind)?.PitchDamage ?? 0, 0, 100)
        };

        if (_stadium.AllowsConcerts && _stadium.Events.All(e => Math.Abs((e.Date - date).Days) >= DaysBetweenOfficeEvents))
        {
            _stadium.Events.Add(show);
            _stadium.AddNews(day, Tr.F($"The office has accepted {show.Name} on {date:dd.MM.yyyy}."));
        }
        else
        {
            _stadium.EventRequests.Add(show);
            _stadium.AddNews(day, Tr.F($"{show.Name} would like to rent the stadium on {date:dd.MM.yyyy}."));
        }
    }

    /// <summary>Reason why there can be no event on this day, otherwise an empty text.</summary>
    private string GetEventObstacle(DateTime date, StadiumEvent? except = null)
    {
        if (GetHomeMatches(date.AddDays(-1), date.AddDays(DaysBeforeMatch)).Count > 0) return Tr.T("There is a home match at that time.");
        return _stadium.Events.Any(e => e != except && Math.Abs((e.Date.Date - date.Date).Days) < DaysBetweenEvents)
            ? Tr.T("There is another event at that time.") : "";
    }

    /// <summary>Returns the reason if it is not possible, otherwise an empty text.</summary>
    public string Accept(StadiumEvent request)
    {
        string obstacle = GetEventObstacle(request.Date);
        if (obstacle != "") return obstacle;
        _stadium.EventRequests.Remove(request);
        _stadium.Events.Add(request);
        return "";
    }

    public void Decline(StadiumEvent request) => _stadium.EventRequests.Remove(request);

    /// <summary>Damage of an event, none if the pitch is outside.</summary>
    public double GetPitchDamage(StadiumEvent show) => _stadium.Has(StadiumFeature.RetractablePitch) ? 0 : show.PitchDamage;

    /// <summary>A cup draw can bring a home match on the same day.</summary>
    private void PostponeEvents(DateTime today)
    {
        foreach (var show in _stadium.Events)
        {
            var date = show.Date;
            while (GetEventObstacle(date, show) != "") date = date.AddDays(1);
            if (date == show.Date) continue;
            show.Date = date;
            _stadium.AddNews(today, Tr.F($"{show.Name} moves to {date:dd.MM.yyyy} because of a match."));
        }
    }

    private void Hold(StadiumEvent show, DateTime day)
    {
        _stadium.Events.Remove(show);
        _season.Finances.Book(_team, FinanceCategory.Sales, show.Fee);
        _stadium.Pitch = Math.Max(0, _stadium.Pitch - GetPitchDamage(show));
        _stadium.AddNews(day, Tr.F($"{show.Name}: {show.Visitors:N0} visitors, {show.Fee:N0} euros for the club."));
    }
}
