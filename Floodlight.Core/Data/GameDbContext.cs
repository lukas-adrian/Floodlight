using Floodlight.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Data;

public class GameDbContext : DbContext
{
    public DbSet<Player> Players { get; set; }
    public DbSet<Team> Teams { get; set; }
    public DbSet<League> Leagues { get; set; }
    public DbSet<Country> Countries { get; set; }
    public DbSet<Coach> Coaches { get; set; }
    public DbSet<LeagueRules> LeagueRules { get; set; }
    // Only in databases made by WorldDatabaseBuilder, older saves do not have this table
    public DbSet<LeaguePromotion> LeaguePromotions { get; set; }
    // Only for leagues with a championship round, older saves do not have this table
    public DbSet<LeagueSplit> LeagueSplits { get; set; }
    public DbSet<LeagueSubstitutions> LeagueSubstitutions { get; set; }
    // Only for databases that know the regions of the clubs
    public DbSet<LeagueRegion> LeagueRegions { get; set; }
    public DbSet<TeamRegion> TeamRegions { get; set; }
    // Leagues in the background, older databases do not have this table
    public DbSet<SideLeague> SideLeagues { get; set; }
    // Created by the editor with raw SQL when it is needed
    public DbSet<ClubSetup> ClubSetups { get; set; }
    public DbSet<CupChange> CupChanges { get; set; }
    public DbSet<ClubTie> ClubTies { get; set; }
    public DbSet<Season> Seasons { get; set; }
    public DbSet<MatchRecord> MatchRecords  { get; set; }
    public DbSet<PlayerMatchStat> PlayerMatchStats { get; set; }
    public DbSet<LeagueTableRecord> LeagueTableRecords { get; set; }
    public DbSet<MatchEventRecord> MatchEventRecords { get; set; }
    public DbSet<SeasonPlayerStat> SeasonPlayerStats { get; set; }
    public DbSet<GameState> GameStates { get; set; }
    // Created with raw SQL on the first save, older saves do not have this table
    public DbSet<CupRecord> CupRecords { get; set; }
    public DbSet<PlayerBan> PlayerBans { get; set; }
    public DbSet<ClubAccount> ClubAccounts { get; set; }
    public DbSet<TransferRecord> TransferRecords { get; set; }
    public DbSet<PlayerTermsRecord> PlayerTerms { get; set; }
    public DbSet<TransferStateRecord> TransferStates { get; set; }
    public DbSet<ClubStadiumRecord> ClubStadiums { get; set; }
    public DbSet<HumorStateRecord> HumorStates { get; set; }
    public DbSet<YouthStateRecord> YouthStates { get; set; }

    private readonly string _dbPath;
    
    public GameDbContext(string dbPath = null)
    {
        _dbPath = dbPath ?? "floodlight.db";
    }
    
    /// <summary>Older databases do not have all tables.</summary>
    public bool HasTable(string name) => Database
        .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = {0}", name).Single() > 0;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlite($"Data Source={_dbPath}");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<League>().Ignore(l => l.Table);
        modelBuilder.Entity<Team>().Ignore(t => t.Tactic);
        modelBuilder.Entity<Team>().Ignore(t => t.Formation);
        
        modelBuilder.Entity<League>().Ignore(l => l.Rules);
        
        // The table has no such column, the training progress is part of GameState.PlayerSkillsJson
        modelBuilder.Entity<PlayerSkill>().Ignore(s => s.Progress);
        
        // Explicitly ignore computed properties to prevent mapping errors
        modelBuilder.Entity<League>().Ignore(l => l.RelegationSpots);
        modelBuilder.Entity<League>().Ignore(l => l.MaxPlayersPerTeam);
        modelBuilder.Entity<League>().Ignore(l => l.MaxBenchPlayers);
        modelBuilder.Entity<League>().Ignore(l => l.MaxU21Players);
        modelBuilder.Entity<League>().Ignore(l => l.PlayersOnField);
        
        modelBuilder.Entity<Season>()
            .HasOne(s => s.League)
            .WithMany()
            .HasForeignKey(s => s.LeagueId);

        modelBuilder.Entity<MatchRecord>()
            .HasOne(m => m.Season)
            .WithMany()
            .HasForeignKey(m => m.SeasonId);

        modelBuilder.Entity<PlayerMatchStat>()
            .HasOne(p => p.MatchResult)
            .WithMany()
            .HasForeignKey(p => p.MatchRecordId);
        
        modelBuilder.Entity<LeagueTableRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.SeasonId);
    
            entity.HasOne(e => e.Season)
                .WithMany()
                .HasForeignKey(e => e.SeasonId);
    
            entity.HasOne(e => e.Team)
                .WithMany()
                .HasForeignKey(e => e.TeamId);
        });
        
        modelBuilder.Entity<MatchEventRecord>()
            .HasOne(e => e.MatchRecord)
            .WithMany()
            .HasForeignKey(e => e.MatchRecordId);

        modelBuilder.Entity<MatchEventRecord>()
            .HasOne(e => e.MainPlayer)
            .WithMany()
            .HasForeignKey(e => e.MainPlayerId);

        modelBuilder.Entity<MatchEventRecord>()
            .HasOne(e => e.SecondaryPlayer)
            .WithMany()
            .HasForeignKey(e => e.SecondaryPlayerId);
    }
}
