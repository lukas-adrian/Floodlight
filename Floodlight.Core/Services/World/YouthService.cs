using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Youth academy and second team of the managed club.</summary>
public class YouthService
{
    public const int MaxLevel = 5;
    private const int MaxPlayers = 24;
    // With their 19th birthday the juniors need a contract or leave in the summer
    private const int AdultAge = 19;
    private const int MinContractAge = 16;
    private const int UpgradeWeeks = 26;
    private const int NormalLevel = 3;
    private const int MinFirstTeam = 16;
    private const int MinSecondTeam = 16;
    private const int MaxSecondTeam = 32;
    private const int FoundingSquad = 20;
    // The academy has more juniors than a computer team, so the average one is weaker. Good years make up for it
    private const double JuniorGap = 1.5;
    private const double GapPerYear = 0.18;

    // Costs per season as share of the usual wages of the club, for level 1 to 5
    private static readonly double[] Costs = [0.01, 0.02, 0.035, 0.055, 0.08];

    private readonly GameWorld _gameWorld;
    private readonly Team _team;
    private readonly WorldSeason _season;
    private readonly PlayerGenerator _generator;
    private readonly Random _random;

    public YouthState State { get; }

    /// <summary>Null if the club has none or is a second team itself.</summary>
    public Team? SecondTeam => _gameWorld.Teams.Values.FirstOrDefault(t => t.FirstTeamId == _team.Id);

    private string CountryCode => _team.League.Country?.Code ?? "DE";

    public YouthService(GameWorld gameWorld, Team team, WorldSeason season, PlayerGenerator generator, Random random)
    {
        _gameWorld = gameWorld;
        _team = team;
        _season = season;
        _generator = generator;
        _random = random;
        State = gameWorld.Youth?.TeamId == team.Id ? gameWorld.Youth : Create();
        gameWorld.Youth = State;
        if (State.FoundedTeamId is { } id && gameWorld.Teams.TryGetValue(id, out var founded)) founded.FirstTeamId = team.Id;
        season.Finances.Youth = this;
    }

    private YouthState Create()
    {
        double strength = PlayerMarket.GetStrength(_team);
        var today = _gameWorld.CurrentDate;
        var state = new YouthState { TeamId = _team.Id, Level = strength >= 8 ? 3 : strength >= 5 ? 2 : 1, LastDay = today };
        for (int age = 15; age < AdultAge; age++)
            for (int i = 0; i < 4; i++) AddJunior(state, age, today);
        return state;
    }

    // -----------------------------------------------------------------------
    // Juniors
    // -----------------------------------------------------------------------

    private static double GetLevelBonus(int level) => (level - NormalLevel) * 0.25;

    private void AddJunior(YouthState state, int age, DateTime today)
    {
        var position = _generator.Specialize(PickPosition(state));
        var player = _generator.CreateJunior(CountryCode, _team.NationalityId, position,
            PlayerMarket.GetTopLevel(_team) + GetLevelBonus(state.Level) + (_season.Finances.Stadium?.Staff.GetEffect(StaffPost.Scout) ?? 0) - JuniorGap + (age - 15) * GapPerYear, age, today);
        state.Players.Add(new YouthPlayer
        {
            Id = state.NextId++, FullName = player.FullName, ShortName = player.ShortName, DateOfBirth = player.DateOfBirth,
            NationalityId = player.NationalityId, Position = position, StrongFoot = player.StrongFoot,
            HairColor = player.HairColor, HairStyle = player.HairStyle, Skill = player.MainSkill, Talent = player.Talent,
            ToldSkill = (int)player.MainSkill
        });
    }

    /// <summary>A boy with much talent who came to the youth day. Null if the academy is full.</summary>
    public YouthPlayer? FindTalent(DateTime today)
    {
        if (State.Players.Count >= MaxPlayers) return null;
        AddJunior(State, _random.Next(15, 17), today);
        var junior = State.Players[^1];
        junior.Talent = Math.Max(junior.Talent, _random.NextDouble() < 0.3 ? 5 : 4);
        AddNews(today, Tr.F($"Youth: The scouts have discovered {junior.ShortName} ({Tr.Short(junior.Position)}, {junior.GetAge(today)})."));
        return junior;
    }

