using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CsvHelper;
using CsvHelper.Configuration;
using Floodlight.Core.Models;
using Floodlight.Core.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Services;

public class CsvImporter
{
    private readonly string _dataFolderPath;
    private readonly string _dbFilePath;
    private readonly GameDbContext _context;
    private int _errorCount = 0;
    private const int BatchSize = 1000;

    private HashSet<int> _countryIds;
    private HashSet<int> _leagueIds;
    private HashSet<int> _teamIds;
    private HashSet<int> _coachIds;

    public CsvImporter(string dataFolderPath, string dbFilePath)
    {
        _dataFolderPath = dataFolderPath;
        _dbFilePath = dbFilePath;
        _context = new GameDbContext(_dbFilePath);
    }

    public void Import()
    {
        Console.WriteLine("--- Starting CSV Data Import ---");
        _context.Database.EnsureCreated();

        _countryIds = _context.Countries.Select(c => c.Id).ToHashSet();
        _leagueIds = _context.Leagues.Select(l => l.Id).ToHashSet();
        _teamIds = _context.Teams.Select(t => t.Id).ToHashSet();
        _coachIds = _context.Coaches.Select(c => c.Id).ToHashSet();

        ImportCountries();
        ImportLeagues();
        ImportTeams();
        ImportCoaches();
        ImportPlayers();

        Console.WriteLine($"--- Import Complete ---");
        Console.WriteLine($"Encountered {_errorCount} errors during import.");
    }

    private void SaveBatched<T>(DbSet<T> dbSet, List<T> entities, string entityName) where T : class
    {
        for (int i = 0; i < entities.Count; i += BatchSize)
        {
            var batch = entities.Skip(i).Take(BatchSize).ToList();
            Console.WriteLine($"Saving batch of {entityName} ({i + batch.Count} / {entities.Count})...");
            dbSet.AddRange(batch);
            _context.SaveChanges();
            _context.ChangeTracker.Clear();
        }
    }

