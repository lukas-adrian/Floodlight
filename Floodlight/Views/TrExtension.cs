using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Resources;
using Floodlight.ViewModels;

namespace Floodlight.Views;

/// <summary>One English text, changes its translation when the language is switched.</summary>
public sealed class TrText : INotifyPropertyChanged, IRecipient<LanguageChangedMessage>
{
    private static readonly Dictionary<string, TrText> Texts = new();
    private readonly string _key;

    public string Text => Tr.T(_key);
    public event PropertyChangedEventHandler? PropertyChanged;

    private TrText(string key)
    {
        _key = key;
        WeakReferenceMessenger.Default.Register(this);
    }

    public static TrText Get(string key)
    {
        if (!Texts.TryGetValue(key, out var text)) Texts[key] = text = new TrText(key);
        return text;
    }

    public void Receive(LanguageChangedMessage message) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
}

/// <summary>Translated text in a view: Text="{l:Tr 'Cancel'}".</summary>
public class TrExtension(string text) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding(nameof(TrText.Text)) { Source = TrText.Get(text), Mode = BindingMode.OneWay };
}

/// <summary>Translated text with a value: Text="{l:TrFormat 'Balance: {0}', Value={Binding BalanceText}}".</summary>
public class TrFormatExtension(string text) : MarkupExtension, IMultiValueConverter
{
    [AssignBinding]
    public BindingBase? Value { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new MultiBinding { Converter = this, Mode = BindingMode.OneWay };
        binding.Bindings.Add(new ReflectionBinding(nameof(TrText.Text)) { Source = TrText.Get(text) });
        binding.Bindings.Add(Value!);
        return binding;
    }

    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values[0] is string format ? string.Format(Strings.Culture, format, values[1] is Avalonia.UnsetValueType ? "" : values[1]) : "";
}

/// <summary>Translated name of an enum value.</summary>
public class EnumNameConverter : IValueConverter
{
    public static readonly EnumNameConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Enum name ? Tr.Name(name) : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