    /// <summary>A son of the manager, as good or bad as the other ones of his age. Empty text = done.</summary>
    public string AddSon(string firstName, string lastName, DateTime born, DateTime today)
    {
        if (State.Players.Count >= MaxPlayers) return Tr.T("The academy is full.");
        AddJunior(State, today.Year - born.Year - (born.AddYears(today.Year - born.Year) > today ? 1 : 0), today);
        var junior = State.Players[^1];
        (junior.FullName, junior.ShortName, junior.DateOfBirth) = ($"{firstName} {lastName}".Trim(), lastName == "" ? firstName : lastName, born);
        return "";
    }

    /// <summary>Half of the juniors play where the scouts look, the others where somebody is missing.</summary>
    private Position PickPosition(YouthState state)
    {
        Position[] wanted = state.Focus switch
        {
            YouthFocus.Goalkeepers => [Position.GK],
            YouthFocus.Defenders   => [Position.CB, Position.LB, Position.RB],
            YouthFocus.Midfielders => [Position.DM, Position.LM, Position.RM, Position.AM],
            // Two of three are centre forwards
            YouthFocus.Strikers    => [Position.ST, Position.ST, Position.ST, Position.ST, Position.LW, Position.RW],
            _                      => []
        };
        if (wanted.Length > 0 && _random.NextDouble() < 0.5) return wanted[_random.Next(wanted.Length)];
        return PlayerGenerator.Positions.OrderBy(p => state.Players.Count(y => PlayerGenerator.GetGroup(y.Position) == p) + _random.NextDouble() * 1.5
            - (p is Position.CB or Position.ST or Position.DM ? 0.7 : 0)).First();
    }

    /// <summary>Growth of a year. Talent counts more than the academy.</summary>
    private double GetGrowth(YouthPlayer player) => 0.35 + player.Talent * 0.18 + GetLevelBonus(State.Level) * 0.4
        + (_season.Finances.Stadium?.Grounds.GetEffect("youth") ?? 0)
        + (_season.Finances.Stadium?.Staff.GetEffect(StaffPost.Youth) ?? 0);

    /// <summary>Everything since the last time, called once per week.</summary>
    public void RunUntil(DateTime today)
    {
        double years = (today.Date - State.LastDay.Date).TotalDays / 365.0;
        if (years <= 0) return;
        foreach (var player in State.Players)
            player.Skill = Math.Clamp(player.Skill + GetGrowth(player) * years + (_random.NextDouble() - 0.5) * years, 1.0, 12.0);
        State.LastDay = today.Date;
        TellProgress(today);

        if (State.UpgradeUntil is { } ready && ready <= today)
        {
            State.UpgradeUntil = null;
            State.Level++;
            AddNews(today, Tr.F($"The youth academy has reached level {State.Level}."));
        }
        // Early enough to decide
        if (today.Month == 5 && today.Day <= 7 && GetLeaving(new DateTime(today.Year, 7, 1)) is { Count: > 0 } leaving)
            AddNews(today,
                Tr.F($"Too old for the youth team on July 1st: {string.Join(", ", leaving.Select(p => p.ShortName))}."));
    }

    private const int MaxNews = 30;

    private void AddNews(DateTime date, string text)
    {
        State.News.Insert(0, new TransferNews(date, text));
        if (State.News.Count > MaxNews) State.News.RemoveRange(MaxNews, State.News.Count - MaxNews);
    }

    /// <summary>Only full points of strength, and each of them once. Otherwise there would be news every week.</summary>
    private void TellProgress(DateTime today)
    {
        foreach (var junior in State.Players)
        {
            int skill = (int)junior.Skill;
            if (skill <= junior.ToldSkill) continue;
            // Saved before there were these news
            if (junior.ToldSkill > 0)
                AddNews(today, Tr.F($"Youth: {junior.ShortName} ({Tr.Short(junior.Position)}, {junior.GetAge(today)}) has improved to strength {skill}."));
            junior.ToldSkill = skill;
        }
    }

    public List<YouthPlayer> GetLeaving(DateTime summer) => State.Players.Where(p => p.GetAge(summer) >= AdultAge).ToList();

    // -----------------------------------------------------------------------
    // Contracts, up and down. Empty text = done.
    // -----------------------------------------------------------------------

    /// <summary>First contract for the first or the second team.</summary>
    public string Promote(YouthPlayer junior, bool toSecondTeam, DateTime today)
    {
        var target = toSecondTeam ? SecondTeam : _team;
        if (target == null) return Tr.T("There is no second team.");
        if (junior.GetAge(today) < MinContractAge) return Tr.F($"{junior.ShortName} is too young for a contract ({MinContractAge}).");
        if (target.Players.Count >= (toSecondTeam ? MaxSecondTeam : TransferMarket.MaxSquadSize)) return Tr.T("The squad is full.");
        SignJunior(junior, target, today);
        _season.ResetSquads();
        return "";
    }

