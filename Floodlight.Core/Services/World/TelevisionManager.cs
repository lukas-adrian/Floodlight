using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Television contract of the managed club. It can be signed until the end of August.</summary>
public class TelevisionManager
{
    private readonly TransferState _state;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public TvContract? Contract => _state.TvContract;
    public IReadOnlyList<TvContract> Offers => _state.TvOffers;

    public TelevisionManager(TransferState state, Team team, WorldSeason season, DateTime today, Random random)
    {
        (_state, _team, _season) = (state, team, season);
        if (Contract is { } old && (old.TeamId != team.Id || old.LeagueId != team.League.Id || old.Until <= season.Year)) state.TvContract = null;
        if (state.TvYear != season.Year)
        {
            state.TvYear = season.Year;
            state.TvOffers = Contract == null ? CreateOffers(random) : new();
        }
        Update(today);
        season.Finances.TvContract = Contract;
    }

    /// <summary>In September it is too late for this season.</summary>
    public void Update(DateTime today)
    {
        if (today.Date > new DateTime(_season.Year, 8, 31)) _state.TvOffers.Clear();
    }

    private List<TvContract> CreateOffers(Random random)
    {
        var rules = ClubFinances.Rules;
        double usual = ClubFinances.GetUsualTelevision(_team);
        var stations = rules.Stations.OrderBy(_ => random.Next()).ToList();
        return rules.Television.Take(stations.Count).Select((kind, index) => new TvContract
        {
            Station = stations[index], TeamId = _team.Id, LeagueId = _team.League.Id, Fixed = PlayerMarket.Round(usual * kind.Fixed),
            PlaceMoney = PlayerMarket.Round(usual * kind.Place), Until = _season.Year + kind.Years,
            Patience = DealTalk.GetPatience(random), Limit = (long)(usual * (kind.Fixed + kind.Place / 2) * (1.02 + random.NextDouble() * 0.1))
        }).ToList();
    }

    public const int MaxYears = 4;
    // The place money must not be more than this part of the limit
    private const double MaxPlaceMoney = 1.2;

    /// <summary>Money of a season for a place in the middle.</summary>
    public static double GetWorth(long fixedMoney, long placeMoney) => fixedMoney + placeMoney / 2.0;

    /// <summary>The same talk as with a sponsor, nothing is signed here.</summary>
    public (DealAnswer Answer, string Text) Negotiate(TvContract offer, long fixedMoney, long placeMoney, int years)
    {
        if (!_state.TvOffers.Contains(offer)) return (DealAnswer.Left, "");
        years = Math.Clamp(years, 1, MaxYears);
        if (offer.Limit <= 0) offer.Limit = (long)(offer.GetAmount(0.5) * 1.06);
        double asked = GetWorth(fixedMoney, placeMoney);
        var (answer, target, patience) = DealTalk.Demand(asked, offer.GetAmount(0.5), offer.Limit, offer.Patience, placeMoney > offer.Limit * MaxPlaceMoney);
        (offer.Patience, offer.DemandedFixed, offer.DemandedPlace, offer.DemandedYears) = (patience, fixedMoney, placeMoney, years);
        if (answer == DealAnswer.LastWord) return (answer, Tr.F($"{offer.Station}: You have our last word. Take it or leave it."));
        if (answer == DealAnswer.Left)
        {
            _state.TvOffers.Remove(offer);
            return (answer, Tr.F($"{offer.Station} hangs up. This station is gone."));
        }
        double factor = answer == DealAnswer.Agreed ? 1 : target / Math.Max(1, asked);
        (offer.Fixed, offer.PlaceMoney, offer.Until) = answer == DealAnswer.Agreed ? (fixedMoney, placeMoney, _season.Year + years)
            : (PlayerMarket.Round(fixedMoney * factor), PlayerMarket.Round(placeMoney * factor), _season.Year + years);
        return (answer, answer == DealAnswer.Agreed ? patience <= DealTalk.LastWord ? Tr.F($"{offer.Station}: Agreed. But that is all we can do.") : Tr.F($"{offer.Station}: Agreed, we can sign that.")
            : patience <= DealTalk.LastWord ? Tr.F($"{offer.Station}: This is our last word.") : Tr.F($"{offer.Station}: That is too much. But we have a new offer."));
    }

    /// <summary>Counts for all days that are not booked yet.</summary>
    public void Sign(TvContract offer)
    {
        if (!_state.TvOffers.Contains(offer)) return;
        _state.TvContract = _season.Finances.TvContract = offer;
        _state.TvOffers.Clear();
    }
}
