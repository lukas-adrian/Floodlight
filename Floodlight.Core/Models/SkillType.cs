namespace Floodlight.Core.Models;

public enum SkillType
{
    // Field Player Skills
    Heading = 1,            // Kopfball
    Tackling = 2,           // Zweikampf
    Speed = 3,              // Schnelligkeit (Shared with GK?)
    ShotPower = 4,          // Schusskraft
    Penalties = 5,          // Elfmeter
    FreeKicks = 6,          // Freistoesse
    Crossing = 7,           // Flanken (Shared with GK?)
    GoalInstinct = 8,       // Torinstinkt
    Stamina = 9,            // Laufstaerke
    Technique = 10,         // Technick
    BallWizard = 11,        // Ballzauberer
    Playmaker = 12,         // Spielmacher
    BackFour = 13,          // Viererkette
    Vision = 14,            // Spieluebersicht
    BallHolding = 15,       // BallHalten
    Dribbling = 16,         // Dribbling
    Passing = 17,           // Passspiel

    // Goalkeeper Skills
    PenaltyKiller = 101,    // Elfmetertoeter
    Reflexes = 102,         // StarkeReflexe
    RushingOut = 103,       // Herauslaufen
    // Flanken (Crossing) is 7
    Punching = 104,         // Fausten
    BallSecurity = 105,     // Ballsicherheit
    // Schnelligkeit (Speed) is 3
    LongKicks = 106,        // WeiteAbschlaege
    LongThrows = 107,       // WeiteAbwuerfe
    OneOnOne = 108          // 1 vs 1
}

public class PlayerSkill
 {
     public int Id { get; set; } // DB Key
     public int PlayerId { get; set; } // FK
     public SkillType Type { get; set; }
     public int Level { get; set; } // 1 = Positive, -1 = Negative
     public double Progress { get; set; } // 0.0 to 100.0
 }
