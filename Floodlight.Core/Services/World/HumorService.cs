using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Funny things that happen to the club, now and then with consequences.</summary>
public class HumorService
{
    // Visits only for longer injuries and once per injury
    public const int MinVisitDays = 5;
    // So much joy and he forgets that he was offended
    private const double ReconcilePoints = 8;
    // Days after the injury
    private const int HintDay = 3;
    private const int OffendedDay = 10;
    private const int OffendedDays = 10;

    private readonly HumorCatalog _catalog;
    private readonly GameWorld _gameWorld;
    private readonly Team _team;
    private readonly WorldSeason _season;
    private readonly string _managerName;
    private readonly Random _random;

    private HumorState State => _gameWorld.HumorState;
    internal string ManagerName => _managerName;

    public HumorService(HumorCatalog catalog, GameWorld gameWorld, Team team, WorldSeason season, string managerName, Random random)
    {
        _catalog = catalog;
        _gameWorld = gameWorld;
        _team = team;
        _season = season;
        _managerName = managerName;
        _random = random;
    }

    /// <summary>Messages of this day, mostly none. Nobody gets injured on a match day, the lineup is already made.</summary>
    public List<HumorNews> RunDay(DateTime date, bool isMatchDay)
    {
        var news = new List<HumorNews>();
        if (date.Date <= State.LastDay) return news;
        State.LastDay = date.Date;

        CheckInjured(date, news);

        // Greetings: the one that was not used for the longest time
        var greeting = _catalog.Events.Where(e => e.Date == date.ToString("MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            .OrderBy(e => State.Seen.GetValueOrDefault(e.Id)).ThenByDescending(e => e.First).ThenBy(_ => _random.Next()).FirstOrDefault();
        if (greeting != null && Happen(greeting, date, isMatchDay) is { } text) news.Add(text);

        foreach (var rarity in _catalog.Rarities)
        {
            if (_random.NextDouble() >= rarity.PerYear / 365) continue;
            var candidates = _catalog.Events.Where(e => e.Date == "" && e.Rarity == rarity.Id && IsFresh(e, rarity, date)).ToList();
            while (candidates.Count > 0)
            {
                var choice = candidates[_random.Next(candidates.Count)];
                candidates.Remove(choice);
                if (Happen(choice, date, isMatchDay) is not { } item) continue;
                news.Add(item);
                break;
            }
        }
        return news;
    }

    private bool IsFresh(HumorEvent item, HumorRarity rarity, DateTime date) =>
        !State.Seen.TryGetValue(item.Id, out var last)
        || rarity.RepeatAfterYears > 0 && last.AddYears(rarity.RepeatAfterYears) <= date;

    /// <summary>Null if the message does not fit today.</summary>
    private HumorNews? Happen(HumorEvent item, DateTime date, bool isMatchDay)
    {
        var condition = item.Condition;
        var effects = item.Effects;
        if (condition.Months.Count > 0 && !condition.Months.Contains(date.Month)) return null;
        if (effects.InjuryDays.Count > 0 && isMatchDay) return null;
        if (condition.AfterHomeMatch && _gameWorld.HomeGround?.History.Any(m => (date - m.Date).TotalDays is >= 0 and <= 3) != true) return null;

        string text = HumorCatalog.GetText(item.Texts);
        Player? player = null, other = null;
        if (text.Contains("{player}"))
        {
            // Who is already injured has other worries
            var players = _team.Players.Where(p => p.InjuryDaysRemaining == 0 && Fits(p, condition, date)).ToList();
            if (players.Count == 0) return null;
            player = players[_random.Next(players.Count)];
        }
        if (text.Contains("{player2}"))
        {
            var others = _team.Players.Where(p => p != player && p.InjuryDaysRemaining == 0).ToList();
            if (others.Count == 0) return null;
            other = others[_random.Next(others.Count)];
        }

        State.Seen[item.Id] = date;
        string effectText = Apply(effects, player);
        string Fill(string message) => message.Replace("{player}", player?.ShortName).Replace("{player2}", other?.ShortName)
            .Replace("{manager}", _managerName).Replace("{club}", _team.Name);
        return new HumorNews(date, Fill(text), effectText, item.Reveal.Count == 0 ? "" : Fill(HumorCatalog.GetText(item.Reveal)),
            item.Title.Count == 0 ? "" : HumorCatalog.GetText(item.Title));
    }

    internal bool Fits(Player player, HumorCondition condition, DateTime date) =>
        (condition.MinAge == null || player.GetAge(date) >= condition.MinAge)
        && (condition.MaxAge == null || player.GetAge(date) <= condition.MaxAge)
        && (condition.Position == null || player.Position == condition.Position)
        && (!condition.Foreign || player.NationalityId != null && player.NationalityId != _team.NationalityId);

    internal string Apply(HumorEffects effects, Player? player)
    {
        var texts = new List<string>();
        void Add(string name, double value)
        {
            if (value != 0) texts.Add($"{name} {value:+0.#;-0.#}");
        }

        if (player != null)
        {
            player.Motivation = Math.Clamp(player.Motivation + effects.Motivation, 0, 100);
            player.Form = Math.Clamp(player.Form + effects.Form, 0, PlayerFitness.MaxForm);
            player.Condition = Math.Clamp(player.Condition + effects.Condition, 0, 100);
            player.Freshness = Math.Clamp(player.Freshness + effects.Freshness, 0, 100);
            Add(Tr.T("Motivation"), effects.Motivation);
            Add(Tr.T("Form"), effects.Form);
            Add(Tr.T("Condition"), effects.Condition);
            Add(Tr.T("Freshness"), effects.Freshness);
            if (effects.InjuryDays.Count > 0)
            {
                player.InjuryDaysRemaining = _random.Next(effects.InjuryDays.Min(), effects.InjuryDays.Max() + 1);
                texts.Add(Tr.F($"injured for {player.InjuryDaysRemaining} days"));
            }
        }

        foreach (var member in _team.Players)
        {
            member.Motivation = Math.Clamp(member.Motivation + effects.TeamMotivation, 0, 100);
            member.Freshness = Math.Clamp(member.Freshness + effects.TeamFreshness, 0, 100);
        }
        Add(Tr.T("Motivation of the team"), effects.TeamMotivation);
        Add(Tr.T("Freshness of the team"), effects.TeamFreshness);

        long money = PlayerMarket.Round(effects.Money * PlayerMarket.GetSize(_team));
        if (money != 0)
        {
            _season.Finances.Book(_team, FinanceCategory.Events, money);
            texts.Add(Tr.F($"{money:+#,0;-#,0} euros"));
        }
        if (effects.Pitch != 0 && _gameWorld.HomeGround is { } ground)
        {
            ground.Pitch = Math.Clamp(ground.Pitch - effects.Pitch, 0, 100);
            texts.Add(Tr.F($"pitch -{effects.Pitch:0} %"));
        }
        return string.Join(", ", texts);
    }

    // --- Visits ---

    /// <summary>Who is injured for a long time hopes for a visit. After ten days without one he can be offended.</summary>
    private void CheckInjured(DateTime date, List<HumorNews> news)
    {
        foreach (int id in State.Injured.Keys.Where(id => _team.Players.All(p => p.Id != id || p.InjuryDaysRemaining == 0)).ToList())
            State.Injured.Remove(id);
        foreach (var player in _team.Players.Where(p => p.InjuryDaysRemaining > 0))
        {
            State.Injured.TryAdd(player.Id, date);
            int days = (date - State.Injured[player.Id]).Days;
            if (GetVisit(player) != null || player.InjuryDaysRemaining < MinVisitDays) continue;
            if (days == HintDay && player.InjuryDaysRemaining >= OffendedDay)
                AddNews(_catalog.VisitHints, player, "", date, news);
            if (days != OffendedDay || _random.NextDouble() >= GetTouchiness(player)) continue;

            double loss = IsTouchy(player) ? 20 : 12;
            player.Motivation = Math.Clamp(player.Motivation - loss, 0, 100);
            _gameWorld.TransferState.Blocked[player.Id] = date.AddDays(OffendedDays);
            AddNews(_catalog.MissedVisits, player,
                Tr.F($"Motivation -{loss:0}, does not negotiate for {OffendedDays} days"), date, news);
        }
    }

    private void AddNews(List<Dictionary<string, string>> texts, Player player, string effect, DateTime date, List<HumorNews> news)
    {
        if (texts.Count == 0) return;
        string text = HumorCatalog.GetText(texts[_random.Next(texts.Count)]).Replace("{player}", player.ShortName).Replace("{manager}", _managerName);
        news.Add(new HumorNews(date, text, effect));
    }

    private static bool Is(Player player, PlayerCharacter character) => player.Character1 == character || player.Character2 == character;

    internal static bool IsTouchy(Player player) => Is(player, PlayerCharacter.Sulky) || Is(player, PlayerCharacter.Sensitive)
        || Is(player, PlayerCharacter.StarAttitude);

    /// <summary>Chance that he is offended.</summary>
    internal static double GetTouchiness(Player player) =>
        IsTouchy(player) ? 0.95
        : Is(player, PlayerCharacter.Cheerful) || Is(player, PlayerCharacter.Phlegmatic) || Is(player, PlayerCharacter.ModelProfessional) ? 0.05
        : Is(player, PlayerCharacter.Hothead) || Is(player, PlayerCharacter.BundleOfNerves) || Is(player, PlayerCharacter.TeenStar) ? 0.5 : 0.25;

    /// <summary>Why the player cannot be visited now, empty if he can.</summary>
    public string GetVisitObstacle(Player player, DateTime today) =>
        player.TeamId != _team.Id || player.InjuryDaysRemaining < MinVisitDays ? Tr.T("He is back soon anyway.")
        : GetVisit(player) != null ? Tr.T("You have already visited him.") : "";

    /// <summary>The visit during this injury.</summary>
    private DateTime? GetVisit(Player player) =>
        State.Injured.TryGetValue(player.Id, out var since) && State.Visits.TryGetValue(player.Id, out var visit) && visit >= since ? visit : null;

    /// <summary>The visit during this injury and if the player waits for one.</summary>
    public (DateTime? Last, bool IsWaiting) GetVisitInfo(Player player, DateTime today)
    {
        DateTime since = State.Injured.TryGetValue(player.Id, out var injured) ? injured : today;
        DateTime? last = GetVisit(player);
        return (last, last == null && player.InjuryDaysRemaining >= MinVisitDays && (today - since).Days >= HintDay);
    }

    public bool CanVisit(Player player, DateTime today) => GetVisitObstacle(player, today) == "";

    public static long GetCost(VisitGift gift) => gift switch
    {
        VisitGift.Flowers => 30,
        VisitGift.Fruit   => 40,
        VisitGift.Beer    => 20,
        VisitGift.Console => 400,
        _                 => 0
    };

    /// <summary>Points of motivation without luck.</summary>
    public static double GetJoy(VisitGift gift, Player player)
    {
        bool isProfessional = Is(player, PlayerCharacter.ModelProfessional);
        return gift switch
        {
            VisitGift.Flowers => 7 + (IsTouchy(player) ? 4 : 0) - (Is(player, PlayerCharacter.Hothead) || Is(player, PlayerCharacter.Troublemaker) ? 4 : 0),
            VisitGift.Fruit   => 8 + (isProfessional ? 5 : 0) - (Is(player, PlayerCharacter.Phlegmatic) ? 3 : 0),
            VisitGift.Beer    => 6 + (Is(player, PlayerCharacter.Cheerful) || Is(player, PlayerCharacter.ScandalMonger) || Is(player, PlayerCharacter.Hothead) ? 6 : 0)
                                 - (isProfessional ? 10 : 0),
            VisitGift.Console => 9 + (Is(player, PlayerCharacter.TeenStar) || Is(player, PlayerCharacter.MoneyGrubber) ? 5 : 0) - (isProfessional ? 4 : 0),
            // Some expect more than a visit
            _                 => 6 + (Is(player, PlayerCharacter.ClubFan) ? 4 : 0) - (Is(player, PlayerCharacter.StarAttitude) || Is(player, PlayerCharacter.MoneyGrubber) ? 3 : 0)
        };
    }

    /// <summary>Cheers up an injured player, now and then he is back a little earlier.</summary>
    public CareResult? Visit(Player player, DateTime today, VisitGift gift = VisitGift.None)
    {
        if (!CanVisit(player, today)) return null;
        // On the day of the injury it is not noted yet
        State.Injured.TryAdd(player.Id, today);
        State.Visits[player.Id] = today;

        double joy = GetJoy(gift, player) + _random.NextDouble() * 4 - 2;
        double before = player.Motivation;
        player.Motivation = Math.Clamp(before + joy, 0, 100);
        var effects = new List<string> { Tr.F($"Motivation of {player.ShortName} {player.Motivation - before:+0.#;-0.#;0}") };
        // Beer does not help a wound
        if (gift != VisitGift.Beer && _random.NextDouble() < 0.4)
        {
            player.InjuryDaysRemaining = Math.Max(1, player.InjuryDaysRemaining - Math.Max(1, player.InjuryDaysRemaining / 15));
            effects.Add(Tr.F($"He recovers faster, {player.InjuryDaysRemaining} days left.").TrimEnd('.'));
        }
        if (joy >= ReconcilePoints && _gameWorld.TransferState.Blocked.Remove(player.Id)) effects.Add(Tr.T("negotiates again"));
        if (GetCost(gift) is > 0 and var cost)
        {
            _season.Finances.Book(_team, FinanceCategory.Events, -cost);
            effects.Add(Tr.F($"{-cost:+#,0;-#,0} euros"));
        }

        string key = joy < 1 ? "wrong" : gift.ToString().ToLowerInvariant();
        var texts = _catalog.GiftVisits.GetValueOrDefault(key) is { Count: > 0 } special ? special : _catalog.Visits;
        string text = texts.Count == 0 ? Tr.F($"{player.ShortName} is happy about your visit.")
            : HumorCatalog.GetText(texts[_random.Next(texts.Count)]).Replace("{player}", player.ShortName).Replace("{manager}", _managerName);
        return new CareResult(text, string.Join(", ", effects));
    }
}
