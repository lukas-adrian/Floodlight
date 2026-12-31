using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Floodlight.Core.Data;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

public class Anstoss3Importer
{
    private readonly string _dataFolderPath;
    private readonly string _dbFilePath;
    private readonly GameDbContext _context;
    
    private Dictionary<int, int> _countryIdMap = new();
    private int _nextTeamId = 1;
    private readonly HashSet<int> _usedTeamIds = new();

    // Fixed ids of known clubs by name, null = count from 1 in the order of the files
    public Dictionary<string, int>? ClubIds { get; init; }
    // Players that could not be read
    public int SkippedPlayers { get; private set; }
    // Age in the file, together with the birthday it tells the year of the data
    public Dictionary<Player, int> Ages { get; } = new();

    public static string? FindCountryFile(string folder) =>
        new[] { "Laender.sav", "Länder.sav" }.Select(name => Path.Combine(folder, name)).FirstOrDefault(File.Exists);

    public Anstoss3Importer(string dataFolderPath, string dbFilePath, GameDbContext? context = null)
    {
        _dataFolderPath = dataFolderPath;
        _dbFilePath = dbFilePath;
        _context = context ?? new GameDbContext(_dbFilePath);
        
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }

    public void Import()
    {
        Console.WriteLine("--- Starting Anstoss 3 Data Import ---");
        _context.Database.EnsureCreated();
        
        if (_context.Teams.Any())
        {
            _nextTeamId = _context.Teams.Max(t => t.Id) + 1;
        }
        
        ImportCountries();

        var filesToProcess = new Dictionary<string, int>
        {
            { "LandEngl.sav", 17 },
            { "LandDeut.sav", 15 },
            { "LandHoll.sav", 25 }
        };

        foreach (var kvp in filesToProcess)
        {
            var filePath = Path.Combine(_dataFolderPath, kvp.Key);
            if (File.Exists(filePath))
            {
                Console.WriteLine($"Processing file: {kvp.Key} (Country ID: {kvp.Value})");
                ParseFile(filePath, kvp.Value);
            }
            else
            {
                Console.WriteLine($"Warning: File not found: {kvp.Key}");
            }
        }

        Console.WriteLine("--- Import Complete ---");
    }
    
    public void ImportCountries()
    {
        var filePath = Path.Combine(_dataFolderPath, "Laender.sav");
        if (!File.Exists(filePath)) filePath = Path.Combine(_dataFolderPath, "Länder.sav");
        
        if (!File.Exists(filePath))
        {
            Console.WriteLine("Warning: Laender.sav not found.");
            return;
        }

        var lines = File.ReadAllLines(filePath, Encoding.GetEncoding("Windows-1252"));
        
        int currentA3Id = 1;
        List<string> buffer = new();
        bool inNation = false;

        foreach (var line in lines)
        {
            if (line.StartsWith("%SECT%NATION"))
            {
                inNation = true;
                buffer.Clear();
            }
            else if (line.StartsWith("%ENDSECT%NATION"))
            {
                if (buffer.Count > 0)
                {
                    string name = buffer[0];
                    var country = _context.Countries.FirstOrDefault(c => c.Id == currentA3Id);
                    if (country == null)
                    {
                        country = new Country { Id = currentA3Id, Name = name };
                        _context.Countries.Add(country);
                    }
                    else
                    {
                        country.Name = name;
                    }
                    // Anstoss counts from 0, the ids of the database start at 1
                    _countryIdMap[currentA3Id - 1] = currentA3Id;
                    currentA3Id++;
                }
                inNation = false;
            }
            else if (inNation)
            {
                buffer.Add(line);
            }
        }
        _context.SaveChanges();
        Console.WriteLine($"Imported {currentA3Id - 1} countries.");
    }

