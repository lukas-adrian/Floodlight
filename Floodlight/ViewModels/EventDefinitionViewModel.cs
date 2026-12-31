using Floodlight.Core.Models;

namespace Floodlight.ViewModels;

public class EventDefinitionViewModel : ViewModelBase
{
    public CalendarEventDefinition Definition { get; }
    public string Title => Definition.GetName();
    public string Color => Definition.Color;
    public EventCategory Category => Definition.Category;
    public string CostText { get; init; } = string.Empty;

    public EventDefinitionViewModel(CalendarEventDefinition def)
    {
        Definition = def;
    }
}