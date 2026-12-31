using CommunityToolkit.Mvvm.ComponentModel;

namespace Floodlight.ViewModels;

public partial class TacticOptionViewModel : ViewModelBase
{
    public string Key { get; }
    public string? Tip { get; init; }
    // Without a picture the text starts at the left
    public bool HasIcon => System.IO.File.Exists(IconPath);

    [ObservableProperty]
    private string _text;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIcon))]
    private string _iconPath;

    [ObservableProperty]
    private bool _isSelected;

    public TacticOptionViewModel(string key)
    {
        Key = key;
        _text = key;
        _iconPath = string.Empty;
    }
}
