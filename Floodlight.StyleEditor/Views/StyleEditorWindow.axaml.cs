using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Services;
using Floodlight.StyleEditor.ViewModels;

namespace Floodlight.StyleEditor.Views;

public partial class StyleEditorWindow : Window
{
    private StyleEditorViewModel? _editor;
    private bool _isAsked;

    public StyleEditorWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor != null) _editor.PreviewChanged -= ShowPreview;
        _editor = DataContext as StyleEditorViewModel;
        if (_editor == null) return;
        _editor.PreviewChanged += ShowPreview;
        ShowPreview(_editor.Effective);
    }

    // The colors only apply inside the preview
    private void ShowPreview(StyleFile style)
    {
        _isAsked = false;
        StyleTheme.Fill(Preview.Resources, style);
    }

    private async void OnChoosePicture(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PictureRow row && await ChoosePicture() is { } path) _editor?.SetPicture(row, path);
    }

    private async void OnChooseFont(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(Tr.T("Fonts")) { Patterns = ["*.ttf", "*.otf"] }]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) _editor?.SetFont(path);
    }

    private async void OnAddBackground(object? sender, RoutedEventArgs e)
    {
        if (await ChoosePicture() is { } path) _editor?.AddBackground(path);
    }

    private async Task<string?> ChoosePicture()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.F1) e.Handled = HelpPages.Open("style-editor");
    }

    /// <summary>The first try only warns when something is not saved.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_editor is { HasChanges: true } editor && !_isAsked)
        {
            _isAsked = true;
            e.Cancel = true;
            editor.Message = Tr.T("Not everything is saved. Close the window again to leave without saving.");
        }
        base.OnClosing(e);
    }
}
