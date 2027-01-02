using System.IO;

namespace Floodlight.Core.Services;

public static class PathService
{
    public static string DataRoot { get; } = FindDataRoot(AppContext.BaseDirectory);

    /// <summary>The folder "Data" next to the program, or the one of the repository during the development.</summary>
    internal static string FindDataRoot(string programFolder)
    {
        for (var folder = new DirectoryInfo(programFolder); folder != null; folder = folder.Parent)
        {
            string data = Path.Combine(folder.FullName, "Data");
            // Other programs have a folder with this name too
            if (File.Exists(Path.Combine(data, "General", "position_compatibility.json"))) return data;
        }
        return Path.Combine(programFolder, "Data");
    }

    // The repository. There the editors change the files of the game itself
    internal static bool IsDevelopment { get; } = File.Exists(Path.Combine(DataRoot, "..", "Floodlight.sln"));

    // --- Files of the player, see UserData. No update touches them ---
    public static string UserRoot => Path.Combine(DataRoot, "User");
    internal static string OldSavesPath => Path.Combine(DataRoot, "Saves");
    internal static string OldSettingsPath => Path.Combine(DataRoot, "Settings");
    internal static string OldClubFilesPath => Path.Combine(DataRoot, "Clubs");
    internal static string OldFormationsPath => Path.Combine(DataRoot, "Formations", "Own");
    internal static string OldWorldsPath => Path.Combine(DataRoot, "DataBase", "Worlds");

    // The old folder only counts if it could not be moved
    private static string GetUserFolder(string name, string old)
    {
        string folder = Path.Combine(UserRoot, name);
        return !Directory.Exists(folder) && Directory.Exists(old) ? old : folder;
    }

    /// <summary>The file of the player goes before the one of the game, for example with the real clubs.</summary>
    private static string GetWorldFile(string name)
    {
        string own = Path.Combine(UserRoot, "World", name);
        return File.Exists(own) ? own : Path.Combine(DataRoot, "World", name);
    }

    public static string SettingsFolderPath => GetUserFolder("Settings", OldSettingsPath);
    public static string OwnFormationsPath => GetUserFolder("Formations", OldFormationsPath);
    // Sounds for all clubs that the player has added
    public static string UserSoundsDirectory => IsDevelopment ? SoundsDirectory : Path.Combine(UserRoot, "Sounds");
    public static string UserStylesPath => Path.Combine(UserRoot, "Styles");

