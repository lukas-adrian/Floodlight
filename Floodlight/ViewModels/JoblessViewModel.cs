using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public record TableRow(int Place, Team Team, int Played, string Goals, int Points);

/// <summary>The manager has no club. The world goes on, only the job market, tables, save and settings are open.</summary>
public partial class JoblessViewModel : ViewModelBase
{
    private readonly GameWorld _gameWorld;
    private readonly SaveFolderService _saveFolderService;
    private readonly SaveGameService _saveService = new();
    private readonly BoardRoom _boards;
    private readonly CareerService _career;
    private WorldSeason _world;

    public CareerViewModel Market { get; }
    public SaveLoadViewModel SaveLoad { get; }
    public GameSettingsViewModel Settings { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarketActive), nameof(IsTablesActive), nameof(IsSaveActive), nameof(IsSettingsActive))]
    private string _tab = "MARKET";
    public bool IsMarketActive => Tab == "MARKET";
    public bool IsTablesActive => Tab == "TABLES";
    public bool IsSaveActive => Tab == "SAVE";
    public bool IsSettingsActive => Tab == "SETTINGS";

    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private string _news = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextWeekCommand))]
    private bool _isBusy;

    public List<League> Leagues { get; }
    [ObservableProperty] private League _league;
    [ObservableProperty] private List<TableRow> _table = [];

    // The last club, the save is stored under its name
    private Team LastTeam => _gameWorld.Teams[_career.Career.Stations[^1].TeamId];

    public JoblessViewModel(GameWorld gameWorld, WorldSeason world, SaveFolderService saveFolderService)
    {
        _gameWorld = gameWorld;
        _saveFolderService = saveFolderService;
        _boards = new BoardRoom(gameWorld, NameList.Load(PathService.WorldNamesPath), Random.Shared);
        _career = new CareerService(gameWorld, _boards, Random.Shared);
        _world = world;
        // After a season has ended the message still brings the old one
        if (gameWorld.PreSeasonStartDate.Year != world.Year) StartSeason();
        TakeOver();

        Leagues = gameWorld.Leagues.Values.OrderBy(l => l.CountryId != LastTeam.League.CountryId).ThenBy(l => l.CountryId).ThenBy(l => l.Tier).ToList();
        _league = LastTeam.League;
        Market = new CareerViewModel(null, gameWorld, _boards, _career, Sign);
        SaveLoad = new SaveLoadViewModel(saveFolderService.GetAllSaves(), id => WeakReferenceMessenger.Default.Send(new LoadGameRequestMessage(id)), SaveGame);
        if (Path.GetFileName(saveFolderService.GetCurrentSaveFolder()) is { } folder) SaveLoad.SetActiveSave(folder);
        TakeNotes();
        Refresh();
    }

    /// <summary>The old club is a computer club now.</summary>
    private void TakeOver()
    {
        (_world.Finances.Stadium, _world.Finances.Youth) = (null, null);
        _world.ResetSquads();
    }

    private void StartSeason()
    {
        _world = WorldSeason.Start(_gameWorld, _gameWorld.PreSeasonStartDate.Year);
        _boards.StartSeason();
    }

    private void TakeNotes()
    {
        News = string.Join("\n", _career.Career.Notes);
        _career.Career.Notes.Clear();
    }

    private void Refresh()
    {
        DateText = _gameWorld.CurrentDate.ToString("ddd, dd.MM.yyyy", Strings.Culture ?? System.Globalization.CultureInfo.CurrentUICulture);
        Market.Refresh();
        ShowTable();
    }

    partial void OnLeagueChanged(League value) => ShowTable();

    private void ShowTable() => Table = League.Table.GetSortedEntries()
        .Select((e, i) => new TableRow(i + 1, e.Team, e.Played, $"{e.GoalsFor}:{e.GoalsAgainst}", e.Points)).ToList();

    [RelayCommand] private void Show(string tab) => Tab = tab;

    private void Sign(JobOffer offer)
    {
        _career.Accept(offer, _gameWorld.CurrentDate.Date);
        WeakReferenceMessenger.Default.Send(new ClubChangedMessage(_gameWorld.Teams[offer.TeamId], _world));
    }

    private bool CanNextWeek() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanNextWeek))]
    private async Task NextWeek()
    {
        IsBusy = true;
        var news = new List<string>();
        await Task.Run(() => RunWeek(news));
        IsBusy = false;
        News = string.Join("\n", news);
        Refresh();
        await Autosave();
    }

    /// <summary>Plays until Sunday and goes on to Monday.</summary>
    private void RunWeek(List<string> news)
    {
        var today = _gameWorld.CurrentDate.Date;
        var sunday = today.AddDays((7 - (int)today.DayOfWeek) % 7);
        _world.Advance(sunday);
        var newYear = new DateTime(_world.Year + 1, 1, 1);
        if (sunday >= newYear && sunday.AddDays(-7) < newYear)
        {
            new PlayerDevelopment(Random.Shared).Review(_world, newYear, PlayerDevelopment.WinterShare);
            new TransferMarket(_gameWorld, _world, Random.Shared).RunComputerClubs(null, newYear, purchases: 1);
        }

        _boards.FillPosts(sunday);
        foreach (var dismissal in _boards.RunWeek(sunday)) Dismiss(dismissal, sunday, news);
        news.AddRange(_career.RunWeek(null, sunday));
        news.AddRange(Market.Private.RunWeek(sunday));
        Market.Money.RunWeek();

        if (_world.Leagues.All(l => l.IsFinished) && _world.Cups.All(c => c.IsFinished))
        {
            var generator = new PlayerGenerator(NameList.Load(PathService.WorldNamesPath), Random.Shared);
            var report = new SeasonEndService(_gameWorld, generator, Random.Shared) { Boards = _boards }.Run(_world);
            foreach (var dismissal in report.Dismissals) Dismiss(dismissal, _gameWorld.CurrentDate.Date, news);
            StartSeason();
            news.Insert(0, Tr.F($"The season {_world.Year}/{(_world.Year + 1) % 100:00} begins."));
            return;
        }
        _gameWorld.CurrentDate = sunday.AddDays(1);
    }

    private void Dismiss(Dismissal dismissal, DateTime today, List<string> news)
    {
        _boards.Dismiss(dismissal.Team, today);
        // Only clubs that are within reach
        if (Math.Abs(PlayerMarket.GetStrength(dismissal.Team) - _career.Career.Fame) < 1.5 && news.Count < 6)
            news.Add(Tr.F($"{dismissal.Team.Name} has dismissed the manager."));
    }

    // --- Save ---

    public async Task Autosave()
    {
        if (!SaveLoad.AutosaveEnabled || Path.GetFileName(_saveFolderService.GetCurrentSaveFolder()) is not { } folderId) return;
        if (_saveFolderService.GetSaveInfo(folderId) is { } info
            && await SaveGame(info.ManagerName, null, isAutosave: true) is { } autosave) SaveLoad.OnSaved(autosave);
    }

    private Task<string?> SaveGame(string saveName, string? targetFolderId) => SaveGame(saveName, targetFolderId, isAutosave: false);

    private Task<string?> SaveGame(string saveName, string? targetFolderId, bool isAutosave) =>
        SaveGameService.RunAlone(() => WriteSave(saveName, targetFolderId, isAutosave));

    private async Task<string?> WriteSave(string saveName, string? targetFolderId, bool isAutosave)
    {
        string folderId = isAutosave ? _saveFolderService.GetAutosaveFolder() : targetFolderId ?? Guid.NewGuid().ToString();
        string? current = _saveFolderService.GetCurrentSaveFolder();
        string source = current != null ? Path.Combine(current, "floodlight.db") : PathService.DataBasePath;
        var progress = new GameProgress { League = LastTeam.League, TeamId = LastTeam.Id, World = _world };
        try
        {
            void WriteFiles()
            {
                _saveFolderService.CopyGameFilesTo(folderId);
                _saveFolderService.WriteSaveConfig(folderId, saveName, LastTeam.Id, Tr.T("Without a club"), _gameWorld.CurrentDate, isAutosave);
            }
            if (!await _saveService.SaveGameAsync(folderId, _gameWorld, source, progress, WriteFiles)) return null;
            _saveFolderService.LoadSave(folderId);
            return folderId;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving game: {ex.Message}");
            return null;
        }
    }
}
