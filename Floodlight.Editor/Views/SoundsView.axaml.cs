using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Editor.ViewModels;

namespace Floodlight.Editor.Views;

public partial class SoundsView : UserControl
{
    public SoundsView()
    {
        InitializeComponent();
    }

    private async void OnAdd(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } window || DataContext is not SoundEditViewModel sounds) return;
        var type = new FilePickerFileType(Tr.T("Sounds")) { Patterns = ClubFiles.SoundTypes.Select(t => "*" + t).ToList() };
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true, FileTypeFilter = [type] });
        if (files.Count > 0) sounds.Add(files.Select(f => f.TryGetLocalPath()).OfType<string>());
    }
}
