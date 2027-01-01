using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Floodlight.Core.Data;
using Floodlight.Core.Services.World;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Services;

public class DbDataProvider : IDataProvider
{
    private readonly string _dbPath;
    
    public DbDataProvider(string dbPath = null)
    {
        _dbPath = dbPath ?? PathService.DataBasePath;
    }
    
    public Task<GameWorld> LoadGameWorldAsync()
    {
        string dbPath = _dbPath;

        if (!File.Exists(dbPath))
        {
            System.Diagnostics.Debug.WriteLine($"[FATAL] Database not found at: {dbPath}");
            return Task.FromResult(new GameWorld());
        }

        using var context = new GameDbContext(dbPath);
        // Saving has its own context. Without tracking 15,000 players load much faster
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        var countries = context.Countries.ToDictionary(c => c.Id);
        
        // 1. Load Rules
        var rules = context.LeagueRules.ToList();
        var rulesById = rules.ToDictionary(r => r.Id.ToString()); 

        // 2. Load Leagues
        var allLeagues = context.Leagues.ToList();
        var validLeagues = new Dictionary<int, League>();

        foreach (var league in allLeagues)
        {
            if (!string.IsNullOrEmpty(league.RulesId) && rulesById.TryGetValue(league.RulesId, out var rule))
            {
                league.Rules = rule;
                if (league.CountryId.HasValue && countries.TryGetValue(league.CountryId.Value, out var country))
                    league.Country = country;
                validLeagues.Add(league.Id, league);
            }
        }

        LoadSplits(context, validLeagues);
        // Older databases do not have the table
        if (context.HasTable(LeagueSubstitutions.TableName))
            foreach (var numbers in context.LeagueSubstitutions.ToList())
                if (validLeagues.TryGetValue(numbers.LeagueId, out var league)) league.Substitutions = numbers;
        var sideLeagues = LoadSideLeagues(context, allLeagues, countries);

        // 3. Load Teams for valid leagues
        var validLeagueIds = validLeagues.Keys.Concat(sideLeagues.Keys).ToHashSet();
        var allTeams = context.Teams.ToList();
        var validTeams = new Dictionary<int, Team>();
        var seasons = context.Seasons.ToList();

        foreach (var team in allTeams)
        {
            if (team.LeagueId.HasValue && validLeagueIds.Contains(team.LeagueId.Value))
            {
                validTeams.Add(team.Id, team);
                
                if (validLeagues.TryGetValue(team.LeagueId.Value, out var league) || sideLeagues.TryGetValue(team.LeagueId.Value, out league))
                {
                    league.Teams.Add(team);
                    team.League = league; 
                }
            }
        }

        // 4. Load Players for valid teams
        var validTeamIds = validTeams.Keys.ToHashSet();
        var allPlayers = context.Players.Include(p => p.Skills).ToList();
        var validPlayers = new Dictionary<int, Player>();

        foreach (var player in allPlayers)
        {
            if (player.TeamId.HasValue && validTeamIds.Contains(player.TeamId.Value))
            {
                validPlayers.Add(player.Id, player);
                
                if (validTeams.TryGetValue(player.TeamId.Value, out var team))
                {
                    team.Players.Add(player);
                }
            }
        }
        
        var gameWorld = new GameWorld
        {
            Countries = countries,
            Leagues = validLeagues,
            SideLeagues = sideLeagues,
            Teams = validTeams,
            Players = validPlayers,
            Coaches = context.Coaches.ToDictionary(c => c.Id),
            // Matches and statistics are only read when they are needed, see SaveGameService.LoadProgress
            Seasons = seasons,
            LeaguePromotions = LoadPromotions(context),
            LeagueRegions = HasRegions(context) ? context.LeagueRegions.AsNoTracking().ToDictionary(r => r.LeagueId) : new(),
            TeamRegions = HasRegions(context) ? context.TeamRegions.AsNoTracking().ToDictionary(r => r.TeamId) : new(),
            // Also counts players that are not loaded, otherwise new players could get their ids
            NextPlayerId = allPlayers.Select(p => p.Id).DefaultIfEmpty(0).Max() + 1
        };

        // A saved game sets the season it is in afterwards
        gameWorld.SetSeason(WorldYear.Read(dbPath));
        gameWorld.CurrentDate = gameWorld.PreSeasonStartDate;
        AssignFormations(gameWorld);
        gameWorld.ReserveRules = ReserveRules.Load(PathService.ReserveTeamsPath);
        gameWorld.ReserveRules.Link(gameWorld);
        LoadSetups(context, gameWorld);
        gameWorld.Ties = new ClubTies(LoadTies(context, gameWorld));
        if (context.HasTable(CupChange.TableName)) gameWorld.CupChanges = context.CupChanges.AsNoTracking().ToList();

        return Task.FromResult(gameWorld);
    }

