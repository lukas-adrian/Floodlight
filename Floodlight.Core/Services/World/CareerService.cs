using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Contract, talks with the board and offers of other clubs for the manager of the player.</summary>
public class CareerService
{
    private const int DaysBetweenTalks = 365;
    private const int DaysBetweenExtensions = 28;
    private const int OfferDays = 21;
    private const int RefusalDays = 90;
    private const int MaxGoalTalks = 3;
    private const double ExtensionTrust = 70;
    // Without a club: after this time some club changes its manager for him
    private const int DaysUntilRescue = 42;
    private const double RescueChance = 0.25;
    // What the best popularity adds to the chance of an application
    private const double ImageShare = 0.15;
    private const int MaxHistory = 60;
    // So much better known than the club: it does not believe that he will stay
    private const double DoubtGap = 1.0;
    private const double DoubtPerPoint = 0.4;
    private const double MinDoubtChance = 0.05;
    private const double FormerClubBonus = 0.4;
    private const double WaiverBonus = 0.35;
    public const double WaiverShare = 0.5;

    private readonly GameWorld _gameWorld;
    private readonly BoardRoom _boards;
    private readonly Random _random;
    private readonly ImageService _image;

    public ManagerCareer Career => _gameWorld.TransferState.Career;

    public CareerService(GameWorld gameWorld, BoardRoom boards, Random random)
    {
        _gameWorld = gameWorld;
        _boards = boards;
        _random = random;
        _image = new ImageService(gameWorld);
    }

    // --- Contract ---

    private void PaySalary(ManagerContract contract, DateTime today, int season)
    {
        double days = Career.PaidUntil is { } last ? Math.Clamp((today - last).TotalDays, 0, 366) : 7;
        long salary = (long)(contract.Salary * days / 365);
        Career.PaidUntil = today;
        Career.Money += salary;
        Career.GetIncome(season).Salary += salary;
    }

    private static int GetSeason(DateTime today) => PlayerMarket.GetSeasonEnd(today) - 1;

    public static DateTime GetContractEnd(DateTime today, int years) => new(PlayerMarket.GetSeasonEnd(today) + years - 1, 6, 30);

    /// <summary>What a club offers. A well known manager gets more.</summary>
    public ManagerContract CreateContract(Team team, DateTime today, int years)
    {
        double fame = Math.Clamp(1 + (Career.Fame - PlayerMarket.GetStrength(team)) * 0.15, 0.8, 1.6);
        double salary = Math.Max(12_000, PlayerMarket.GetLevel(team) * 0.03 * fame);
        return new ManagerContract
        {
            Salary = PlayerMarket.Round(salary), PointBonus = PlayerMarket.Round(salary * 0.005), TitleBonus = PlayerMarket.Round(salary * 0.3),
            GoalBonus = PlayerMarket.Round(salary * 0.15), Until = GetContractEnd(today, years)
        };
    }

    /// <summary>New game or a save from before the boards: the manager is already at the club.</summary>
    public void Start(Team team, DateTime today)
    {
        if (Career.Stations.Count > 0) return;
        Career.Fame = PlayerMarket.GetStrength(team);
        Join(team, CreateContract(team, today, 2), today);
    }

    private void Join(Team team, ManagerContract contract, DateTime today)
    {
        Career.Contract = contract;
        Career.Offers.Clear();
        Career.History.Clear();
        (Career.LastTalk, Career.LastExtension, Career.GoalTalks) = (null, null, 0);
        Career.PaidUntil = today.Date;
        Career.Stations.Add(new CareerStation { TeamId = team.Id, TeamName = team.Name, From = today.Date });
        _boards.Appoint(team, today);
    }

