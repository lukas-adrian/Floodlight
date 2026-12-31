using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CsvHelper;
using CsvHelper.Configuration;
using Floodlight.Core.Models;
using Floodlight.Core.Data; // For GameDbContext
using System.Linq; // For FirstOrDefault

namespace Floodlight.CLI;

public class CsvImporter
{
    private readonly string _dataFolderPath;
    private readonly string _dbFilePath;
    private readonly GameDbContext _context;
    private int _errorCount = 0;

    public CsvImporter(string dataFolderPath, string dbFilePath)
    {
        _dataFolderPath = dataFolderPath;
        _dbFilePath = dbFilePath;
        _context = new GameDbContext(_dbFilePath);
    }

    public void Import()
    {
        Console.WriteLine("--- Starting CSV Data Import ---");

        // Ensure the database is created and any pending migrations are applied
        _context.Database.EnsureCreated();

        // The order is important to resolve dependencies (e.g., countries before teams)
        ImportCountries(); // Now separate from teams
        ImportLeagues();   // Now separate from teams
        ImportTeams();
        ImportCoaches();
        ImportPlayers();

        Console.WriteLine("Saving changes to database...");
        _context.SaveChanges(); // Commit all changes to the database
        Console.WriteLine("Changes saved.");

        Console.WriteLine($"--- Import Complete ---");
        Console.WriteLine($"Successfully loaded:");
        Console.WriteLine($"  {_context.Countries.Count()} Countries");
        Console.WriteLine($"  {_context.Leagues.Count()} Leagues");
        Console.WriteLine($"  {_context.Teams.Count()} Club Teams");
        // National teams are not yet in DbSet, so we can't count them directly from context
        Console.WriteLine($"  {_context.Coaches.Count()} Coaches");
        Console.WriteLine($"  {_context.Players.Count()} Players");
        Console.WriteLine($"Encountered {_errorCount} errors during import.");
    }

    private void ImportCountries()
    {
        var path = Path.Combine(_dataFolderPath, "teams.csv"); // Countries are in teams.csv
        Console.WriteLine($"Importing countries from {path}...");

        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var records = csv.GetRecords<dynamic>();
        int row = 0;
        foreach (var record in records)
        {
            row++;
            try
            {
                int nationalityId = int.Parse(record.nationality_id);
                if (_context.Countries.Find(nationalityId) == null) // Check if country already exists
                {
                    _context.Countries.Add(new Country { Id = nationalityId, Name = record.nationality_name });
                }
            }
            catch (Exception ex)
            {
                _errorCount++;
                Console.WriteLine($"[Error] Failed to process row {row} in teams.csv (country): {ex.Message}");
            }
        }
    }

