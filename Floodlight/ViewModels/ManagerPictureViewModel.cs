using System;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Resources;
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
    [NotifyPropertyChangedFor(nameof(Picture), nameof(IsOwn), nameof(HappyPicture), nameof(AngryPicture))]
    private string? _selected;
    public Bitmap? Picture => ManagerPictures.Get(Selected);
    public bool IsOwn => ManagerPictures.IsOwn(Selected);
    // Only for own pictures, null = the usual one is shown
    public Bitmap? HappyPicture => IsOwn ? ManagerPictures.GetExact(Selected, ManagerMood.Happy) : null;
    public Bitmap? AngryPicture => IsOwn ? ManagerPictures.GetExact(Selected, ManagerMood.Angry) : null;
    // Why the last picture could not be used
    [ObservableProperty] private string _message = "";

    public ManagerPictureViewModel(string? selected, Action<string>? onChosen = null)
    {
        _onChosen = onChosen;
        LoadPictures(selected);
        Selected = selected;
    }

    private void LoadPictures(string? selected, bool isFirstPage = false) =>
        Pictures.Set(ManagerPictures.GetNames().Select(n => new ManagerPictureRow(n) { IsSelected = n == selected }), isFirstPage);

    /// <summary>A file of the player. It is copied, so it can be moved or deleted later.</summary>
    public void AddOwn(string file)
    {
        string? name = ManagerPictures.Add(file);
        ShowResult(name != null);
        if (name == null) return;
        LoadPictures(name, true);
        Choose(Pictures.All.FirstOrDefault(r => r.Name == name));
    }

    /// <summary>The face after a win or a defeat for the chosen own picture.</summary>
    public void AddMood(ManagerMood mood, string file)
    {
        if (Selected is not { } name || !IsOwn) return;
        ShowResult(ManagerPictures.AddMood(name, mood, file));
        OnPropertyChanged(nameof(HappyPicture));
        OnPropertyChanged(nameof(AngryPicture));
        _onChosen?.Invoke(name);
    }

    private void ShowResult(bool isRead) => Message = isRead ? "" : Tr.T("This picture cannot be read. JPG and PNG always work.");

    [RelayCommand]
    private void RemoveOwn()
    {
        if (Selected is not { } name || !ManagerPictures.Remove(name)) return;
        LoadPictures(null);
        Choose(Pictures.All.FirstOrDefault(r => !ManagerPictures.IsOwn(r.Name)));
    }

    [RelayCommand]
    private void Choose(ManagerPictureRow? row)
    {
        if (row == null) return;
        Message = "";
        foreach (var other in Pictures.All) other.IsSelected = other == row;
        Selected = row.Name;
        _onChosen?.Invoke(row.Name);
    }
}
