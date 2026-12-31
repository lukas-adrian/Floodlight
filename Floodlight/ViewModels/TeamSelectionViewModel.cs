using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class TeamSelectionViewModel : ViewModelBase
{
    private GameWorld _gameWorld;
    private readonly Manager _manager;
    private readonly SaveFolderService _saveFolderService = new SaveFolderService();
    
    // Start databases, named like their files
    public List<StartWorld> Worlds { get; } = WorldLibrary.GetWorlds();
    public bool HasSeveralWorlds => Worlds.Count > 1;
    [ObservableProperty] private StartWorld? _selectedWorld;
    [ObservableProperty] private string _worldError = string.Empty;

    // Options of the new game, the same as in the settings
    public GameSettingsViewModel Settings { get; } = new();
    // How the style looks in the chosen league
    private const int PreviewWidth = 320;
    [ObservableProperty] private Bitmap? _previewBackground;
    [ObservableProperty] private Bitmap? _previewPitch;

    [ObservableProperty]
    private ObservableCollection<Country> _countries = new();
    
    [ObservableProperty]
    private ObservableCollection<League> _leagues = new();
    
    [ObservableProperty]
    private ObservableCollection<Team> _teams = new();
    
    [ObservableProperty]
    private Country? _selectedCountry;
    
    [ObservableProperty]
    private League? _selectedLeague;
    
    [ObservableProperty]
    private Team? _selectedTeam;
    
    [ObservableProperty]
    private bool _canStart;
    
    public Action<string>? Navigate { get; set; }
    public Action<Team>? OnTeamSelected { get; set; }
    
    [RelayCommand]
    private void GoBack()
    {
        Navigate?.Invoke("BackToCreateManager");
    }


    public TeamSelectionViewModel(GameWorld gameWorld, Manager manager)
    {
        _gameWorld = gameWorld;
        _manager = manager;
        // Already loaded, so not again
        _selectedWorld = Worlds.FirstOrDefault(w => Path.GetFullPath(w.Path) == Path.GetFullPath(PathService.DataBasePath));
        WorldPack.Use(_selectedWorld?.Name);
        LoadCountries();
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GameSettingsViewModel.SelectedStyle)) ShowPreview();
        };
        ShowPreview();
    }

    private void ShowPreview()
    {
        int tier = SelectedLeague?.Tier ?? 1;
        PreviewBackground = LoadPreview(StyleService.FindImage(StyleService.CurrentStyleName, tier, "Main", "background0.png"));
        PreviewPitch = LoadPreview(StyleService.FindImage(StyleService.CurrentStyleName, tier, "Formation", "pitch.png"));
    }

    /// <summary>A broken picture must not stop the start of a game.</summary>
    private static Bitmap? LoadPreview(string? path)
    {
        if (path == null) return null;
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, PreviewWidth);
        }
        catch (Exception)
        {
            return null;
        }
    }

    [ObservableProperty] private bool _isReading;

    async partial void OnSelectedWorldChanged(StartWorld? value)
    {
        if (value == null) return;
        SelectedCountry = null;
        Countries.Clear();
        WorldError = string.Empty;
        IsReading = true;
        try
        {
            var world = await System.Threading.Tasks.Task.Run(() => new DbDataProvider(value.Path).LoadGameWorldAsync());
            // Somebody was faster and has already chosen another one
            if (SelectedWorld != value) return;
            _gameWorld = world;
            WorldPack.Use(value.Name);
            LoadCountries();
        }
        catch (Exception ex)
        {
            if (SelectedWorld == value) WorldError = $"{value.Name}: {ex.Message}";
        }
        finally
        {
            if (SelectedWorld == value) IsReading = false;
        }
    }
    
    private void LoadCountries()
    {
        Countries.Clear();
        // Most countries are only nationalities of players
        var playable = _gameWorld.Leagues.Values.Select(l => l.CountryId).ToHashSet();
        foreach (var country in _gameWorld.Countries.Values.Where(c => playable.Contains(c.Id)).OrderBy(c => c.Name))
        {
            Countries.Add(country);
        }
    }
    
    partial void OnSelectedCountryChanged(Country? value)
    {
        if (value == null)
        {
            Leagues.Clear();
            SelectedLeague = null;
            return;
        }
        
        // Load leagues for selected country
        var countryLeagues = _gameWorld.Leagues.Values
            .Where(l => l.CountryId.HasValue && l.CountryId.Value == value.Id)
            .OrderBy(l => l.Tier)
            .ThenBy(l => l.Name);
        
        Leagues.Clear();
        foreach (var league in countryLeagues)
        {
            Leagues.Add(league);
        }
        
        SelectedLeague = null;
    }
    
    partial void OnSelectedLeagueChanged(League? value)
    {
        ShowPreview();
        if (value == null)
        {
            Teams.Clear();
            SelectedTeam = null;
            CanStart = false;
            return;
        }
        
        // Load teams for selected league
        var leagueTeams = _gameWorld.Teams.Values
            .Where(t => t.LeagueId == value.Id)
            .OrderBy(t => t.Name);
        
        Teams.Clear();
        foreach (var team in leagueTeams)
        {
            Teams.Add(team);
        }
        
        SelectedTeam = null;
        CanStart = false;
    }
    
    partial void OnSelectedTeamChanged(Team? value)
    {
        CanStart = value != null;
    }
    
    [RelayCommand]
    private async System.Threading.Tasks.Task StartGame()
    {
        if (SelectedTeam is { } team && !IsReading)
        {
            _manager.CurrentTeamId = team.Id;
            string folderId;
            string? world = SelectedWorld?.Path;
            IsReading = true;
            try
            {
                // The check of the database takes a moment
                folderId = await System.Threading.Tasks.Task.Run(() => _saveFolderService.CreateNewSave(_manager, team.Id, team.Name, world));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                WorldError = ex.Message;
                return;
            }
            finally
            {
                IsReading = false;
            }
            Navigate?.Invoke($"StartGameWithSave:{folderId}");
        }
    }
}