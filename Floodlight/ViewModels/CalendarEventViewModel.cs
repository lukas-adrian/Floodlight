using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;

namespace Floodlight.ViewModels;

public class CalendarEventViewModel : ViewModelBase
{
    private readonly CalendarEventInstance _instance;
    private readonly CalendarEventDefinition _definition;

    // Opponents of a friendly
    public string Opponents { get; init; } = string.Empty;
    public string Title => _definition.GetName() + (Opponents == "" ? "" : $": {Opponents}");
    public EventCategory Category => _definition.Category;
    public string Color => _definition.Color ?? "#3498db";
    public DateTime StartDate => _instance.StartDate;
    public DateTime EndDate => _instance.EndDate;
    public string DateRangeText => StartDate == EndDate
        ? StartDate.ToString("dd.MM")
        : $"{StartDate:dd.MM} – {EndDate:dd.MM}";
    public CalendarEventInstance Instance => _instance;

    public CalendarEventViewModel(CalendarEventInstance instance, CalendarEventDefinition definition)
    {
        _instance = instance;
        _definition = definition;
    }
}