    private Player SignJunior(YouthPlayer junior, Team target, DateTime today)
    {
        State.Players.Remove(junior);
        var player = _generator.CreatePlayer(CountryCode, junior.NationalityId, junior.Position, junior.Skill, 24, today);
        (player.FullName, player.ShortName, player.DateOfBirth) = (junior.FullName, junior.ShortName, junior.DateOfBirth);
        (player.StrongFoot, player.HairColor, player.HairStyle) = (junior.StrongFoot, junior.HairColor, junior.HairStyle);
        (player.MainSkill, player.Talent) = (Math.Round(junior.Skill, 1), junior.Talent);
        (player.Motivation, player.TeamId) = (85, target.Id);
        player.ClubJerseyNumber = PlayerGenerator.GetFreeNumber(target);
        player.WageEur = PlayerMarket.Round(PlayerMarket.GetWage(player) * 0.6);
        player.ContractValidUntil = PlayerMarket.GetSeasonEnd(today) + 2;
        player.Id = _gameWorld.NextPlayerId++;
        foreach (var skill in player.Skills) skill.PlayerId = player.Id;
        _gameWorld.Players.Add(player.Id, player);
        target.Players.Add(player);
        return player;
    }

    public void Release(YouthPlayer junior) => State.Players.Remove(junior);

    /// <summary>Between first and second team, possible at any time.</summary>
    public string Move(Player player, bool toSecondTeam, DateTime today)
    {
        if (SecondTeam is not { } second) return Tr.T("There is no second team.");
        var (from, to) = toSecondTeam ? (_team, second) : (second, _team);
        if (player.TeamId != from.Id) return "";
        if (player.Terms.IsOnLoan) return Tr.F($"{player.ShortName} is on loan.");
        if (player.Terms.NextTeamId != null) return Tr.F($"{player.ShortName} has already signed with another club.");
        if (from.Players.Count <= (toSecondTeam ? MinFirstTeam : MinSecondTeam)) return Tr.F($"{from.Name} does not have enough players.");
        if (to.Players.Count >= (toSecondTeam ? MaxSecondTeam : TransferMarket.MaxSquadSize)) return Tr.T("The squad is full.");

        var rules = _gameWorld.ReserveRules;
        if (toSecondTeam && player.GetAge(today) > rules.MaxAge && second.Players.Count(p => p.GetAge(today) > rules.MaxAge) >= rules.MaxOlderPlayers)
            return Tr.F($"Only {rules.MaxOlderPlayers} players older than {rules.MaxAge} are allowed in the second team.");

        // Nobody who belongs into the first team likes that
        double difference = player.MainSkill - PlayerMarket.GetStrength(_team);
        player.Motivation = Math.Clamp(player.Motivation + (!toSecondTeam ? 12 : difference > -0.5 ? -25 : player.GetAge(today) > 21 ? -8 : 0), 0, 100);
        from.Players.Remove(player);
        player.TeamId = to.Id;
        if (to.Players.Any(p => p.ClubJerseyNumber == player.ClubJerseyNumber)) player.ClubJerseyNumber = PlayerGenerator.GetFreeNumber(to);
        to.Players.Add(player);
        _season.ResetSquads();
        return "";
    }

    // -----------------------------------------------------------------------
    // Academy
    // -----------------------------------------------------------------------

    /// <summary>Costs per season.</summary>
    public long GetCosts(int level) => PlayerMarket.Round(PlayerMarket.GetLevel(_team) * Costs[Math.Clamp(level, 1, MaxLevel) - 1]);

    public long GetUpgradeCosts() => PlayerMarket.Round(PlayerMarket.GetLevel(_team) * 0.03 * (State.Level + 1));

    public string Upgrade(DateTime today)
    {
        if (State.Level >= MaxLevel || State.UpgradeUntil != null) return "";
        long costs = GetUpgradeCosts();
        if (costs > _team.TransferBudgetEur) return Tr.T("Not enough money.");
        _season.Finances.Book(_team, FinanceCategory.Youth, -costs);
        State.UpgradeUntil = today.AddDays(UpgradeWeeks * 7);
        return "";
    }

