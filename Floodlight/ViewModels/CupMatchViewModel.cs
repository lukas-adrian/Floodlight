using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Bonus to choose from, null = no bonus.</summary>
public partial class CupBonusOption(CupBonus? bonus, string text) : ObservableObject
{
    public CupBonus? Bonus { get; } = bonus;
    public string Text { get; } = text;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>After the draw: the opponent, the bonus for the team and the ticket prices of the home match.</summary>
public partial class CupMatchViewModel : ViewModelBase
{
    private readonly Cup _cup;
    private readonly CupRound _round;
    private readonly CupBonuses _bonuses;
    private readonly Action _onContinue;

    public string Title { get; }
    public string Subtitle { get; }
    // The home team of the first leg is on the left
    public Team Home { get; }
    public Team Away { get; }
    public Team Opponent { get; }
    public string PlaceText { get; }
    public string ChanceText { get; }
    public List<CompareRow> Rows { get; }
    public List<FormRow> HomeForm { get; }
    public List<FormRow> AwayForm { get; }
    public bool HasForm => HomeForm.Count + AwayForm.Count > 0;

    public string BonusTitle { get; }
    public List<CupBonusOption> BonusOptions { get; }
    [ObservableProperty] private string _bonusText = string.Empty;

    // Null without a home match in the own stadium
    public TicketsViewModel? Tickets { get; }
    public bool HasTickets => Tickets != null;
    public string TicketsTitle { get; }
    public string NoTicketsText { get; }

    public CupMatchViewModel(Team team, Cup cup, CupRound round, WorldSeason world, CupBonuses bonuses, DateTime today,
        Func<DateTime, int, TicketsViewModel> getTickets, Action onContinue)
    {
        _cup = cup;
        _round = round;
        _bonuses = bonuses;
        _onContinue = onContinue;

        var match = round.Legs[0].First(m => m.Involves(team.Id));
        Home = world.GetTeam(match.HomeId);
        Away = world.GetTeam(match.AwayId);
        Opponent = Home.Id == team.Id ? Away : Home;
        Title = $"{cup.Name}, {Tr.T(round.Name)}";
        Subtitle = string.Join(Tr.T(" and "), round.Dates.Select(d => d.ToString("ddd, dd.MM.yyyy")));
        bool isHome = Home.Id == team.Id;
        PlaceText = round.IsNeutral ? Tr.T("on neutral ground") : round.Dates.Count > 1
            ? isHome ? Tr.T("first at home") : Tr.T("first away") : isHome ? Tr.T("at home") : Tr.T("away");
        ChanceText = (PlayerMarket.GetStrength(team) - PlayerMarket.GetStrength(Opponent)) switch
        {
            > 3    => Tr.T("Everything but a victory would be an embarrassment."),
            > 0.5  => Tr.T("You are the favourite."),
            >= -0.5 => Tr.T("Both teams are about equally strong."),
            >= -3  => Tr.T("The opponent is the favourite."),
            _      => Tr.T("Only a small miracle helps here.")
        };
        Rows = TeamComparison.Build(Home, Away, world, today);
        HomeForm = TeamComparison.GetForm(Home, world);
        AwayForm = TeamComparison.GetForm(Away, world);

        BonusTitle = cup.Rounds.LastOrDefault() == round ? Tr.T("Bonus for the cup victory") : Tr.T("Bonus for reaching the next round");
        // The amounts are rounded, so the promised one is found again
        var promised = bonuses.Get(cup, round);
        BonusOptions = [new CupBonusOption(null, Tr.T("No bonus")),
            .. bonuses.GetChoices(cup, round).Select(b => new CupBonusOption(b, FinanceViewModel.FormatMoney(b.Amount)))];
        ShowBonus(BonusOptions.FirstOrDefault(o => o.Bonus?.Motivation == promised?.Motivation) ?? BonusOptions[0]);

        int leg = round.IsNeutral ? -1 : round.Legs.FindIndex(l => l.Any(m => m.HomeId == team.Id && m.AwayId == Opponent.Id));
        if (leg >= 0 && getTickets(round.Dates[leg], Opponent.Id) is { HasSelection: true } tickets) Tickets = tickets;
        TicketsTitle = leg >= 0 ? Tr.F($"Tickets for the home match, {round.Dates[leg]:dd.MM.yyyy}") : Tr.T("Tickets");
        NoTicketsText = round.IsNeutral ? Tr.T("The match is in another stadium, the organizer sells the tickets.") : Tr.T("The opponent sells the tickets for this match.");
    }

    private void ShowBonus(CupBonusOption selected)
    {
        foreach (var option in BonusOptions) option.IsSelected = option == selected;
        BonusText = selected.Bonus is { } bonus
            ? Tr.F($"Motivation +{bonus.Motivation:0} before every match of this round. You only pay if the team wins it.")
            : Tr.T("The team plays for the honour.");
    }

    [RelayCommand]
    private void ChooseBonus(CupBonusOption? option)
    {
        if (option == null || !_bonuses.CanChange(_cup, _round)) return;
        _bonuses.Choose(_cup, _round, option.Bonus);
        ShowBonus(option);
    }

    [RelayCommand]
    private void ShowOpponent() => WeakReferenceMessenger.Default.Send(new ShowClubMessage(Opponent.Id));

    [RelayCommand]
    private void Continue() => _onContinue();
}
