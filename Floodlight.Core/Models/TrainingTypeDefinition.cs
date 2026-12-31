using System.Collections.Generic;

namespace Floodlight.Core.Models;

public class TrainingTypeDefinition
{
    public string Type { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string NameDE { get; set; } = string.Empty;
    public string NameEN { get; set; } = string.Empty;
    public string Category { get; set; } = "Other";
    
    public BaseEffects BaseEffects { get; set; } = new();
    public Dictionary<SkillType, double> SkillGains { get; set; } = new();
    public List<CharacterReaction> CharacterReactions { get; set; } = new();
    public List<Position> RestrictedPositions { get; set; } = new();
    public List<Position> AllowedPositions { get; set; } = new();
    public InverseImpact? InverseImpact { get; set; }
}

public class BaseEffects
{
    public double Condition { get; set; }
    public double Freshness { get; set; }
    public double Motivation { get; set; }
    public double Form { get; set; }
    public double InjuryRisk { get; set; }
}

public class CharacterReaction
{
    public PlayerProperty? Property { get; set; }
    public PlayerCharacter? Character { get; set; }
    public double? FreshnessMultiplier { get; set; }
    public double? SkillMultiplier { get; set; }
    public int? MotivationChange { get; set; }
}

public class InverseImpact
{
    public double MotivationImpact { get; set; }
}
