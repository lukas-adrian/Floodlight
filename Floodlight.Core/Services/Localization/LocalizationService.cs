using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Floodlight.Core.Services.Localization;

public class LocalizationService : INotifyPropertyChanged
{
    private static readonly Lazy<LocalizationService> _instance = new(() => new LocalizationService());
    public static LocalizationService Instance => _instance.Value;

    private readonly ResourceManager _resourceManager;
    private CultureInfo _currentCulture;

    private LocalizationService()
    {
        // Load the resource file. 
        _resourceManager = new ResourceManager("Floodlight.Core.Resources.Languages", typeof(LocalizationService).Assembly);
        _currentCulture = CultureInfo.CurrentUICulture;
    }

    public string this[string key]
    {
        get
        {
            var result = _resourceManager.GetString(key, _currentCulture);
            return result ?? $"[{key}]";
        }
    }

    public void SetLanguage(string cultureCode)
    {
        try
        {
            _currentCulture = new CultureInfo(cultureCode);
            
            // Notify that ALL properties have changed
            // "Item[]" is the standard for indexers in WPF/Avalonia
            // "Item" is sometimes used in older frameworks
            OnPropertyChanged("Item[]"); 
            OnPropertyChanged("Item"); 
            OnPropertyChanged(nameof(CurrentLanguageName));
        }
        catch (CultureNotFoundException)
        {
            System.Diagnostics.Debug.WriteLine($"Culture not found: {cultureCode}");
        }
    }

    public string CurrentLanguageName => _currentCulture.NativeName;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
