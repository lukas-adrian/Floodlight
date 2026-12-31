using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Chooses the referee for the matches of the managed club.</summary>
public class RefereeService
{
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _season;
    private readonly Random _random;
    private Dictionary<string, NameList>? _names;

    public RefereeRules Rules { get; } = RefereeRules.Load(PathService.RefereesPath);
    private RefereeState State => _gameWorld.TransferState.Referees;

    public RefereeService(GameWorld gameWorld, WorldSeason season, Random random)
    {
        _gameWorld = gameWorld;
        _season = season;
        _random = random;
    }

    private Dictionary<string, NameList> Names => _names ??= NameList.Load(PathService.WorldNamesPath);

    private List<Referee> GetPool(string country, DateTime today)
    {
        if (State.Pools.TryGetValue(country, out var pool) && pool.Count > 0) return pool;
        pool = State.Pools[country] = new List<Referee>();
        for (int i = 0; i < Math.Max(3, Rules.PerCountry); i++) pool.Add(Create(country, today, 27, 45));
        return pool;
    }

    private Referee Create(string country, DateTime today, int youngest, int oldest)
    {
        var names = Names.GetValueOrDefault(country) ?? Names.Values.First();
        return new Referee
        {
            Id = State.NextId++,
            Name = $"{names.FirstNames[_random.Next(names.FirstNames.Length)]} {names.LastNames[_random.Next(names.LastNames.Length)]}",
            Born = today.Date.AddDays(-_random.Next(youngest * 365, oldest * 365)),
            Strictness = Roll(Rules.StrictnessChances), Quality = Roll(Rules.QualityChances),
            HomeLean = Rules.HomeLean[_random.Next(Rules.HomeLean.Length)]
        };
    }

    private int Roll(double[] chances)
    {
        double roll = _random.NextDouble() * chances.Sum();
        for (int i = 0; i < chances.Length; i++)
            if ((roll -= chances[i]) < 0) return i + 1;
        return chances.Length;
    }

    // Nobody whistles longer
    private const int LastAge = 47;

    /// <summary>Young ones follow the oldest.</summary>
    private void Retire(string country, DateTime today)
    {
        var pool = GetPool(country, today);
        for (int i = 0; i < pool.Count; i++)
            if (pool[i].GetAge(today) >= LastAge) pool[i] = Create(country, today, 27, 32);
    }

    /// <summary>Neutral country for a European match.</summary>
    private string GetCountry(Team home, Team away, CupFixture? cup)
    {
        string own = home.League.Country?.Code ?? "DE";
        if (cup == null || cup.Cup.CountryCode != null) return cup?.Cup.CountryCode ?? own;
        var others = Names.Keys.Where(c => c != own && c != away.League.Country?.Code && c != "BR").ToList();
        return others.Count == 0 ? own : others[_random.Next(others.Count)];
    }

    private Referee? Find(int id) => State.Pools.Values.SelectMany(p => p).FirstOrDefault(r => r.Id == id);

    /// <summary>The same referee for the whole day, also after loading.</summary>
    public Referee GetReferee(Team home, Team away, CupFixture? cup, DateTime date)
    {
        if (State.Date == date.Date && Find(State.RefereeId) is { } chosen) return chosen;
        string country = GetCountry(home, away, cup);
        Retire(country, date);
        var pool = GetPool(country, date);
        // Not the last one again, and nobody the club has rejected in this season
        var free = pool.Where(r => r.RejectedIn != _season.Year && r.Id != State.RefereeId).ToList();
        if (free.Count == 0) free = pool;
        var referee = free[_random.Next(free.Count)];
        (State.Date, State.RefereeId) = (date.Date, referee.Id);
        return referee;
    }

    public int GetRejectionsLeft() => Math.Max(0, Rules.Rejections - (State.Year == _season.Year ? State.Rejections : 0));

    /// <summary>Another one comes, nobody knows who. The rejected one does not forget it.</summary>
    public bool Reject(Referee referee)
    {
        if (GetRejectionsLeft() == 0) return false;
        if (State.Year != _season.Year) (State.Year, State.Rejections) = (_season.Year, 0);
        State.Rejections++;
        referee.RejectedIn = _season.Year;
        State.Date = null;
        return true;
    }

    public bool IsAngry(Referee referee) => referee.RejectedIn == _season.Year - 1;

    public bool HasVideo(Team home, CupFixture? cup)
    {
        if (cup == null) return Rules.VideoLeagues.GetValueOrDefault(home.League.Country?.Code ?? "") >= home.League.Tier;
        // A small round before the big clubs join does not count
        return cup.Cup.CountryCode == null || cup.Cup.Rounds.SkipWhile(r => r != cup.Round).All(r => r.Places * 2 <= Rules.VideoCupTeams);
    }

    public MatchReferee Create(Referee referee, Team home, CupFixture? cup, bool isManagedHome) => new()
    {
        Referee = referee, Rules = Rules, HasVideo = HasVideo(home, cup), AngryAtHome = IsAngry(referee) ? isManagedHome : null
    };
}
