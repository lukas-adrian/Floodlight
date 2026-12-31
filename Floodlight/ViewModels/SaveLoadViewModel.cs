using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public class OpenSaveLoadMessage { }
public class CloseSaveLoadMessage { }
public class LoadGameRequestMessage 
{ 
    public string FolderId { get; }
    public LoadGameRequestMessage(string folderId) => FolderId = folderId;
}

public partial class SaveLoadViewModel : ViewModelBase
{
    public enum SaveLoadMode
    {
        SaveAndLoad,  // In game - can save and load
        LoadOnly      // Main menu - only load
    }
    
    private readonly SaveLoadMode _mode;
    private readonly Action<string> _loadGameCallback;
    // Parameters: save name, folder to overwrite (null = new save). Returns the folder id, or null on failure.
    private readonly Func<string, string?, Task<string?>> _saveGameCallback;
    private readonly List<SaveInfo> _savesList;
    private string _currentSaveConfigPath = "";
    private readonly SaveFolderService _saveFolderService = new SaveFolderService();

    [ObservableProperty]
    private string _title = Tr.T("SAVE / LOAD GAME");

    [ObservableProperty]
    private bool _showSaveControls = true;
    
    [ObservableProperty]
    private ObservableCollection<SaveInfo> _saves = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOverwrite))]
    private SaveInfo? _selectedSave;

    [ObservableProperty]
    private string _newSaveName = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;
    
    [ObservableProperty]
    private bool _isInGameMode = true;

    [ObservableProperty]
    private bool _autosaveEnabled = true;

    [ObservableProperty]
    private int _autosaveFrequency = 1;

    // First click asks, a deleted save cannot come back
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteText))]
    private bool _isDeleteAsked;
    public string DeleteText => IsDeleteAsked ? Tr.T("Really delete?") : Tr.T("Delete Selected");

    // The same for all saves of a game together
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteGameText))]
    private bool _isDeleteGameAsked;
    private List<SaveInfo> SavesOfGame => SelectedSave is not { } save ? [] : save.GameId == "" ? [save] : _savesList.Where(s => s.GameId == save.GameId).ToList();
    public string DeleteGameText => IsDeleteGameAsked ? Tr.F($"Really delete all {SavesOfGame.Count} saves?") : Tr.T("Delete whole game with autosaves");

    // Not every player wants to see them all the time
    [ObservableProperty]
    private bool _showAutosaves = new SettingsService().Settings.ShowAutosaves;

    // An autosave is replaced by the game, so nobody should put his own save there
    public bool CanOverwrite => SelectedSave is { IsAutosave: false };

    [ObservableProperty]
    private List<int> _autosaveFrequencies = new() { 1, 2, 4 };

    public Action<string>? Navigate { get; set; }

    public SaveLoadViewModel(List<SaveInfo> saves, Action<string> loadGame, Func<string, string?, Task<string?>> saveGame, SaveLoadMode mode = SaveLoadMode.SaveAndLoad)
    {
        _mode = mode;
        _loadGameCallback = loadGame;
        _saveGameCallback = saveGame;
        _savesList = saves;
        ShowSaveControls = mode == SaveLoadMode.SaveAndLoad;
        IsInGameMode = mode == SaveLoadMode.SaveAndLoad;
        if (mode == SaveLoadMode.LoadOnly) Title = Tr.T("Load Game");
        
        LoadSettings();
        RefreshSaves();
        // Mostly the last one is loaded
        if (mode == SaveLoadMode.LoadOnly) SelectedSave = Saves.MaxBy(s => s.LastPlayed);
    }

    partial void OnShowAutosavesChanged(bool value)
    {
        new SettingsService().Change(s => s.ShowAutosaves = value);
        RefreshSaves();
    }

    partial void OnSelectedSaveChanged(SaveInfo? value)
    {
        IsDeleteAsked = IsDeleteGameAsked = false;
        if (value != null)
        {
            NewSaveName = value.ManagerName;
        }
    }

    // The autosave settings belong to the running save and are stored right away
    partial void OnAutosaveEnabledChanged(bool value) => SaveSaveConfig();
    partial void OnAutosaveFrequencyChanged(int value) => SaveSaveConfig();

    /// <summary>Shows the autosave settings of the running save.</summary>
    public void SetActiveSave(string folderId)
    {
        string configPath = Path.Combine(PathService.SavesRootPath, folderId, "config.json");
        // No path while reading, otherwise the first value would overwrite the file
        _currentSaveConfigPath = "";

        if (File.Exists(configPath))
        {
            try
            {
                // Saves without these entries keep the values from settings.json
                var config = JsonNode.Parse(File.ReadAllText(configPath));
                AutosaveEnabled = config?["AutosaveEnabled"]?.GetValue<bool>() ?? AutosaveEnabled;
                AutosaveFrequency = config?["AutosaveFrequency"]?.GetValue<int>() ?? AutosaveFrequency;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error reading autosave settings: {ex.Message}");
            }
        }
        _currentSaveConfigPath = configPath;
    }

    /// <summary>The game was written to this folder: it is the running save now.</summary>
    public void OnSaved(string folderId)
    {
        _currentSaveConfigPath = Path.Combine(PathService.SavesRootPath, folderId, "config.json");
        try
        {
            SaveSaveConfig();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Blocked for a moment, by a virus scanner for example. The game itself is saved, the week must go on
            Console.WriteLine($"Error writing autosave settings: {ex.Message}");
        }
        SetActiveSave(folderId);
        ReloadSaves();
    }

    private void LoadSettings()
    {
        string settingsPath = Path.Combine(PathService.SavesRootPath, "settings.json");
    
        if (File.Exists(settingsPath))
        {
            try
            {
                string json = File.ReadAllText(settingsPath);
                var settings = JsonSerializer.Deserialize<SaveLoadSettings>(json);
                if (settings != null)
                {
                    AutosaveEnabled = settings.AutosaveEnabled;
                    AutosaveFrequency = settings.AutosaveFrequency;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading settings: {ex.Message}");
            }
        }
    }
    
    private void SaveSaveConfig()
    {
        if (string.IsNullOrEmpty(_currentSaveConfigPath)) return;
    
        string folder = Path.GetDirectoryName(_currentSaveConfigPath);
        if (!Directory.Exists(folder))
            Directory.CreateDirectory(folder);
    
        // Only change the autosave values, the file also holds manager and team
        var config = File.Exists(_currentSaveConfigPath)
            ? JsonNode.Parse(File.ReadAllText(_currentSaveConfigPath)) as JsonObject ?? new JsonObject()
            : new JsonObject();
        config["AutosaveEnabled"] = AutosaveEnabled;
        config["AutosaveFrequency"] = AutosaveFrequency;
    
        string json = config.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_currentSaveConfigPath, json);
    }

    private void RefreshSaves()
    {
        Saves.Clear();
        // Game by game, the autosaves below the saves of the player
        foreach (var save in _savesList.Where(s => ShowAutosaves || !s.IsAutosave).GroupBy(s => s.GameId).OrderByDescending(g => g.Max(s => s.LastPlayed))
                     .SelectMany(g => g.OrderBy(s => s.IsAutosave).ThenByDescending(s => s.LastPlayed)))
        {
            Saves.Add(save);
        }
    }

    private void ReloadSaves()
    {
        _savesList.Clear();
        _savesList.AddRange(_saveFolderService.GetAllSaves());
        RefreshSaves();
    }

    private async Task<bool> SaveTo(string saveName, string? targetFolderId)
    {
        string? folderId = await _saveGameCallback(saveName, targetFolderId);
        if (folderId == null)
        {
            StatusMessage = Tr.T("Save failed!");
            return false;
        }

        OnSaved(folderId);
        return true;
    }

    [RelayCommand]
    private async Task SaveNew()
    {
        if (string.IsNullOrWhiteSpace(NewSaveName)) return;
    
        string saveName = NewSaveName;
        if (!await SaveTo(saveName, null)) return;
    
        StatusMessage = Tr.F($"Game saved as '{saveName}'");
        NewSaveName = string.Empty;
    }

    [RelayCommand]
    private async Task Overwrite()
    {
        if (SelectedSave == null || !CanOverwrite) return;
    
        var target = SelectedSave;
        if (!await SaveTo(target.ManagerName, target.FolderId)) return;

        StatusMessage = Tr.F($"Overwrote '{target.ManagerName}'");
    }

    [RelayCommand]
    private void Load()
    {
        if (SelectedSave == null)
        {
            StatusMessage = Tr.T("Select a save to load");
            return;
        }

        _loadGameCallback(SelectedSave.FolderId);
        Navigate?.Invoke("CloseSaveLoad");
    }

    /// <summary>False if one of the saves is needed right now, the message says why.</summary>
    private bool CanDelete(List<SaveInfo> saves)
    {
        if (!SaveGameService.Running.IsCompleted)
        {
            StatusMessage = Tr.T("The game is being saved, try again in a moment.");
            return false;
        }
        // The next save is copied from it
        string? running = Path.GetFileName(Path.GetDirectoryName(_currentSaveConfigPath));
        if (_mode != SaveLoadMode.SaveAndLoad || saves.All(s => s.FolderId != running)) return true;
        StatusMessage = Tr.T("The running game needs this save. Save the game under a new name first.");
        return false;
    }

    /// <summary>The selected save, all other saves and the autosaves of the same game.</summary>
    [RelayCommand]
    private void DeleteGame()
    {
        var saves = SavesOfGame;
        if (saves.Count == 0) return;
        IsDeleteAsked = false;
        IsDeleteGameAsked = !IsDeleteGameAsked;
        if (IsDeleteGameAsked || !CanDelete(saves)) return;

        var deleted = saves.Where(s => _saveFolderService.DeleteSave(s.FolderId)).ToList();
        _savesList.RemoveAll(deleted.Contains);
        StatusMessage = Tr.F($"{deleted.Count} of {saves.Count} saves deleted");
        SelectedSave = null;
        RefreshSaves();
    }

    [RelayCommand]
    private void Delete()
    {
        if (SelectedSave == null)
        {
            StatusMessage = Tr.T("Select a save to delete");
            return;
        }

        IsDeleteGameAsked = false;
        if (!IsDeleteAsked)
        {
            IsDeleteAsked = true;
            return;
        }
        IsDeleteAsked = false;
        if (!CanDelete([SelectedSave])) return;

        var result = _saveFolderService.DeleteSave(SelectedSave.FolderId);
        if (result)
        {
            StatusMessage = Tr.F($"Deleted '{SelectedSave.ManagerName}'");
            _savesList.Remove(SelectedSave);
            RefreshSaves();
            SelectedSave = null;
        }
        else
        {
            StatusMessage = Tr.F($"Failed to delete '{SelectedSave.ManagerName}'");
        }
    }

    [RelayCommand]
    private void Close()
    {
        // Back to the main menu, there are no settings on the screen
        if (_mode == SaveLoadMode.LoadOnly)
        {
            Navigate?.Invoke("BackToMainMenu");
            return;
        }
        var settings = new
        {
            AutosaveEnabled = AutosaveEnabled,
            AutosaveFrequency = AutosaveFrequency
        };
    
        string settingsPath = Path.Combine(PathService.SavesRootPath, "settings.json");
        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(settingsPath, json);
    
        Navigate?.Invoke("CloseSaveLoad");
    }
}

public class SaveLoadSettings
{
    public bool AutosaveEnabled { get; set; } = true;
    public int AutosaveFrequency { get; set; } = 1;
}