    /// <summary>Ends the time at the club. What has been built there is kept for a return.</summary>
    public void Leave(Team team, DepartureReason reason, DateTime today)
    {
        // The rest of the contract is paid in part after a dismissal
        if (reason == DepartureReason.Dismissed && Career.Contract is { } contract)
        {
            long severance = (long)(contract.Salary * Math.Max(0, (contract.Until - today).TotalDays) / 365 * 0.6);
            Career.Money += severance;
            Career.GetIncome(GetSeason(today)).Severance += severance;
        }
        Career.Fame = Math.Round(Math.Max(1, Career.Fame - reason switch
        {
            DepartureReason.Dismissed => 0.5,
            DepartureReason.Resigned  => 0.2,
            _                         => 0
        }), 2);
        if (Career.Station is { } station) (station.To, station.Reason) = (today.Date, reason);
        Career.Contract = null;
        // They have just parted
        Career.Refusals[team.Id] = today;

        var state = _gameWorld.TransferState;
        if (_gameWorld.HomeGround is { } ground && ground.TeamId == team.Id)
        {
            BankManager.Close(team, ground);
            state.FormerGrounds[team.Id] = ground;
        }
        if (_gameWorld.Youth is { } youth && youth.TeamId == team.Id) state.FormerYouth[team.Id] = youth;
        (_gameWorld.HomeGround, _gameWorld.Youth) = (null, null);
        team.GroundsAttraction = team.GroundsTraining = team.GroundsSafety = team.GroundsTrust = 0;
        state.LeaveClub();
        _boards.Dismiss(team, today);
        // The Sunday is already over
        if (_gameWorld.CurrentDate.DayOfWeek == DayOfWeek.Sunday) _gameWorld.CurrentDate = _gameWorld.CurrentDate.Date.AddDays(1);
        // It was not the fault of the board
        if (reason != DepartureReason.Dismissed) _boards.Get(team).Dismissals--;
    }

    /// <summary>Signs the offer. The manager has to have left his old club.</summary>
    public void Accept(JobOffer offer, DateTime today)
    {
        var team = _gameWorld.Teams[offer.TeamId];
        var state = _gameWorld.TransferState;
        if (state.FormerGrounds.Remove(team.Id, out var ground)) _gameWorld.HomeGround = ground;
        if (state.FormerYouth.Remove(team.Id, out var youth)) _gameWorld.Youth = youth;
        Join(team, offer.Contract, today);
    }

    /// <summary>Why the board does not want to talk about a new contract, empty if it does.</summary>
    public string GetExtensionObstacle(Team team, DateTime today)
    {
        if (Career.Contract is not { } contract) return Tr.T("You have no club.");
        if ((contract.Until - today).TotalDays > 540) return Tr.T("Your contract still runs long enough.");
        if (Career.LastExtension is { } last && (today - last).TotalDays < DaysBetweenExtensions) return Tr.T("The board does not want to talk about it again so soon.");
        return _boards.Get(team).Trust < ExtensionTrust ? Tr.T("The board first wants to see better results.") : "";
    }

    /// <summary>Talk about a new contract. Call FinishTalk with it at the end.</summary>
    public ContractTalk StartExtension(Team team, DateTime today)
    {
        var board = _boards.Get(team);
        var offer = CreateContract(team, today, board.Trust >= 85 ? 4 : 3);
        // Nobody gets less than before
        offer.Salary = Math.Max(offer.Salary, Career.Contract?.Salary ?? 0);
        return new ContractTalk(ContractTalkKind.Extension, team, board, offer, today, _random, Career.Skills.GetEffect(ManagerSkill.Negotiation));
    }

    /// <summary>First contract of a new game.</summary>
    public ContractTalk StartFirstTalk(Team team, DateTime today) =>
        new(ContractTalkKind.Start, team, _boards.Get(team), Career.Contract ?? CreateContract(team, today, 2), today, _random, Career.Skills.GetEffect(ManagerSkill.Negotiation));

    public ContractTalk StartOfferTalk(JobOffer offer, DateTime today)
    {
        var team = _gameWorld.Teams[offer.TeamId];
        return new ContractTalk(ContractTalkKind.NewClub, team, _boards.Get(team), offer.Contract, today, _random, Career.Skills.GetEffect(ManagerSkill.Negotiation));
    }

