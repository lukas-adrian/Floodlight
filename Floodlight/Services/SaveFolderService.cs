using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.Services;

public class SaveInfo
{
    public string FolderId { get; set; } = string.Empty;
    public string ManagerName { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public int TeamId { get; set; }
    public DateTime LastPlayed { get; set; }
    // Day of the game, null for saves without this entry
    public DateTime? GameDate { get; set; }
    public bool IsAutosave { get; set; }
    // The same for all saves of one game
    public string GameId { get; set; } = string.Empty;
    
    public string DisplayName => (IsAutosave ? "Autosave: " : "") + $"{ManagerName} - {TeamName}";
    public string DateText => Tr.F($"Saved {LastPlayed:dd.MM.yyyy HH:mm}") + (GameDate is { } date ? Tr.F($", game date {date:dd.MM.yyyy}") : "");
}

public class SaveConfig
{
    public int ManagerId { get; set; }
    public string ManagerName { get; set; } = string.Empty;
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public DateTime Created { get; set; }
    public DateTime LastPlayed { get; set; }
    public DateTime? GameDate { get; set; }
    public bool AutosaveEnabled { get; set; } = true;
    public int AutosaveFrequency { get; set; } = 1;
    public bool IsAutosave { get; set; }
    // Folder of the first save of this game, null in that save itself
    public string? GameId { get; set; }
    // Start database, its folder has the pictures of the clubs. null in saves from before that
    public string? World { get; set; }
}

public class SaveFolderService
{
    // Autosaves of one game. A new one replaces the oldest
    public const int AutosaveCount = 3;

    private readonly string _savesPath;
    private string _currentSaveFolder;
    
    public SaveFolderService()
    {
        _savesPath = PathService.SavesRootPath;
        Directory.CreateDirectory(_savesPath);
    }

    public string CreateNewSave(Manager manager, int teamId, string teamName, string? worldPath = null)
    {
        string folderId = Guid.NewGuid().ToString();
        string savePath = Path.Combine(_savesPath, folderId);
        Directory.CreateDirectory(savePath);

        // Copy database
        string sourceDb = worldPath ?? PathService.DataBasePath;
        string targetDb = Path.Combine(savePath, "floodlight.db");
        File.Copy(sourceDb, targetDb, overwrite: true);
        // Only the copy for this game is changed
        var check = WorldCheck.Repair(targetDb, false);
        if (check.Errors.Count > 0)
        {
            Directory.Delete(savePath, true);
            throw new InvalidDataException(string.Join(" ", check.Errors));
        }
        if (check.Repairs.Count > 0) File.WriteAllLines(Path.Combine(savePath, "database_check.txt"), check.Repairs);

        // Create config.json
        var config = new
        {
            ManagerId = manager.Id,
            ManagerName = manager.FullName,
            TeamId = teamId,
            TeamName = teamName,
            Created = DateTime.Now,
            LastPlayed = DateTime.Now,
            World = Path.GetFileNameWithoutExtension(sourceDb)
        };

        string configPath = Path.Combine(savePath, "config.json");
        string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(configPath, json);

        SetActiveSave(folderId);
        
        return folderId;
    }
    
    private void SetActiveSave(string folderId)
    {
        _currentSaveFolder = Path.Combine(_savesPath, folderId);
    }

