using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class ManagerPictureView : UserControl
{
    public ManagerPictureView() => InitializeComponent();

    private async void OnAddOwn(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ManagerPictureViewModel pictures || TopLevel.GetTopLevel(this) is not { } window) return;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) pictures.AddOwn(path);
    }
}
