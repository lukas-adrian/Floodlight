using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

public record WorldRow(StartWorld World, string Name, string Details, string DeleteText);

/// <summary>All start databases and the import of foreign data.</summary>
public partial class DatabasesViewModel : ViewModelBase
{
    private const int WorldsPerPage = 9;
    private const int MaxNotes = 8;

    private readonly Func<StartWorld, Task> _open;

    [ObservableProperty] private string _folder = string.Empty;
    [ObservableProperty] private string _name = string.Empty;
    // More than one if the folder has several databases of We Are Football
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSeveralSources))] private List<ImportSource> _sources = [];
    [ObservableProperty] private ImportSource? _selectedSource;
    public bool HasSeveralSources => Sources.Count > 1;
    [ObservableProperty] private string _folderText = string.Empty;
    [ObservableProperty] private bool _isFolderValid;
    [ObservableProperty] private bool _canImport;
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private string _importText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private List<string> _notes = [];
    // The copy gets its name from the player
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsCopying))] private WorldRow? _copySource;
    [ObservableProperty] private string _copyName = string.Empty;
    [ObservableProperty] private string _copyTitle = string.Empty;
    public bool IsCopying => CopySource != null;
    // Asked once before a database is deleted
    private string? _asked;

    public PagedList<WorldRow> Worlds { get; } = new(WorldsPerPage);

    public DatabasesViewModel(Func<StartWorld, Task> open)
    {
        _open = open;
        ShowWorlds();
        Check();
    }

    partial void OnFolderChanged(string value)
    {
        Sources = WorldLibrary.FindSources(value);
        SelectedSource = Sources.FirstOrDefault();
        Check();
    }

    partial void OnNameChanged(string value) => Check();
    partial void OnIsImportingChanged(bool value) => Check();

    private void Check()
    {
        IsFolderValid = Sources.Count > 0;
        FolderText = Folder.Trim() == "" ? Tr.T("Choose the folder of Anstoss 3 or of We Are Football.")
            : !IsFolderValid ? Tr.T("There is no Anstoss 3 and no database of We Are Football in this folder.")
            : Sources[0].IsWaf ? Tr.T("Database of We Are Football found.") : Tr.T("Anstoss 3 found.");
        CanImport = IsFolderValid && !IsImporting && WorldLibrary.GetFileName(Name) != "";
        ImportText = WorldLibrary.GetFileName(Name) != "" && WorldLibrary.Exists(Name) ? Tr.T("Import and replace") : Tr.T("Import");
    }

    private void ShowWorlds() => Worlds.Set(WorldLibrary.GetWorlds().Select(w => new WorldRow(w, w.Name,
        Tr.F($"{w.Season}, {w.Teams:N0} teams, {w.Players:N0} players, {w.Changed:dd.MM.yyyy}"),
        _asked == w.Path ? Tr.T("Really delete?") : Tr.T("Delete"))));

    private void Show(string message, bool isError = false, List<string>? notes = null) => (Message, IsError, Notes) = (message, isError, notes ?? []);

    [RelayCommand]
    private async Task Import()
    {
        if (!CanImport || SelectedSource is not { } source) return;
        IsImporting = true;
        _asked = null;
        Show("");
        try
        {
            string name = Name;
            var result = await Task.Run(() => WorldLibrary.Import(source, name));
            Show(Tr.F($"{result.Teams:N0} teams and {result.Players:N0} players imported. You can open \"{result.World.Name}\" now or choose it in the game when you start a new game."),
                notes: result.Notes.Count <= MaxNotes ? result.Notes
                    : result.Notes.Take(MaxNotes).Append(Tr.F($"and {result.Notes.Count - MaxNotes} more notes")).ToList());
        }
        // Foreign files can be broken in every possible way
        catch (Exception ex)
        {
            Show(Tr.F($"The import has failed: {ex.Message}"), true);
        }
        IsImporting = false;
        ShowWorlds();
    }

    [RelayCommand]
    private async Task Open(WorldRow? row)
    {
        if (row == null || IsImporting) return;
        try
        {
            await _open(row.World);
        }
        catch (Exception ex)
        {
            Show($"{row.Name}: {ex.Message}", true);
        }
    }

    [RelayCommand]
    private void Copy(WorldRow? row)
    {
        if (row == null || IsImporting) return;
        PackSource = null;
        CopySource = row;
        CopyName = string.Empty;
        CopyTitle = Tr.F($"Name for the copy of \"{row.Name}\"");
        Show("");
    }

    [RelayCommand]
    private void CancelCopy() => CopySource = null;

    [RelayCommand]
    private void ConfirmCopy()
    {
        if (CopySource is not { } row || IsImporting) return;
        try
        {
            Show(Tr.F($"\"{WorldLibrary.Copy(row.World, CopyName).Name}\" is ready."));
            CopySource = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, true);
        }
        ShowWorlds();
        Check();
    }

    [RelayCommand]
    private void Delete(WorldRow? row)
    {
        if (row == null || IsImporting) return;
        if (_asked != row.World.Path)
        {
            _asked = row.World.Path;
            ShowWorlds();
            return;
        }
        _asked = null;
        try
        {
            WorldLibrary.Delete(row.World);
            CopySource = null;
            PackSource = null;
            Show(Tr.F($"\"{row.Name}\" is deleted. Saved games are not affected."),
                // They can be big and hard to get again, so nobody but the owner deletes them
                notes: System.IO.Directory.Exists(WorldPack.GetFolder(row.Name)) ? [Tr.F($"The pictures are still there: {WorldPack.GetFolder(row.Name)}")] : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, true);
        }
        ShowWorlds();
        Check();
    }
}
