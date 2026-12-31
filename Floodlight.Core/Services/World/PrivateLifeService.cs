using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Home, partner and children of the manager. Everything is voluntary and nothing here changes football.</summary>
public class PrivateLifeService
{
    public const int WeeksUntilProposal = 26;
    private const int DaysBetweenProposals = 60;
    // Somebody new does not wait longer
    private const int MeetingDays = 60;
    private const double SaleShare = 0.9;
    private const double BaseHarmony = 50;
    private const double CrisisHarmony = 25;
    // Per week
    private const double HobbyChance = 0.045;
    // How often the hobby is the reason
    private const double HobbyShare = 0.4;
    private const double MeetChance = 0.03;
    private const double NiceChance = 0.06;
    private const double QuarrelChance = 0.035;
    private const double ChildChance = 0.04;
    private const double BreakupChance = 0.03;
    private const double DivorceChance = 0.015;
    private const int PregnancyDays = 270;
    public const int AcademyAge = 15;
    private const int AdultAge = 19;
    private const int LeavingAge = 20;
    // Also after a hundred years on the bench
    private const int MostChildren = 12;

    private readonly ManagerCareer _career;
    private readonly PrivateLifeFile _file;
    private readonly Random _random;

    public PrivateLife Life => _career.Private;
    public List<HomeType> Homes => _file.Homes;
    public List<LifeActivity> Activities => _file.Activities;
    public List<ManagerHobby> OwnHobbies => _file.OwnHobbies;
    public ManagerHobby? OwnHobby => OwnHobbies.Find(h => h.Id == Life.OwnHobby);
    public bool IsUsable => _file.IsUsable;
    public HomeType Home => Homes.Find(h => h.Id == Life.Home) ?? Homes[0];
    public bool HasPartner => Life.Stage is RelationshipStage.Couple or RelationshipStage.Married;

    public PrivateLifeService(ManagerCareer career, PrivateLifeFile file, Random random)
    {
        _career = career;
        _file = file;
        _random = random;
    }

    private string GetText(string group, int age = 0, ManagerChild? child = null)
    {
        var texts = _file.Texts.GetValueOrDefault(group)?.Where(t => t.Age == age).ToList();
        return texts is not { Count: > 0 } ? "" : Fill(texts[_random.Next(texts.Count)], age, child);
    }

    private string GetHobbyNews(ManagerHobby hobby)
    {
        var all = HasPartner ? hobby.News.Concat(hobby.PartnerNews).ToList() : hobby.News;
        if (all.Count == 0) return "";
        var texts = all.Where(t => !Life.ShownNews.Contains(t.En)).ToList();
        if (texts.Count == 0)
        {
            Life.ShownNews.RemoveAll(shown => all.Exists(t => t.En == shown));
            texts = all;
        }
        var text = texts[_random.Next(texts.Count)];
        Life.ShownNews.Add(text.En);
        return Fill(text);
    }

    /// <summary>Null = this time the hobby is not the reason.</summary>
    private string? GetHobbyText(Func<ManagerHobby, List<LifeText>> getTexts) =>
        OwnHobby is { } hobby && getTexts(hobby) is { Count: > 0 } texts && _random.NextDouble() < HobbyShare ? Fill(texts[_random.Next(texts.Count)]) : null;

    /// <summary>Congratulations for the manager.</summary>
    public string GetBirthdayText(DateTime today)
    {
        int age = today.Year - (_career.BirthDate?.Year ?? today.Year);
        string text = GetText(age % 10 == 0 ? "ownRoundBirthday" : HasPartner && _random.Next(2) == 0 ? "ownBirthdayPartner" : "ownBirthday");
        return text == "" ? Tr.F($"Today you are {age} years old.") : text.Replace("{years}", age.ToString());
    }

    private string Fill(LifeText text, int age = 0, ManagerChild? child = null)
    {
        return text.Get().Replace("{partner}", Life.Partner)
            .Replace("{child}", child?.Name ?? "").Replace("{age}", age.ToString()).Replace("{job}", GetJob()).Replace("{hobby}", GetHobby());
    }

    // The lists in the file can be shorter now
    public string GetJob() => _file.Jobs.ElementAtOrDefault(Life.Job)?.Get() ?? "";
    public string GetHobby() => _file.Hobbies.ElementAtOrDefault(Life.Hobby)?.Get() ?? "";

