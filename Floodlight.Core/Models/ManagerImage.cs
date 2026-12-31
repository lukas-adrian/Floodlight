namespace Floodlight.Core.Models;

public enum ImageTrait { DrillSergeant, Buddy, Buyer, YouthFriend, Wanderer, Faithful, Drinker }

/// <summary>What people think of the manager. 50 is neutral everywhere. Stored as a part of ManagerCareer.</summary>
public class ManagerImage
{
    public const double Neutral = 50;
    // From here on people talk about it, below the second value it is forgotten
    public const double KnownFrom = 60;
    public const double ForgottenBelow = 40;

    public static readonly ImageTrait[] All = Enum.GetValues<ImageTrait>();

    public double Public { get; set; } = Neutral;
    public double Media { get; set; } = Neutral;
    public double Fans { get; set; } = Neutral;
    public double Players { get; set; } = Neutral;
    // 0 to 100
    public Dictionary<ImageTrait, double> Traits { get; set; } = new();
    public List<ImageTrait> Known { get; set; } = new();
    // Transfers up to this day have been judged
    public DateTime? JudgedUntil { get; set; }

    public double Get(ImageTrait trait) => Traits.GetValueOrDefault(trait);

    /// <summary>-1 = everybody is against him, 1 = everybody loves him.</summary>
    public static double GetEffect(double popularity) => (popularity - Neutral) / Neutral;

    public void Change(double people, double media, double fans, double players)
    {
        Public = Math.Clamp(Public + people, 0, 100);
        Media = Math.Clamp(Media + media, 0, 100);
        Fans = Math.Clamp(Fans + fans, 0, 100);
        Players = Math.Clamp(Players + players, 0, 100);
    }
}

/// <summary>Own money in one fund or share.</summary>
public class Holding
{
    public double Price { get; set; }
    public double Units { get; set; }
    // What the units have cost
    public double Paid { get; set; }
    // Price of every week, the last one last
    public List<double> History { get; set; } = new();

    public double Value => Units * Price;
}

public class InvestmentType : LifeText
{
    public string Id { get; set; } = "";
    public double Price { get; set; } = 100;
    // Usual growth and ups and downs in a year, 0.07 = 7 %
    public double Growth { get; set; }
    public double Risk { get; set; }
    public string InfoEn { get; set; } = "";
    public string InfoDe { get; set; } = "";

    public string GetInfo() => PrivateLifeFile.IsGerman && InfoDe != "" ? InfoDe : InfoEn;
}

public class DonationType : LifeText
{
    public string Id { get; set; } = "";
    public long Price { get; set; }
    // Popularity with the public
    public double Joy { get; set; }
}

public class ManagerHobby : LifeText
{
    public string Id { get; set; } = "";
    // Per month
    public long Price { get; set; }
    public List<LifeText> News { get; set; } = new();
    // With {partner}: about the hobby, a quarrel about it, and leaving because of it. May be missing
    public List<LifeText> PartnerNews { get; set; } = new();
    public List<LifeText> Quarrel { get; set; } = new();
    public List<LifeText> Breakup { get; set; } = new();
}