    /// <summary>offer = the job offer if it was about another club. The new club still needs a signature.</summary>
    public void FinishTalk(ContractTalk talk, JobOffer? offer, DateTime today)
    {
        // Who has only listened can come back
        bool hasDemanded = talk.Patience < ContractTalk.MaxPatience;
        switch (talk.Kind)
        {
            case ContractTalkKind.Start:
                if (talk.IsAgreed) Career.Contract = talk.Offer;
                break;
            case ContractTalkKind.Extension:
                if (talk.IsAgreed) Career.Contract = talk.Offer;
                if (talk.IsAgreed || hasDemanded) Career.LastExtension = today;
                if (talk.IsOver && !talk.IsAgreed) _boards.Get(talk.Team).Trust = Math.Max(0, _boards.Get(talk.Team).Trust - 4);
                break;
            case ContractTalkKind.NewClub when offer != null:
                if (talk.IsOver && !talk.IsAgreed)
                {
                    Career.Offers.Remove(offer);
                    Career.Refusals[talk.Team.Id] = today;
                    break;
                }
                offer.Contract = talk.Offer;
                offer.HasTalked = talk.IsAgreed || hasDemanded;
                break;
        }
    }

    // --- Talks ---

    public bool CanTalk(DateTime today) => Career.LastTalk is not { } last || (today - last).TotalDays >= DaysBetweenTalks;

    /// <summary>Only helps in a crisis, and it can go wrong.</summary>
    public string Talk(Team team, DateTime today)
    {
        var board = _boards.Get(team);
        Career.LastTalk = today;
        if (board.Trust >= 75) return Tr.F($"{board.President}: Everything is fine, what do you want from me?");
        if (_random.NextDouble() < 0.25 - Career.Skills.GetEffect(ManagerSkill.Charisma) * 0.15)
        {
            board.Trust = Math.Max(0, board.Trust - 3);
            return Tr.F($"{board.President} does not want to hear excuses. There was a quarrel.");
        }
        board.Trust += _random.Next(4, 10);
        return Tr.F($"{board.President} believes in you and gives you more time.");
    }

    public bool CanTalkAboutGoal(Team team) => Career.GoalTalks < MaxGoalTalks && _boards.Get(team) is { JudgedMatches: 0, GoalPlace: > 0 } board
        && board.GoalPlace < team.League.Teams.Count;

    /// <summary>One place less. The board gives in if it has asked too much.</summary>
    public string LowerGoal(Team team)
    {
        var board = _boards.Get(team);
        Career.GoalTalks++;
        double chance = 0.35 + (board.RealisticPlace - board.GoalPlace) * 0.15 + (board.Calm - 3) * 0.08;
        board.Trust = Math.Max(0, board.Trust - 1);
        if (_random.NextDouble() < chance)
        {
            board.GoalPlace++;
            return Tr.F($"{board.President}: All right, place {board.GoalPlace} is enough.");
        }
        board.Trust = Math.Max(0, board.Trust - 2);
        return Tr.F($"{board.President}: No, it stays at place {board.GoalPlace}.");
    }

    // --- Offers ---

    /// <summary>Clubs without a manager, the strongest first.</summary>
    public List<Team> GetFreePosts() => _gameWorld.Leagues.Values.SelectMany(l => l.Teams)
        .Where(t => t.FirstTeamId == null && _boards.Get(t).VacantUntil != null).OrderByDescending(PlayerMarket.GetStrength).ToList();

    public string GetApplyObstacle(Team team, DateTime today) =>
        Career.Offers.Any(o => o.TeamId == team.Id) ? Tr.T("Offer received")
        : Career.Refusals.TryGetValue(team.Id, out var date) && (today - date).TotalDays < RefusalDays ? Tr.T("Refused") : "";

    /// <summary>A small club thinks that a star would soon be gone again.</summary>
    public bool HasDoubts(Team team) => Career.Fame - PlayerMarket.GetStrength(team) > DoubtGap;

    public bool WasHereBefore(Team team) => Career.Stations.Any(s => s.TeamId == team.Id);

    /// <summary>Chance that the club wants him. With doubts a waiver helps, and so does an old friendship.</summary>
    public double GetChance(Team team, bool isWaiver = false)
    {
        double gap = Career.Fame - PlayerMarket.GetStrength(team);
        if (!HasDoubts(team)) return Math.Clamp(0.6 + gap * 0.6 + Career.Skills.GetEffect(ManagerSkill.Charisma) * 0.15
            + ManagerImage.GetEffect((Career.Image.Public + Career.Image.Media) / 2) * ImageShare, 0, 1);
        return Math.Min(1, Math.Max(MinDoubtChance, 1 - (gap - DoubtGap) * DoubtPerPoint)
            + (WasHereBefore(team) ? FormerClubBonus : 0) + (isWaiver ? WaiverBonus : 0));
    }

