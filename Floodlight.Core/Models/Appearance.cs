namespace Floodlight.Core.Models;

public enum SkinColor
{
    Light = 0,      // Hell
    Dark = 1,       // Dunkel
    Black = 2,      // Schwarz
    Asian = 3       // Asiatisch
}

public enum HairColor
{
    LightBlond = 0, // Hellblond
    Blond = 1,      // Blond
    Brown = 2,      // Braun
    Red = 3,        // Rot
    Black = 4,      // Schwarz
    Bald = 5,       // Glatze
    Grey = 6        // Grau
}

public enum HairStyle
{
    ExtremelyShort = 0, // ExtremKurz
    Short = 1,          // Kurz
    Curly = 2,          // Wuschelkopf
    Long = 3            // Lang
}

public enum Talent
{
    Mega = 1,           // Megatalent
    High = 2,           // Talent
    Normal = 3,         // Normal
    Low = 4,            // WenigBegabt
    None = 5            // ZweiLinkeFuesse
}

public enum Health
{
    Normal = 1,         // Normal
    Robust = 2,         // Robust
    Fragile = 3,        // Anfaellig
    KneeProblems = 4,   // Knieprobleme
    FastRecovery = 5,   // SchnellWiederFit
    SlowRecovery = 6,   // DauertBisWiederFit
    Whiny = 7           // Wehleidig
}

public enum Audience
{
    Normal = 1,         // Normal
    Favorite = 2,       // Liebling
    Hated = 3           // Hassfigur
}