    /// <summary>Imports all teams with their players. The league files refer to this order, starting at 1.</summary>
    public List<Team> ImportTeams(string fileName, int countryId)
    {
        // Other teams may have been added since the last file
        _nextTeamId = (_context.Teams.Max(t => (int?)t.Id) ?? 0) + 1;
        return ParseFile(Path.Combine(_dataFolderPath, fileName), countryId);
    }

    private List<Team> ParseFile(string filePath, int countryId)
    {
        var teams = new List<Team>();
        using var reader = new StreamReader(filePath, Encoding.GetEncoding("Windows-1252"));
        
        Team? currentTeam = null;
        string line;
        List<string> buffer = new();
        string currentSection = "";

        while ((line = reader.ReadLine()) != null)
        {
            if (line.StartsWith("%SECT%"))
            {
                string newSection = line.Substring(6);
                
                currentSection = newSection;
                buffer.Clear();
                
                if (currentSection == "VEREIN")
                {
                    var teamLines = new List<string>();
                    for(int i=0; i<5; i++) teamLines.Add(reader.ReadLine() ?? "");
                    
                    currentTeam = ParseTeam(teamLines, countryId);
                    if (currentTeam != null)
                    {
                        _context.Teams.Add(currentTeam);
                        teams.Add(currentTeam);
                    }
                }
            }
            else if (line.StartsWith("%ENDSECT%"))
            {
                string endSection = line.Substring(9);
                
                if (endSection == "SPIELER" && currentTeam != null)
                {
                    var player = ParsePlayer(buffer, currentTeam);
                    if (player != null)
                    {
                        currentTeam.Players.Add(player);
                    }
                    else SkippedPlayers++;
                }
                else if (endSection == "VEREIN")
                {
                    currentTeam = null;
                }
                
                buffer.Clear();
                currentSection = "";
            }
            else
            {
                buffer.Add(line);
            }
        }
        _context.SaveChanges();
        return teams;
    }

    // Above all ids of known clubs
    private const int FirstUnknownId = 100001;

    private int GetTeamId(string name)
    {
        if (ClubIds == null) return _nextTeamId++;
        if (ClubIds.TryGetValue(name, out int id) && _usedTeamIds.Add(id)) return id;
        for (id = FirstUnknownId; !_usedTeamIds.Add(id); id++) { }
        return id;
    }

    private Team? ParseTeam(List<string> lines, int countryId)
    {
        try
        {
            if (lines.Count < 2) return null;
            
            return new Team
            {
                Id = GetTeamId(lines[1]),
                Name = lines[1],
                NationalityId = countryId,
                HomeStadium = "Unknown Stadium",
                DefensiveStyle = "Balanced",
                OffensiveStyle = "Balanced"
            };
        }
        catch
        {
            return null;
        }
    }

