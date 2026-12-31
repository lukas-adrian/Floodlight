using Floodlight.Core.Models;
using Floodlight.ViewModels;

namespace Floodlight.Services;

public class DragDropService
{
    public bool IsDragging { get; private set; }
    public object? DraggedItem { get; private set; }
    public object? Source { get; private set; }

    public void StartDrag(object item, object source)
    {
        IsDragging = true;
        DraggedItem = item;
        Source = source;
    }

    public void EndDrag()
    {
        IsDragging = false;
        DraggedItem = null;
        Source = null;
    }
}
