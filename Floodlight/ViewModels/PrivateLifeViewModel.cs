using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public record HomeRow(HomeType Home, string Name, string Info, string Price, string Obstacle, bool IsHere, string ButtonText)
{
    public bool CanMove => Obstacle == "";
    public bool HasObstacle => !CanMove;
}

public record ActivityRow(LifeActivity Activity, string Name, string Price, string Obstacle)
{
    public bool IsPossible => Obstacle == "";
}

public record WishRow(PartnerWish Wish, string Name);

public partial class ChildRow(ManagerChild child, string age, string info, bool canJoin) : ObservableObject
{
    public ManagerChild Child => child;
    public string Age => age;
    public string Info => info;
    public bool CanJoin => canJoin;

    // The parents decide about the name
    public string Name
    {
        get => child.Name;
        set
        {
            if (!string.IsNullOrWhiteSpace(value)) child.Name = value.Trim();
            OnPropertyChanged();
        }
    }
}

public record HobbyRow(string Id, string Name);

/// <summary>Home and family of the manager. Page behind the career, works with and without a club.</summary>
public partial class PrivateLifeViewModel : ViewModelBase
{
    private readonly PrivateLifeService _service;
    private readonly ManagerCareer _career;
    private readonly GameWorld _gameWorld;
    private DateTime Today => _gameWorld.CurrentDate.Date;
    private PrivateLife Life => _service.Life;

    // First name, last name, birthday, today. Null without a club
    public Func<string, string, DateTime, DateTime, string>? AddSon { get; set; }
    public string ManagerName { get; set; } = "";

    public bool IsEnabled => _service.IsUsable && new SettingsService().Settings.HasPrivateLife;

    public string GetBirthdayText(DateTime today) => _service.GetBirthdayText(today);

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _moneyText = "";
    [ObservableProperty] private List<HomeRow> _homes = [];
    [ObservableProperty] private List<ActivityRow> _activities = [];
    [ObservableProperty] private List<ChildRow> _children = [];
    [ObservableProperty] private List<DetailRow> _partnerFacts = [];
    [ObservableProperty] private string _partnerText = "";
    [ObservableProperty] private bool _isSingle;
    [ObservableProperty] private bool _hasMet;
    [ObservableProperty] private bool _hasPartner;
    [ObservableProperty] private double _harmony;
    [ObservableProperty] private string _harmonyColor = StyleTheme.Good;
    [ObservableProperty] private bool _canPropose;
    [ObservableProperty] private string _proposalHint = "";
    [ObservableProperty] private bool _isSeparating;
    [ObservableProperty] private string _separationText = "";
    [ObservableProperty] private string _childHint = "";
    [ObservableProperty] private bool _hasNoChildren;

    public List<WishRow> Wishes { get; } =
    [
        new(PartnerWish.Nobody, Tr.T("Nobody at the moment")), new(PartnerWish.Woman, Tr.T("A woman")),
        new(PartnerWish.Man, Tr.T("A man")), new(PartnerWish.Either, Tr.T("Both possible"))
    ];

    // The first one is "none"
    public List<HobbyRow> Hobbies { get; }
    public bool HasHobbies => Hobbies.Count > 1;

    public HobbyRow OwnHobby
    {
        get => Hobbies.Find(h => h.Id == Life.OwnHobby) ?? Hobbies[0];
        set
        {
            // The list sends null while it is closed
            if (value == null! || value.Id == Life.OwnHobby) return;
            Life.OwnHobby = value.Id;
            Refresh();
        }
    }

    public WishRow Wish
    {
        get => Wishes.Find(w => w.Wish == Life.Wish) ?? Wishes[0];
        set
        {
            // The list sends null while it is closed
            if (value == null! || value.Wish == Life.Wish) return;
            Life.Wish = value.Wish;
            Refresh();
        }
    }

    public bool WantsChildren
    {
        get => Life.WantsChildren;
        set
        {
            Life.WantsChildren = value;
            Refresh();
        }
    }

    public PrivateLifeViewModel(ManagerCareer career, GameWorld gameWorld)
    {
        _career = career;
        _gameWorld = gameWorld;
        _service = new PrivateLifeService(career, PrivateLifeFile.Load(PathService.PrivateLifePath), Random.Shared);
        Hobbies = [new("", Tr.T("No hobby"))];
        Hobbies.AddRange(_service.OwnHobbies.Select(h => new HobbyRow(h.Id, Tr.F($"{h.Get()} ({FinanceViewModel.FormatFull(h.Price)} per month)"))));
    }

    /// <summary>Nothing happens while it is switched off. Returns the news.</summary>
    public List<string> RunWeek(DateTime today) => IsEnabled ? _service.RunWeek(today) : [];

