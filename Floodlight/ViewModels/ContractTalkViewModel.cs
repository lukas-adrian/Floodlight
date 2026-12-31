using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Talk with a president about the own contract.</summary>
public partial class ContractTalkViewModel : ViewModelBase
{
    private readonly ContractTalk _talk;
    private readonly DateTime _today;
    private readonly Action<ContractTalk> _onClosed;

    public string Title { get; }
    public string Hint { get; }
    public ObservableCollection<NegotiationLine> Lines { get; } = new();
    public List<int> YearChoices { get; } = [];

    [ObservableProperty] private List<DetailRow> _offer = [];
    [ObservableProperty] private decimal _salary;
    [ObservableProperty] private decimal _pointBonus;
    [ObservableProperty] private decimal _titleBonus;
    [ObservableProperty] private decimal _goalBonus;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UntilText))]
    private int _years;
    [ObservableProperty] private bool _wantsClause;

    public decimal SalaryStep { get; }
    public decimal BonusStep { get; }
    public string UntilText => Tr.F($"until {CareerService.GetContractEnd(_today, Math.Max(1, Years)):dd.MM.yyyy}");
    public string PatienceText => new string('\u25CF', _talk.Patience) + new string('\u25CB', ContractTalk.MaxPatience - _talk.Patience);
    public bool IsRunning => !_talk.IsOver;
    public bool IsOver => _talk.IsOver;
    // At the start of a game there is no way around a contract
    public bool CanLeave => IsRunning && _talk.Kind != ContractTalkKind.Start;

    public ContractTalkViewModel(ContractTalk talk, DateTime today, Action<ContractTalk> onClosed)
    {
        (_talk, _today, _onClosed) = (talk, today, onClosed);
        for (int year = 1; year <= ContractTalk.MaxYears; year++) YearChoices.Add(year);
        Title = talk.Kind switch
        {
            ContractTalkKind.Start     => Tr.F($"Your contract with {talk.Team.Name}"),
            ContractTalkKind.Extension => Tr.F($"New contract with {talk.Team.Name}"),
            _                          => Tr.F($"Talk with {talk.Team.Name}")
        };
        Hint = Tr.T("The president has a limit he does not tell. Lower bonuses make room for more salary, a release clause costs money.");
        var offer = talk.Offer;
        (Salary, PointBonus, TitleBonus, GoalBonus) = (DealTalk.GetFirstDemand(offer.Salary), DealTalk.GetFirstDemand(offer.PointBonus),
            DealTalk.GetFirstDemand(offer.TitleBonus), DealTalk.GetFirstDemand(offer.GoalBonus));
        (Years, WantsClause) = (Math.Clamp(offer.Until.Year - PlayerMarket.GetSeasonEnd(today) + 1, 1, ContractTalk.MaxYears), offer.HasReleaseClause);
        SalaryStep = Math.Max(100, PlayerMarket.Round(offer.Salary * 0.05));
        BonusStep = Math.Max(10, PlayerMarket.Round(offer.PointBonus * 0.1));
        Lines.Add(new NegotiationLine(Tr.F($"{talk.President}: This is our offer. What do you think?"), StyleTheme.Field, false));
        Refresh();
    }

    private void Refresh()
    {
        var offer = _talk.Offer;
        Offer =
        [
            new(Tr.T("Salary per year"), FinanceViewModel.FormatFull(offer.Salary)),
            new(Tr.T("Bonus per point"), FinanceViewModel.FormatFull(offer.PointBonus)),
            new(Tr.T("Bonus for a title or promotion"), FinanceViewModel.FormatFull(offer.TitleBonus)),
            new(Tr.T("Bonus for the goal"), FinanceViewModel.FormatFull(offer.GoalBonus)),
            new(Tr.T("Runs until"), offer.Until.ToString("dd.MM.yyyy")),
            new(Tr.T("Release clause"), offer.HasReleaseClause ? Tr.T("Agreed") : Tr.T("Not agreed"))
        ];
        foreach (string name in new[] { nameof(PatienceText), nameof(IsRunning), nameof(IsOver), nameof(CanLeave) }) OnPropertyChanged(name);
    }

    private void Answer(string text)
    {
        Lines.Add(new NegotiationLine(text, _talk.IsAgreed ? StyleTheme.GoodRow : _talk.IsOver ? StyleTheme.BadRow : StyleTheme.Field, false));
        // The window does not scroll
        while (Lines.Count > 7) Lines.RemoveAt(0);
        Refresh();
    }

    [RelayCommand]
    private void Demand()
    {
        Lines.Add(new NegotiationLine(Tr.F($"I want {Salary:N0} euros {UntilText}."), StyleTheme.OwnRow, true));
        Answer(_talk.Demand(new ManagerContract
        {
            Salary = (long)Salary, PointBonus = (long)PointBonus, TitleBonus = (long)TitleBonus, GoalBonus = (long)GoalBonus,
            Until = CareerService.GetContractEnd(_today, Years), HasReleaseClause = WantsClause
        }));
    }

    [RelayCommand]
    private void Accept()
    {
        Lines.Add(new NegotiationLine(Tr.T("I accept your offer."), StyleTheme.OwnRow, true));
        Answer(_talk.Accept());
    }

    [RelayCommand]
    private void Close() => _onClosed(_talk);
}
