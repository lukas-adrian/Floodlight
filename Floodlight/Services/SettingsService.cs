using System.IO;
using System.Text.Json;
using Floodlight.Core.Services;

namespace Floodlight.Services;

public class GlobalSettings
{
    // de or en
    public string LanguageCode { get; set; } = "de";
    // Training weeks the player has saved, for every game
    public System.Collections.Generic.List<Floodlight.Core.Models.TrainingPreset> OwnTrainings { get; set; } = new();
    // Folder in Data/Styles
    public string Style { get; set; } = "Styles1";
    public bool IsFullScreen { get; set; } = true;
    // Squad list: keys of the columns, null = the usual ones
    public System.Collections.Generic.List<string>? SquadColumns { get; set; }
    public bool SquadOffers { get; set; } = true;
    // Key of a column, null = not sorted
    public string? SquadSorting { get; set; }
    public bool IsSquadSortedUp { get; set; }

    public bool ShowMascot { get; set; } = true;
    // Match notes from 1 (very good) to 6, otherwise from 1 to 10 (world class)
    public bool HasSchoolGrades { get; set; } = true;
    // How well the computer clubs work
    public DifficultyLevel Difficulty { get; set; } = DifficultyLevel.Normal;
    // Home and family of the manager
    public bool HasPrivateLife { get; set; } = true;
    // List of saves
    public bool ShowAutosaves { get; set; } = true;
    public int SoundVolume { get; set; } = 80;
    public int MusicVolume { get; set; } = 50;
    // Switched off the volume stays as it was
    public bool IsSoundOn { get; set; } = true;
    public bool IsMusicOn { get; set; } = true;
    // Speed of the live match, 1 = slow, 10 = fast
    public int MatchSpeed { get; set; } = 4;
    public Floodlight.Core.Models.TickerDetail TickerDetail { get; set; } = Floodlight.Core.Models.TickerDetail.Full;

    // How fast the days of a week go by, 1 = slow, 6 = without waiting, see SimulateWeekViewModel
    public int WeekSpeed { get; set; } = 6;
    // When the week stops
    public bool StopOnInjury { get; set; } = true;
    public bool StopOnOffer { get; set; } = true;
    public bool StopOnStadiumRequest { get; set; } = true;
    public bool StopEveryDay { get; set; }
}

public class SettingsService
{
    private readonly string _settingsPath;
    private GlobalSettings _settings;

    public SettingsService()
    {
        string settingsFolder = PathService.SettingsFolderPath;
        Directory.CreateDirectory(settingsFolder);
        _settingsPath = Path.Combine(settingsFolder, "settings.json");
        Load();
    }

    public GlobalSettings Settings => _settings;

    public void Load()
    {
        if (File.Exists(_settingsPath))
        {
            try
            {
                string json = File.ReadAllText(_settingsPath);
                _settings = JsonSerializer.Deserialize<GlobalSettings>(json) ?? new GlobalSettings();
            }
            catch
            {
                _settings = new GlobalSettings();
            }
        }
        else
        {
            // The very first start: German for a German system, English for everybody else
            _settings = new GlobalSettings { LanguageCode = LanguageService.GetSystemLanguage() };
        }
    }

    public void Save()
    {
        string json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
        try
        {
            File.WriteAllText(_settingsPath, json);
        }
        catch (System.Exception ex) when (ex is IOException or System.UnauthorizedAccessException)
        {
            // Only the setting is lost, not worth a crash in the middle of a match
        }
    }

    /// <summary>Other parts of the game write the file too, so it is read again first.</summary>
    public void Change(System.Action<GlobalSettings> change)
    {
        Load();
        change(_settings);
        Save();
    }

    public void SetLanguage(string language)
    {
        Change(s => s.LanguageCode = language);
    }

    public void SetSoundVolume(int volume)
    {
        Change(s => s.SoundVolume = volume);
    }

    public void SetTickerDetail(Floodlight.Core.Models.TickerDetail detail)
    {
        Change(s => s.TickerDetail = detail);
    }

    public void SetMusicVolume(int volume)
    {
        Change(s => s.MusicVolume = volume);
    }
}