    /// <summary>Costs, news of the family. Returns the news.</summary>
    public List<string> RunWeek(DateTime today)
    {
        var news = new List<string>();
        if (!IsUsable) return news;
        // Nobody has to starve because of the rent
        _career.Money -= Math.Min(Math.Max(0, _career.Money), (Home.Rent + Home.Upkeep) * 12 / 52);

        if (OwnHobby is { } hobby)
        {
            _career.Money -= Math.Min(Math.Max(0, _career.Money), hobby.Price * 12 / 52);
            if (_random.NextDouble() < HobbyChance) news.Add(GetHobbyNews(hobby));
        }

        if (Life.Stage == RelationshipStage.Met && Life.StageSince is { } met && (today - met).TotalDays > MeetingDays) SetSingle(today);
        if (Life.Stage == RelationshipStage.Single && Life.Wish != PartnerWish.Nobody && _random.NextDouble() < MeetChance) news.Add(Meet(today));
        if (HasPartner) RunRelationship(news, today);

        if (Life.ExpectedBirth <= today) news.Add(AddChild(today));
        foreach (var child in Life.Children)
        {
            int age = child.GetAge(today);
            if (age <= child.ShownAge) continue;
            child.ShownAge = age;
            news.Add(age == AcademyAge && child.LikesFootball ? GetText(child.IsGirl ? "girlsTeam" : "football", 0, child) : GetText("birthday", age, child));
        }
        news.RemoveAll(n => n == "");
        return news;
    }

    private void RunRelationship(List<string> news, DateTime today)
    {
        // Slowly back to normal, so nobody has to look after it every week
        Life.Harmony += (BaseHarmony + Home.Comfort - Life.Harmony) * 0.04;
        double dice = _random.NextDouble();
        if (dice < NiceChance)
        {
            Change(5);
            // Not every nice evening is news
            if (_random.NextDouble() < 0.5) news.Add(GetText("nice"));
        }
        else if (dice < NiceChance + QuarrelChance)
        {
            Change(-_random.Next(6, 19));
            news.Add(GetHobbyText(h => h.Quarrel) ?? GetText("quarrel"));
        }

        if (Life.Harmony >= CrisisHarmony)
        {
            Life.HasCrisis = false;
        }
        else if (!Life.HasCrisis)
        {
            // A warning comes first
            Life.HasCrisis = true;
            news.Add(GetText("crisis"));
        }
        else if (_random.NextDouble() < (Life.Stage == RelationshipStage.Married ? DivorceChance : BreakupChance))
        {
            bool isMarried = Life.Stage == RelationshipStage.Married;
            string? reason = GetHobbyText(h => h.Breakup);
            news.Add(reason == null ? GetText(isMarried ? "divorce" : "breakup")
                : isMarried ? $"{reason} {Tr.T("With the divorce half of your money is gone, you keep the home.")}" : reason);
            if (isMarried) _career.Money -= Math.Max(0, _career.Money) / 2;
            SetSingle(today);
            return;
        }

        if (Life.WantsChildren && Life.ExpectedBirth == null && GetChildObstacle(today) == "" && Life.Harmony > BaseHarmony - 5 && _random.NextDouble() < ChildChance)
        {
            Life.ExpectedBirth = today.AddDays(PregnancyDays + _random.Next(-10, 11));
            news.Add(GetText("expecting"));
        }
    }

    private void Change(double value) => Life.Harmony = Math.Clamp(Life.Harmony + value, 0, 100);

    private void SetSingle(DateTime today)
    {
        (Life.Stage, Life.StageSince, Life.Partner, Life.HasCrisis, Life.WantsChildren, Life.LastProposal) = (RelationshipStage.Single, today, "", false, false, null);
    }

    private string Meet(DateTime today)
    {
        var names = Life.Wish == PartnerWish.Woman || Life.Wish == PartnerWish.Either && _random.Next(2) == 0 ? _file.Women : _file.Men;
        (Life.Partner, Life.Job, Life.Hobby) = (names[_random.Next(names.Count)], _random.Next(Math.Max(1, _file.Jobs.Count)), _random.Next(Math.Max(1, _file.Hobbies.Count)));
        (Life.Stage, Life.StageSince) = (RelationshipStage.Met, today);
        return GetText("meet");
    }

    private string AddChild(DateTime today)
    {
        Life.ExpectedBirth = null;
        bool isGirl = _random.Next(2) == 0;
        var names = (isGirl ? _file.Girls : _file.Boys).Where(n => Life.Children.All(c => c.Name != n)).DefaultIfEmpty(isGirl ? _file.Girls[0] : _file.Boys[0]).ToList();
        var child = new ManagerChild { Name = names[_random.Next(names.Count)], IsGirl = isGirl, Born = today, LikesFootball = _random.NextDouble() < 0.6 };
        Life.Children.Add(child);
        return GetText("birth", 0, child);
    }