    private Player? ParsePlayer(List<string> lines, Team team)
    {
        // Fixed Structure (0-based):
        // 0: Surname
        // 1: Firstname
        // 2: Unshaven (0/1)
        // 3: Skin
        // 4: Hair Color
        // 5: Age
        // 6: Strength
        // 7: Nationality
        // 8: Main Pos
        // 9: Side Pos 1
        // 10: Side Pos 2
        // 11: Pos Skills
        // 12: Neg Skills
        // 13: Properties
        // 14: Character
        // 15: Hair Style
        // 16: Artist Name (Empty if none)
        // 17: Foot
        // 18: Talent
        // 19: Health
        // 20: Audience
        // 21: DOB
        // 22: Beard Type
        // 23: 2nd Nat
        // 24: Nat Status
        // 25: Domestic
        // 26: Retired Nat
        // 27: Retired Cap
        // 28: Jersey
        // 29: Mask
        
        if (lines.Count < 30) return null;

        try
        {
            int a3NatId = int.Parse(lines[7]);
            int? dbNatId = _countryIdMap.TryGetValue(a3NatId, out int countryId) ? countryId : null;

            var player = new Player
            {
                ShortName = lines[0],
                FullName = $"{lines[1]} {lines[0]}",
                TeamId = team.Id,
                NationalityId = dbNatId,
                
                // Appearance
                IsUnshaven = lines[2] == "1",
                SkinColor = (SkinColor)Math.Clamp(int.Parse(lines[3]), 0, 3),
                HairColor = (HairColor)Math.Clamp(int.Parse(lines[4]), 0, 6),
                
                MainSkill = double.Parse(lines[6]),
                Position = MapPosition(int.Parse(lines[8])),
                SidePosition = MapSidePositions(int.Parse(lines[9]), int.Parse(lines[10])),
                
                StrongFoot = MapFoot(int.Parse(lines[17])),
                Talent = MapTalent(int.Parse(lines[18])),
                
                DateOfBirth = ParseDate(lines[21]),
                ClubJerseyNumber = int.Parse(lines[28]),
                
                NationalTeamStatus = (NationalTeamStatus)Math.Clamp(int.Parse(lines[24]), 0, 5),
                IsDomesticPlayer = lines[25] == "1",
                IsRetiredFromNationalTeam = lines[26] == "1",
                IsRetiredFromNationalCaptaincy = lines[27] == "1",
                
                // Defaults
                Condition = 70,
                Freshness = 100,
                Motivation = 70,
                Form = 10
            };
            
            // Skills (Line 11 - Positive)
            if (int.TryParse(lines[11], out int posSkillMask))
            {
                if (player.Position == Position.GK)
                    ParseGKSkills(player, posSkillMask, 1);
                else
                    ParseFieldSkills(player, posSkillMask, 1);
            }
            
            // Skills (Line 12 - Negative)
            if (int.TryParse(lines[12], out int negSkillMask))
            {
                if (player.Position == Position.GK)
                    ParseGKSkills(player, negSkillMask, -1);
                else
                    ParseFieldSkills(player, negSkillMask, -1);
            }
            
            // Properties (Line 13)
            if (int.TryParse(lines[13], out int propMask))
            {
                ParseProperties(player, propMask);
            }
            
            // Character (Line 14)
            if (int.TryParse(lines[14], out int charMask))
            {
                ParseCharacter(player, charMask);
            }
            
            // Hair Style (Line 15)
            if (int.TryParse(lines[15], out int hairStyle))
            {
                player.HairStyle = (HairStyle)Math.Clamp(hairStyle, 0, 3);
            }
            
            // Beard Type (Line 22)
            if (int.TryParse(lines[22], out int beardType))
            {
                player.BeardType = beardType;
            }
            
            player.AssignedPosition = player.Position;
            if (int.TryParse(lines[5], out int age)) Ages[player] = age;
            return player;
        }
        catch (Exception ex)
        {
            // Console.WriteLine($"Error parsing player {lines[0]}: {ex.Message}");
            return null;
        }
    }
    
    // Anstoss never uses the lowest bit of the masks, the first entry of each list is "none"