    public static string MatchConfigFolderPath => Path.Combine(DataRoot, "MatchEngineConfig");
    public static string MatchConfigFilePath => Path.Combine(DataRoot, "MatchEngineConfig", "game_config.json");
    
   
    public static string TrainingPresetsPath => Path.Combine(DataRoot, "Training", "training_presets.json");
    public static string TrainingTypesPath => Path.Combine(DataRoot, "Training", "TrainingTypes.json");
    public static string PositionCompatibilityPath => Path.Combine(DataRoot, "General", "position_compatibility.json");
    //public static string MenuImagesFolderPath => Path.Combine(DataRoot, "Images");
    public static string TrainigTypesFolderPath => Path.Combine(DataRoot, "Images", "TrainingTypes");
    // Start database that new games copy. The one with real names is only for the development and is not delivered
    public static string DataBasePath => File.Exists(RealWorldPath) ? RealWorldPath : File.Exists(InventedWorldPath) || !Directory.Exists(ImportedWorldsPath) ? InventedWorldPath
        : Directory.GetFiles(ImportedWorldsPath, "*.db").FirstOrDefault() ?? InventedWorldPath;
    // Made by "Floodlight.CLI world"
    public static string RealWorldPath => new[] { Path.Combine(ImportedWorldsPath, "floodlight_world.db"), Path.Combine(DataBaseFolderPath, "floodlight_world.db") } is var paths
        && File.Exists(paths[1]) && !File.Exists(paths[0]) ? paths[1] : paths[0];
    // Made by "Floodlight.CLI invented"
    public static string InventedWorldPath => Path.Combine(ImportedWorldsPath, "floodlight_invented.db") is var own && File.Exists(own) ? own : GameWorldPath;
    // The only database that comes with the game
    internal static string GameWorldPath => Path.Combine(DataBaseFolderPath, "floodlight_invented.db");
    public static string DataBaseFolderPath => Path.Combine(DataRoot, "DataBase");
    public static string InventedNamesPath => Path.Combine(DataRoot, "World", "invented_world.json");
    // Databases that the player has imported. They contain real names and must not be delivered
    public static string ImportedWorldsPath => GetUserFolder("DataBase", OldWorldsPath);
    public static string WafImportPath => Path.Combine(DataRoot, "World", "waf_import.json");
    public static string WorldSetupPath => Path.Combine(DataRoot, "World", "world_setup.json");
    public static string ClubLooksPath => GetWorldFile("club_looks.json");
    public static string ClubTiesPath => GetWorldFile("club_ties.json");
    public static string FanArticlesPath => Path.Combine(DataRoot, "World", "fan_articles.json");
    public static string FanBasePath => Path.Combine(DataRoot, "World", "fan_base.json");
    public static string ClubStadiumsPath => GetWorldFile("club_stadiums.json");
    public static string ClubBoardsPath => GetWorldFile("club_boards.json");
    public static string FanChantsPath => Path.Combine(DataRoot, "Events", "fan_chants.json");
    public static string MatchTextsPath => Path.Combine(DataRoot, "Events", "match_texts.json");
    // One folder for every SoundKind, "Fans" for the files in fan_chants.json
    public static string SoundsDirectory => Path.Combine(DataRoot, "Sounds");
    public static string FanSoundsDirectory => Path.Combine(SoundsDirectory, "Fans");
    // Crests and sounds of single clubs
    public static string ClubFilesDirectory => GetUserFolder("Clubs", OldClubFilesPath);
    public static string IncomePath => Path.Combine(DataRoot, "World", "income.json");
    public static string BankPath => Path.Combine(DataRoot, "World", "bank.json");
    public static string CompanyPath => Path.Combine(DataRoot, "World", "company.json");
    public static string StaffPath => Path.Combine(DataRoot, "World", "staff.json");
    public static string RefereesPath => Path.Combine(DataRoot, "World", "referees.json");
    public static string PartnersPath => Path.Combine(DataRoot, "World", "partners.json");
    public static string HouseRulesPath => Path.Combine(DataRoot, "World", "house_rules.json");
    // 01.png, 01_angry.png and 01_winter.png, only the first one is needed
    public static string ManagerImagesPath => Path.Combine(DataRoot, "Images", "Manager");
    // Pictures that the player has added in the game
    public static string OwnManagerImagesPath => Path.Combine(UserRoot, "Manager");
    public static string MascotPath => Path.Combine(DataRoot, "World", "mascot.json");
    public static string ClubGroundsPath => Path.Combine(DataRoot, "World", "club_grounds.json");
    public static string ReserveTeamsPath => Path.Combine(DataRoot, "World", "reserve_teams.json");
    public static string SideCountriesPath => Path.Combine(DataRoot, "World", "side_countries.json");
    public static string CupsPath => Path.Combine(DataRoot, "World", "cups.json");
    public static string HelpFolderPath => Path.Combine(DataRoot, "Help");
    public static string LanguagesFolderPath => Path.Combine(DataRoot, "Languages");
    public static string WorldNamesPath => Path.Combine(DataRoot, "World", "names.json");
    public static string FormationsFolderPath => Path.Combine(DataRoot, "Formations");
    public static string TacticsFolderPath => Path.Combine(DataRoot, "Tactics");
    public static string TacticsSettingsPath => Path.Combine(TacticsFolderPath, "tactics.json");
    public static string TacticsImagesFolderPath => Path.Combine(DataRoot, "Images", "Tactics");