    /// <summary>The answer comes at once. isWaiver = he offers to work for half of the usual contract.</summary>
    public (bool Success, string Text) Apply(Team team, DateTime today, bool isWaiver = false)
    {
        double chance = GetChance(team, isWaiver);
        if (GetApplyObstacle(team, today) != "" || _random.NextDouble() >= chance)
        {
            Career.Refusals[team.Id] = today;
            return (false, HasDoubts(team) ? Tr.F($"{team.Name}: You are too good for us. Next year you would be gone again.")
                : Tr.F($"{team.Name}: Thank you, but we are looking for somebody else."));
        }
        AddOffer(team, today, isWaiver ? WaiverShare : 1);
        return (true, Tr.F($"{team.Name} would like to hire you."));
    }

    private void AddOffer(Team team, DateTime today, double share = 1)
    {
        var contract = CreateContract(team, today, _random.Next(2, 4));
        (contract.Salary, contract.PointBonus) = (PlayerMarket.Round(contract.Salary * share), PlayerMarket.Round(contract.PointBonus * share));
        (contract.TitleBonus, contract.GoalBonus) = (PlayerMarket.Round(contract.TitleBonus * share), PlayerMarket.Round(contract.GoalBonus * share));
        contract.HasReleaseClause = _random.NextDouble() < 0.4;
        Career.Offers.Add(new JobOffer { TeamId = team.Id, Contract = contract, ValidUntil = today.AddDays(OfferDays) });
        // The club waits for the answer
        var board = _boards.Get(team);
        if (board.VacantUntil < today.AddDays(OfferDays + 1)) board.VacantUntil = today.AddDays(OfferDays + 1);
    }

    public bool NeedsRelease(JobOffer offer, DateTime today) => Career.Contract is { HasReleaseClause: false } contract && !offer.IsReleased
        && (contract.Until - today).TotalDays > 30;

    /// <summary>A board that is not convinced lets him go gladly. To ask costs trust in any case.</summary>
    public (bool Success, string Text) AskForRelease(Team team, JobOffer offer)
    {
        var board = _boards.Get(team);
        bool isReleased = _random.NextDouble() < Math.Clamp((90 - board.Trust) / 40, 0.1, 0.95);
        board.Trust = Math.Max(0, board.Trust - 6);
        offer.IsReleased = isReleased;
        if (!isReleased) Career.Offers.Remove(offer);
        return (isReleased, isReleased ? Tr.F($"{board.President}: If you want to go, then go.") : Tr.F($"{board.President}: You have a contract. You stay here."));
    }

    // --- Week and season ---

    /// <summary>Salary, trust curve and new offers. team = null without a club. Returns news.</summary>
    public List<string> RunWeek(Team? team, DateTime today)
    {
        var news = new List<string>();
        foreach (var offer in Career.Offers.Where(o => o.ValidUntil < today || _boards.Get(_gameWorld.Teams[o.TeamId]).VacantUntil == null).ToList())
            Career.Offers.Remove(offer);

        if (Career.Skills.Learn(today, team != null) != null) news.Add(Tr.T("Your course is over. You have learned a lot."));
        if (team != null && Career.Contract is { } contract)
        {
            PaySalary(contract, today, GetSeason(today));
            Career.History.Add(new TrustPoint(today, _boards.Get(team).Trust));
            if (Career.History.Count > MaxHistory) Career.History.RemoveAt(0);
        }
        // The public forgets slowly, so there is always a club that is small enough
        else Career.Fame = Math.Round(Math.Max(1, Career.Fame - 0.01), 2);

        news.AddRange(_image.RunWeek(team, today));
        double strength = team != null ? PlayerMarket.GetStrength(team) : 0;
        foreach (var club in GetFreePosts().Where(c => c.Id != team?.Id && GetApplyObstacle(c, today) == ""))
        {
            double level = PlayerMarket.GetStrength(club);
            // Nobody asks the manager of a clearly better club
            if (level > Career.Fame + 0.5 || level < Career.Fame - 2.5 || team != null && level < strength - 0.3) continue;
            if (Career.Offers.Count >= 3 || _random.NextDouble() >= (team == null ? 0.12 : 0.05)) continue;
            AddOffer(club, today);
            news.Add(Tr.F($"{club.Name} would like to hire you as the manager."));
        }

        if (team == null && Career.Offers.Count == 0 && Career.Stations.LastOrDefault()?.To is { } end && (today - end).TotalDays >= DaysUntilRescue
            && _random.NextDouble() < RescueChance && FindRescue(today) is { } rescue)
        {
            if (_boards.Get(rescue).VacantUntil == null) _boards.Dismiss(rescue, today);
            AddOffer(rescue, today);
            news.Add(Tr.F($"{rescue.Name} would like to hire you as the manager."));
        }
        return news;
    }

