using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Floodlight.Controls;

/// <summary>Field for an amount in euros. The separators appear while typing: 5000000 is shown as 5,000,000.</summary>
public class MoneyBox : TextBox
{
    private const long Limit = 999_999_999_999;

    public static readonly StyledProperty<long> AmountProperty =
        AvaloniaProperty.Register<MoneyBox, long>(nameof(Amount), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<bool> AllowsNegativeProperty = AvaloniaProperty.Register<MoneyBox, bool>(nameof(AllowsNegative));

    public long Amount { get => GetValue(AmountProperty); set => SetValue(AmountProperty, value); }
    public bool AllowsNegative { get => GetValue(AllowsNegativeProperty); set => SetValue(AllowsNegativeProperty, value); }

    private bool _isFormatting;
    // The base class moves the caret after it has changed the text
    private bool _isTyping;

    protected override Type StyleKeyOverride => typeof(TextBox);

    public MoneyBox()
    {
        PlaceholderText = "0";
        InnerRightContent = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0), Children = { CreateButton("M0,4 L4,0 L8,4 Z", 1), CreateButton("M0,0 L8,0 L4,4 Z", -1) } };
    }

    // Held down it goes on
    private RepeatButton CreateButton(string arrow, int direction)
    {
        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(arrow), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, this.GetObservable(ForegroundProperty));
        var button = new RepeatButton
        {
            Content = icon, Width = 20, Height = 13, MinHeight = 0, MinWidth = 0, Padding = default, BorderThickness = default, Background = Brushes.Transparent, Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Arrow)
        };
        button.Click += (_, _) => Step(direction);
        return button;
    }

    /// <summary>A round step that fits to the amount: 1, 2 or 5 with zeros, about a twentieth of it.</summary>
    public static long GetStep(long amount)
    {
        long step = 1_000;
        while (step * 20 < Math.Abs(amount))
            step = step.ToString()[0] == '2' ? step / 2 * 5 : step * 2;
        return step;
    }

    /// <summary>The next round amount above or below.</summary>
    private void Step(int direction)
    {
        long step = GetStep(Amount), rest = Amount % step;
        long amount = rest == 0 ? Amount + direction * step : direction > 0 == Amount > 0 ? Amount - rest + direction * step : Amount - rest;
        SetCurrentValue(AmountProperty, Math.Clamp(amount, AllowsNegative ? -Limit : 0, Limit));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_isFormatting) return;
        if (change.Property == TextProperty && !_isTyping) ReadText();
        // Nobody has to type around a zero, it is only shown as a hint
        else if (change.Property == AmountProperty) Show(Amount == 0 ? "" : Amount.ToString("N0", CultureInfo.CurrentCulture), int.MaxValue);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        SelectAll();
    }

    protected override void OnTextInput(TextInputEventArgs e) => Type(() => base.OnTextInput(e));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down)
        {
            Step(e.Key == Key.Up ? 1 : -1);
            e.Handled = true;
            return;
        }
        string text = Text ?? "";
        // A separator cannot be deleted, the digit next to it can
        if (SelectionStart == SelectionEnd && e.Key == Key.Back && CaretIndex > 1 && CaretIndex <= text.Length && IsSeparator(text[CaretIndex - 1])) CaretIndex--;
        if (SelectionStart == SelectionEnd && e.Key == Key.Delete && CaretIndex < text.Length && IsSeparator(text[CaretIndex])) CaretIndex++;
        Type(() => base.OnKeyDown(e));
    }

    private static bool IsSeparator(char letter) => !char.IsAsciiDigit(letter) && letter != '-';

    private void Type(Action input)
    {
        string? before = Text;
        _isTyping = true;
        try { input(); }
        finally { _isTyping = false; }
        if (Text != before) ReadText();
    }

    private void ReadText()
    {
        string text = Text ?? "";
        bool isNegative = AllowsNegative && text.Contains('-');
        string digits = new(text.Where(char.IsAsciiDigit).ToArray());
        long amount = digits.Length == 0 ? 0 : Math.Min(Limit, long.TryParse(digits, out long value) ? value : Limit);
        // The caret stays behind the same digit, although the separators move
        int behind = text.Skip(Math.Min(text.Length, CaretIndex)).Count(char.IsAsciiDigit);
        // An empty field and a single minus stay as they are, otherwise nobody could type on
        string shown = digits.Length == 0 ? isNegative ? "-" : "" : (isNegative ? "-" : "") + amount.ToString("N0", CultureInfo.CurrentCulture);
        Show(shown, behind);
        _isFormatting = true;
        SetCurrentValue(AmountProperty, isNegative ? -amount : amount);
        _isFormatting = false;
    }

    /// <summary>digitsBehind = digits on the right of the caret, more than there are = leave the caret at the end.</summary>
    private void Show(string text, int digitsBehind)
    {
        _isFormatting = true;
        SetCurrentValue(TextProperty, text);
        int caret = text.Length;
        if (digitsBehind != int.MaxValue)
            for (int left = digitsBehind; caret > 0 && left > 0; caret--)
                if (char.IsAsciiDigit(text[caret - 1])) left--;
        SetCurrentValue(CaretIndexProperty, caret);
        _isFormatting = false;
    }
}
