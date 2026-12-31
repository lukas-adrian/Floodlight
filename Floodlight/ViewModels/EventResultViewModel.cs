using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;

namespace Floodlight.ViewModels;

public partial class EventResultViewModel : ViewModelBase
{
    private readonly CalendarEventInstance _instance;
    private readonly CalendarEventDefinition _definition;
    private readonly EventResultEntry _result;

    public string EventTitle => _definition.GetName();
    public EventCategory Category => _definition.Category;
    public string Color => _definition.Color ?? "#3498db";

    public bool IsTrainingResult => _definition.Category == EventCategory.Training;
    public bool IsMatchResult => _definition.Category == EventCategory.Match;
    public bool IsSocialResult => _definition.Category == EventCategory.Social;
    public bool IsTeamResult => _definition.Category == EventCategory.Team;
    public bool IsFansResult => _definition.Category == EventCategory.Fans;

    // Shared: flavor text
    public string FlavorText => _result.FlavorText ?? string.Empty;

    // Training: per-player stat deltas
    public ObservableCollection<PlayerStatDeltaRow> PlayerDeltas { get; } = new();

    // Team: motivation/atmosphere summary
    public string MotivationDelta => FormatDelta(_result.MotivationDelta);
    public string AtmosphereDelta => FormatDelta(_result.AtmosphereDelta);

    // Fans: fan happiness delta
    public string FanHappinessDelta => FormatDelta(_result.FanHappinessDelta);

    public Action? OnClosed { get; set; }

    public EventResultViewModel(CalendarEventInstance instance, CalendarEventDefinition definition, EventResultEntry result, Team myTeam)
    {
        _instance = instance;
        _definition = definition; 
        _result = result;

        BuildPlayerDeltas(myTeam);
    }

    private void BuildPlayerDeltas(Team myTeam)
    {
        if (!IsTrainingResult) return;

        foreach (var player in myTeam.Players)
        {
            PlayerDeltas.Add(new PlayerStatDeltaRow
            {
                PlayerName = player.ShortName,
                ConditionDelta = _result.GetPlayerDelta(player.Id, "Condition"),
                FreshnessDelta = _result.GetPlayerDelta(player.Id, "Freshness"),
                FormDelta = _result.GetPlayerDelta(player.Id, "Form"),
                MotivationDelta = _result.GetPlayerDelta(player.Id, "Motivation"),
            });
        }
    }

    private static string FormatDelta(double value)
    {
        return value >= 0 ? $"+{value:0.#}" : $"{value:0.#}";
    }

    [RelayCommand]
    private void Close()
    {
        OnClosed?.Invoke();
    }
}

public class PlayerStatDeltaRow
{
    public string PlayerName { get; set; } = string.Empty;
    public double ConditionDelta { get; set; }
    public double FreshnessDelta { get; set; }
    public double FormDelta { get; set; }
    public double MotivationDelta { get; set; }

    public string ConditionText => FormatDelta(ConditionDelta);
    public string FreshnessText => FormatDelta(FreshnessDelta);
    public string FormText => FormatDelta(FormDelta);
    public string MotivationText => FormatDelta(MotivationDelta);

    private static string FormatDelta(double v) => v >= 0 ? $"+{v:0.#}" : $"{v:0.#}";
}