    public List<SaveInfo> GetAllSaves()
    {
        var saves = new List<SaveInfo>();

        foreach (string folder in Directory.GetDirectories(_savesPath))
        {
            string configPath = Path.Combine(folder, "config.json");
            if (File.Exists(configPath))
            {
                try
                {
                    string json = File.ReadAllText(configPath);
                    var config = JsonSerializer.Deserialize<SaveConfig>(json);
                    if (config != null)
                    {
                        saves.Add(new SaveInfo
                        {
                            FolderId = Path.GetFileName(folder),
                            ManagerName = config.ManagerName,
                            TeamName = config.TeamName,
                            LastPlayed = config.LastPlayed,
                            GameDate = config.GameDate,
                            IsAutosave = config.IsAutosave,
                            GameId = config.GameId ?? Path.GetFileName(folder)
                        });
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error reading save {folder}: {ex.Message}");
                }
            }
        }

        return saves;
    }
    
    public string LoadSave(string folderId)
    {
        string savePath = Path.Combine(_savesPath, folderId);
        if (Directory.Exists(savePath))
        {
            SetActiveSave(folderId);
            return _currentSaveFolder;
        }
        return null;
    }

    public string GetSaveDatabasePath(string folderId)
    {
        SaveGameService.WaitForRunning();
        return Path.Combine(_savesPath, folderId, "floodlight.db");
    }

    /// <summary>Folder for the next autosave of the running game: a new one, later the oldest.</summary>
    public string GetAutosaveFolder()
    {
        string? gameId = GetGameId();
        var autosaves = GetAllSaves().Where(s => s.IsAutosave && s.GameId == gameId).OrderBy(s => s.LastPlayed).ToList();
        return autosaves.Count < AutosaveCount ? Guid.NewGuid().ToString() : autosaves[0].FolderId;
    }

    /// <summary>Which game the running save belongs to.</summary>
    private string? GetGameId()
    {
        if (_currentSaveFolder == null) return null;
        return ReadConfig(_currentSaveFolder)?.GameId ?? Path.GetFileName(_currentSaveFolder);
    }

    private static SaveConfig? ReadConfig(string folder)
    {
        string configPath = Path.Combine(folder, "config.json");
        return File.Exists(configPath) ? JsonSerializer.Deserialize<SaveConfig>(File.ReadAllText(configPath)) : null;
    }

    /// <summary>Shows the pictures of the database that the running game was started with.</summary>
    public void UsePictures(IEnumerable<Team> teams) =>
        WorldPack.Use((_currentSaveFolder == null ? null : ReadConfig(_currentSaveFolder)?.World) ?? WorldPack.Guess(teams));

    /// <summary>
    /// Copies formation and tactics of the running game into another save folder, those of former clubs too.
    /// </summary>
    public void CopyGameFilesTo(string folderId)
    {
        string targetFolder = Path.Combine(_savesPath, folderId);
        if (_currentSaveFolder == null || _currentSaveFolder == targetFolder) return;

        foreach (string pattern in new[] { "club_formation*.json", "club_tactics*.json" })
        {
            // Nothing of the overwritten save may stay
            foreach (string old in Directory.GetFiles(targetFolder, pattern)) File.Delete(old);
            foreach (string source in Directory.GetFiles(_currentSaveFolder, pattern))
                File.Copy(source, Path.Combine(targetFolder, Path.GetFileName(source)), overwrite: true);
        }
    }

    /// <summary>
    /// Formation and tactics belong to the club: those of the old one are put aside, those of a former one come back.
    /// </summary>
    public void SwitchClubFiles(int? oldTeamId, int? newTeamId)
    {
        if (_currentSaveFolder == null) return;
        foreach (string name in new[] { "club_formation", "club_tactics" })
        {
            string active = Path.Combine(_currentSaveFolder, name + ".json");
            string Stored(int? id) => Path.Combine(_currentSaveFolder, $"{name}_{id}.json");
            if (oldTeamId != null && File.Exists(active)) File.Move(active, Stored(oldTeamId), overwrite: true);
            if (newTeamId != null && File.Exists(Stored(newTeamId))) File.Copy(Stored(newTeamId), active, overwrite: true);
        }
    }

    /// <summary>
    /// Writes name and team into config.json and keeps all other existing values.
    /// The save belongs to the running game from now on.
    /// </summary>
    public void WriteSaveConfig(string folderId, string saveName, int teamId, string teamName, DateTime gameDate, bool isAutosave = false)
    {
        string configPath = Path.Combine(_savesPath, folderId, "config.json");
        SaveConfig? config = null;
        if (File.Exists(configPath))
            config = JsonSerializer.Deserialize<SaveConfig>(File.ReadAllText(configPath));

        config ??= new SaveConfig { Created = DateTime.Now };
        config.ManagerName = saveName;
        config.TeamId = teamId;
        config.TeamName = teamName;
        config.LastPlayed = DateTime.Now;
        config.GameDate = gameDate;
        config.IsAutosave = isAutosave;
        config.GameId = GetGameId();
        config.World = (_currentSaveFolder == null ? null : ReadConfig(_currentSaveFolder)?.World) ?? (WorldPack.World == "" ? null : WorldPack.World);

        string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(configPath, json);
    }

    public void UpdateLastPlayed(string folderId)
    {
        string configPath = Path.Combine(_savesPath, folderId, "config.json");
        if (File.Exists(configPath))
        {
            try
            {
                string json = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<SaveConfig>(json);
                if (config != null)
                {
                    config.LastPlayed = DateTime.Now;
                    string newJson = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(configPath, newJson);
                }
            }
            catch { }
        }
    }

    public SaveInfo GetSaveInfo(string folderId)
    {
        string configPath = Path.Combine(_savesPath, folderId, "config.json");
        if (File.Exists(configPath))
        {
            string json = File.ReadAllText(configPath);
            var config = JsonSerializer.Deserialize<SaveConfig>(json);
            if (config != null)
            {
                return new SaveInfo
                {
                    FolderId = folderId,
                    ManagerName = config.ManagerName,
                    TeamName = config.TeamName,
                    TeamId = config.TeamId,
                    LastPlayed = config.LastPlayed
                };
            }
        }
        return null;
    }

    public bool DeleteSave(string folderId)
    {
        try
        {
            SaveGameService.WaitForRunning();
            string savePath = Path.Combine(_savesPath, folderId);
            if (Directory.Exists(savePath))
            {
                // SQLite keeps the file open for the next connection, Windows would refuse to delete it
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Directory.Delete(savePath, true);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error deleting save: {ex.Message}");
            return false;
        }
    }

    public string GetCurrentSaveFolder()
    {
        return _currentSaveFolder;
    }
}