    private DateTime ParseDate(string dateString)
    {
        if (string.IsNullOrWhiteSpace(dateString)) return DateTime.MinValue;
        string[] formats = { "M/d/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "d/M/yyyy" };
        if (DateTime.TryParseExact(dateString.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime result))
        {
            return result;
        }
        return DateTime.MinValue;
    }

    private (Position Main, SidePositionFlags Side) MapPositions(string clubPosition, string playerPositions)
    {
        var allPositions = new List<string>();

        if (!string.IsNullOrWhiteSpace(clubPosition)) 
            allPositions.AddRange(clubPosition.Split(','));
            
        if (!string.IsNullOrWhiteSpace(playerPositions)) 
            allPositions.AddRange(playerPositions.Split(','));

        var validPositions = allPositions
            .Select(p => p.Trim().ToUpper())
            .Where(p => !string.IsNullOrWhiteSpace(p) && p != "SUB" && p != "RES")
            .Distinct()
            .ToList();

        string mainPosStr = validPositions.FirstOrDefault() ?? "CM";
        Position mainPos = localConvert(mainPosStr);

        SidePositionFlags sideFlags = SidePositionFlags.None;
        foreach (var pos in validPositions.Skip(1))
        {
            if (pos == "GK") { sideFlags |= SidePositionFlags.GK; continue; }

            if (pos == "ST" || pos == "STR" || pos == "CF") { sideFlags |= SidePositionFlags.STR | SidePositionFlags.Center; }
            else if (pos == "LW") { sideFlags |= SidePositionFlags.STR | SidePositionFlags.Left; }
            else if (pos == "RW") { sideFlags |= SidePositionFlags.STR | SidePositionFlags.Right; }

            else if (pos == "CAM" || pos == "AM") { sideFlags |= SidePositionFlags.CAM | SidePositionFlags.Center; }
            else if (pos == "LAM") { sideFlags |= SidePositionFlags.CAM | SidePositionFlags.Left; }
            else if (pos == "RAM") { sideFlags |= SidePositionFlags.CAM | SidePositionFlags.Right; }

            else if (pos == "DM" || pos == "CDM") { sideFlags |= SidePositionFlags.DM | SidePositionFlags.Center; }
            else if (pos == "LDM") { sideFlags |= SidePositionFlags.DM | SidePositionFlags.Left; }
            else if (pos == "RDM") { sideFlags |= SidePositionFlags.DM | SidePositionFlags.Right; }

            else if (pos == "L") sideFlags |= SidePositionFlags.Left;
            else if (pos == "R") sideFlags |= SidePositionFlags.Right;
            else if (pos == "C") sideFlags |= SidePositionFlags.Center;
        }

        return (mainPos, sideFlags);
        
        Position localConvert(string mainPosStrIn)
        {
            return mainPosStrIn switch
            {
                "GK" => Position.GK,
                "SW" => Position.SW,
                "CB" or "LCB" or "RCB" => Position.CB,
                "LB" => Position.LB,
                "RB" => Position.RB,
                "LWB" => Position.LWB,
                "RWB" => Position.RWB,
                "DM" or "CDM" or "LDM" or "RDM" => Position.DM,
                "CM" or "LCM" or "RCM" => Position.CM,
                "AM" or "CAM" or "LAM" or "RAM" => Position.AM,
                "LM" => Position.LM,
                "RM" => Position.RM,
                "LW" or "LF" => Position.LW,
                "RW" or "RF" => Position.RW,
                "ST" or "LS" or "RS" or "CF" or "STR" => Position.ST,
                _ => Position.CM
            };
        }
    }

    private void ImportCountries()
    {
        var path = Path.Combine(_dataFolderPath, "teams.csv");
        Console.WriteLine($"Importing countries from {path}...");
        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var countriesInFile = new Dictionary<int, string>();
        foreach (var record in csv.GetRecords<dynamic>())
        {
            try { countriesInFile[int.Parse(record.nationality_id)] = record.nationality_name; }
            catch { /* Ignore */ }
        }

        foreach (var country in countriesInFile)
        {
            if (!_countryIds.Contains(country.Key))
            {
                _context.Countries.Add(new Country { Id = country.Key, Name = country.Value });
            }
        }
        _context.SaveChanges();
        _countryIds = _context.Countries.Select(c => c.Id).ToHashSet();
        Console.WriteLine($"Imported {countriesInFile.Count} new countries.");
    }

    private void ImportLeagues()
    {
        var path = Path.Combine(_dataFolderPath, "teams.csv");
        Console.WriteLine($"Importing leagues from {path}...");
        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var leaguesInFile = new Dictionary<int, (string Name, int? CountryId, int Tier)>();
        foreach (var record in csv.GetRecords<dynamic>())
        {
            try
            {
                if (int.TryParse(record.league_level, out int leagueLevel))
                {
                    int? countryId = int.TryParse(record.nationality_id, out int cId) && _countryIds.Contains(cId) ? (int?)cId : null;
                    leaguesInFile[int.Parse(record.league_id)] = ((string)record.league_name, countryId, leagueLevel);
                }
            }
            catch { /* Ignore */ }
        }

        foreach (var league in leaguesInFile)
        {
            if (!_leagueIds.Contains(league.Key))
            {
                _context.Leagues.Add(new League { Id = league.Key, Name = league.Value.Name, CountryId = league.Value.CountryId, Tier = league.Value.Tier });
            }
        }
        _context.SaveChanges();
        _leagueIds = _context.Leagues.Select(l => l.Id).ToHashSet();
        Console.WriteLine($"Imported {leaguesInFile.Count} new leagues.");
    }

    private void ImportTeams()
    {
        var path = Path.Combine(_dataFolderPath, "teams.csv");
        Console.WriteLine($"Importing teams from {path}...");
        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var teamsInFile = new Dictionary<int, dynamic>();
        foreach (var record in csv.GetRecords<dynamic>())
        {
            try { if (int.TryParse(record.league_level, out int _)) { teamsInFile[int.Parse(record.team_id)] = record; } }
            catch { /* Ignore */ }
        }

        var newTeams = new List<Team>();
        foreach (var record in teamsInFile.Values)
        {
            try
            {
                int teamId = int.Parse(record.team_id);
                if (!_teamIds.Contains(teamId))
                {
                    int? leagueId = int.TryParse(record.league_id, out int lId) && _leagueIds.Contains(lId) ? (int?)lId : null;
                    int? natId = int.TryParse(record.nationality_id, out int nId) && _countryIds.Contains(nId) ? (int?)nId : null;
                    
                    newTeams.Add(new Team { Id = teamId, Name = record.team_name, LeagueId = leagueId, NationalityId = natId, HomeStadium = record.home_stadium, InternationalPrestige = int.TryParse(record.international_prestige, out int ip) ? ip : 0, DomesticPrestige = int.TryParse(record.domestic_prestige, out int dp) ? dp : 0, TransferBudgetEur = long.TryParse(record.transfer_budget_eur, out long tbe) ? tbe : 0, ClubWorthEur = long.TryParse(record.club_worth_eur, out long cwe) ? cwe : 0, StartingXiAverageAge = float.TryParse(record.starting_xi_average_age, out float siaa) ? siaa : 0, WholeTeamAverageAge = float.TryParse(record.whole_team_average_age, out float wtaa) ? wtaa : 0, DefensiveStyle = record.def_style, OffensiveStyle = record.off_style });
                }
            }
            catch (Exception ex) { _errorCount++; Console.WriteLine($"[Error] Processing team {record.team_id}: {ex.Message}"); }
        }
        SaveBatched(_context.Teams, newTeams, "teams");
        _teamIds = _context.Teams.Select(t => t.Id).ToHashSet();
    }

    private void ImportCoaches()
    {
        var path = Path.Combine(_dataFolderPath, "coaches.csv");
        Console.WriteLine($"Importing coaches from {path}...");
        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var coachesInFile = new Dictionary<int, dynamic>();
        foreach (var record in csv.GetRecords<dynamic>())
        {
            try { coachesInFile[int.Parse(record.coach_id)] = record; }
            catch { /* Ignore */ }
        }

        var newCoaches = new List<Coach>();
        foreach (var record in coachesInFile.Values)
        {
            try
            {
                int coachId = int.Parse(record.coach_id);
                if (!_coachIds.Contains(coachId))
                {
                    DateTime dateOfBirth = ParseDate(record.dob);
                    string coachNationalityName = record.nationality_name;
                    var country = _context.Countries.FirstOrDefault(c => c.Name == coachNationalityName);
                    newCoaches.Add(new Coach { Id = coachId, Name = record.long_name, DateOfBirth = dateOfBirth, NationalityId = country?.Id });
                }
            }
            catch (Exception ex) { _errorCount++; Console.WriteLine($"[Error] Processing coach {record.coach_id}: {ex.Message}"); }
        }
        SaveBatched(_context.Coaches, newCoaches, "coaches");
        _coachIds = _context.Coaches.Select(c => c.Id).ToHashSet();
    }
    
    private void ImportPlayers()
    {
        var path = Path.Combine(_dataFolderPath, "players.csv");
        Console.WriteLine($"Importing players from {path}...");
        var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HeaderValidated = null, MissingFieldFound = null };
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, config);

