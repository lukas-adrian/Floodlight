using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Floodlight.Editor.ViewModels;

namespace Floodlight.Editor.Views;

public partial class WorldEditView : UserControl
{
    public WorldEditView()
    {
        InitializeComponent();
    }

    private async void OnChooseCrest(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || DataContext is not WorldEditViewModel { TeamEdit: { } team }) return;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) team.SetPicture(path);
    }
}