    // -----------------------------------------------------------------------
    // What the manager does. The text is the answer.
    // -----------------------------------------------------------------------

    public long GetSaleValue() => (long)(Home.Price * SaleShare);

    /// <summary>What a change of the home costs now, negative = money comes back.</summary>
    public long GetMoveCosts(HomeType home) => home.Price - GetSaleValue();

    public string GetMoveObstacle(HomeType home)
    {
        if (home == Home) return Tr.T("You live here");
        if (GetMoveCosts(home) > _career.Money) return Tr.T("Not enough money.");
        return CountChildrenAtHome() > home.Children ? Tr.T("Too small for your family") : "";
    }

    public int CountChildrenAtHome() => Life.Children.Count(c => c.ShownAge < LeavingAge);

    public string Move(HomeType home)
    {
        if (GetMoveObstacle(home) is { Length: > 0 } obstacle) return obstacle;
        _career.Money -= GetMoveCosts(home);
        if (HasPartner) Change((home.Comfort - Home.Comfort) * 0.8);
        Life.Home = home.Id;
        return Tr.F($"New home: {home.Get()}");
    }

    public string GetActivityObstacle(LifeActivity activity, DateTime today)
    {
        if (Life.LastActivity is { } last && (today - last).TotalDays < 7) return Tr.T("Once a week is enough.");
        if (activity.Price > _career.Money) return Tr.T("Not enough money.");
        return !activity.IsPub && !HasPartner && (activity.Meet == 0 || Life.Stage == RelationshipStage.Met || Life.Wish == PartnerWish.Nobody) ? Tr.T("Only with a partner.") : "";
    }

    public string Do(LifeActivity activity, DateTime today)
    {
        if (GetActivityObstacle(activity, today) is { Length: > 0 } obstacle) return obstacle;
        _career.Money -= activity.Price;
        Life.LastActivity = today;
        if (activity.IsPub)
        {
            _career.Image.Traits[ImageTrait.Drinker] = Math.Min(100, _career.Image.Get(ImageTrait.Drinker) + ImageService.PubNight);
            if (HasPartner) Change(activity.Harmony);
            return GetText("pub");
        }
        if (!HasPartner) return _random.NextDouble() < activity.Meet ? Meet(today) : Tr.T("A nice time, but you have not met anybody.");
        Change(activity.Harmony);
        return Tr.F($"{Life.Partner} enjoyed it.");
    }

    public string Accept(DateTime today)
    {
        if (Life.Stage != RelationshipStage.Met) return "";
        (Life.Stage, Life.StageSince, Life.Harmony) = (RelationshipStage.Couple, today, 65);
        return GetText("couple");
    }

    public string Decline(DateTime today)
    {
        if (Life.Stage == RelationshipStage.Met) SetSingle(today);
        return "";
    }

    public string GetProposalObstacle(DateTime today)
    {
        if (Life.StageSince is { } since && (today - since).TotalDays < WeeksUntilProposal * 7) return Tr.F($"Possible after {since.AddDays(WeeksUntilProposal * 7):dd.MM.yyyy}.");
        return Life.LastProposal is { } last && (today - last).TotalDays < DaysBetweenProposals ? Tr.F($"Possible after {last.AddDays(DaysBetweenProposals):dd.MM.yyyy}.") : "";
    }

    public string Propose(DateTime today)
    {
        if (Life.Stage != RelationshipStage.Couple) return "";
        if (GetProposalObstacle(today) is { Length: > 0 } obstacle) return obstacle;
        if (_random.NextDouble() * 100 > Life.Harmony + 20)
        {
            Life.LastProposal = today;
            return GetText("no");
        }
        (Life.Stage, Life.StageSince) = (RelationshipStage.Married, today);
        Life.Marriages++;
        Change(15);
        return GetText("yes");
    }

    /// <summary>The manager ends it. After a wedding it is as expensive as the other way round.</summary>
    public string Separate(DateTime today)
    {
        if (!HasPartner) return "";
        string text = Tr.F($"You have separated from {Life.Partner}.");
        if (Life.Stage == RelationshipStage.Married) _career.Money -= Math.Max(0, _career.Money) / 2;
        SetSingle(today);
        return text;
    }

    public string GetChildObstacle(DateTime today) =>
        Life.Children.Count >= MostChildren ? Tr.T("Your family is big enough.") : CountChildrenAtHome() >= Home.Children ? Tr.T("There is no room for another child in this home.") : "";

    public bool CanJoinAcademy(ManagerChild child, DateTime today) =>
        child is { LikesFootball: true, IsGirl: false, IsInAcademy: false } && child.GetAge(today) is >= AcademyAge and < AdultAge;
}
