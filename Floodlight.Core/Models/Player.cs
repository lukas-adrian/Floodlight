using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using Floodlight.Core.Services;

namespace Floodlight.Core.Models;

public enum Position
{
    GK, SW, CB, RB, LB, RWB, LWB, DM, CM, AM, RM, LM, RW, LW, ST
}

[Flags]
public enum SidePositionFlags
{
    None   = 0,
    Left   = 1,   // Side
    Center = 2,   // Side
    Right  = 4,   // Side
    DM     = 8,   // Secondary Role
    CAM    = 16,  // Secondary Role
    STR    = 32,   // Secondary Role
    GK    = 64   // Secondary Role
}

public enum StrongFoot
{
    Left,
    Right,
    Both
}

public enum NationalTeamStatus
{
    None = 0,
    Active = 1,
    Retired = 2,
    ActiveAndRetired = 3, // ?
    // Add 4, 5 if discovered
    Unknown5 = 5
}

public class SpecialSkill
{
    [Key]
    public int Id { get; set; }
    public string Name { get; set; }
    public string Abbreviation { get; set; }
    [NotMapped]
    public SkillType Type { get; set; }
    public string Color { get; set; }
}

public class Player : INotifyPropertyChanged
{
    [Key]
    public int Id { get; set; }
    
    public string FullName { get; set; } = string.Empty;
    private string _shortName = string.Empty;

    public string ShortName 
    { 
        get => string.IsNullOrWhiteSpace(_shortName) ? FullName : _shortName;
        set => _shortName = value;
    }
    
    public DateTime DateOfBirth { get; set; }
    
    [NotMapped]
    public int Age => (DateTime.Now.Year - DateOfBirth.Year);
    
    /// <summary>Age in full years on a day of the game.</summary>
    public int GetAge(DateTime today)
    {
        int age = today.Year - DateOfBirth.Year;
        return DateOfBirth.Date > today.AddYears(-age) ? age - 1 : age;
    }

    public int? TeamId { get; set; }
    public int? NationalityId { get; set; }
    public Position Position { get; set; }
    
    public SidePositionFlags? SidePosition { get; set; }
    
    public StrongFoot StrongFoot { get; set; }
    
    // --- Appearance ---
    public SkinColor SkinColor { get; set; }
    public HairColor HairColor { get; set; }
    public HairStyle HairStyle { get; set; }
    public bool IsUnshaven { get; set; }
    public bool HasBeard { get; set; }
    public bool HasMustache { get; set; }
    public bool HasGoatee { get; set; }
    public int BeardType { get; set; } // Raw value from line 23
    
    // --- Personality ---
    public PlayerProperty Property1 { get; set; }
    public PlayerProperty Property2 { get; set; }
    public PlayerCharacter Character1 { get; set; }
    public PlayerCharacter Character2 { get; set; }
    
    // --- Status ---
    public NationalTeamStatus NationalTeamStatus { get; set; }
    public bool IsDomesticPlayer { get; set; }
    public bool IsRetiredFromNationalTeam { get; set; }
    public bool IsRetiredFromNationalCaptaincy { get; set; }
    
