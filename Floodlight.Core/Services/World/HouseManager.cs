using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Food and curfew of the managed team, and what the detective finds out about it.</summary>
public class HouseManager
{
    private const int MaxReports = 20;
    private const double DisciplineDrift = 0.02;
    // Part of the wage of a year
    private const double FineShare = 0.005;

    // Fewer breaches with the best manager
    private const double AuthorityShare = 0.4;

    /// <summary>0 = usual manager, 1 = the best one.</summary>
    public double Authority { get; set; }

    private readonly Team _team;
    private readonly WorldSeason _season;

    public HouseRulesFile Rules { get; } = HouseRulesFile.Load(PathService.HouseRulesPath);
    public HouseRules Data { get; }

    public HouseManager(StadiumManager stadium, Team team, WorldSeason season)
    {
        _team = team;
        _season = season;
        // Also for saves from before this
        Data = stadium.Stadium.House ??= new HouseRules();
    }

    private static bool Is(Player player, PlayerCharacter character) => player.Character1 == character || player.Character2 == character;
    private static bool Is(Player player, PlayerProperty property) => player.Property1 == property || player.Property2 == property;

    // --- Effects of the rules ---

    /// <summary>Loss of condition compared to the usual one.</summary>
    public double GetConditionLoss(int level) => 1 - (HouseRules.UsualLevel - level) * Rules.Condition / 100;
    public double GetConditionLoss() => GetConditionLoss(Data.Food);

    /// <summary>Points per night.</summary>
    public double GetFreshness(int level) => (HouseRules.UsualLevel - level) * Rules.Freshness;
    public double GetFreshness() => GetFreshness(Data.Curfew);

    /// <summary>Points of motivation per day for an ordinary player.</summary>
    public double GetMood(int level) => (level - HouseRules.UsualLevel) * Rules.Mood;

    /// <summary>A model professional likes order, others suffer more.</summary>
    public double GetMood(Player player) => (GetMood(Data.Food) + GetMood(Data.Curfew))
        * (Is(player, PlayerCharacter.ModelProfessional) ? -0.5 : IsPartyLover(player) ? 1.5 : 1);

    private static bool IsPartyLover(Player player) =>
        Is(player, PlayerCharacter.ScandalMonger) || Is(player, PlayerCharacter.TeenStar) || Is(player, PlayerCharacter.Troublemaker) || Is(player, PlayerProperty.Carefree);

    /// <summary>Chance that this player breaks a rule today.</summary>
    public double GetBreachChance(Player player, bool isFood)
    {
        if (Rules.Breaches.Length == 0) return 0;
        double chance = Rules.Breaches[Math.Clamp((isFood ? Data.Food : Data.Curfew) - 1, 0, Rules.Breaches.Length - 1)];
        if (IsPartyLover(player)) chance *= 2.5;
        if (Is(player, PlayerProperty.Lazy)) chance *= 1.5;
        if (Is(player, PlayerCharacter.ModelProfessional)) chance *= 0.2;
        return chance * (1.5 - Data.Discipline / 100) * (1 - AuthorityShare * Authority);
    }

    // --- Detective ---

    private DetectiveRules? Detective => Data.Detective > 0 && Data.Detective < Rules.Detectives.Count ? Rules.Detectives[Data.Detective] : null;

    /// <summary>Per season.</summary>
    public long GetDetectiveCosts(int index) => index < Rules.Detectives.Count ? PlayerMarket.Round(PlayerMarket.GetLevel(_team) * Rules.Detectives[index].Costs / 100) : 0;

    public void Book(DateTime day)
    {
        if (day.Day == 1 && Detective != null) _season.Finances.Book(_team, FinanceCategory.Staff, -GetDetectiveCosts(Data.Detective) / 12.0);
    }

    public double Forecast(DateTime from, DateTime until)
    {
        int months = (until.Year - from.Year) * 12 + until.Month - from.Month;
        return Detective == null ? 0 : -GetDetectiveCosts(Data.Detective) / 12.0 * Math.Max(0, months);
    }

    // --- Day ---