        var playersInFile = new Dictionary<int, dynamic>();
        foreach (var record in csv.GetRecords<dynamic>())
        {
            try { playersInFile[int.Parse(record.player_id)] = record; }
            catch { /* Ignore */ }
        }
        
        var existingPlayerIds = _context.Players.Select(p => p.Id).ToHashSet();
        var newPlayers = new List<Player>();
        foreach (var record in playersInFile.Values)
        {
            try
            {
                int playerId = int.Parse(record.player_id);
                if (!existingPlayerIds.Contains(playerId))
                {
                    DateTime dateOfBirth = ParseDate(record.dob);
                    DateTime clubJoinedDate = ParseDate(record.club_joined_date);
                    
                    int? teamId = int.TryParse(record.club_team_id, out int tId) && _teamIds.Contains(tId) ? (int?)tId : null;
                    int? natId = int.TryParse(record.nationality_id, out int nId) && _countryIds.Contains(nId) ? (int?)nId : null;

                    (Position Main, SidePositionFlags Side) positions = MapPositions(record.club_position, record.player_positions);

                    var potentialSkills = new List<(string Name, int Value)>
                    {
                        ("Speed", int.TryParse(record.movement_sprint_speed, out int mss) ? mss : 0),
                        ("GoalInstinct", int.TryParse(record.attacking_finishing, out int af) ? af : 0),
                        ("Heading", int.TryParse(record.attacking_heading_accuracy, out int aha) ? aha : 0),
                        ("Tackling", int.TryParse(record.defending_standing_tackle, out int dst) ? dst : 0),
                        ("Technique", int.TryParse(record.skill_ball_control, out int sbc) ? sbc : 0),
                        ("Playmaker", int.TryParse(record.mentality_vision, out int vis) ? vis : 0)
                    };

                    var topSkills = potentialSkills
                        .Where(s => s.Value > 80)        
                        .OrderByDescending(s => s.Value) 
                        .Take(3)                         
                        .Select(s => s.Name)
                        .ToHashSet();

                    var random = new Random();
                    StrongFoot strongFoot;

                    if (int.TryParse(record.weak_foot, out int wfValue))
                    {
                        strongFoot = wfValue >= 5 
                            ? StrongFoot.Both 
                            : (record.preferred_foot == "Left" ? StrongFoot.Left : StrongFoot.Right);
                    }
                    else
                    {
                        strongFoot = record.preferred_foot == "Left" ? StrongFoot.Left : StrongFoot.Right;
                    }
                    
                    Player player = new Player
                    {
                        Id = playerId,
                        ShortName = record.short_name,
                        FullName = record.long_name,
                        DateOfBirth = dateOfBirth,
                        Position = positions.Main,
                        SidePosition = positions.Side, 
                        AssignedPosition = positions.Main,
                        StrongFoot = strongFoot,
                        TeamId = teamId,
                        NationalityId = natId,
                        ClubJerseyNumber = int.TryParse(record.club_jersey_number, out int jersey) ? jersey : 0,
                        ContractValidUntil = int.TryParse(record.club_contract_valid_until_year, out int cvu) ? cvu : 0,

                        MainSkill = Math.Round((int.Parse(record.overall) / 100.0) * 12.5, 1),
                        Talent = MapTalent(int.Parse(record.overall), int.Parse(record.potential)),
                        Freshness = 100,
                        
                        Motivation = random.Next(50, 95), 
                        Form = random.Next(8, 15),       
                        Condition = int.TryParse(record.power_stamina, out int ps) ? ps : 70,

                        // FIX: Use Skills list instead of bools
                        // HasSpeed = topSkills.Contains("Speed"),
                        // HasGoalInstinct = topSkills.Contains("GoalInstinct"),
                        // HasHeading = topSkills.Contains("Heading"),
                        // HasTackling = topSkills.Contains("Tackling"),
                        // HasTechnique = topSkills.Contains("Technique"),
                        // HasPlaymaker = topSkills.Contains("Playmaker"),

                        ValueEur = long.TryParse(record.value_eur, out long val) ? val : 0,
                        WageEur = long.TryParse(record.wage_eur, out long wage) ? wage : 0
                    };
                    
                    // Add skills to list
                    if (topSkills.Contains("Speed")) player.Skills.Add(new PlayerSkill { Type = SkillType.Speed, Level = 1 });
                    if (topSkills.Contains("GoalInstinct")) player.Skills.Add(new PlayerSkill { Type = SkillType.GoalInstinct, Level = 1 });
                    if (topSkills.Contains("Heading")) player.Skills.Add(new PlayerSkill { Type = SkillType.Heading, Level = 1 });
                    if (topSkills.Contains("Tackling")) player.Skills.Add(new PlayerSkill { Type = SkillType.Tackling, Level = 1 });
                    if (topSkills.Contains("Technique")) player.Skills.Add(new PlayerSkill { Type = SkillType.Technique, Level = 1 });
                    if (topSkills.Contains("Playmaker")) player.Skills.Add(new PlayerSkill { Type = SkillType.Playmaker, Level = 1 });

                    newPlayers.Add(player);
                }
            }
            catch (Exception ex) { _errorCount++; Console.WriteLine($"[Error] Processing player {record.player_id}: {ex.Message}"); }
        }
        SaveBatched(_context.Players, newPlayers, "players");
        
        int MapTalent(int overall, int potential)
        {
            int gap = potential - overall;
            return gap switch
            {
                > 15 => 4, // Riesig (Huge)
                > 10 => 3, // Groß (Big)
                > 5  => 2, // Normal
                > 1  => 1, // Wenig (Small)
                _    => 0  // Kein (None)
            };
        }
    }
}
