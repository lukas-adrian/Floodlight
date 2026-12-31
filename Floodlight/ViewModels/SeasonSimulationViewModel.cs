using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Data;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class SeasonSimulationViewModel : ViewModelBase
{
    private readonly Team _myTeam;
    private readonly GameWorld _gameWorld;
    private readonly SaveFolderService _saveFolderService;
    private int _currentYear = 2025;
    private Dictionary<int, (int Played, int Won, int Drawn, int Lost, int GF, int GA, int Points)> _leagueStats  = new();
    private GameDbContext _context;
    
    [ObservableProperty] private bool _isSimulating;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private ObservableCollection<LeagueTableDisplay> _leagueTable  = new();
    [ObservableProperty] private List<Season> _availableSeasons = new();
    [ObservableProperty] private Season _selectedSeason;
    [ObservableProperty] private ObservableCollection<TopScorer> _topScorers = new();
    
    public ICommand SimulateCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand LoadSeasonCommand { get; }
    
    public Action<string>? Navigate { get; set; }

    public SeasonSimulationViewModel(SaveFolderService saveFolderService)
    {
        _saveFolderService = saveFolderService;
        var saves = _saveFolderService.GetAllSaves();
        var firstSave = saves.FirstOrDefault();
        if (firstSave == null) return;
    
        string dbPath = Path.Combine(PathService.SavesRootPath, firstSave.FolderId, "floodlight.db");
        _context = new GameDbContext(dbPath);
    
        // Load all data into _gameWorld using _context
        _gameWorld = LoadGameWorldFromContext(_context);
        
        _myTeam = GetMyTeamFromSave();
        _currentYear = GetNextYear();

        SimulateCommand = new AsyncRelayCommand(SimulateSeason);
        CloseCommand = new RelayCommand(Close);
        LoadSeasonCommand = new RelayCommand(LoadSeason);
        LoadAvailableSeasons();
    }
    
    private GameWorld LoadGameWorldFromContext(GameDbContext context)
    {
        // Load rules
        var rules = context.LeagueRules.ToList();
        var rulesById = rules.ToDictionary(r => r.Id.ToString());

        // Load leagues
        var allLeagues = context.Leagues.ToList();
        var validLeagues = new Dictionary<int, League>();

        foreach (var league in allLeagues)
        {
            if (!string.IsNullOrEmpty(league.RulesId) && rulesById.TryGetValue(league.RulesId, out var rule))
            {
                league.Rules = rule;
                validLeagues.Add(league.Id, league);
            }
        }

        // Load teams
        var validLeagueIds = validLeagues.Keys.ToHashSet();
        var allTeams = context.Teams.ToList();
        var validTeams = new Dictionary<int, Team>();

        foreach (var team in allTeams)
        {
            if (team.LeagueId.HasValue && validLeagueIds.Contains(team.LeagueId.Value))
            {
                validTeams.Add(team.Id, team);
                if (validLeagues.TryGetValue(team.LeagueId.Value, out var league))
                {
                    if (!league.Teams.Any(t => t.Id == team.Id))
                        league.Teams.Add(team);
                    team.League = league;
                }
            }
        }

        // Load players
        var validTeamIds = validTeams.Keys.ToHashSet();
        var allPlayers = context.Players.ToList();
        var validPlayers = new Dictionary<int, Player>();

        foreach (var player in allPlayers)
        {
            if (player.TeamId.HasValue && validTeamIds.Contains(player.TeamId.Value))
            {
                validPlayers.Add(player.Id, player);
                if (validTeams.TryGetValue(player.TeamId.Value, out var team))
                {
                    if (!team.Players.Any(p => p.Id == player.Id))
                    {
                        team.Players.Add(player);
                    }
                }
            }
        }

        // Load countries, seasons, match records, player stats, league table records
        var countries = context.Countries.ToDictionary(c => c.Id);
        var seasons = context.Seasons.ToList();
        var matchRecords = context.MatchRecords.ToList();
        var playerMatchStats = context.PlayerMatchStats.ToList();
        var leagueTableRecords = context.LeagueTableRecords.ToList();

        var gameWorld = new GameWorld
        {
            Countries = countries,
            Leagues = validLeagues,
            Teams = validTeams,
            Players = validPlayers,
            Coaches = context.Coaches.ToDictionary(c => c.Id),
            Seasons = seasons,
            MatchRecords = matchRecords,
            PlayerMatchStats = playerMatchStats,
            LeagueTableRecords = leagueTableRecords
        };

        AssignFormations(gameWorld);
        return gameWorld;
    }
        
    private void AssignFormations(GameWorld world)
    {
        var availableFormations = FormationLibrary.GetDefaultFormations();
        if (!availableFormations.Any()) return;

        var random = new Random();
        foreach (var team in world.Teams.Values)
        {
            team.Formation = availableFormations[random.Next(availableFormations.Count)];
        }
    }
    
    private void LoadTopScorers(int seasonId)
    {
        
        // Get all match IDs for this season
        // var matchIds = _gameWorld.MatchRecords
        //     .Where(m => m.SeasonId == seasonId)
        //     .Select(m => m.Id)
        //     .ToHashSet();
        
        var matchIds = _context.MatchRecords.Where(m => m.SeasonId == seasonId).Select(m => m.Id).ToList();
        
        if (matchIds.Count == 0 || matchIds.Contains(0))
        {
            return;
        }
    
        // Get player stats for those matches
        var goals = _context.PlayerMatchStats
            .Where(p => matchIds.Contains(p.MatchRecordId))
            .GroupBy(p => p.PlayerId)
            .Select(g => new { PlayerId = g.Key, TotalGoals = g.Sum(p => p.Goals) })
            .Where(g => g.TotalGoals > 0)
            .OrderByDescending(g => g.TotalGoals)
            .Take(10)
            .ToList();
    
        TopScorers.Clear();
        int pos = 1;
        foreach (var scorer in goals)
        {
            if (_gameWorld.Players.TryGetValue(scorer.PlayerId, out var player))
            {
                var team = _gameWorld.Teams.Values.FirstOrDefault(t => t.Players.Any(p => p.Id == scorer.PlayerId));
            
                TopScorers.Add(new TopScorer
                {
                    Position = pos++,
                    PlayerName = player.ShortName,
                    TeamName = team?.Name ?? "Unknown",
                    Goals = scorer.TotalGoals
                });
            }
        }
    }
    
    private void LoadAvailableSeasons()
    {
        TopScorers.Clear();
        
        AvailableSeasons = _gameWorld.Seasons
            .Where(s => s.LeagueId == _myTeam.League.Id)
            .OrderByDescending(s => s.Year)
            .ToList();
    
        if (AvailableSeasons.Any())
        {
            SelectedSeason = AvailableSeasons.First(); // Select most recent
        }
    }

    private void LoadSeason()
    {
        if (SelectedSeason == null) return;
        TopScorers.Clear();

        var tableEntries = _context.LeagueTableRecords
            .Where(t => t.SeasonId == SelectedSeason.Id)
            .ToList();

        if (tableEntries.Count == 0)
        {
            StatusText = $"No league table found for season {SelectedSeason.Year}.";
            return;
        }

        _leagueTable.Clear();
        var sorted = tableEntries.OrderByDescending(t => t.Points)
            .ThenByDescending(t => t.GoalsFor - t.GoalsAgainst)
            .ThenByDescending(t => t.GoalsFor)
            .ToList();

        int pos = 1;
        foreach (var entry in sorted)
        {
            var team = _gameWorld.Teams[entry.TeamId];
            _leagueTable.Add(new LeagueTableDisplay
            {
                Position = pos++,
                TeamName = team.Name,
                Played = entry.Played,
                Won = entry.Won,
                Drawn = entry.Drawn,
                Lost = entry.Lost,
                GoalsFor = entry.GoalsFor,
                GoalsAgainst = entry.GoalsAgainst,
                Points = entry.Points
            });
        }

        LoadTopScorers(SelectedSeason.Id);
        StatusText = $"Showing season {SelectedSeason.Year}";
    }
    
    private Team GetMyTeamFromSave()
    {
        var saves = _saveFolderService.GetAllSaves();
        var firstSave = saves.FirstOrDefault();
        if (firstSave == null) return null;
    
        string folderId = firstSave.FolderId;
        string saveFolder = Path.Combine(PathService.SavesRootPath, folderId);
        var saveInfo = _saveFolderService.GetSaveInfo(folderId);
    
        if (saveInfo != null)
        {
            return _gameWorld.Teams.Values.FirstOrDefault(t => t.Id == saveInfo.TeamId);
        }
    
        return null;
    }

    private async Task SaveSeasonToDatabase(Season season)
    {
        _context.Seasons.Add(season);
        await _context.SaveChangesAsync();
    }
    

    private async Task SimulateSeason()
    {
        _leagueStats.Clear();
        TopScorers.Clear();
        
        IsSimulating = true;
        StatusText = $"Simulating season {_currentYear}...";

        // Get the season from the already loaded _gameWorld
        var season = _gameWorld.Seasons.FirstOrDefault(s => s.LeagueId == _myTeam.League.Id && s.Year == _currentYear);
        
        // If season doesn't exist, create it in memory
        if (season == null)
        {
            season = new Season
            {
                LeagueId = _myTeam.League.Id,
                Year = _currentYear,
                CurrentMatchday = 1,
                IsFinished = false
            };
            _gameWorld.Seasons.Add(season);
            
            await SaveSeasonToDatabase(season);
        }

        // Get matches from _gameWorld (already loaded)
        var matches = _gameWorld.MatchRecords.Where(m => m.SeasonId == season.Id).ToList();
        
        // If no matches, generate fixtures
        if (matches.Count == 0)
        {
            await GenerateFixturesInMemory(season);
            matches = _gameWorld.MatchRecords.Where(m => m.SeasonId == season.Id).ToList();
        }

        // Reset matches
        foreach (var match in matches)
        {
            match.IsPlayed = false;
            match.HomeGoals = 0;
            match.AwayGoals = 0;
        }

        var matchEngine = new SimpleMatchEngineSimple();
        var config = GameConfig.LoadGameGeneralConfig();

        int maxMatchday = matches.Max(m => m.Matchday);
        for (int matchday = 1; matchday <= maxMatchday; matchday++)
        {
            var dayMatches = matches.Where(m => m.Matchday == matchday).ToList();
            foreach (var match in dayMatches)
            {
                var result = await SimulateMatchInMemory(match, matchEngine, config);
                UpdateLeagueTable(match.HomeTeamId, match.AwayTeamId, result.HomeGoals, result.AwayGoals);
            }
            season.CurrentMatchday = matchday + 1;
            StatusText = $"Simulating matchday {matchday} of {maxMatchday}";
        }

        season.IsFinished = true;

        // Save to database at the end (one save operation)
        await SaveAllToDatabase();

        LoadAvailableSeasons(); 
        
        // Display results
        LoadLeagueTableDisplay();
        LoadTopScorers(season.Id);
        
        StatusText = $"Season {_currentYear} complete! Click again for next season.";
        IsSimulating = false;
        _currentYear++;
    }
    
    private async Task SaveAllToDatabase()
    {
        var season = _gameWorld.Seasons.FirstOrDefault(s => s.Year == _currentYear);
        if (season == null) return;

        // Save league table
        var existingTable = _context.LeagueTableRecords
            .Where(t => t.SeasonId == season.Id)
            .ToList();
        _context.LeagueTableRecords.RemoveRange(existingTable);

        foreach (var entry in _leagueStats)
        {
            _context.LeagueTableRecords.Add(new LeagueTableRecord
            {
                SeasonId = season.Id,
                TeamId = entry.Key,
                Points = entry.Value.Points,
                Played = entry.Value.Played,
                Won = entry.Value.Won,
                Drawn = entry.Value.Drawn,
                Lost = entry.Value.Lost,
                GoalsFor = entry.Value.GF,
                GoalsAgainst = entry.Value.GA
            });
        }

        // Update season
        var dbSeason = await _context.Seasons.FindAsync(season.Id);
        if (dbSeason != null)
        {
            dbSeason.CurrentMatchday = season.CurrentMatchday;
            dbSeason.IsFinished = season.IsFinished;
        }

        await _context.SaveChangesAsync();
    }
    
    private async Task<MatchResultSimple> SimulateMatchInMemory(MatchRecord match, IMatchEngineSimple matchEngineSimple, GameConfig config)
    {
        var homeTeam = _gameWorld.Teams[match.HomeTeamId];
        var awayTeam = _gameWorld.Teams[match.AwayTeamId];

        var homeSquad = CreateSimulationSquad(homeTeam);
        var awaySquad = CreateSimulationSquad(awayTeam);

        var result = matchEngineSimple.SimulateMatch(homeSquad, awaySquad, config);

        match.HomeGoals = result.HomeGoals;
        match.AwayGoals = result.AwayGoals;
        match.IsPlayed = true;

        // // Save match result immediately
        // var dbMatch = await _context.MatchRecords.FindAsync(match.Id);
        // if (dbMatch != null)
        // {
        //     dbMatch.HomeGoals = result.HomeGoals;
        //     dbMatch.AwayGoals = result.AwayGoals;
        //     dbMatch.IsPlayed = true;
        // }

        // Save player stats with real match ID
        foreach (var ev in result.Events.Where(e => e.Type == MatchEventTypeSimple.Goal && e.MainPlayer != null))
        {
            var stat = new PlayerMatchStat
            {
                MatchRecordId = match.Id, // Real ID now
                PlayerId = ev.MainPlayer.Id,
                TeamId = ev.IsHomeTeam ? match.HomeTeamId : match.AwayTeamId,
                Goals = 1,
                Assists = 0,
                YellowCards = 0,
                RedCard = false,
                MatchRating = (float)ev.MainPlayer.MatchRating
            };
            _context.PlayerMatchStats.Add(stat);
            _gameWorld.PlayerMatchStats.Add(stat);
        }

        //await _context.SaveChangesAsync();
        return result;
    }
    
    private async Task GenerateFixturesInMemory(Season season)
    {
        var league = _myTeam.League;
        var teams = league.Teams.ToList();
        var fixtures = GenerateFixtures(teams.ShuffleList().ToList(), 2);

        int matchday = 1;
        foreach (var round in fixtures)
        {
            foreach (var (home, away) in round)
            {
                if (home == null || away == null) continue;
                _context.MatchRecords.Add(new MatchRecord
                {
                    SeasonId = season.Id,
                    Matchday = matchday,
                    HomeTeamId = home.Id,
                    AwayTeamId = away.Id,
                    HomeGoals = 0,
                    AwayGoals = 0,
                    IsPlayed = false
                });
            }
            matchday++;
        }
        await _context.SaveChangesAsync();

        // Load back with real IDs
        var saved = _context.MatchRecords
            .Where(m => m.SeasonId == season.Id)
            .ToList();
        _gameWorld.MatchRecords.AddRange(saved);
    }

    private MatchSquad CreateSimulationSquad(Team team)
    {
        var squad = new MatchSquad
        {
            Team = team,
            Tactics = TacticSettings.CreateDefault()
        };
        TeamFormationService.AutoFillFormation(squad);
        return squad;
    }

    private void UpdateLeagueTable(int homeTeamId, int awayTeamId, int homeGoals, int awayGoals)
    {
        if (!_leagueStats .ContainsKey(homeTeamId))
            _leagueStats [homeTeamId] = (0, 0, 0, 0, 0, 0, 0);
        if (!_leagueStats .ContainsKey(awayTeamId))
            _leagueStats [awayTeamId] = (0, 0, 0, 0, 0, 0, 0);

        var home = _leagueStats [homeTeamId];
        var away = _leagueStats [awayTeamId];

        home.Played++;
        away.Played++;
        home.GF += homeGoals;
        home.GA += awayGoals;
        away.GF += awayGoals;
        away.GA += homeGoals;

        if (homeGoals > awayGoals)
        {
            home.Won++;
            away.Lost++;
            home.Points += 3;
        }
        else if (awayGoals > homeGoals)
        {
            away.Won++;
            home.Lost++;
            away.Points += 3;
        }
        else
        {
            home.Drawn++;
            away.Drawn++;
            home.Points += 1;
            away.Points += 1;
        }

        _leagueStats [homeTeamId] = home;
        _leagueStats [awayTeamId] = away;
    }

    private void LoadLeagueTableDisplay()
    {
        _leagueTable.Clear();
        var sorted = _leagueStats .OrderByDescending(t => t.Value.Points)
            .ThenByDescending(t => t.Value.GF - t.Value.GA)
            .ThenByDescending(t => t.Value.GF)
            .ToList();
        
        int pos = 1;
        foreach (var entry in sorted)
        {
            var team = _gameWorld.Teams[entry.Key];
            var stats = entry.Value;
            _leagueTable.Add(new LeagueTableDisplay
            {
                Position = pos++,
                TeamName = team.Name,
                Played = stats.Played,
                Won = stats.Won,
                Drawn = stats.Drawn,
                Lost = stats.Lost,
                GoalsFor = stats.GF,
                GoalsAgainst = stats.GA,
                Points = stats.Points
            });
        }
    }

    private async Task GenerateFixturesForSeason(Season season, GameDbContext context)
    {
        var league = _myTeam.League;
        var teams = league.Teams.ToList();
    
        var fixtures = GenerateFixtures(teams, 2);
    
        int matchday = 1;
        foreach (var round in fixtures)
        {
            foreach (var (home, away) in round)
            {
                context.MatchRecords.Add(new MatchRecord
                {
                    SeasonId = season.Id,
                    Matchday = matchday,
                    HomeTeamId = home.Id,
                    AwayTeamId = away.Id,
                    HomeGoals = 0,
                    AwayGoals = 0,
                    IsPlayed = false
                });
            }
            matchday++;
        }
        await context.SaveChangesAsync();
    
    }
    
    private int GetNextYear()
    {
        var lastSeason = _gameWorld.Seasons
            .Where(s => s.LeagueId == _myTeam.League.Id)
            .OrderByDescending(s => s.Year)
            .FirstOrDefault();
    
        if (lastSeason != null)
        {
            return lastSeason.Year + 1;
        }
    
        return 2025;
    }

    private List<(Team Home, Team Away)[]> GenerateFixtures(List<Team> teams, int totalRounds = 2)
    {
        var list = new List<Team>(teams);
        if (list.Count % 2 != 0) list.Add(null);
        
        int numTeams = list.Count;
        int matchesPerRound = numTeams / 2;
        int uniqueMatchdays = numTeams - 1;
        var allFixtures = new List<(Team, Team)[]>();
        
        for (int round = 0; round < uniqueMatchdays; round++)
        {
            var roundMatches = new (Team, Team)[matchesPerRound];
            for (int i = 0; i < matchesPerRound; i++)
            {
                var home = list[i];
                var away = list[numTeams - 1 - i];
                if (home == null || away == null) continue;
                roundMatches[i] = (round % 2 == 0) ? (home, away) : (away, home);
            }
            allFixtures.Add(roundMatches);
            
            var lastTeam = list[numTeams - 1];
            list.RemoveAt(numTeams - 1);
            list.Insert(1, lastTeam);
        }
        
        var finalSchedule = new List<(Team, Team)[]>();
        for (int r = 0; r < totalRounds; r++)
        {
            foreach (var round in allFixtures)
            {
                var currentRound = round.Select(m => (r % 2 == 0) ? m : (m.Item2, m.Item1)).ToArray();
                finalSchedule.Add(currentRound);
            }
        }
        return finalSchedule;
    }

    private void Close()
    {
        Navigate?.Invoke("MainGame");
    }
}

public class TopScorer
{
    public int Position { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public string TeamName { get; set; } = string.Empty;
    public int Goals { get; set; }
}

public class LeagueTableDisplay
{
    public int Position { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public int Played { get; set; }
    public int Won { get; set; }
    public int Drawn { get; set; }
    public int Lost { get; set; }
    public int GoalsFor { get; set; }
    public int GoalsAgainst { get; set; }
    public int Points { get; set; }
}