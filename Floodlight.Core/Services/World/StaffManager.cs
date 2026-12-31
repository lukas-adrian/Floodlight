using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Trainers, doctor and scout of the managed club. Computer clubs have usual ones without a name.</summary>
public class StaffManager
{
    private const double WagePerStar = 1.5;
    private const int ContractYears = 2;
    // Part of the remaining wages for somebody who has to go
    private const double Severance = 0.5;

    private readonly Team _team;
    private readonly WorldSeason _season;
    private Dictionary<string, NameList>? _names;

    public StaffRules Rules { get; } = StaffRules.Load(PathService.StaffPath);
    public ClubStaff Data { get; }

    public StaffManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _team = team;
        _season = season;
        if (stadium.Stadium.Staff == null)
        {
            // Also for saves from before the staff. Two of them differ, on average the club is usual
            stadium.Stadium.Staff = new ClubStaff();
            var random = new Random(team.Id * 31 + season.Year);
            var order = Rules.Posts.OrderBy(_ => random.Next()).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                var member = Create(order[i], random, new DateTime(season.Year, 7, 1), i == 0 ? 4 : i == 1 ? 2 : ClubStaff.UsualStars);
                member.Until = season.Year + 1 + i % 2;
                stadium.Stadium.Staff.Members.Add(member);
            }
        }
        Data = stadium.Stadium.Staff;
        CountPlayers();
    }

    // --- Years at the club ---

    /// <summary>Players on loan at another club still belong to this one.</summary>
    private List<Player> GetPlayers() => _team.Players.Concat(_season.Leagues.SelectMany(l => l.League.Teams).SelectMany(t => t.Players)
            .Where(p => p.Terms.LoanOwnerId == _team.Id)).ToList();

    /// <summary>Remembers who has come. The databases do not know how long somebody was there before the game started.</summary>
    private void CountPlayers()
    {
        var players = GetPlayers();
        if (Data.Since == null)
        {
            Data.Since = new Dictionary<int, int>();
            foreach (var player in players) Data.Since[player.Id] = _season.Year - GuessYears(player);
            return;
        }
        foreach (var player in players) Data.Since.TryAdd(player.Id, _season.Year);
    }

    /// <summary>Not at the start of a season: who has just retired is still needed there.</summary>
    private void ForgetPlayers()
    {
        var ids = GetPlayers().Select(p => p.Id).ToHashSet();
        foreach (int gone in Data.Since!.Keys.Where(id => !ids.Contains(id)).ToList()) Data.Since.Remove(gone);
        Data.Promises.RemoveWhere(id => !Data.Since.ContainsKey(id));
    }

    /// <summary>Always the same for one player. Most have come lately, some have been there since their youth.</summary>
    private int GuessYears(Player player)
    {
        double luck = new Random(player.Id * 31).NextDouble();
        return (int)(Math.Max(0, player.GetAge(new DateTime(_season.Year, 7, 1)) - 18) * luck * luck);
    }

    public int GetSince(Player player) => Data.Since?.GetValueOrDefault(player.Id, _season.Year) ?? _season.Year;

    public int GetYears(Player player, DateTime today) => Math.Max(0, today.Year - GetSince(player));

    public bool IsPromised(Player player) => Data.Promises.Contains(player.Id);

    // Goalkeepers can only train goalkeepers, the others look after juniors or talents
    private static StaffPost[] GetFormerPosts(Player player) => player.Position == Position.GK ? [StaffPost.Keeper] : [StaffPost.Youth, StaffPost.Scout];

    /// <summary>Empty = a post after the career can be promised, otherwise the reason why not.</summary>
    public string GetPromiseProblem(Player player, DateTime today)
    {
        if (IsPromised(player)) return Tr.T("already promised");
        if (player.Terms.IsOnLoan) return Tr.T("only on loan");
        if (player.GetAge(today) < Rules.PromiseAge) return Tr.F($"from {Rules.PromiseAge} years on");
        if (GetYears(player, today) < Rules.PromiseYears) return Tr.F($"after {Rules.PromiseYears} years at the club");
        // There are not more posts to give away
        int taken = _team.Players.Count(p => IsPromised(p) && (p.Position == Position.GK) == (player.Position == Position.GK));
        return taken >= GetFormerPosts(player).Length ? Tr.T("no more posts to promise") : "";
    }

    public CareResult? Promise(Player player, DateTime today)
    {
        if (GetPromiseProblem(player, today) != "") return null;
        Data.Promises.Add(player.Id);
        return new CareResult(Tr.F($"{player.ShortName} beams. \"I have been here since {GetSince(player)}, where else should I go?\""),
            Tr.T("Surely applies for a post after the career, if he is still at the club then"));
    }

    private void Book(FinanceCategory category, double amount) => _season.Finances.Book(_team, category, amount);

    private StaffPostRules? GetRules(StaffPost post) => Rules.Posts.FirstOrDefault(p => p.Post == post);

    /// <summary>Change by the person on this post, 0 with three stars. The unit depends on the post, see staff.json.</summary>
    public double GetEffect(StaffPost post) => GetRules(post) is { } rules ? rules.Effect * Data.GetQuality(post) : 0;

    /// <summary>-1 to 1, see ClubStaff.GetQuality.</summary>
    public double GetQuality(StaffPost post) => GetRules(post) != null ? Data.GetQuality(post) : 0;

    /// <summary>Percent fewer injuries in the training.</summary>
    public double GetInjuryEffect() => GetRules(StaffPost.Fitness) is { } rules ? rules.Injuries * Data.GetQuality(StaffPost.Fitness) : 0;

    // --- People ---

    public long GetUsualWage(StaffPost post, int stars) =>
        PlayerMarket.Round(PlayerMarket.GetLevel(_team) * (GetRules(post)?.Wage ?? 0) / 100 * Math.Pow(WagePerStar, stars - ClubStaff.UsualStars));

    private StaffMember Create(StaffPostRules post, Random random, DateTime today, int stars)
    {
        _names ??= NameList.Load(PathService.WorldNamesPath);
        var names = _names.GetValueOrDefault(_team.League?.Country?.Code ?? "") ?? _names.Values.First();
        return new StaffMember
        {
            Post = post.Post, Name = $"{names.FirstNames[random.Next(names.FirstNames.Length)]} {names.LastNames[random.Next(names.LastNames.Length)]}",
            Born = today.Date.AddDays(-random.Next(34 * 365, 62 * 365)), Stars = stars, Quirk = random.Next(Math.Max(1, Rules.Quirks.Count)),
            Wage = PlayerMarket.Round(GetUsualWage(post.Post, stars) * (0.88 + random.NextDouble() * 0.24)),
            Until = PlayerMarket.GetSeasonEnd(today) + ContractYears - 1
        };
    }

    private int RollStars(Random random)
    {
        double roll = random.NextDouble() * Rules.Chances.Sum();
        for (int i = 0; i < Rules.Chances.Count; i++)
            if ((roll -= Rules.Chances[i]) < 0) return Math.Clamp(i + 1, 1, 5);
        return ClubStaff.UsualStars;
    }

    /// <summary>New candidates every month.</summary>
    public void RefreshMarket(DateTime today, Random random)
    {
        int month = today.Year * 12 + today.Month;
        if (Data.MarketMonth == month) return;
        Data.MarketMonth = month;
        // Former players wait longer than the others
        var waiting = Data.Candidates.Where(c => c.WaitsUntil > today).ToList();
        Data.Candidates = Rules.Posts.SelectMany(p => Enumerable.Range(0, Rules.Candidates).Select(_ => Create(p, random, today, RollStars(random))))
            .OrderByDescending(c => c.Stars).ToList();
        Data.Candidates.InsertRange(0, waiting);
    }

    /// <summary>Every own player gets a farewell, some of them apply for a post. Returns the applications.</summary>
    public List<StaffMember> SayGoodbye(List<Player> retired, DateTime today, Random random)
    {
        var applications = AddFormerPlayers(retired, today, random);
        var texts = FarewellText.Load(PathService.FarewellsPath);
        foreach (var player in retired.Where(p => !p.Terms.IsOnLoan).OrderBy(GetSince))
        {
            int years = GetYears(player, today);
            var application = applications.Find(a => a.Name == player.FullName && a.Born == player.DateOfBirth);
            var fitting = texts.Where(t => t.Stays == (application != null) && years >= t.MinYears && years <= t.MaxYears).ToList();
            // The words for those who were here for a long time come first
            if (fitting.Any(t => t.MinYears > 0) && random.NextDouble() < 0.7) fitting.RemoveAll(t => t.MinYears == 0);
            var text = fitting.Count > 0 ? fitting[random.Next(fitting.Count)] : null;
            // Not the same words twice on one day
            if (text != null) texts.Remove(text);
            Data.Farewells.Add(new Farewell
            {
                Name = player.FullName, Born = player.DateOfBirth, Position = player.Position, Since = GetSince(player), Until = today.Year, Post = application?.Post,
                Text = text?.GetText(player.ShortName, _team.Name, years) ?? Tr.F($"{player.ShortName} ends the career.")
            });
        }
        return applications;
    }

    /// <summary>
    /// Some players want to stay when their career ends. They ask for a bit less, but work like everybody else with the same stars.
    /// Returns who has asked for which post.
    /// </summary>
    public List<StaffMember> AddFormerPlayers(IEnumerable<Player> retired, DateTime today, Random random)
    {
        var added = new List<StaffMember>();
        // Those with a promise first, then the ones who have been here for the longest time
        foreach (var player in retired.Where(p => !p.Terms.IsOnLoan).OrderByDescending(IsPromised).ThenBy(GetSince))
        {
            bool isPromised = IsPromised(player);
            if (!isPromised && random.NextDouble() * 100 >= Math.Min(90, Rules.FormerChance + Rules.FormerChancePerYear * GetYears(player, today))) continue;
            // One for every post is enough, but a promise counts
            var known = GetFormerPosts(player).Where(p => GetRules(p) != null).ToList();
            var posts = known.Where(p => !Data.Candidates.Any(c => c.Post == p && c.WaitsUntil != null)).ToList();
            if (posts.Count == 0 && isPromised) posts = known;
            if (posts.Count == 0) continue;
            var post = posts[random.Next(posts.Count)];
            // Nobody starts as a master, but nobody is clueless after all these years
            int stars = Math.Clamp(RollStars(random), 2, 4);
            added.Add(new StaffMember
            {
                Post = post, Name = player.FullName, Born = player.DateOfBirth, Stars = stars, Quirk = -1,
                Wage = PlayerMarket.Round(GetUsualWage(post, stars) * (1 - Rules.FormerDiscount / 100)),
                PlayedUntil = today.Year, WaitsUntil = today.Date.AddMonths(Rules.FormerMonths)
            });
            Data.Candidates.Insert(0, added[^1]);
        }
        return added;
    }

    public long GetSeverance(StaffMember member, DateTime today) =>
        PlayerMarket.Round(member.Wage * Math.Max(0, (new DateTime(member.Until, 6, 30) - today.Date).TotalDays) / 365 * Severance);

    public (bool Success, string Text) Dismiss(StaffMember member, DateTime today)
    {
        if (!Data.Members.Contains(member)) return (false, "");
        long costs = GetSeverance(member, today);
        if (costs > _team.TransferBudgetEur) return (false, Tr.T("You do not have that much money."));
        Data.Members.Remove(member);
        Book(FinanceCategory.Staff, -costs);
        return (true, Tr.F($"{member.Name} leaves the club. The compensation is {costs:N0} €."));
    }

    /// <summary>Whoever is on this post now has to go first.</summary>
    public (bool Success, string Text) Hire(StaffMember candidate, DateTime today)
    {
        if (!Data.Candidates.Contains(candidate)) return (false, "");
        if (Data.Get(candidate.Post) is { } present && Dismiss(present, today) is { Success: false } failure) return failure;
        Data.Candidates.Remove(candidate);
        candidate.WaitsUntil = null;
        candidate.Until = PlayerMarket.GetSeasonEnd(today) + ContractYears - 1;
        Data.Members.Add(candidate);
        return (true, Tr.F($"{candidate.Name} has signed until 30 June {candidate.Until}."));
    }

    public long GetExtensionWage(StaffMember member) => Math.Max(member.Wage, GetUsualWage(member.Post, member.Stars));

    /// <summary>Only in the last year of the contract.</summary>
    public bool CanExtend(StaffMember member, DateTime today) => member.Until <= PlayerMarket.GetSeasonEnd(today) && !IsRetiring(member);

    /// <summary>Old enough when the contract ends.</summary>
    public bool IsRetiring(StaffMember member) => member.GetAge(new DateTime(member.Until, 6, 30)) >= Rules.Retirement;

    public (bool Success, string Text) Extend(StaffMember member, DateTime today)
    {
        if (!CanExtend(member, today)) return (false, Tr.T("A longer contract is only possible in the last year."));
        member.Wage = GetExtensionWage(member);
        member.Until += ContractYears;
        return (true, Tr.F($"{member.Name} stays until 30 June {member.Until}, for {member.Wage:N0} € per season."));
    }

    // --- Courses ---

    public long GetCourseCosts(StaffMember member) => PlayerMarket.Round(member.Wage * Rules.CourseCosts / 100);

    /// <summary>Percent. The last star is the hardest one.</summary>
    public double GetCourseChance(StaffMember member) => member.Stars >= 5 ? 0 : member.Stars == 4 ? Rules.CourseChance * 0.6 : Rules.CourseChance;

    public (bool Success, string Text) StartCourse(StaffMember member, DateTime today)
    {
        if (member.Stars >= 5) return (false, Tr.F($"{member.Name} gives the courses, nobody can teach more."));
        if (member.CourseUntil != null) return (false, Tr.F($"{member.Name} is on a course until {member.CourseUntil:dd.MM.yyyy}."));
        if (GetCourseCosts(member) > _team.TransferBudgetEur) return (false, Tr.T("You do not have that much money."));
        Book(FinanceCategory.Staff, -GetCourseCosts(member));
        member.CourseUntil = today.Date.AddDays(7 * Rules.CourseWeeks);
        return (true, Tr.F($"{member.Name} is on a course until {member.CourseUntil:dd.MM.yyyy}."));
    }

    // --- Booking ---

    // The usual staff is already part of the costs for the operation, so only the difference counts
    private double GetUsualCosts() => PlayerMarket.GetLevel(_team) * Rules.Posts.Sum(p => p.Wage) / 100;

    public void RunDays(int days)
    {
        Book(FinanceCategory.Operation, GetUsualCosts() * days / 365);
        Book(FinanceCategory.Staff, -Data.Members.Sum(m => (double)m.Wage) * days / 365);
    }

    public List<(FinanceCategory Category, double Amount)> Forecast(DateTime from, DateTime until)
    {
        double share = Math.Max(0, (until.Date - from.Date).Days) / 365.0;
        return [(FinanceCategory.Operation, GetUsualCosts() * share), (FinanceCategory.Staff, -Data.Members.Sum(m => (double)m.Wage) * share)];
    }

    /// <summary>Courses, contracts and new candidates. Returns news.</summary>
    public List<string> RunWeek(DateTime today, Random random)
    {
        CountPlayers();
        ForgetPlayers();
        var news = new List<string>();
        foreach (var member in Data.Members.Where(m => m.CourseUntil <= today).ToList())
        {
            bool isPassed = random.NextDouble() * 100 < GetCourseChance(member);
            member.CourseUntil = null;
            if (isPassed) member.Stars++;
            news.Add(isPassed ? Tr.F($"{member.Name} has passed the course and has {member.Stars} stars now.")
                : Tr.F($"{member.Name} has failed the course. The buffet was excellent."));
        }

        foreach (var member in Data.Members.Where(m => today.Date > new DateTime(m.Until, 6, 30)).ToList())
        {
            if (!IsRetiring(member) && Data.ExtendsAlone)
            {
                // Also after some years without this manager
                member.Wage = GetExtensionWage(member);
                member.Until = PlayerMarket.GetSeasonEnd(today) + ContractYears - 1;
                news.Add(Tr.F($"The office has extended the contract of {member.Name} until 30 June {member.Until}."));
                continue;
            }
            Data.Members.Remove(member);
            news.Add(IsRetiring(member) ? Tr.F($"{member.Name} retires. The post is free.") : Tr.F($"The contract of {member.Name} is over. The post is free."));
        }
        RefreshMarket(today, random);
        return news;
    }
}