    /// <summary>One night with everything that happens in it. Returns what the manager hears.</summary>
    public List<BreachReport> RunDay(DateTime day, Random random)
    {
        Data.Discipline += (50 - Data.Discipline) * DisciplineDrift;
        foreach (var report in Data.Reports.Where(r => r.Reaction == null && (day.Date - r.Date).TotalDays > Rules.ReactionDays).ToList())
            React(report, BreachReaction.Ignore);

        var news = new List<BreachReport>();
        foreach (var player in _team.Players.Where(p => p.InjuryDaysRemaining == 0))
        {
            player.Motivation = Math.Clamp(player.Motivation + GetMood(player), 0, 100);
            foreach (bool isFood in new[] { true, false })
            {
                if (random.NextDouble() >= GetBreachChance(player, isFood)) continue;
                // It happens in any case, only not everybody hears of it
                if (isFood) player.Condition = Math.Max(0, player.Condition - Rules.FoodDamage);
                else player.Freshness = Math.Max(0, player.Freshness - Rules.NightDamage);
                bool isFound = Detective is { } detective && random.NextDouble() < detective.Finds / 100;
                bool isPress = !isFound && random.NextDouble() < Rules.Press / 100;
                if (!isFound && !isPress) continue;
                var suspect = player;
                bool isWrong = isFound && random.NextDouble() < Detective!.Wrong / 100;
                if (isWrong && _team.Players.Where(p => p != player && p.InjuryDaysRemaining == 0).ToList() is { Count: > 0 } others)
                    suspect = others[random.Next(others.Count)];
                news.Add(new BreachReport
                {
                    Date = day.Date, PlayerId = suspect.Id, IsFood = isFood, Text = random.Next(Math.Max(1, GetTexts(isFood).Count)),
                    IsFromPress = isPress, IsWrong = suspect != player
                });
            }
        }
        Data.Reports.InsertRange(0, news);
        if (Data.Reports.Count > MaxReports) Data.Reports.RemoveRange(MaxReports, Data.Reports.Count - MaxReports);
        return news;
    }

    private List<Dictionary<string, string>> GetTexts(bool isFood) => isFood ? Rules.Food : Rules.Night;

    public string GetText(BreachReport report)
    {
        string name = Find(report)?.ShortName ?? Tr.T("A former player");
        var texts = GetTexts(report.IsFood);
        return texts.Count == 0 ? name : HouseRulesFile.GetText(texts[Math.Clamp(report.Text, 0, texts.Count - 1)]).Replace("{player}", name);
    }

    public Player? Find(BreachReport report) => _team.Players.FirstOrDefault(p => p.Id == report.PlayerId);

    // --- Reaction ---

    public long GetFine(Player player) => Math.Max(50, PlayerMarket.Round(player.WageEur * FineShare));

    /// <summary>Only once per report.</summary>
    public void React(BreachReport report, BreachReaction reaction)
    {
        if (report.Reaction != null) return;
        report.Reaction = reaction;
        if (Find(report) is not { } player)
        {
            report.Result = Tr.T("He does not play here any more.");
            return;
        }
        void Change(double points) => player.Motivation = Math.Clamp(player.Motivation + points, 0, 100);
        void Discipline(double points) => Data.Discipline = Math.Clamp(Data.Discipline + points, 0, 100);

        if (reaction == BreachReaction.Ignore)
        {
            Discipline(-6);
            if (!report.IsWrong) Change(2);
            report.Result = Tr.T("You let it pass. That gets around in the team.");
            return;
        }
        if (reaction == BreachReaction.Fine) _season.Finances.Book(_team, FinanceCategory.Events, GetFine(player));
        if (reaction == BreachReaction.ExtraLaps)
        {
            player.Condition = Math.Min(100, player.Condition + 1);
            player.Freshness = Math.Max(0, player.Freshness - 5);
        }
        if (report.IsWrong)
        {
            // Everybody knows that it was somebody else
            Change(reaction == BreachReaction.Talk ? -6 : -14);
            Discipline(-3);
            report.Result = Tr.F($"It was not {player.ShortName}! The detective has mixed him up with somebody. He is hurt.");
            return;
        }
        bool isTouchy = HumorService.IsTouchy(player);
        switch (reaction)
        {
            case BreachReaction.Talk:
                Change(isTouchy ? -4 : -1);
                Discipline(3);
                report.Result = Tr.F($"{player.ShortName} looks at the floor and promises to behave.");
                break;
            case BreachReaction.ExtraLaps:
                Change(isTouchy ? -7 : -3);
                Discipline(5);
                report.Result = Tr.F($"{player.ShortName} runs his laps. The others count aloud.");
                break;
            default:
                Change(isTouchy ? -10 : -5);
                Discipline(8);
                report.Result = Tr.F($"{player.ShortName} pays {GetFine(player):N0} euros. The team fund says thank you.");
                break;
        }
    }
}
