using Avalonia.Controls;
using Avalonia.Input;

namespace Floodlight.Views;

public partial class TacticView : UserControl
{
    public TacticView()
    {
        InitializeComponent();
    }

    /// <summary>The right mouse button goes one step back, the left one is the command of the button.</summary>
    private void OnCyclerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Button { Command: { } command } button) return;
        if (!e.GetCurrentPoint(button).Properties.IsRightButtonPressed) return;
        command.Execute("-1");
        e.Handled = true;
    }
}