    /// <summary>To save money. The next level has to be paid again.</summary>
    public void Downgrade()
    {
        if (State.Level > 1 && State.UpgradeUntil == null) State.Level--;
    }

    // -----------------------------------------------------------------------
    // Second team
    // -----------------------------------------------------------------------

    /// <summary>Why no second team can be founded. Empty text = it is possible.</summary>
    public string GetFoundingObstacle()
    {
        if (_team.FirstTeamId != null) return Tr.T("This club is a second team itself.");
        if (SecondTeam != null) return Tr.T("There is already a second team.");
        if (_gameWorld.ReserveRules.GetHighestTier(_team.League.Country?.Code) == 0) return Tr.T("Second teams do not play in the leagues of this country.");
        return _team.League.Tier >= GetLowestTier() ? Tr.T("The first team plays in the lowest division.") : "";
    }

    private int GetLowestTier() => _gameWorld.Leagues.Values.Where(l => l.CountryId == _team.League.CountryId).Max(l => l.Tier);

    /// <summary>Takes the place of the last team in the lowest division. It keeps its id, so all old tables stay readable.</summary>
    private void Found(SeasonEndReport report, DateTime today)
    {
        State.IsFounding = false;
        if (GetFoundingObstacle() is { Length: > 0 } obstacle)
        {
            AddNews(today, Tr.F($"The second team could not start. {obstacle}"));
            return;
        }
        int lowest = GetLowestTier();
        var last = report.Leagues.Where(l => l.League.CountryId == _team.League.CountryId && l.League.Tier == lowest)
            .Select(l => l.Table.Last(e => e.Team.FirstTeamId == null).Team).First(t => t.League.Tier == lowest);

        foreach (var player in last.Players.ToList())
        {
            player.TeamId = null;
            _gameWorld.Players.Remove(player.Id);
        }
        double level = last.League.Teams.Where(t => t.Id != last.Id).Average(PlayerMarket.GetStrength);
        last.Players.Clear();
        report.Youth.RemoveAll(y => y.Team.Id == last.Id);
        (last.Name, last.FirstTeamId, last.Reputation, last.TransferBudgetEur) = ($"{_team.Name} II", _team.Id, 0, 0);
        State.FoundedTeamId = last.Id;
        foreach (var player in _generator.FillSquad(last, CountryCode, _team.NationalityId, level, today, FoundingSquad))
        {
            player.Id = _gameWorld.NextPlayerId++;
            player.TeamId = last.Id;
            foreach (var skill in player.Skills) skill.PlayerId = player.Id;
            _gameWorld.Players.Add(player.Id, player);
        }
        PlayerMarket.Initialize([last], today, _random);
        AddNews(today, Tr.F($"{last.Name} starts in {last.League.Name}."));
    }

    /// <summary>
    /// July 1st, after promotion and relegation. The oldest juniors go to the second team if they are good enough, new ones arrive.
    /// </summary>
    public void RunSummer(SeasonEndReport report, DateTime today)
    {
        RunUntil(today);
        if (State.IsFounding) Found(report, today);

        var left = new List<YouthPlayer>();
        foreach (var junior in GetLeaving(today).OrderByDescending(p => p.Skill))
        {
            if (SecondTeam is { } second && second.Players.Count < MaxSecondTeam - 4 && junior.Skill >= PlayerMarket.GetStrength(second) - 1.5)
                report.Youth.Add((SignJunior(junior, second, today), second));
            else
            {
                State.Players.Remove(junior);
                left.Add(junior);
            }
        }
        if (left.Count > 0)
            AddNews(today, Tr.F($"Left the youth team without a contract: {string.Join(", ", left.Select(p => p.ShortName))}."));

        int count = Math.Min(MaxPlayers - State.Players.Count, NormalLevel + State.Level);
        for (int i = 0; i < count; i++) AddJunior(State, 15, today);
        if (count > 0)
        {
            AddNews(today, Tr.F($"{count} new juniors have joined the youth team."));
            var best = State.Players.TakeLast(count).OrderByDescending(p => p.Talent).ThenByDescending(p => p.Skill).First();
            AddNews(today, Tr.F($"Youth: The most promising new junior is {best.ShortName} ({Tr.Short(best.Position)}, {best.GetAge(today)})."));
        }
        foreach (var partner in _season.Finances.Stadium?.Partners.GetYouthPartners() ?? [])
            if (FindTalent(today) is { } talent)
                AddNews(today, Tr.F($"{talent.ShortName} comes from {partner.Name} to the youth team."));
    }
}
