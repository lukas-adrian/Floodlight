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

/// <summary>Farewell of the players whose career has ended, one after the other. Some of them can be hired at once.</summary>
public partial class FarewellViewModel : ViewModelBase
{
    private readonly StaffManager _staff;
    private readonly DateTime _today;
    private readonly int _count;
    private StaffMember? _candidate;

    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _pageText = string.Empty;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _details = string.Empty;
    [ObservableProperty] private string _text = string.Empty;
    [ObservableProperty] private string _offerText = string.Empty;
    [ObservableProperty] private string _stars = string.Empty;
    [ObservableProperty] private string _hireText = string.Empty;
    [ObservableProperty] private string _closeText = string.Empty;
    [ObservableProperty] private bool _canHire;
    [ObservableProperty] private string _message = string.Empty;

    public FarewellViewModel(StaffManager staff, DateTime today)
    {
        (_staff, _today, _count) = (staff, today, staff.Data.Farewells.Count);
        Show();
    }

    private Farewell Present => _staff.Data.Farewells[0];

    private void Show()
    {
        var farewell = Present;
        _candidate = farewell.Post == null ? null : _staff.Data.Candidates.Find(c => c.PlayedUntil != null && c.Name == farewell.Name && c.Born == farewell.Born);
        Title = _candidate == null ? Tr.T("Farewell") : Tr.T("Farewell and a new start?");
        PageText = _count > 1 ? Tr.F($"{_count - _staff.Data.Farewells.Count + 1} of {_count}") : "";
        Name = farewell.Name;
        Text = farewell.Text;
        Message = "";

        var parts = new List<string> { Tr.Short(farewell.Position), Tr.F($"at the club from {farewell.Since} to {farewell.Until}") };
        if (farewell.Seasons == 1) parts.Add(Tr.F($"last season {farewell.Matches} matches, {farewell.Goals} goals"));
        else if (farewell.Seasons > 1) parts.Add(Tr.F($"in the last {farewell.Seasons} seasons {farewell.Matches} matches, {farewell.Goals} goals"));
        Details = string.Join(", ", parts);

        CanHire = _candidate != null;
        CloseText = CanHire ? Tr.T("Decide later") : Tr.T("Continue");
        if (_candidate == null) return;
        Stars = StaffViewModel.GetStars(_candidate.Stars);
        OfferText = Tr.F($"Would like to work here: {StaffViewModel.GetName(_candidate.Post)}, {FinanceViewModel.FormatFull(_candidate.Wage)} per season.") + " " + (
            _staff.Data.Get(_candidate.Post) is { } present
                ? Tr.F($"{present.Name} ({StaffViewModel.GetStars(present.Stars)}) has to go for that, the compensation is {FinanceViewModel.FormatFull(_staff.GetSeverance(present, _today))}.")
                : Tr.T("The post is free."));
        HireText = Tr.T("Hire");
    }

    [RelayCommand]
    private void Hire()
    {
        if (_candidate == null) return;
        var (success, text) = _staff.Hire(_candidate, _today);
        Message = text;
        // Without the money the offer stays open for a while
        CanHire = false;
        if (success) CloseText = Tr.T("Continue");
    }

    [RelayCommand]
    private void Continue()
    {
        _staff.Data.Farewells.RemoveAt(0);
        if (_staff.Data.Farewells.Count > 0) Show();
        else WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
    }
}