    private void ImportLeagues()
    {
        var path = Path.Combine(_dataFolderPath, "teams.csv"); // Leagues are in teams.csv
        Console.WriteLine($"Importing leagues from {path}...");

        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var records = csv.GetRecords<dynamic>();
        int row = 0;
        foreach (var record in records)
        {
            row++;
            try
            {
                bool isClub = int.TryParse(record.league_level, out int leagueLevel);
                if (isClub)
                {
                    int leagueId = int.Parse(record.league_id);
                    if (_context.Leagues.Find(leagueId) == null) // Check if league already exists
                    {
                        _context.Leagues.Add(new League
                        {
                            Id = leagueId,
                            Name = record.league_name,
                            CountryId = int.Parse(record.nationality_id),
                            Tier = leagueLevel
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _errorCount++;
                Console.WriteLine($"[Error] Failed to process row {row} in teams.csv (league): {ex.Message}");
            }
        }
    }

    private void ImportTeams()
    {
        var path = Path.Combine(_dataFolderPath, "teams.csv");
        Console.WriteLine($"Importing teams from {path}...");

        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var records = csv.GetRecords<dynamic>();
        int row = 0;
        foreach (var record in records)
        {
            row++;
            try
            {
                int teamId = int.Parse(record.team_id);
                // --- FIX: Explicitly type the discard variable ---
                bool isClub = int.TryParse(record.league_level, out int _);

                if (isClub)
                {
                    if (_context.Teams.Find(teamId) == null) // Check if team already exists
                    {
                        _context.Teams.Add(new Team
                        {
                            Id = teamId,
                            Name = record.team_name,
                            LeagueId = int.Parse(record.league_id),
                            NationalityId = int.Parse(record.nationality_id),
                            HomeStadium = record.home_stadium,
                            InternationalPrestige = int.TryParse(record.international_prestige, out int ip) ? ip : 0,
                            DomesticPrestige = int.TryParse(record.domestic_prestige, out int dp) ? dp : 0,
                            TransferBudgetEur = long.TryParse(record.transfer_budget_eur, out long tbe) ? tbe : 0,
                            ClubWorthEur = long.TryParse(record.club_worth_eur, out long cwe) ? cwe : 0,
                            StartingXiAverageAge = float.TryParse(record.starting_xi_average_age, out float siaa) ? siaa : 0,
                            WholeTeamAverageAge = float.TryParse(record.whole_team_average_age, out float wtaa) ? wtaa : 0,
                            DefensiveStyle = record.def_style,
                            OffensiveStyle = record.off_style
                        });
                    }
                }
                // National teams are not yet in DbSet, so we skip them for now.
            }
            catch (Exception ex)
            {
                _errorCount++;
                Console.WriteLine($"[Error] Failed to process row {row} in teams.csv (team): {ex.Message}");
            }
        }
    }

    private void ImportCoaches()
    {
        var path = Path.Combine(_dataFolderPath, "coaches.csv");
        Console.WriteLine($"Importing coaches from {path}...");

        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var records = csv.GetRecords<dynamic>();
        int row = 0;
        foreach (var record in records)
        {
            row++;
            try
            {
                int coachId = int.Parse(record.coach_id);
                if (_context.Coaches.Find(coachId) == null)
                {
                    DateTime.TryParseExact(record.dob, "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateOfBirth);

                    _context.Coaches.Add(new Coach
                    {
                        Id = coachId,
                        Name = record.long_name,
                        DateOfBirth = dateOfBirth,
                        NationalityId = int.Parse(record.nationality_id) // Assuming nationality_id exists in coaches.csv
                    });
                }
            }
            catch (Exception ex)
            {
                _errorCount++;
                Console.WriteLine($"[Error] Failed to process row {row} in coaches.csv: {ex.Message}");
            }
        }
    }

    private void ImportPlayers()
    {
        var path = Path.Combine(_dataFolderPath, "players.csv");
        Console.WriteLine($"Importing players from {path}...");

        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var records = csv.GetRecords<dynamic>();
        int row = 0;
        foreach (var record in records)
        {
            row++;
            try
            {
                int playerId = int.Parse(record.player_id);
                if (_context.Players.Find(playerId) == null)
                {
                    DateTime.TryParseExact(record.dob, "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateOfBirth);
                    DateTime.TryParseExact(record.club_joined_date, "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime clubJoinedDate);

                    var player = new Player
                    {
                        Id = playerId,
                        ShortName = record.short_name,
                        LastName = record.long_name,
                        DateOfBirth = dateOfBirth,
                        HeightCm = int.Parse(record.height_cm),
                        WeightKg = int.Parse(record.weight_kg),
                        NationalityId = int.Parse(record.nationality_id),
                        TeamId = int.TryParse(record.club_team_id, out int teamId) ? teamId : 0,
                        ClubPosition = record.club_position,
                        ClubJerseyNumber = int.TryParse(record.club_jersey_number, out int jersey) ? jersey : 0,
                        JoinedClub = clubJoinedDate,
                        ContractValidUntil = int.TryParse(record.club_contract_valid_until_year, out int contract) ? contract : 0,
                        Overall = int.Parse(record.overall),
                        Potential = int.Parse(record.potential),
                        ValueEur = long.TryParse(record.value_eur, out long val) ? val : 0,
                        WageEur = long.TryParse(record.wage_eur, out long wage) ? wage : 0,
                        ReleaseClauseEur = long.TryParse(record.release_clause_eur, out long rc) ? rc : 0,

                        // Basic Skills
                        Pace = int.TryParse(record.pace, out int pace) ? pace : 0,
                        Shooting = int.TryParse(record.shooting, out int shoot) ? shoot : 0,
                        Passing = int.TryParse(record.passing, out int pass) ? pass : 0,
                        Dribbling = int.TryParse(record.dribbling, out int drib) ? drib : 0,
                        Defending = int.TryParse(record.defending, out int def) ? def : 0,
                        Physic = int.TryParse(record.physic, out int phy) ? phy : 0,

                        // Detailed Skills
                        Crossing = int.TryParse(record.attacking_crossing, out int ac) ? ac : 0,
                        Finishing = int.TryParse(record.attacking_finishing, out int af) ? af : 0,
                        HeadingAccuracy = int.TryParse(record.attacking_heading_accuracy, out int aha) ? aha : 0,
                        ShortPassing = int.TryParse(record.attacking_short_passing, out int asp) ? asp : 0,
                        Volleys = int.TryParse(record.attacking_volleys, out int av) ? av : 0,
                        SkillDribbling = int.TryParse(record.skill_dribbling, out int sd) ? sd : 0,
                        Curve = int.TryParse(record.skill_curve, out int sc) ? sc : 0,
                        FkAccuracy = int.TryParse(record.skill_fk_accuracy, out int sfa) ? sfa : 0,
                        LongPassing = int.TryParse(record.skill_long_passing, out int slp) ? slp : 0,
                        BallControl = int.TryParse(record.skill_ball_control, out int sbc) ? sbc : 0,
                        Acceleration = int.TryParse(record.movement_acceleration, out int ma) ? ma : 0,
                        SprintSpeed = int.TryParse(record.movement_sprint_speed, out int mss) ? mss : 0,
                        Agility = int.TryParse(record.movement_agility, out int mag) ? mag : 0,
                        Reactions = int.TryParse(record.movement_reactions, out int mr) ? mr : 0,
                        Balance = int.TryParse(record.movement_balance, out int mb) ? mb : 0,
                        ShotPower = int.TryParse(record.power_shot_power, out int psp) ? psp : 0,
                        Jumping = int.TryParse(record.power_jumping, out int pj) ? pj : 0,
                        Stamina = int.TryParse(record.power_stamina, out int ps) ? ps : 0,
                        Strength = int.TryParse(record.power_strength, out int pst) ? pst : 0,
                        LongShots = int.TryParse(record.power_long_shots, out int pls) ? pls : 0,
                        Aggression = int.TryParse(record.mentality_aggression, out int ma2) ? ma2 : 0,
                        Interceptions = int.TryParse(record.mentality_interceptions, out int mi) ? mi : 0,
                        Positioning = int.TryParse(record.mentality_positioning, out int mp) ? mp : 0,
                        Vision = int.TryParse(record.mentality_vision, out int mv) ? mv : 0,
                        Penalties = int.TryParse(record.mentality_penalties, out int mp2) ? mp2 : 0,
                        Composure = int.TryParse(record.mentality_composure, out int mc) ? mc : 0,
                        Marking = int.TryParse(record.defending_marking_awareness, out int dma) ? dma : 0,
                        StandingTackle = int.TryParse(record.defending_standing_tackle, out int dst) ? dst : 0,
                        SlidingTackle = int.TryParse(record.defending_sliding_tackle, out int dslt) ? dslt : 0,

                        // Goalkeeping
                        GkDiving = int.TryParse(record.goalkeeping_diving, out int gd) ? gd : 0,
                        GkHandling = int.TryParse(record.goalkeeping_handling, out int gh) ? gh : 0,
                        GkKicking = int.TryParse(record.goalkeeping_kicking, out int gk) ? gk : 0,
                        GkPositioning = int.TryParse(record.goalkeeping_positioning, out int gkp) ? gkp : 0,
                        GkReflexes = int.TryParse(record.goalkeeping_reflexes, out int gr) ? gr : 0,
                    };
                    _context.Players.Add(player);
                }
            }
            catch (Exception ex)
            {
                _errorCount++;
                Console.WriteLine($"[Error] Failed to process row {row} in players.csv: {ex.Message}");
            }
        }
    }
}