    private Position _assignedPosition;
    [NotMapped]
    public Position AssignedPosition
    {
        get => _assignedPosition;
        set
        {
            if (_assignedPosition != value)
            {
                _assignedPosition = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PitchMatchRating)); 
            }
        }
    }
    
    private int _clubJerseyNumber;
    public int ClubJerseyNumber
    {
        get => _clubJerseyNumber;
        set
        {
            if (_clubJerseyNumber == value) return;
            _clubJerseyNumber = value;
            OnPropertyChanged();
        }
    }

    public double MainSkill { get; set; } 
    public int Talent { get; set; }
    public double Form { get; set; }
    public double Motivation { get; set; }
    public double Condition { get; set; }
    public double Freshness { get; set; }
    public int InjuryDaysRemaining { get; set; } = 0;
    // One entry per competition, stored in an own table
    [NotMapped]
    public List<PlayerBan> Bans { get; } = new();
    // Bonuses, clauses and loan, stored in an own table
    [NotMapped]
    public PlayerTerms Terms { get; set; } = new();
    // Penalties, free kicks and corners taken, stored with the transfer state
    [NotMapped]
    public SetPieceRecord SetPieces { get; set; } = new();
    // Positions he learns or has learned, in percent, stored with the transfer state
    [NotMapped]
    public Dictionary<Position, double> PositionProgress { get; set; } = new();
    // Matches on positions that are not his own one, see PositionChange, stored with the transfer state
    [NotMapped]
    public Dictionary<Position, double> PositionMatches { get; set; } = new();
    [NotMapped]
    public double MatchRating => CalculateMatchRating(this.Position);

    [NotMapped]
    public double PitchMatchRating => CalculateMatchRating(this.AssignedPosition);

    // --- New Skills System ---
    public List<PlayerSkill> Skills { get; set; } = new();

    // Legacy/Helper properties for UI binding if needed (Read-Only)
    [NotMapped]
    public bool HasSpeed => HasSkill(SkillType.Speed);
    [NotMapped]
    public bool HasGoalInstinct => HasSkill(SkillType.GoalInstinct);
    [NotMapped]
    public bool HasHeading => HasSkill(SkillType.Heading);
    [NotMapped]
    public bool HasTackling => HasSkill(SkillType.Tackling);
    [NotMapped]
    public bool HasTechnique => HasSkill(SkillType.Technique);
    [NotMapped]
    public bool HasPlaymaker => HasSkill(SkillType.Playmaker);

    public bool HasSkill(SkillType type)
    {
        return Skills.Any(s => s.Type == type && s.Level > 0);
    }

    public bool HasWeakness(SkillType type) => Skills.Any(s => s.Type == type && s.Level < 0);

    /// <summary>What a skill makes of the strength: the factor with the skill, half as much less as a weakness.</summary>
    public double GetSkillFactor(SkillType type, double factor)
    {
        foreach (var skill in Skills)
            if (skill.Type == type) return skill.Level > 0 ? factor : skill.Level < 0 ? 1 - (factor - 1) / 2 : 1;
        return 1;
    }
    
    [NotMapped]
    public List<SpecialSkill> ActiveSkills
    {
        get
        {
            var list = new List<SpecialSkill>();
            foreach (var skill in Skills)
            {
                if (skill.Level == 0) continue;
                
                string prefix = skill.Level > 0 ? "" : "-"; // Or use color to indicate negative
                // Green for good, red for bad. Dark enough for white pictures
                string color = skill.Level > 0 ? "#1E8449" : "#C0392B";
                
                // Map SkillType to display info (Simplified for now)
                list.Add(new SpecialSkill 
                { 
                    Type = skill.Type,
                    Name = prefix + Floodlight.Core.Resources.Tr.Name(skill.Type), 
                    Abbreviation = skill.Type.ToString().Substring(0, Math.Min(2, skill.Type.ToString().Length)), 
                    Color = color 
                });
            }
            return list;
        }
        set { /* Ignored */ }
    }

    public long ValueEur { get; set; }
    public long WageEur { get; set; }
    public int ContractValidUntil { get; set; }
    
    /// <summary>Share of his strength on this position. What he learns helps from the first day, but only a little.</summary>
    public double GetPositionFit(Position target)
    {
        double fit = PositionCompatibilityManager.GetMultiplier(Position, target);
        if (target == Position || target == Position.GK || Position == Position.GK || fit >= SidePositions.KnownFit) return fit;
        if (SidePositions.Has(Position, SidePosition, target)) return SidePositions.KnownFit;
        return PositionProgress.Count > 0 && PositionProgress.TryGetValue(target, out double progress)
            ? fit + (SidePositions.KnownFit - fit) * progress / 100 : fit;
    }

    public double CalculateMatchRating(Position targetPosition)
    {
        double positionMultiplier = GetPositionFit(targetPosition);
        
        double rating = MainSkill * positionMultiplier;

        if (Motivation > 70) rating += (Motivation - 70) * 0.033; 
        else if (Motivation < 30) rating -= (30 - Motivation) * 0.033;

        // 10 is normal, the best form is worth one point
        rating += (Math.Min(Form, 20) - 10) * 0.1;
        // A fit player gains a little, one without stamina loses a lot
        if (Condition < 50) rating -= (50 - Condition) * 0.04;
        else rating += (Condition - 50) * 0.02;
        // Tired from training and matches
        if (Freshness < 70) rating -= (70 - Freshness) * 0.025;

        return Math.Max(0.5, Math.Round(rating, 1));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
