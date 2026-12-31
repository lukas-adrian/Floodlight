using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Floodlight.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlayStyle
{
    TotalDefense,
    CounterAttack,
    Cautious,
    Normal,
    ControlledAttack,
    Offensive,
    AllOutAttack
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Hardness
{
    UltraFair,
    Fair,
    Normal,
    Rough,
    Hard,
    Brutal
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Commitment
{
    None,
    Low,
    Normal100,
    Percent110,
    Percent120,
    Percent150
}

[Flags]
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AttackSide
{
    None = 0,
    Right = 1,
    Left = 2,
    Middle = 4,
    Wings = 8
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpecialTactic
{
    None,
    ShootOnSight,
    HighCrosses,
    ClearBall,
    LongBallsToStrikers,
    SlowBuildUp,
    EndToEnd,
    CalmDown
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TimeWasting
{
    Never,
    FinalStages,
    Always
}

public class TacticSettings
{
    public string Name { get; set; } = "Default";

    public PlayStyle PlayStyle { get; set; } = PlayStyle.Normal;
    public Hardness Hardness { get; set; } = Hardness.Normal;
    public Commitment Commitment { get; set; } = Commitment.Normal100;

    public AttackSide AttackSide { get; set; } = AttackSide.None;
    public SpecialTactic SpecialTactic { get; set; } = SpecialTactic.None;

    public TimeWasting TimeWasting { get; set; } = TimeWasting.Never;

    public bool DirtyTricks { get; set; }
    public bool OffsideTrap { get; set; }
    public bool Pressing { get; set; }
    public bool SweeperKeeper { get; set; }

    public int PassingLength { get; set; } = 3;
    public int PassingRisk { get; set; } = 3;
    public int PositionalDiscipline { get; set; } = 3;

    public int? SpecialWinBonusEur { get; set; }

    public static TacticSettings CreateDefault() => new();

    /// <summary>Copy for a running match, so changes do not touch the saved tactics.</summary>
    public TacticSettings Clone() => (TacticSettings)MemberwiseClone();
}
