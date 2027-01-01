using System;
using System.Collections.Generic;
using Floodlight.Core.Services.World;

namespace Floodlight.Core.Models;

/// <summary>
/// Represents the entire loaded game world, containing all data
/// from the imported CSV files.
/// </summary>
public class GameWorld
{
    public Dictionary<int, Country> Countries { get; set; } = new();
    public Dictionary<int, League> Leagues { get; set; } = new();
    // Leagues in the background, never in Leagues. Their clubs and players are in Teams and Players like all others
    public Dictionary<int, League> SideLeagues { get; set; } = new();
    // Per league id, empty for saves from before the other leagues
    public Dictionary<int, LeaguePromotion> LeaguePromotions { get; set; } = new();
    // Per league id and per team id, empty if the database knows no regions
    public Dictionary<int, LeagueRegion> LeagueRegions { get; set; } = new();
    public Dictionary<int, TeamRegion> TeamRegions { get; set; } = new();
    public Dictionary<int, Team> Teams { get; set; } = new();
    public Dictionary<int, Player> Players { get; set; } = new();
    public Dictionary<int, Coach> Coaches { get; set; } = new();
    public List<Team> NationalTeams { get; set; } = new();
    public List<Season> Seasons { get; set; } = new();
    public List<MatchRecord> MatchRecords { get; set; } = new();
    public List<PlayerMatchStat> PlayerMatchStats { get; set; } = new();
    public List<LeagueTableRecord> LeagueTableRecords { get; set; } = new();
    
    // Rules for second teams
    public ReserveRules ReserveRules { get; set; } = new();

    // Id for the next generated player
    public int NextPlayerId { get; set; } = 1;

    // Seasons that ended since the last save
    public List<FinishedLeagueSeason> FinishedSeasons { get; set; } = new();

    // Cups of the seasons that ended since the last save
    public List<Cup> FinishedCups { get; set; } = new();

    // Cups that the editor has changed in this database
    public List<CupChange> CupChanges { get; set; } = new();

    // Derbies, rivals and friends
    public ClubTies Ties { get; set; } = new();

    // Transfers of the running season. After the end of a season also those before it until the next save
    public List<Transfer> Transfers { get; } = new();

    // Appointments, offers and news of the managed team
    public TransferState TransferState { get; set; } = new();

    // Funny messages the player has already read
    public HumorState HumorState { get; set; } = new();

    // Youth academy and second team of the managed team
    public YouthState? Youth { get; set; }

    // Stadium and sponsors of the managed team
    public ClubStadium? HomeGround { get; set; }

    public DateTime CurrentDate { get; set; } = new DateTime(2025, 7, 1);
    
    // Season Dates
    public DateTime PreSeasonStartDate { get; set; } = new DateTime(2025, 7, 1);
    public DateTime SeasonStartDate { get; set; } = new DateTime(2025, 8, 15);
    public DateTime SeasonEndDate { get; set; } = new DateTime(2026, 6, 7);
    
    /// <summary>Sets the dates of the season that starts in this year.</summary>
    public void SetSeason(int year)
    {
        PreSeasonStartDate = new DateTime(year, 7, 1);
        SeasonStartDate = new DateTime(year, 8, 15);
        // The last cup final is on the first Saturday in June, the week after it is for the celebrations
        SeasonEndDate = new DateTime(year + 1, 6, 15);
    }

    // --- Event System ---
    public List<CalendarEventInstance> ScheduledEvents { get; set; } = new();
    public SeasonEventLog EventLog { get; set; } = new();
    public SeasonAchievements CurrentSeasonAchievements { get; set; } = new();
}