    [RelayCommand]
    private void Open()
    {
        Message = "";
        IsSeparating = false;
        IsOpen = true;
        Refresh();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsEnabled));
        if (!IsOpen || !_service.IsUsable) return;
        MoneyText = Tr.F($"Own money: {FinanceViewModel.FormatFull(_career.Money)}");

        Homes = _service.Homes.Select(h =>
        {
            bool isHere = h == _service.Home;
            long costs = _service.GetMoveCosts(h);
            string price = h.Price == 0 ? Tr.F($"{FinanceViewModel.FormatFull(h.Rent)} rent per month")
                : Tr.F($"{FinanceViewModel.FormatFull(h.Price)}, {FinanceViewModel.FormatFull(h.Upkeep)} per month");
            // Only of interest if something is sold for it
            if (!isHere && _service.Home.Price > 0)
                price += "\n" + (costs < 0 ? Tr.F($"after the sale {FinanceViewModel.FormatFull(-costs)} remain") : Tr.F($"after the sale {FinanceViewModel.FormatFull(costs)} to pay"));
            return new HomeRow(h, h.Get(), h.GetInfo(), price, _service.GetMoveObstacle(h), isHere, h.Price == 0 ? Tr.T("Rent") : Tr.T("Buy it"));
        }).ToList();
        Activities = _service.Activities.Select(a => new ActivityRow(a, a.Get(), FinanceViewModel.FormatFull(a.Price), _service.GetActivityObstacle(a, Today))).ToList();

        (IsSingle, HasMet, HasPartner) = (Life.Stage == RelationshipStage.Single, Life.Stage == RelationshipStage.Met, _service.HasPartner);
        PartnerText = Life.Stage switch
        {
            RelationshipStage.Single => Life.Wish == PartnerWish.Nobody ? Tr.T("You live alone. If you are looking for somebody, choose it here.") : Tr.T("You live alone. Going out raises the chance to meet somebody."),
            RelationshipStage.Met => Tr.F($"You have met {Life.Partner}. Do you want to see each other again?"),
            RelationshipStage.Couple => Tr.F($"You and {Life.Partner} are a couple."),
            _ => Tr.F($"You and {Life.Partner} are married.")
        };
        PartnerFacts = Life.Stage == RelationshipStage.Single ? [] :
        [
            new(Tr.T("Work"), _service.GetJob()), new(Tr.T("Hobby"), _service.GetHobby()),
            new(Life.Stage switch { RelationshipStage.Met => Tr.T("Met on"), RelationshipStage.Couple => Tr.T("Together since"), _ => Tr.T("Married since") }, $"{Life.StageSince:dd.MM.yyyy}")
        ];
        Harmony = Life.Harmony;
        HarmonyColor = Life.Harmony < 25 ? StyleTheme.Bad : Life.Harmony < 45 ? StyleTheme.Warn : StyleTheme.Good;
        string obstacle = Life.Stage == RelationshipStage.Couple ? _service.GetProposalObstacle(Today) : "";
        CanPropose = Life.Stage == RelationshipStage.Couple && obstacle == "";
        ProposalHint = obstacle == "" ? "" : Tr.T("Marriage:") + " " + obstacle;
        SeparationText = Life.Stage == RelationshipStage.Married ? Tr.T("Really? A divorce costs half of your money.") : Tr.T("Really?");

        Children = Life.Children.Select(c => new ChildRow(c, c.GetAge(Today) == 1 ? Tr.T("1 year") : Tr.F($"{c.GetAge(Today)} years"),
            c.IsInAcademy ? Tr.T("Plays in your academy") : c.GetAge(Today) >= 20 ? Tr.T("Has moved out") : c.IsGirl ? Tr.T("Daughter") : Tr.T("Son"),
            AddSon != null && _service.CanJoinAcademy(c, Today))).ToList();
        HasNoChildren = Children.Count == 0;
        ChildHint = Life.ExpectedBirth is { } birth ? Tr.F($"A child is due around {birth:dd.MM.yyyy}.") : HasPartner && WantsChildren ? _service.GetChildObstacle(Today) : "";
        OnPropertyChanged(nameof(Wish));
        OnPropertyChanged(nameof(OwnHobby));
        OnPropertyChanged(nameof(WantsChildren));
    }

    private void Show(string message)
    {
        Message = message;
        IsSeparating = false;
        Refresh();
    }

    [RelayCommand] private void Move(HomeRow row) => Show(_service.Move(row.Home));
    [RelayCommand] private void Do(ActivityRow row) => Show(_service.Do(row.Activity, Today));
    [RelayCommand] private void Accept() => Show(_service.Accept(Today));
    [RelayCommand] private void Decline() => Show(_service.Decline(Today));
    [RelayCommand] private void Propose() => Show(_service.Propose(Today));
    [RelayCommand] private void AskSeparation() => IsSeparating = !IsSeparating;
    [RelayCommand] private void Separate() => Show(_service.Separate(Today));

    [RelayCommand]
    private void Join(ChildRow row)
    {
        if (AddSon == null) return;
        // A save can be renamed later, the family is not
        if (Life.LastName == "") Life.LastName = ManagerName.Trim().Split(' ')[^1];
        string obstacle = AddSon(row.Child.Name, Life.LastName, row.Child.Born, Today);
        if (obstacle == "") row.Child.IsInAcademy = true;
        Show(obstacle != "" ? obstacle : Tr.F($"{row.Child.Name} plays in your academy now."));
    }
}
