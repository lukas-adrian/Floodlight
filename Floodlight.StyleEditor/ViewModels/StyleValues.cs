using System;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Services;
using Floodlight.ViewModels;

namespace Floodlight.StyleEditor.ViewModels;

/// <summary>One value of style.json. Without an own value the row shows what the game would take.</summary>
public abstract partial class StyleValue(string title, string tip, Action changed) : ViewModelBase
{
    public string Title { get; } = title;
    public string Tip { get; } = tip;
    public abstract bool IsOwn { get; }
    protected Action Changed { get; } = changed;

    public abstract void Refresh();

    [RelayCommand]
    private void Reset()
    {
        if (!IsOwn) return;
        Clear();
        Changed();
    }

    protected abstract void Clear();
}

public class ColorValue(string title, string tip, Func<string?> get, Action<string?> set, Func<Color> effective, Action changed) : StyleValue(title, tip, changed)
{
    public override bool IsOwn => get() != null;
    public Color Color => effective();
    public IBrush Brush => new SolidColorBrush(Color);

    public string Hex
    {
        get => ToHex(Color);
        // Half typed colors are not taken over
        set
        {
            if (value?.Trim() is { Length: 7 } text && text[0] == '#' && Color.TryParse(text, out var color)) Set(color);
        }
    }

    public void Set(Color color)
    {
        if (color == Color) return;
        set(ToHex(color));
        Changed();
    }

    protected override void Clear() => set(null);

    public override void Refresh() => OnPropertyChanged(string.Empty);

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

/// <summary>Shown as percent if the factor is 100.</summary>
public class NumberValue(string title, string tip, double min, double max, double step, double factor, Func<double?> get, Action<double?> set, Func<double> effective, Action changed)
    : StyleValue(title, tip, changed)
{
    public double Min => min;
    public double Max => max;
    public double Step => step;
    public override bool IsOwn => get() != null;
    public string Text => factor == 1 ? $"{Value:0.#}" : $"{Value:0} %";

    public double Value
    {
        get => effective() * factor;
        set
        {
            // The slider reports its own value back when it is filled
            if (Math.Abs(value - Value) < step / 10) return;
            set(Math.Round(value / factor, 3));
            Changed();
        }
    }

    protected override void Clear() => set(null);

    public override void Refresh() => OnPropertyChanged(string.Empty);
}
