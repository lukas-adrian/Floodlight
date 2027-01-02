using Floodlight.Core.Resources;
﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Services;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Data;
using Floodlight.Core.Services.World;
using Floodlight.Core.Services;

namespace Floodlight.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty] private ViewModelBase _currentView;

    private const int YoungestManager = 18;

    private IDataProvider _dataProvider;
    private GameWorld? _gameWorld;
    private FixtureService _fixtureService;
    private readonly SaveGameService _saveService = new();
    [ObservableProperty] private string _statusMessage = string.Empty;
    private string _currentSaveName = string.Empty;
    private SaveFolderService _saveFolderService = new SaveFolderService();
    private string _currentSaveFolderId;
    private int _currentTeamId;

    // Another game was loaded or the menu was opened
    partial void OnCurrentViewChanged(ViewModelBase value) => SoundPlayer.LeaveMatch();

    public MainViewModel()
    {
        _dataProvider = new DbDataProvider();
        _saveService = new SaveGameService();

        var menuViewModel = new MainMenuViewModel();
        menuViewModel.Navigate = Navigate;
        _currentView = menuViewModel;

        LoadData();


        WeakReferenceMessenger.Default.Register<LoadGameRequestMessage>(this,
            (r, m) => _ = LoadGameFromFolder(m.FolderId));
        // Clubs may have changed, so the next new game reads the database again
        WeakReferenceMessenger.Default.Register<EditorClosedMessage>(this, (r, m) => _isStartWorld = false);
        WeakReferenceMessenger.Default.Register<NewSeasonMessage>(this, (r, m) => _ = StartNewSeason(m.Team));
        WeakReferenceMessenger.Default.Register<ClubChangedMessage>(this, (r, m) => _ = ChangeClub(m.Team, m.World));
    }

    /// <summary>A replaced game must not react to messages any more.</summary>
    partial void OnCurrentViewChanged(ViewModelBase? oldValue, ViewModelBase newValue)
    {
        if (oldValue is MainGameViewModel) WeakReferenceMessenger.Default.UnregisterAll(oldValue);
    }

    private async void LoadData()
    {
        _gameWorld = await _dataProvider.LoadGameWorldAsync();

        foreach (var league in _gameWorld.Leagues.Values)
        {
            league.InitializeTable();
        }
    }

    // --- Waiting ---

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    private string _busyText = string.Empty;
    public bool IsBusy => BusyText != "";

    /// <summary>Reads in the background, so the bar on the screen keeps moving.</summary>
    private async Task<T> Wait<T>(string text, Func<Task<T>> read)
    {
        BusyText = text;
        try
        {
            return await Task.Run(read);
        }
        finally
        {
            BusyText = string.Empty;
        }
    }

    // Stays while the player goes back and forth before a new game
    private CreateManagerViewModel? _createManager;
    // _gameWorld is the start database, not a save
    private bool _isStartWorld = true;

    private async void Navigate(string destination)
    {
        switch (destination)
        {
            case "NewGame":
            {
                _createManager = new CreateManagerViewModel { Navigate = Navigate };
                CurrentView = _createManager;

                break;
            }
            case "BackToMainMenu":
            {
                // Return to main menu
                var menuViewModel = new MainMenuViewModel();
                menuViewModel.Navigate = Navigate;
                CurrentView = menuViewModel;
                break;
            }
            case "LoadGame":
            {
                var saves = _saveFolderService.GetAllSaves();

                var saveLoadVm = new SaveLoadViewModel(
                    saves,
                    (folderId) => _ = LoadGameFromFolder(folderId),
                    // LoadOnly mode never saves
                    (saveName, targetFolderId) => Task.FromResult<string?>(null),
                    SaveLoadViewModel.SaveLoadMode.LoadOnly
                );
                saveLoadVm.Navigate = Navigate;
                CurrentView = saveLoadVm;
                break;
            }
            case "BackToCreateManager":
            {
                // With everything that has already been entered
                _createManager ??= new CreateManagerViewModel { Navigate = Navigate };
                CurrentView = _createManager;
                break;
            }
            case "SeasonSim":
            {
                var seasonSimVm = new SeasonSimulationViewModel(_saveFolderService);
                seasonSimVm.Navigate = Navigate;
                CurrentView = seasonSimVm;
                break;
            }
            case "MainGame":
            {
                var myTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == _currentTeamId);
                if (myTeam != null)
                {
                    CurrentView = new MainGameViewModel(myTeam, _gameWorld, _fixtureService, _saveFolderService);
                }

                break;
            }
            case "FormationTester":
            {
                if (_gameWorld != null && _gameWorld.Teams.Any())
                {
                    //DONT CHANGE MY START TEAM
                    var myTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == 103);

                    if (myTeam != null)
                    {
                        _fixtureService = new FixtureService(myTeam.League);

                        // Navigate to the new MainGameView shell
                        // FIX: Pass _gameWorld
                        CurrentView = new MainGameViewModel(myTeam, _gameWorld, _fixtureService, _saveFolderService);
                    }
                }

                break;
            }
            case "MatchSimulation":
            {
                if (_gameWorld != null && _gameWorld.Teams.Any())
                {
                    //DONT CHANGE MY START TEAM
                    var homeTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == 103);
                    _fixtureService = new FixtureService(homeTeam.League);

                    var awayTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == 103);

                    FormationViewModel formationViewModel = new FormationViewModel(homeTeam, _saveFolderService);
                    TacticViewModel tacticViewModel = new TacticViewModel(homeTeam, _saveFolderService);

                    var homeSquad = new MatchSquad
                    {
                        Team = homeTeam,
                        Tactics = tacticViewModel.GetCurrentTactics(),
                        Formation = formationViewModel.GetCurrentFormationWithPlayers(),
                        PitchPlayers = formationViewModel.GetPitchPlayers(),
                        BenchPlayers = formationViewModel.GetBenchPlayers()
                    };

                    var awaySquad = new MatchSquad
                    {
                        Team = awayTeam,
                        Tactics = tacticViewModel.GetCurrentTactics(),
                        Formation = formationViewModel.GetCurrentFormationWithPlayers(),
                        PitchPlayers = formationViewModel.GetPitchPlayers(),
                        BenchPlayers = formationViewModel.GetBenchPlayers()
                    };

                    // var awaySquad = new MatchSquad
                    // {
                    //     Team = awayTeam
                    // };

                    CalendarEventService calendarEventService = new CalendarEventService(_gameWorld);
                    calendarEventService.LoadAll();
                    
                    var matchSimulationViewModel = new MatchSimulationViewModel(homeSquad, awaySquad, _gameWorld,
                        new CalendarViewModel(homeSquad.Team, _gameWorld, _fixtureService, calendarEventService), _fixtureService);

                    CurrentView = matchSimulationViewModel;
                }

                break;
            }
            case { } s when s.StartsWith("TeamSelection:"):
            {
                string[] nameParts = s.Substring("TeamSelection:".Length).Split('|');
                var manager = new Manager
                {
                    FirstName = nameParts[0],
                    LastName = nameParts[1],
                    BirthDate = _createManager?.BirthDate.DateTime ?? default,
                    Nationality = _createManager?.Nationality ?? ""
                };
                // After a game this is still the world of that save
                if (!_isStartWorld)
                {
                    _gameWorld = await Wait(Tr.T("Reading the database ..."), () => new DbDataProvider().LoadGameWorldAsync());
                    _isStartWorld = true;
                }
                var teamSelectionVm = new TeamSelectionViewModel(_gameWorld, manager);
                teamSelectionVm.Navigate = Navigate;
                CurrentView = teamSelectionVm;

                break;
            }
            case { } s when s.StartsWith("StartGameWithSave:"):
            {
                string folderId = s.Substring("StartGameWithSave:".Length);
                _saveFolderService.LoadSave(folderId);
                string dbPath = _saveFolderService.GetSaveDatabasePath(folderId);

                if (IsBusy) break;
                _gameWorld = await Wait(Tr.T("The game is being prepared ..."), () => LoadWorld(dbPath));
                _isStartWorld = false;

                // Get the user's team from config.json
                var saveInfo = _saveFolderService.GetSaveInfo(folderId);
                var myTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == saveInfo.TeamId);

                _currentTeamId = saveInfo.TeamId;

                CurrentView = await OpenGame(myTeam, folderId, dbPath);

                _currentSaveFolderId = folderId;
                break;
            }
        }
    }

    private List<(Team Home, Team Away)[]> GenerateFixtures(List<Team> teams, int totalRounds = 2)
    {
        var list = new List<Team>(teams);
        if (list.Count % 2 != 0) list.Add(null); // Add ghost team for odd number

        int numTeams = list.Count;
        int matchesPerRound = numTeams / 2;
        int uniqueMatchdays = numTeams - 1;
        var allFixtures = new List<(Team, Team)[]>();

        // First round
        for (int round = 0; round < uniqueMatchdays; round++)
        {
            var roundMatches = new (Team, Team)[matchesPerRound];
            for (int i = 0; i < matchesPerRound; i++)
            {
                var home = list[i];
                var away = list[numTeams - 1 - i];
                if (home == null || away == null) continue;

                // Alternate home/away
                if (i == 0)
                    roundMatches[i] = (round % 2 == 0) ? (home, away) : (away, home);
                else
                    roundMatches[i] = (i % 2 == 0) ? (away, home) : (home, away);
            }

            allFixtures.Add(roundMatches);

            // Rotate
            var lastTeam = list[numTeams - 1];
            list.RemoveAt(numTeams - 1);
            list.Insert(1, lastTeam);
        }

        // Add return rounds if needed
        var finalSchedule = new List<(Team, Team)[]>();
        for (int r = 0; r < totalRounds; r++)
        {
            foreach (var originalRound in allFixtures)
            {
                var currentRoundMatches = originalRound.Select(m =>
                    (r % 2 == 0) ? m : (m.Item2, m.Item1)).ToArray();
                finalSchedule.Add(currentRoundMatches);
            }
        }

        return finalSchedule;
    }

    private async Task SaveCurrentGame(string saveName)
    {
        if (_gameWorld == null) return;

        // Get current save folder or create new
        string folderId = _currentSaveFolderId;
        if (string.IsNullOrEmpty(folderId))
        {
            // New save - create folder
            folderId = Guid.NewGuid().ToString();
            string savePath = Path.Combine(PathService.SavesRootPath, folderId);
            Directory.CreateDirectory(savePath);

            // Copy database
            string sourceDb = PathService.DataBasePath;
            string targetDb = Path.Combine(savePath, "floodlight.db");
            File.Copy(sourceDb, targetDb, overwrite: true);

            _currentSaveFolderId = folderId;
        }

        // Update database with current game state
        string dbPath = _saveFolderService.GetSaveDatabasePath(folderId);
        using var context = new GameDbContext(dbPath);

        // Update players
        foreach (var player in _gameWorld.Players.Values)
        {
            var dbPlayer = await context.Players.FindAsync(player.Id);
            if (dbPlayer != null)
            {
                dbPlayer.Form = player.Form;
                dbPlayer.Motivation = player.Motivation;
                dbPlayer.Condition = player.Condition;
                dbPlayer.Freshness = player.Freshness;
                dbPlayer.InjuryDaysRemaining = player.InjuryDaysRemaining;
                dbPlayer.WageEur = player.WageEur;
                dbPlayer.ContractValidUntil = player.ContractValidUntil;
                dbPlayer.TeamId = player.TeamId;
            }
        }

        // Update teams
        foreach (var team in _gameWorld.Teams.Values)
        {
            var dbTeam = await context.Teams.FindAsync(team.Id);
            if (dbTeam != null)
            {
                dbTeam.TransferBudgetEur = team.TransferBudgetEur;
                dbTeam.ClubWorthEur = team.ClubWorthEur;
            }
        }

        await context.SaveChangesAsync();
    }

    private static async Task<GameWorld> LoadWorld(string dbPath)
    {
        var world = await new DbDataProvider(dbPath).LoadGameWorldAsync();
        foreach (var league in world.Leagues.Values) league.InitializeTable();
        return world;
    }

    /// <summary>Continues the season of the save, or starts a new one if it has no progress yet.</summary>
    private async Task<ViewModelBase> OpenGame(Team myTeam, string folderId, string dbPath)
    {
        var progress = await Wait(Tr.T("The game is being loaded ..."), () => Task.FromResult(_saveService.LoadProgress(dbPath, _gameWorld!, myTeam.League)));
        // Not before the save could be read: until then the running game still writes its formation
        _saveFolderService.LoadSave(folderId);
        _saveFolderService.UsePictures(_gameWorld!.Teams.Values);
        // The manager has no club at the moment
        if (progress != null && _gameWorld!.TransferState.Career is { HasClub: false, Stations.Count: > 0 })
            return new JoblessViewModel(_gameWorld, progress.World, _saveFolderService);
        _fixtureService = new FixtureService(myTeam.League, progress?.Fixtures);
        // All leagues get their fixtures, that takes longer than everything else
        var newSeason = progress != null ? null : await Wait(Tr.T("The game is being prepared ..."),
            () => Task.FromResult(WorldSeason.Start(_gameWorld!, _gameWorld!.PreSeasonStartDate.Year)));
        var game = new MainGameViewModel(myTeam, _gameWorld!, _fixtureService, _saveFolderService, progress, newSeason);
        // A new game starts with the budget, like every season
        if (progress == null)
        {
            if (_createManager != null)
            {
                _gameWorld!.TransferState.Career.Skills = _createManager.GetSkills();
                _gameWorld.TransferState.Career.Picture = _createManager.Face.Selected;
                var born = _createManager.BirthDate.Date;
                // In a database from long ago nobody would be born yet, so the manager is as old as in the usual one
                int start = _gameWorld.PreSeasonStartDate.Year;
                if (start - born.Year < YoungestManager) born = born.AddYears(start - WorldYear.Usual);
                _gameWorld.TransferState.Career.BirthDate = born;
            }
            _createManager = null;
            game.ShowSeasonBudget();
            game.ShowFirstContract();
        }
        game.ShowNewspaper();
        game.ShowFarewells();
        return game;
    }

    /// <summary>The game world is already in the new season, only the screens start again.</summary>
    private async Task StartNewSeason(Team myTeam)
    {
        _fixtureService = new FixtureService(myTeam.League);
        var game = new MainGameViewModel(myTeam, _gameWorld!, _fixtureService, _saveFolderService);
        CurrentView = game;
        // A season starts with the plan for the money
        game.ShowSeasonBudget();
        game.ShowNotes();
        game.ShowNewspaper();
        game.ShowFarewells();
        await game.Autosave();
    }

    /// <summary>The season goes on, only the desk is another one. team = null: without a club.</summary>
    private async Task ChangeClub(Team? team, WorldSeason world)
    {
        if (team == null)
        {
            var jobless = new JoblessViewModel(_gameWorld!, world, _saveFolderService);
            CurrentView = jobless;
            await jobless.Autosave();
            return;
        }
        _saveFolderService.SwitchClubFiles(null, team.Id);
        world.ResetSquads();
        var progress = new GameProgress { League = team.League, TeamId = team.Id, World = world };
        _fixtureService = new FixtureService(team.League, progress.Fixtures);
        var game = new MainGameViewModel(team, _gameWorld!, _fixtureService, _saveFolderService, progress);
        CurrentView = game;
        game.ShowNotes();
        await game.Autosave();
    }

    private async Task LoadGameFromFolder(string folderId)
    {
        try
        {
            string dbPath = _saveFolderService.GetSaveDatabasePath(folderId);

            if (IsBusy) return;
            _gameWorld = await Wait(Tr.T("The game is being loaded ..."), () => LoadWorld(dbPath));
            _isStartWorld = false;

            var saveInfo = _saveFolderService.GetSaveInfo(folderId);
            if (saveInfo != null)
            {
                _currentTeamId = saveInfo.TeamId;
            }

            var myTeam = _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == _currentTeamId);

            CurrentView = await OpenGame(myTeam, folderId, dbPath);

            _currentSaveFolderId = folderId;
            StatusMessage = Tr.F($"Game loaded from '{folderId}'");
        }
        catch (Exception ex)
        {
            StatusMessage = Tr.F($"Failed to load game: {ex.Message}");
        }
    }


    public List<string> GetSavedGames() => _saveService.GetSavedGames();
}