using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public record ImageRow(string Name, string Info, double Value, string Text, string Color, bool IsKnown = false);

/// <summary>Popularity and image of the manager.</summary>
public partial class ImageViewModel(ManagerCareer career) : ViewModelBase
{
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private List<ImageRow> _popularity = [];
    [ObservableProperty] private List<ImageRow> _traits = [];

    [RelayCommand]
    private void Open()
    {
        IsOpen = true;
        Refresh();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    private static ImageRow CreateRow(string name, string info, double value) => new(name, info, value, value switch
    {
        >= 80 => Tr.T("adored"), >= 62 => Tr.T("popular"), >= 40 => Tr.T("neutral"), >= 22 => Tr.T("unpopular"), _ => Tr.T("hated")
    }, value >= 62 ? StyleTheme.Good : value >= 40 ? StyleTheme.Warn : StyleTheme.Bad);

    public void Refresh()
    {
        if (!IsOpen) return;
        var image = career.Image;
        Popularity =
        [
            CreateRow(Tr.T("Public"), Tr.T("Results, titles and donations. Helps with applications."), image.Public),
            CreateRow(Tr.T("Media"), Tr.T("Results and big transfers. Helps with applications."), image.Media),
            CreateRow(Tr.T("Fans"), Tr.T("Results, new stars, stars that are sold."), image.Fans),
            CreateRow(Tr.T("Players"), Tr.T("Results, talks and fines. Popular managers get new players a little cheaper."), image.Players)
        ];
        Traits = ManagerImage.All.Select(t => new ImageRow(ImageService.GetName(t), ImageService.GetReason(t), image.Get(t),
            image.Known.Contains(t) ? Tr.T("That is what they call you") : "", image.Known.Contains(t) ? StyleTheme.Good : StyleTheme.Warn, image.Known.Contains(t))).ToList();
    }
}
