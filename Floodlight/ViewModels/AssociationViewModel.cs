using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record LicenceRow(string Season, string Required, string Balance, string Result, string Color);

/// <summary>Conditions of the association and donations, a tab of the finances.</summary>
public partial class AssociationViewModel : ViewModelBase
{
    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;

    private readonly Team _team;
    private readonly WorldSeason _world;
    private readonly StadiumManager _stadium;
    private readonly LicenceService _licence;
    private readonly Func<long> _getExpected;
    private readonly Action _onChanged;

    [ObservableProperty] private string _status = string.Empty;
    [ObservableProperty] private string _statusColor = Good;
    [ObservableProperty] private List<DetailRow> _facts = [];
    [ObservableProperty] private List<LicenceRow> _checks = [];
    [ObservableProperty] private bool _hasNoChecks;

    [ObservableProperty] private long _donation;
    [ObservableProperty] private string _donationHint = string.Empty;
    [ObservableProperty] private List<DetailRow> _donationFacts = [];
    [ObservableProperty] private string _message = string.Empty;

    partial void OnDonationChanged(long value) => ShowHint();

    public AssociationViewModel(Team team, WorldSeason world, StadiumManager stadium, LicenceService licence, Func<long> getExpected, Action onChanged)
    {
        _team = team;
        _world = world;
        _stadium = stadium;
        _licence = licence;
        _getExpected = getExpected;
        _onChanged = onChanged;
    }

    public void OnActivated()
    {
        (Message, Donation) = (string.Empty, 0);
        Refresh();
    }

    private void Refresh()
    {
        long expected = _getExpected();
        long? required = _licence.GetRequired(_world.Year);
        Facts =
        [
            new(Tr.T("Demand of the association"), required is { } value ? Tr.F($"At least {FinanceViewModel.FormatFull(value)} on 30 June") : Tr.T("None")),
            new(Tr.T("Balance"), FinanceViewModel.FormatFull(_team.TransferBudgetEur)),
            new(Tr.T("Expected on 30 June, investments included"), FinanceViewModel.FormatFull(expected)),
            new(Tr.T("Deduction in this season"), _team.PointsDeduction == 0 ? Tr.T("None") : Tr.F($"{_team.PointsDeduction} points"))
        ];
        bool isMet = expected >= (required ?? 0);
        StatusColor = isMet ? Good : Bad;
        Status = (required != null, isMet) switch
        {
            (true, true)   => Tr.T("You will probably meet the condition."),
            (true, false)  => Tr.F($"{FinanceViewModel.FormatFull(required!.Value - expected)} are missing. Sell players, save wages or stop building."),
            (false, true)  => Tr.T("The association is satisfied with your club."),
            (false, false) => Tr.T("Debts at the end of the season lead to a condition for the next one.")
        };
        Checks = _licence.Licence.Checks.Select(c => new LicenceRow($"{c.Year}/{(c.Year + 1) % 100:00}", FinanceViewModel.FormatFull(c.Required),
            FinanceViewModel.FormatFull(c.Balance), c.Points == 0 ? Tr.T("Met") : Tr.F($"-{c.Points} points, fine {FinanceViewModel.FormatMoney(c.Fine)}"),
            c.Points == 0 ? Good : Bad)).ToList();
        HasNoChecks = Checks.Count == 0;

        DonationFacts =
        [
            new(Tr.T("Donated in this season"), FinanceViewModel.FormatFull(_licence.GetDonated(_world.Year))),
            new(Tr.T("Mood of the fans"), $"{_stadium.Stadium.FanMood:+0.0;-0.0;0} %")
        ];
        ShowHint();
    }

    private void ShowHint() => DonationHint = Donation <= 0 ? "" : _licence.GetEffect(_team, _world.Year, Donation) switch
    {
        >= 0.3  => Tr.T("Expected effect: big"),
        >= 0.08 => Tr.T("Expected effect: noticeable"),
        _       => Tr.T("Expected effect: hardly any")
    };

    [RelayCommand]
    private void Donate()
    {
        (bool success, string text) = _licence.Donate(_team, _world, Donation);
        if (success)
        {
            Donation = 0;
            _onChanged();
        }
        Message = text;
        Refresh();
    }
}
