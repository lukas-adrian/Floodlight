using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Report with the answers that are still possible.</summary>
public record BreachRow(BreachReport Report, Player? Player, string Source, string Text, string Result, bool IsOpen, string FineText);

/// <summary>Food, curfew and detective, a page of the training.</summary>
public partial class HouseRulesViewModel : ViewModelBase
{
    private const int MaxRows = 6;

    private readonly GameWorld _gameWorld;
    private readonly Action _onChanged;

    public HouseManager Manager { get; }

    public List<TermOption> FoodOptions { get; }
    public List<TermOption> CurfewOptions { get; }
    public List<TermOption> DetectiveOptions { get; }
    [ObservableProperty] private string _foodText = string.Empty;
    [ObservableProperty] private string _curfewText = string.Empty;
    [ObservableProperty] private string _detectiveText = string.Empty;
    [ObservableProperty] private string _disciplineText = string.Empty;
    [ObservableProperty] private List<BreachRow> _reports = [];
    [ObservableProperty] private bool _hasNoReports;
    // With the number of reports without an answer
    [ObservableProperty] private string _buttonText = string.Empty;

    public HouseRulesViewModel(GameWorld gameWorld, HouseManager manager, Action onChanged)
    {
        _gameWorld = gameWorld;
        _onChanged = onChanged;
        Manager = manager;
        FoodOptions = [new(1, Tr.T("Steamed vegetables")), new(2, Tr.T("Healthy")), new(3, Tr.T("Usual")), new(4, Tr.T("Home cooking")), new(5, Tr.T("Chip shop"))];
        CurfewOptions = [new(1, Tr.T("Like in prison")), new(2, Tr.T("Strict")), new(3, Tr.T("Usual")), new(4, Tr.T("Relaxed")), new(5, Tr.T("Party"))];
        DetectiveOptions = manager.Rules.Detectives.Select((d, i) => new TermOption(i, HouseRulesFile.GetText(d.Names))).ToList();
        Refresh();
    }

    public void Refresh()
    {
        foreach (var option in FoodOptions) option.IsSelected = option.Length == Manager.Data.Food;
        foreach (var option in CurfewOptions) option.IsSelected = option.Length == Manager.Data.Curfew;
        foreach (var option in DetectiveOptions) option.IsSelected = option.Length == Manager.Data.Detective;
        FoodText = Tr.F($"Condition gets lost {(Manager.GetConditionLoss() - 1) * 100:+0;-0;0} % faster, motivation {Manager.GetMood(Manager.Data.Food):+0.00;-0.00;0} per day");
        CurfewText = Tr.F($"Freshness {Manager.GetFreshness():+0.0;-0.0;0} per night, motivation {Manager.GetMood(Manager.Data.Curfew):+0.00;-0.00;0} per day");
        DetectiveText = Manager.Data.Detective == 0 || Manager.Data.Detective >= Manager.Rules.Detectives.Count
            ? Tr.T("You only hear what is in the newspaper.")
            : Tr.F($"{FinanceViewModel.FormatFull(Manager.GetDetectiveCosts(Manager.Data.Detective))} per season. Finds about {Manager.Rules.Detectives[Manager.Data.Detective].Finds:0} % of the breaches, but sometimes mixes up the players.");
        DisciplineText = Manager.Data.Discipline switch
        {
            >= 70 => Tr.T("The team keeps to the rules."), >= 40 => Tr.T("Discipline is usual."),
            >= 25 => Tr.T("The team takes the rules less and less seriously."), _ => Tr.T("Nobody takes the rules seriously any more.")
        };
        Reports = Manager.Data.Reports.OrderBy(r => r.Reaction != null).ThenByDescending(r => r.Date).Take(MaxRows).Select(CreateRow).ToList();
        HasNoReports = Reports.Count == 0;
        int open = Manager.Data.Reports.Count(r => r.Reaction == null);
        ButtonText = open == 0 ? Tr.T("House rules") : Tr.F($"House rules ({open})");
    }

    private BreachRow CreateRow(BreachReport report)
    {
        var player = Manager.Find(report);
        return new BreachRow(report, player, $"{report.Date:dd.MM.} " + (report.IsFromPress ? Tr.T("Newspaper") : Tr.T("Detective")), Manager.GetText(report), report.Result,
            report.Reaction == null && player != null, player == null ? "" : Tr.F($"Fine {FinanceViewModel.FormatMoney(Manager.GetFine(player))}"));
    }

    [RelayCommand]
    private void SelectFood(TermOption option)
    {
        Manager.Data.Food = option.Length;
        Refresh();
    }

    [RelayCommand]
    private void SelectCurfew(TermOption option)
    {
        Manager.Data.Curfew = option.Length;
        Refresh();
    }

    [RelayCommand]
    private void SelectDetective(TermOption option)
    {
        Manager.Data.Detective = option.Length;
        Refresh();
    }

    private void React(BreachRow? row, BreachReaction reaction)
    {
        if (row == null) return;
        Manager.React(row.Report, reaction);
        Refresh();
        _onChanged();
    }

    [RelayCommand] private void Ignore(BreachRow? row) => React(row, BreachReaction.Ignore);
    [RelayCommand] private void Talk(BreachRow? row) => React(row, BreachReaction.Talk);
    [RelayCommand] private void Run(BreachRow? row) => React(row, BreachReaction.ExtraLaps);
    [RelayCommand] private void Fine(BreachRow? row) => React(row, BreachReaction.Fine);
}
