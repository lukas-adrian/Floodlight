using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Asks MainViewModel to go on with another club, null = without a club.</summary>
public record ClubChangedMessage(Team? Team, WorldSeason World);

public record JobRow(Team Team, string League, string Strength, string Place, string Obstacle)
{
    public bool CanApply => Obstacle == "";
}

public record OfferCard(JobOffer Offer, Team Team, string Title, string Text, bool NeedsRelease)
{
    public bool CanSign => !NeedsRelease;
    public bool CanTalk => !Offer.HasTalked;
}

public record StationRow(string Time, string Club, string Matches, string Success, string End);

/// <summary>Board, own contract, offers and career. Also the main page of a manager without a club.</summary>
public partial class CareerViewModel : ViewModelBase
{
    public const double CurveWidth = 400;
    public const double CurveHeight = 90;

    private readonly Team? _team;
    private readonly GameWorld _gameWorld;
    private readonly BoardRoom _boards;
    private readonly CareerService _career;
    private readonly Action<JobOffer> _onSigned;
    private readonly Action? _onResigned;
    private DateTime Today => _gameWorld.CurrentDate.Date;
    private ManagerCareer Career => _career.Career;

    public bool HasClub => _team != null;
    public PrivateLifeViewModel Private { get; }
    public IncomeViewModel Income { get; }
    public ManagerSkillsViewModel Skills { get; }
    public ImageViewModel Image { get; }
    public PrivateMoneyViewModel Money { get; }
    public bool IsMainPage => !Private.IsOpen && !Income.IsOpen && !Skills.IsOpen && !Image.IsOpen && !Money.IsOpen;
    // Angry when the place is in danger
    private const double AngryTrust = 55;
    public Avalonia.Media.Imaging.Bitmap? Picture => ManagerPictures.Get(Career.Picture, _team != null && Trust < AngryTrust ? ManagerMood.Angry : ManagerMood.Usual);
    public bool HasNoPicture => Picture == null;
    // Changes the face
    public ManagerPictureViewModel Face { get; }
    // Opened with a click on the face
    public ManagerCardViewModel Card { get; }
    public string Title => _team?.Name ?? Tr.T("Without a club");

