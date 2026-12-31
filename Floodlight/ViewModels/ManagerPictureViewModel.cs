using System;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class ManagerPictureRow(string name) : ObservableObject
{
    public string Name { get; } = name;
    public Bitmap? Picture { get; } = ManagerPictures.Get(name);
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Chooses the face of the manager, at the start and later on the page of the board.</summary>
public partial class ManagerPictureViewModel : ViewModelBase
{
    private readonly Action<string>? _onChosen;

    public PagedList<ManagerPictureRow> Pictures { get; } = new(18);
    public bool HasPictures => Pictures.All.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Picture))]
    private string? _selected;
    public Bitmap? Picture => ManagerPictures.Get(Selected);

    public ManagerPictureViewModel(string? selected, Action<string>? onChosen = null)
    {
        _onChosen = onChosen;
        Pictures.Set(ManagerPictures.GetNames().Select(n => new ManagerPictureRow(n) { IsSelected = n == selected }));
        Selected = selected;
    }

    [RelayCommand]
    private void Choose(ManagerPictureRow? row)
    {
        if (row == null) return;
        foreach (var other in Pictures.All) other.IsSelected = other == row;
        Selected = row.Name;
        _onChosen?.Invoke(row.Name);
    }
}
