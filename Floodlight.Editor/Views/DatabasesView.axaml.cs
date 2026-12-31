using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Floodlight.Editor.ViewModels;

namespace Floodlight.Editor.Views;

public partial class DatabasesView : UserControl
{
    public DatabasesView()
    {
        InitializeComponent();
    }

    private async void OnChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || DataContext is not DatabasesViewModel databases) return;
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) databases.Folder = path;
    }

    private static readonly FilePickerFileType Zip = new("Zip") { Patterns = ["*.zip"] };

    private async void OnTakePictures(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || DataContext is not DatabasesViewModel databases) return;
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) await databases.TakePictures(path);
    }

    private async void OnOpenPackFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || (DataContext as DatabasesViewModel)?.CreatePackFolder() is not { } folder) return;
        await window.Launcher.LaunchDirectoryInfoAsync(new System.IO.DirectoryInfo(folder));
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || DataContext is not DatabasesViewModel { PackSource: { } row } databases) return;
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            { SuggestedFileName = row.Name + ".zip", DefaultExtension = "zip", FileTypeChoices = [Zip] });
        if (file?.TryGetLocalPath() is { } path) await databases.Export(path);
    }

    private async void OnReadPack(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || DataContext is not DatabasesViewModel databases) return;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [Zip] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) await databases.ReadPack(path);
    }
}