    /// <summary>Empty for databases from before the leagues in the background.</summary>
    private static Dictionary<int, League> LoadSideLeagues(GameDbContext context, List<League> leagues, Dictionary<int, Country> countries)
    {
        if (!context.HasTable(SideLeague.TableName)) return new();
        var sides = context.SideLeagues.AsNoTracking().ToDictionary(s => s.LeagueId);
        // A league with rules has real matches
        var result = leagues.Where(l => sides.ContainsKey(l.Id) && l.Rules == null).ToDictionary(l => l.Id);
        foreach (var league in result.Values)
        {
            league.Side = sides[league.Id];
            if (league.CountryId is { } id && countries.TryGetValue(id, out var country)) league.Country = country;
        }
        return result;
    }

    private static void LoadSplits(GameDbContext context, Dictionary<int, League> leagues)
    {
        // Saves from before the championship rounds do not have the table
        bool hasTable = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'LeagueSplits'")
            .Single() > 0;
        if (!hasTable) return;
        foreach (var split in context.LeagueSplits.AsNoTracking().ToList())
            if (leagues.TryGetValue(split.LeagueId, out var league)) league.Split = split;
    }

    /// <summary>The list of the database, otherwise the pairs that are known for these names.</summary>
    private static List<ClubTie> LoadTies(GameDbContext context, GameWorld world)
    {
        var ties = context.HasTable(ClubTie.TableName) ? context.ClubTies.AsNoTracking().ToList() : [];
        return ties.Count > 0 ? ties : ClubTies.LoadKnown(PathService.ClubTiesPath, world.Teams.Values);
    }

    /// <summary>Colours, stadiums and boards from the editor.</summary>
    private static void LoadSetups(GameDbContext context, GameWorld world)
    {
        if (!context.HasTable(ClubSetup.TableName)) return;
        foreach (var setup in context.ClubSetups.AsNoTracking().ToList())
            if (world.Teams.TryGetValue(setup.TeamId, out var team)) team.Setup = setup;
        // A second team looks like the first one
        foreach (var team in world.Teams.Values.Where(t => t.FirstTeamId != null && t.Setup?.Look == null))
            if (world.Teams.GetValueOrDefault(team.FirstTeamId!.Value)?.Setup?.Look is { } look)
                team.Setup = new ClubSetup { TeamId = team.Id, Look = look, Stadium = team.Setup?.Stadium, Board = team.Setup?.Board };
    }

    private static bool HasRegions(GameDbContext context) => context.Database
        .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name IN ('LeagueRegions', 'TeamRegions')")
        .Single() == 2;

    private static Dictionary<int, LeaguePromotion> LoadPromotions(GameDbContext context)
    {
        // Saves from before the other leagues do not have the table
        bool hasTable = context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'LeaguePromotions'")
            .Single() > 0;
        return hasTable ? context.LeaguePromotions.ToDictionary(p => p.LeagueId) : new();
    }

    private void AssignFormations(GameWorld world)
    {
        // "Custom" has no slots, a team would start without a lineup
        var availableFormations = FormationLibrary.GetDefaultFormations().Where(f => f.Slots.Count > 0).ToList();
        if (!availableFormations.Any()) return;

        var random = new Random();
        foreach (var team in world.Teams.Values)
        {
            team.Formation = availableFormations[random.Next(availableFormations.Count)];
        }
    }
}
