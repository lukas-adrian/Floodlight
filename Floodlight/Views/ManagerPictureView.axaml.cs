using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Floodlight.Services;
using Floodlight.ViewModels;

namespace Floodlight.Views;

public partial class ManagerPictureView : UserControl
{
    public ManagerPictureView() => InitializeComponent();

    private async void OnAddOwn(object? sender, RoutedEventArgs e)
    {
        if (await ChooseFile() is { } path) (DataContext as ManagerPictureViewModel)?.AddOwn(path);
    }

    private async void OnAddMood(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is ManagerMood mood && await ChooseFile() is { } path) (DataContext as ManagerPictureViewModel)?.AddMood(mood, path);
    }

    private async Task<string?> ChooseFile()
    {
        if (TopLevel.GetTopLevel(this) is not { } window) return null;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