    [ObservableProperty] private List<DetailRow> _boardFacts = [];
    [ObservableProperty] private List<DetailRow> _contractFacts = [];
    [ObservableProperty] private List<DetailRow> _careerFacts = [];
    [ObservableProperty] private double _trust;
    [ObservableProperty] private string _trustText = "";
    [ObservableProperty] private string _trustColor = StyleTheme.Good;
    [ObservableProperty] private AvaloniaList<Point> _curve = new();
    // Answer to the last action
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _extensionText = "";
    [ObservableProperty] private bool _canExtend;
    // Overlay above this page
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContractTalk))]
    private ContractTalkViewModel? _contractTalk;
    public bool HasContractTalk => ContractTalk != null;
    [ObservableProperty] private bool _isResigning;
    [ObservableProperty] private List<OfferCard> _offers = [];
    [ObservableProperty] private bool _hasNoOffers;
    public PagedList<JobRow> Jobs { get; } = new(9);
    public PagedList<StationRow> Stations { get; } = new(6);
    [ObservableProperty] private bool _hasNoJobs;

    // Small club that asks whether the star is serious
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDoubt))]
    private Team? _doubtingClub;
    public bool HasDoubt => DoubtingClub != null;

    /// <summary>Reason why the club cannot be changed right now, empty if it is possible.</summary>
    public Func<string> GetObstacle { get; init; } = () => "";

    public CareerViewModel(Team? team, GameWorld gameWorld, BoardRoom boards, CareerService career, Action<JobOffer> onSigned, Action? onResigned = null)
    {
        _team = team;
        _gameWorld = gameWorld;
        _boards = boards;
        _career = career;
        _onSigned = onSigned;
        _onResigned = onResigned;
        Face = new ManagerPictureViewModel(career.Career.Picture, name =>
        {
            Career.Picture = name;
            ShowPicture();
            Card?.Refresh();
        });
        Private = new PrivateLifeViewModel(career.Career, gameWorld);
        Card = new ManagerCardViewModel(career.Career, gameWorld, Face, () => Private.ManagerName);
        Income = new IncomeViewModel(career.Career);
        Skills = new ManagerSkillsViewModel(career.Career, gameWorld);
        Image = new ImageViewModel(career.Career);
        Money = new PrivateMoneyViewModel(career.Career, gameWorld);
        foreach (ObservableObject page in new ObservableObject[] { Private, Income, Skills, Image, Money })
            page.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IncomeViewModel.IsOpen)) OnPropertyChanged(nameof(IsMainPage));
            };
        Refresh();
    }

    public void OnActivated()
    {
        Message = "";
        DoubtingClub = null;
        IsResigning = false;
        Card.IsOpen = Private.IsOpen = Income.IsOpen = Skills.IsOpen = Image.IsOpen = Money.IsOpen = false;
        ContractTalk = null;
        Refresh();
    }

    private void ShowPicture()
    {
        OnPropertyChanged(nameof(Picture));
        OnPropertyChanged(nameof(HasNoPicture));
    }

    public void Refresh()
    {
        Private.Refresh();
        Income.Refresh();
        Skills.Refresh();
        Image.Refresh();
        Money.Refresh();
        if (_team != null) ShowBoard(_team);
        CareerFacts =
        [
            new(Tr.T("Reputation"), $"{Career.Fame:0.0} ({GetFameText(Career.Fame)})"),
            new(Tr.T("Image"), Career.Image.Known.Count == 0 ? Tr.T("nothing special") : string.Join(", ", Career.Image.Known.Select(ImageService.GetName))),
            new(Tr.T("Own money"), FinanceViewModel.FormatMoney(Career.Money)),
            new(Tr.T("Titles"), Career.Stations.Sum(s => s.Titles).ToString())
        ];

        Offers = Career.Offers.Select(o =>
        {
            var club = _gameWorld.Teams[o.TeamId];
            string clause = o.Contract.HasReleaseClause ? Tr.T("with release clause") : Tr.T("no release clause");
            return new OfferCard(o, club, club.Name, Tr.F($"{club.League.Name}, {FinanceViewModel.FormatMoney(o.Contract.Salary)} per year until {o.Contract.Until:yyyy}, {clause}. Valid until {o.ValidUntil:dd.MM.}"),
                _career.NeedsRelease(o, Today));
        }).ToList();
        HasNoOffers = Offers.Count == 0;

        Jobs.Set(_career.GetFreePosts().Where(t => t.Id != _team?.Id).Select(t =>
        {
            int place = t.League.Table.GetSortedEntries().FindIndex(e => e.Team.Id == t.Id) + 1;
            return new JobRow(t, t.League.Name, PlayerMarket.GetStrength(t).ToString("0.0"), $"{place}.", _career.GetApplyObstacle(t, Today));
        }));
        HasNoJobs = Jobs.Page.Count == 0;

        Stations.Set(Enumerable.Reverse(Career.Stations).Select(s => new StationRow(
            $"{s.From:MM/yyyy} - {s.To?.ToString("MM/yyyy") ?? Tr.T("today")}", s.TeamName, $"{s.Won} / {s.Drawn} / {s.Lost}",
            string.Join(", ", new[]
            {
                s.Titles > 0 ? Tr.F($"{s.Titles} titles") : "", s.Promotions > 0 ? Tr.F($"{s.Promotions} promotions") : "",
                s.Relegations > 0 ? Tr.F($"{s.Relegations} relegations") : ""
            }.Where(t => t != "")), GetReasonText(s.Reason))));
    }

    private void ShowBoard(Team team)
    {
        var board = _boards.Get(team);
        int place = team.League.Table.GetSortedEntries().FindIndex(e => e.Team.Id == team.Id) + 1;
        Trust = board.Trust;
        ShowPicture();
        TrustText = $"{board.Trust:0} %  {GetTrustText(board.Trust)}";
        TrustColor = board.Trust < 55 ? StyleTheme.Bad : board.Trust < 70 ? StyleTheme.Warn : StyleTheme.Good;
        BoardFacts =
        [
            new(Tr.T("President"), board.President),
            new(Tr.T("Board"), GetCalmText(board.Calm)),
            new(Tr.T("Press"), GetPressText(PressService.GetHeat(team, board))),
            new(Tr.T("Goal of the season"), board.GoalPlace == 1 ? Tr.T("Champion") : Tr.F($"Place {board.GoalPlace} or better")),
            new(Tr.T("Present place"), board.JudgedMatches > 0 ? $"{place}." : "-")
        ];

        // 100 at the top, 40 at the bottom
        var points = Career.History.Select(p => p.Trust).Append(board.Trust).ToList();
        if (points.Count == 1) points.Add(board.Trust);
        Curve = new AvaloniaList<Point>(points.Select((t, i) =>
            new Point(CurveWidth * i / (points.Count - 1), CurveHeight * (1 - Math.Clamp((t - 40) / 60, 0, 1)))));

        if (Career.Contract is { } contract)
            ContractFacts =
            [
                new(Tr.T("Runs until"), contract.Until.ToString("dd.MM.yyyy")),
                new(Tr.T("Salary per year"), FinanceViewModel.FormatMoney(contract.Salary)),
                new(Tr.T("Bonus per point"), FinanceViewModel.FormatMoney(contract.PointBonus)),
                new(Tr.T("Bonus for a title or promotion"), FinanceViewModel.FormatMoney(contract.TitleBonus)),
                new(Tr.T("Bonus for the goal"), FinanceViewModel.FormatMoney(contract.GoalBonus)),
                new(Tr.T("Release clause"), contract.HasReleaseClause ? Tr.T("Agreed") : Tr.T("Not agreed"))
            ];
        ExtensionText = _career.GetExtensionObstacle(team, Today);
        CanExtend = ExtensionText == "";
        if (CanExtend) ExtensionText = Tr.T("The board would like to extend your contract.");
        TalkCommand.NotifyCanExecuteChanged();
        LowerGoalCommand.NotifyCanExecuteChanged();
    }

    // --- Texts ---

    private static string GetPressText(PressHeat heat) => heat switch
    {
        PressHeat.Quiet => Tr.T("Quiet, only the local newspaper"),
        PressHeat.Normal => Tr.T("Normal interest"),
        _ => Tr.T("Shark pool")
    };

    public static string GetCalmText(double calm) => (int)Math.Round(calm) switch
    {
        0 => Tr.T("Powder keg"),
        1 => Tr.T("Ejector seat"),
        2 => Tr.T("Nervous"),
        3 => Tr.T("Normal"),
        4 => Tr.T("Composed"),
        _ => Tr.T("Loyal")
    };

    private static string GetTrustText(double trust) => trust switch
    {
        >= 95 => Tr.T("You are the king of the town."),
        >= 85 => Tr.T("You are undisputed."),
        >= 75 => Tr.T("The club stands behind you."),
        >= 65 => Tr.T("There are some critics."),
        >= 55 => Tr.T("Your position is no longer safe."),
        _     => Tr.T("You are about to be dismissed.")
    };

    private static string GetFameText(double fame) => fame switch
    {
        >= 11 => Tr.T("World class"),
        >= 9  => Tr.T("Known all over Europe"),
        >= 7  => Tr.T("Respected"),
        >= 5  => Tr.T("Solid"),
        _     => Tr.T("Hardly known")
    };

    private static string GetReasonText(DepartureReason reason) => reason switch
    {
        DepartureReason.Dismissed     => Tr.T("Dismissed"),
        DepartureReason.Resigned      => Tr.T("Resigned"),
        DepartureReason.ContractEnded => Tr.T("Contract ended"),
        DepartureReason.OtherClub     => Tr.T("Other club"),
        _                             => ""
    };

    // --- Actions ---

    private bool CanTalk() => _team != null && _career.CanTalk(Today);

    [RelayCommand(CanExecute = nameof(CanTalk))]
    private void Talk()
    {
        Message = _career.Talk(_team!, Today);
        Refresh();
    }

    private bool CanLowerGoal() => _team != null && _career.CanTalkAboutGoal(_team);

    [RelayCommand(CanExecute = nameof(CanLowerGoal))]
    private void LowerGoal()
    {
        Message = _career.LowerGoal(_team!);
        Refresh();
    }

    // --- Contract ---

    [RelayCommand]
    private void Extend()
    {
        if (_team != null && _career.GetExtensionObstacle(_team, Today) == "") OpenTalk(_career.StartExtension(_team, Today), null);
    }

    [RelayCommand]
    private void Negotiate(OfferCard? card)
    {
        if (card is { CanTalk: true }) OpenTalk(_career.StartOfferTalk(card.Offer, Today), card.Offer);
    }

    private void OpenTalk(ContractTalk talk, JobOffer? offer) => ContractTalk = new ContractTalkViewModel(talk, Today, finished =>
    {
        _career.FinishTalk(finished, offer, Today);
        ContractTalk = null;
        Message = finished.IsAgreed && offer != null ? Tr.T("Agreed. Now you still have to sign.") : "";
        Refresh();
    });

    [RelayCommand]
    private void Apply(JobRow? row)
    {
        if (row == null) return;
        DoubtingClub = null;
        if (row.CanApply && _career.HasDoubts(row.Team))
        {
            DoubtingClub = row.Team;
            Message = _career.WasHereBefore(row.Team) ? Tr.F($"{row.Team.Name}: You were one of us. But are you not much too good for us by now?")
                : Tr.F($"{row.Team.Name}: You? Here? You are much too good for us! Is this a joke?");
            return;
        }
        Message = _career.Apply(row.Team, Today).Text;
        Refresh();
    }

    /// <summary>Answer to the doubts: "waiver" = for half of the money, "no" = he does not apply.</summary>
    [RelayCommand]
    private void AnswerDoubt(string answer)
    {
        if (DoubtingClub is not { } club) return;
        DoubtingClub = null;
        Message = answer == "no" ? "" : _career.Apply(club, Today, answer == "waiver").Text;
        Refresh();
    }

    [RelayCommand]
    private void AskForRelease(OfferCard? card)
    {
        if (card == null) return;
        Message = _career.AskForRelease(_team!, card.Offer).Text;
        Refresh();
    }

    [RelayCommand]
    private void Decline(OfferCard? card)
    {
        if (card == null) return;
        Career.Offers.Remove(card.Offer);
        Career.Refusals[card.Team.Id] = Today;
        Refresh();
    }

    [RelayCommand]
    private void Sign(OfferCard? card)
    {
        if (card == null) return;
        Message = GetObstacle();
        if (Message == "") _onSigned(card.Offer);
    }

    // Asks again before it is final
    [RelayCommand] private void StartResigning() => IsResigning = true;
    [RelayCommand] private void StopResigning() => IsResigning = false;

    [RelayCommand]
    private void Resign()
    {
        Message = GetObstacle();
        if (Message == "") _onResigned?.Invoke();
    }
}