    /// <summary>The least satisfied club within reach, or the weakest of all. So the manager never stays without a club for ever.</summary>
    private Team? FindRescue(DateTime today)
    {
        var clubs = _gameWorld.Leagues.Values.SelectMany(l => l.Teams).Where(t => t.FirstTeamId == null && GetApplyObstacle(t, today) == "").ToList();
        return clubs.Where(t => PlayerMarket.GetStrength(t) is var level && level <= Career.Fame + 0.3 && level >= Career.Fame - 2.5).MinBy(t => _boards.Get(t).Trust)
            ?? clubs.MinBy(PlayerMarket.GetStrength);
    }

    /// <summary>Result of a match of the manager, for the career and the bonus.</summary>
    public void AddMatch(int goals, int against)
    {
        if (Career.Station is not { } station) return;
        if (goals > against) station.Won++;
        else if (goals == against) station.Drawn++;
        else station.Lost++;
        _image.AddMatch(goals, against);
        if (Career.Contract is not { } contract) return;
        long bonus = contract.PointBonus * (goals > against ? 3 : goals == against ? 1 : 0);
        Career.Money += bonus;
        Career.GetIncome(GetSeason(_gameWorld.CurrentDate)).Bonus += bonus;
    }

    /// <summary>Bonuses, fame and titles. place = final place, starting at 1. Call this before the boards get new goals.</summary>
    public void EndSeason(Team team, League league, List<LeagueTableEntry> table, SeasonEndReport report)
    {
        int place = table.FindIndex(e => e.Team.Id == team.Id) + 1;
        if (place == 0 || Career.Contract is not { } contract || Career.Station is not { } station) return;
        int titles = (place == 1 ? 1 : 0) + report.Cups.Count(c => c.WinnerId == team.Id);
        // A supercup is a title, but the contract pays nothing for it
        int paid = titles - report.Cups.Count(c => c.WinnerId == team.Id && c.IsSupercup);
        bool isUp = report.Moves.Any(m => m.IsPromotion && m.Team.Id == team.Id), isDown = report.Moves.Any(m => !m.IsPromotion && m.Team.Id == team.Id);
        station.Titles += titles;
        _image.EndSeason(titles, isUp, isDown);
        if (isUp) station.Promotions++;
        if (isDown) station.Relegations++;

        var board = _boards.Get(team);
        long bonus = paid * contract.TitleBonus + (isUp && place != 1 ? contract.TitleBonus : 0) + (board.GoalPlace > 0 && place <= board.GoalPlace ? contract.GoalBonus : 0);
        Career.Money += bonus;
        // Also the weeks after the last match, or the whole season if it was only simulated
        PaySalary(contract, new DateTime(report.Year + 1, 7, 1), report.Year);
        // The new season can already have begun
        Career.GetIncome(report.Year).Bonus += bonus;
        // The salary follows the league
        if (isUp) contract.Salary = PlayerMarket.Round(contract.Salary * 1.2);
        if (isDown) contract.Salary = PlayerMarket.Round(contract.Salary * 0.8);

        // As good as the club that usually ends on this place
        double result = table.Select(e => PlayerMarket.GetStrength(e.Team)).OrderDescending().ElementAt(place - 1) + titles * 0.4 + (isUp ? 0.4 : 0) - (isDown ? 0.3 : 0);
        Career.Fame = Math.Round(Math.Max(1, Career.Fame * 0.65 + result * 0.35 + (result > Career.Fame ? 0.15 : 0)), 2);
        Career.GoalTalks = 0;
    }

    public bool IsContractOver(DateTime today) => Career.Contract is { } contract && contract.Until.Date <= today.Date;
}