    private void ParseFieldSkills(Player player, int mask, int level)
    {
        mask >>= 1;
        if ((mask & 1) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Heading, Level = level });
        if ((mask & 2) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Tackling, Level = level });
        if ((mask & 4) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Speed, Level = level });
        if ((mask & 8) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.ShotPower, Level = level });
        if ((mask & 16) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Penalties, Level = level });
        if ((mask & 32) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.FreeKicks, Level = level });
        if ((mask & 64) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Crossing, Level = level });
        if ((mask & 128) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.GoalInstinct, Level = level });
        if ((mask & 256) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Stamina, Level = level });
        if ((mask & 512) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Technique, Level = level });
        if ((mask & 1024) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.BallWizard, Level = level });
        if ((mask & 2048) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Playmaker, Level = level });
        if ((mask & 4096) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.BackFour, Level = level });
        if ((mask & 8192) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Vision, Level = level });
        if ((mask & 16384) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.BallHolding, Level = level });
        if ((mask & 32768) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Dribbling, Level = level });
    }
    
    private void ParseGKSkills(Player player, int mask, int level)
    {
        mask >>= 1;
        if ((mask & 1) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.PenaltyKiller, Level = level });
        if ((mask & 2) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Reflexes, Level = level });
        if ((mask & 4) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.RushingOut, Level = level });
        if ((mask & 8) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Crossing, Level = level }); // Flanken (Shared)
        if ((mask & 16) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Punching, Level = level });
        if ((mask & 32) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.BallSecurity, Level = level });
        if ((mask & 64) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.Speed, Level = level }); // Schnelligkeit (Shared)
        if ((mask & 128) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.LongKicks, Level = level });
        if ((mask & 256) != 0) player.Skills.Add(new PlayerSkill { Type = SkillType.LongThrows, Level = level });
    }
    
    private void ParseProperties(Player player, int mask)
    {
        mask >>= 1;
        int count = 0;
        for (int i = 0; i < 16; i++)
        {
            if ((mask & (1 << i)) != 0)
            {
                var prop = (PlayerProperty)(i + 1);
                if (count == 0) player.Property1 = prop;
                else if (count == 1) player.Property2 = prop;
                count++;
            }
        }
    }
    
    private void ParseCharacter(Player player, int mask)
    {
        mask >>= 1;
        int count = 0;
        for (int i = 0; i < 16; i++)
        {
            if ((mask & (1 << i)) != 0)
            {
                var character = (PlayerCharacter)(i + 1);
                if (count == 0) player.Character1 = character;
                else if (count == 1) player.Character2 = character;
                count++;
            }
        }
    }
    
    private DateTime ParseDate(string dateString)
    {
        dateString = dateString.Trim();
        string[] formats = { "dd.MM.yyyy", "d.M.yyyy", "dd.MM.yy" };
        
        if (DateTime.TryParseExact(dateString, formats, CultureInfo.GetCultureInfo("de-DE"), DateTimeStyles.None, out DateTime result))
        {
            return result;
        }
        return DateTime.MinValue;
    }

    private StrongFoot MapFoot(int a3Foot)
    {
        return a3Foot switch
        {
            1 => StrongFoot.Right,
            2 => StrongFoot.Left,
            3 => StrongFoot.Both,
            _ => StrongFoot.Right
        };
    }

    private int MapTalent(int a3Talent)
    {
        return a3Talent switch
        {
            1 => 4,
            2 => 3,
            3 => 2,
            4 => 1,
            _ => 0
        };
    }

    private Position MapPosition(int a3Pos)
    {
        return a3Pos switch
        {
            1 => Position.GK,
            2 => Position.SW,
            3 => Position.CB,
            4 => Position.LB,
            5 => Position.RB,
            6 => Position.DM,
            7 => Position.LM,
            8 => Position.RM,
            9 => Position.AM,
            10 => Position.ST,
            11 => Position.RM,
            _ => Position.CM
        };
    }
    
    private SidePositionFlags MapSidePositions(int pos1, int pos2)
    {
        SidePositionFlags flags = SidePositionFlags.None;
        
        void AddFlag(int p)
        {
            switch (p)
            {
                case 1: flags |= SidePositionFlags.GK; break;
                case 3: flags |= SidePositionFlags.Center; break;
                case 4: flags |= SidePositionFlags.Left; break;
                case 5: flags |= SidePositionFlags.Right; break;
                case 6: flags |= SidePositionFlags.DM; break;
                case 7: flags |= SidePositionFlags.Left; break;
                case 8: flags |= SidePositionFlags.Right; break;
                case 9: flags |= SidePositionFlags.CAM; break;
                case 10: flags |= SidePositionFlags.STR; break;
            }
        }
        
        if (pos1 > 0) AddFlag(pos1);
        if (pos2 > 0) AddFlag(pos2);
        
        return flags;
    }
}