    public static string GetFormationSavePath(string saveFolder, string teamType) => Path.Combine(saveFolder, $"{teamType}_formation.json");
    public static string GetFormationSavePath(string saveFolder) => Path.Combine(saveFolder, "club_formation.json");

    public static string GetTacticsSavePath(string saveFolder, string teamType) => Path.Combine(saveFolder, $"{teamType}_tactics.json");
    
    
    // --- Style Paths ---
    public static string StylesRootPath => Path.Combine(DataRoot, "Styles");
    public static string DefaultStylePath => GetStyleFolderPath("Default");
    // Has everything, also after an update when the own copy is older
    public static string GameDefaultStylePath => Path.Combine(StylesRootPath, "Default");
    public static string DefaultStyleFile => Path.Combine(DefaultStylePath, "AnstossModernBright.axaml") is var file && File.Exists(file) ? file
        : Path.Combine(GameDefaultStylePath, "AnstossModernBright.axaml");
    
    /// <summary>The own style goes before the one of the game with the same name. New ones are created at the player.</summary>
    public static string GetStyleFolderPath(string styleName)
    {
        string own = Path.Combine(UserStylesPath, styleName), game = Path.Combine(StylesRootPath, styleName);
        return !Directory.Exists(own) && Directory.Exists(game) ? game : own;
    }
    public static string GetStyleFilePath(string styleName) => Path.Combine(GetStyleFolderPath(styleName), "AnstossModernBright.axaml");
    
    public static string GetStyleImagesFolderPath(string styleName, string imageType) => Path.Combine(GetStyleFolderPath(styleName), "Images", imageType);
    public static string GetDefaultStyleImagesFolderPath(string imageType) => Path.Combine(DefaultStylePath, "Images", imageType);
    
    
    public static string SavesRootPath => GetUserFolder("Saves", OldSavesPath);
    public static string GetSaveFolderPath(string saveName) => Path.Combine(SavesRootPath, saveName);
    
    public static string GetSaveFilePath(string saveName) => Path.Combine(SavesRootPath, saveName, "game.json");
    
    public static string EventsFilePath => Path.Combine(DataRoot, "Events", "events.json");
    public static string StadiumEventsFilePath => Path.Combine(DataRoot, "Events", "stadium_events.json");
    public static string KickoffTalksPath => Path.Combine(DataRoot, "Events", "kickoff_talks.json");
    public static string FarewellsPath => Path.Combine(DataRoot, "Events", "farewells.json");
    public static string PressPath => Path.Combine(DataRoot, "Events", "press.json");
    public static string PrivateLifePath => Path.Combine(DataRoot, "World", "private_life.json");
    public static string DecisionsPath => Path.Combine(DataRoot, "Events", "decisions.json");
    public static string HumorEventsFilePath => Path.Combine(DataRoot, "Events", "humor_events.json");
    public static string TrainingLocationsFilePath => Path.Combine(DataRoot, "Events", "training_locations.json");
    
    // // --- New Icon Paths (Added for Calendar/Menu) ---
    // public static string FormationIconPath => Path.Combine(MenuImagesFolderPath, "formation.png");
    // public static string TacticsIconPath => Path.Combine(MenuImagesFolderPath, "tactics.png");
    // public static string TrainingIconPath => Path.Combine(MenuImagesFolderPath, "training.png");
    // public static string StadiumIconPath => Path.Combine(MenuImagesFolderPath, "stadium.png");
    // public static string FinanceIconPath => Path.Combine(MenuImagesFolderPath, "finance.png");
    // public static string SettingsIconPath => Path.Combine(MenuImagesFolderPath, "settings.png");
    // public static string NextGameIconPath => Path.Combine(MenuImagesFolderPath, "nextgame.png");
    // public static string SimulateIconPath => Path.Combine(MenuImagesFolderPath, "simulate.png");
    // public static string CalendarIconPath => Path.Combine(MenuImagesFolderPath, "calendar.png");
}
