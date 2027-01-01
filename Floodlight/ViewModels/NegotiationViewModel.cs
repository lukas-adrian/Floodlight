using Floodlight.Services;
using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record NegotiationLine(string Text, string Color, bool IsOwn)
{
    public Avalonia.Layout.HorizontalAlignment Alignment =>
        IsOwn ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Left;
}

/// <summary>The meeting itself: fee or loan with the club, then the contract with the player.</summary>
public partial class NegotiationViewModel : ViewModelBase
{
    private static string OwnColor => StyleTheme.OwnRow;
    private static string OtherColor => StyleTheme.Field;
    private static string GoodColor => StyleTheme.GoodRow;
    private static string BadColor => StyleTheme.BadRow;
    // First own proposal, as share of the demand
    private const double OpeningShare = 0.85;

    private readonly Negotiation _negotiation;
    private readonly DateTime _today;
    private readonly Func<long, long> _getSeasonEnd;
    private readonly Action _onFinished;

    public string Title { get; }
    public string Subtitle { get; }
    public string RivalText { get; }
    public List<DetailRow> Facts { get; }
    public ObservableCollection<NegotiationLine> Lines { get; } = new();
    public ObservableCollection<DetailRow> Demand { get; } = new();

    // Transfer or loan
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Money))]
    private decimal _fee;
    public List<int> WageShares { get; } = [100, 75, 50, 25, 0];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Money))]
    private int _wageShare = 100;
    [ObservableProperty] private bool _hasOption;
    [ObservableProperty] private decimal _option;

    // Contract
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Money))]
    private decimal _wage;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UntilText))]
    private int _years = 2;
    public List<int> YearChoices { get; } = [1, 2, 3, 4, 5];
    [ObservableProperty] private decimal _appearanceBonus;
    [ObservableProperty] private decimal _goalBonus;
    [ObservableProperty] private decimal _cleanSheetBonus;
    [ObservableProperty] private decimal _successBonus;
    [ObservableProperty] private bool _hasReleaseClause;
    [ObservableProperty] private decimal _releaseClause;

    public bool IsClubStage => _negotiation.Stage == NegotiationStage.Club;
    public bool IsPlayerStage => _negotiation.Stage == NegotiationStage.Player;
    public bool IsLoanStage => IsClubStage && _negotiation.IsLoan;
    public bool IsRunning => IsClubStage || IsPlayerStage;
    public bool IsOver => !IsRunning;
    public bool IsKeeper => _negotiation.Player.Position == Position.GK;
    public bool IsFieldPlayer => !IsKeeper;
    public string TemperText => _negotiation.Temper switch
    {
        < 0.3 => Tr.T("very patient"),
        < 0.6 => Tr.T("normal"),
        _     => Tr.T("easily annoyed")
    };
    public string PatienceText => new string('\u25CF', _negotiation.Patience) + new string('\u25CB', Math.Max(0, 5 - _negotiation.Patience));
    // Placeholder until there are faces, Mood chooses the face and Anger is the strength of the morph
    public NegotiationMood Mood => _negotiation.Mood;
    public double Anger => _negotiation.Anger;
    public string MoodText => Tr.Name(Mood);
    public string MoodFace => Mood switch
    {
        NegotiationMood.Happy    => "\U0001F600",
        NegotiationMood.Friendly => "\U0001F642",
        NegotiationMood.Neutral  => "\U0001F610",
        NegotiationMood.Annoyed  => "\U0001F612",
        NegotiationMood.Angry    => "\U0001F620",
        _                        => "\U0001F602"
    };
    public string DemandTitle => IsPlayerStage ? Tr.F($"{_negotiation.Player.ShortName} wants") : Tr.F($"{_negotiation.Club.Name} wants");
    public string UntilText => Tr.F($"until 30.06.{GetEnd(Years)}");

    public NegotiationViewModel(Negotiation negotiation, DateTime today, Func<long, long> getSeasonEnd, Action onFinished)
    {
        _negotiation = negotiation;
        _today = today;
        _getSeasonEnd = getSeasonEnd;
        _onFinished = onFinished;

        var player = negotiation.Player;
        Title = $"{player.FullName} ({Tr.Short(player.Position)}, {player.MainSkill:0.0})";
        Subtitle = negotiation.Appointment.Kind switch
        {
            AppointmentKind.Buy  => Tr.F($"Transfer from {negotiation.Club.Name}"),
            AppointmentKind.Loan => Tr.F($"Loan from {negotiation.Club.Name}"),
            AppointmentKind.Free => Tr.F($"Free transfer from {negotiation.Club.Name} on July 1st"),
            _                    => Tr.T("New contract")
        };
        RivalText = negotiation.Rival != null ? Tr.F($"{negotiation.Rival.Name} is interested too.") : "";
        Facts =
        [
            new(Tr.T("Age"), player.GetAge(today).ToString()),
            new(Tr.T("Value"), FinanceViewModel.FormatMoney(PlayerMarket.GetValue(player, today))),
            new(Tr.T("Wage now"), FinanceViewModel.FormatMoney(player.WageEur)),
            new(Tr.T("Contract until"), $"30.06.{player.ContractValidUntil}"),
            new(Tr.T("Your wages"), FinanceViewModel.FormatMoney((long)ClubFinances.GetWages(negotiation.Team)))
        ];
        ReleaseClause = PlayerMarket.Round(PlayerMarket.GetValue(player, today, contractYears: 3) * 2.0);
        Option = negotiation.UsualOption;
        StartStage();
    }

    /// <summary>What is there and what would be left with the numbers of the own offer.</summary>
    public List<ReviewRow> Money
    {
        get
        {
            long balance = _negotiation.Team.TransferBudgetEur;
            long fee = IsClubStage ? (long)Fee : _negotiation.AgreedFee;
            bool comesNow = _negotiation.Appointment.Kind is AppointmentKind.Buy or AppointmentKind.Loan;
            double restOfSeason = Math.Clamp((new DateTime(PlayerMarket.GetSeasonEnd(_today), 6, 30) - _today).TotalDays / 365, 0, 1);
            // The wage of a transfer is not known before the player has talked
            double wage = !comesNow ? 0 : IsLoanStage ? _negotiation.Player.WageEur * WageShare / 100.0 : IsPlayerStage ? (double)Wage : 0;
            long end = _getSeasonEnd(fee) - (long)(wage * restOfSeason);

            static ReviewRow Row(string name, long amount) =>
                new(name, FinanceViewModel.FormatMoney(amount), amount < 0 ? ReviewRow.Bad : ReviewRow.Good);
            var rows = new List<ReviewRow> { Row(Tr.T("In the account"), balance) };
            if (comesNow) rows.Add(Row(IsClubStage ? Tr.T("Left after this offer") : Tr.T("Left after the fee"), balance - fee));
            rows.Add(Row(!comesNow ? Tr.T("Expected at the end of the season") : wage > 0 ? Tr.T("Then at the end of the season, with his wage")
                : Tr.T("Then at the end of the season, without his wage"), end));
            return rows;
        }
    }

    private int GetEnd(int years) => _negotiation.Appointment.Kind switch
    {
        // From the next season on
        AppointmentKind.Extend => Math.Max(_negotiation.Player.ContractValidUntil, PlayerMarket.GetSeasonEnd(_today) + years),
        AppointmentKind.Free   => PlayerMarket.GetSeasonEnd(_today) + years,
        _                      => PlayerMarket.GetSeasonEnd(_today) + years - 1
    };

    /// <summary>First own proposal for the club or the player.</summary>
    private void StartStage()
    {
        if (_negotiation.Refusal != "")
        {
            Lines.Add(new NegotiationLine(Tr.F($"We would like to have you at {_negotiation.Team.Name}."), OwnColor, true));
            Lines.Add(new NegotiationLine(_negotiation.Refusal, BadColor, false));
            Lines.Add(new NegotiationLine(Tr.F($"{_negotiation.Player.ShortName} does not want to play for {_negotiation.Team.Name}. The good name of the club is not enough yet."), OtherColor, false));
            Refresh();
            return;
        }
        if (IsClubStage)
        {
            Fee = PlayerMarket.Round(_negotiation.ClubDemand * OpeningShare);
            Lines.Add(new NegotiationLine(_negotiation.IsLoan
                ? Tr.F($"{_negotiation.Club.Name}: We could lend the player for {_negotiation.ClubDemand:N0} euros.")
                : Tr.F($"{_negotiation.Club.Name}: We want {_negotiation.ClubDemand:N0} euros."), OtherColor, false));
        }
        else
        {
            var demand = _negotiation.PlayerDemand;
            Wage = PlayerMarket.Round(demand.Wage * OpeningShare);
            Years = demand.Years;
            AppearanceBonus = demand.AppearanceBonus;
            GoalBonus = demand.GoalBonus;
            CleanSheetBonus = demand.CleanSheetBonus;
            Lines.Add(new NegotiationLine(Tr.F($"{_negotiation.Player.ShortName}: I imagine {demand.Wage:N0} euros per season."), OtherColor, false));
        }
        Refresh();
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(Mood));
        OnPropertyChanged(nameof(Anger));
        OnPropertyChanged(nameof(MoodText));
        OnPropertyChanged(nameof(MoodFace));
        Demand.Clear();
        if (IsClubStage)
        {
            Demand.Add(new DetailRow(_negotiation.IsLoan ? Tr.T("Loan fee") : Tr.T("Transfer fee"), FinanceViewModel.FormatMoney(_negotiation.ClubDemand)));
            if (_negotiation.IsLoan)
            {
                Demand.Add(new DetailRow(Tr.T("Wage"), Tr.T("all paid by you")));
                Demand.Add(new DetailRow(Tr.T("Usual buy option"), FinanceViewModel.FormatMoney(_negotiation.UsualOption)));
            }
        }
        else if (IsPlayerStage)
        {
            var demand = _negotiation.PlayerDemand;
            Demand.Add(new DetailRow(Tr.T("Wage per season"), FinanceViewModel.FormatMoney(demand.Wage)));
            Demand.Add(new DetailRow(Tr.T("Seasons"), demand.Years.ToString()));
            Demand.Add(new DetailRow(Tr.T("Per match"), FinanceViewModel.FormatMoney(demand.AppearanceBonus)));
            if (demand.GoalBonus > 0) Demand.Add(new DetailRow(Tr.T("Per goal"), FinanceViewModel.FormatMoney(demand.GoalBonus)));
            if (demand.CleanSheetBonus > 0) Demand.Add(new DetailRow(Tr.T("Per clean sheet"), FinanceViewModel.FormatMoney(demand.CleanSheetBonus)));
        }
        foreach (string name in new[]
                 {
                     nameof(IsClubStage), nameof(IsPlayerStage), nameof(IsLoanStage), nameof(IsRunning), nameof(IsOver),
                     nameof(PatienceText), nameof(TemperText), nameof(DemandTitle), nameof(Money)
                 })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private void ShowPlayer() => WeakReferenceMessenger.Default.Send(new ShowPlayerDetailMessage(_negotiation.Player, null));

    [RelayCommand]
    private void Offer()
    {
        if (IsClubStage && _negotiation.IsLoan)
            Send(Tr.F($"{Fee:N0} euros, we pay {WageShare} % of the wage") + (HasOption ? Tr.F($", buy option {Option:N0} euros.") : Tr.T(", no buy option.")),
                () => _negotiation.OfferLoan((long)Fee, WageShare, HasOption ? (long)Option : null));
        else if (IsClubStage)
            Send(Tr.F($"We offer {Fee:N0} euros."), () => _negotiation.OfferFee((long)Fee));
        else
            SendContract(new ContractOffer
            {
                Wage = (long)Wage, Years = Years, AppearanceBonus = (long)AppearanceBonus, GoalBonus = (long)GoalBonus,
                CleanSheetBonus = (long)CleanSheetBonus, SuccessBonus = (long)SuccessBonus,
                ReleaseClause = HasReleaseClause ? (long)ReleaseClause : 0
            });
    }

    /// <summary>Agrees to everything the other side wants.</summary>
    [RelayCommand]
    private void Accept()
    {
        if (IsPlayerStage) SendContract(_negotiation.PlayerDemand);
        else if (_negotiation.IsLoan) Send(Tr.T("Agreed, without a buy option."), () => _negotiation.OfferLoan(_negotiation.ClubDemand, 100, null));
        else Send(Tr.T("Agreed."), () => _negotiation.OfferFee(_negotiation.ClubDemand));
    }

    private void SendContract(ContractOffer offer)
    {
        var bonuses = new[]
        {
            (offer.AppearanceBonus, Tr.T("per match")), (offer.GoalBonus, Tr.T("per goal")), (offer.CleanSheetBonus, Tr.T("per clean sheet")),
            (offer.SuccessBonus, Tr.T("for a title or promotion"))
        }.Where(b => b.Item1 > 0).Select(b => $", {b.Item1:N0} {b.Item2}");
        Send(Tr.F($"{offer.Wage:N0} euros {Tr.F($"until 30.06.{GetEnd(offer.Years)}")}{string.Concat(bonuses)}")
            + (offer.ReleaseClause > 0 ? Tr.F($", release clause {offer.ReleaseClause:N0}") : "") + ".", () => _negotiation.OfferContract(offer));
    }

    private void Send(string text, Func<string> answer)
    {
        Lines.Add(new NegotiationLine(text, OwnColor, true));
        var before = _negotiation.Stage;
        string reply = answer();
        Lines.Add(new NegotiationLine(reply, _negotiation.Stage switch
        {
            NegotiationStage.Failed => BadColor,
            _ when _negotiation.Stage != before => GoodColor,
            _ => OtherColor
        }, false));
        if (before == NegotiationStage.Club && IsPlayerStage) StartStage();
        Refresh();
    }

    [RelayCommand]
    private void BreakOff()
    {
        _negotiation.BreakOff();
        Lines.Add(new NegotiationLine(Tr.T("You leave the meeting."), BadColor, true));
        Refresh();
    }

    [RelayCommand]
    private void Continue() => _onFinished();
}
