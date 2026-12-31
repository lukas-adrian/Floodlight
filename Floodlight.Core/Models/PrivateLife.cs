using System.Text.Json;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

public enum PartnerWish { Nobody, Woman, Man, Either }
public enum RelationshipStage { Single, Met, Couple, Married }

public class ManagerChild
{
    public string Name { get; set; } = "";
    public bool IsGirl { get; set; }
    public DateTime Born { get; set; }
    public bool LikesFootball { get; set; }
    public bool IsInAcademy { get; set; }
    // The birthdays up to this one have been celebrated
    public int ShownAge { get; set; }

    public int GetAge(DateTime today) => today.Year - Born.Year - (Born.AddYears(today.Year - Born.Year) > today ? 1 : 0);
}

/// <summary>Home and family of the manager. No influence on football. Stored as a part of ManagerCareer.</summary>
public class PrivateLife
{
    public string Home { get; set; } = "";
    // Family name of the children
    public string LastName { get; set; } = "";
    public PartnerWish Wish { get; set; }
    public RelationshipStage Stage { get; set; }
    public DateTime? StageSince { get; set; }
    public string Partner { get; set; } = "";
    // Numbers in the lists of private_life.json
    public int Job { get; set; }
    public int Hobby { get; set; }
    // Id of the own hobby, empty = none
    public string OwnHobby { get; set; } = "";
    // News of the hobby that have been shown, they do not come back before all others had their turn
    public List<string> ShownNews { get; set; } = new();
    // 0 to 100
    public double Harmony { get; set; }
    public bool HasCrisis { get; set; }
    public bool WantsChildren { get; set; }
    public DateTime? ExpectedBirth { get; set; }
    public List<ManagerChild> Children { get; set; } = new();
    public DateTime? LastActivity { get; set; }
    public DateTime? LastProposal { get; set; }
    public int Marriages { get; set; }
}

public class LifeText
{
    public string En { get; set; } = "";
    public string De { get; set; } = "";
    public int Age { get; set; }

    public string Get() => PrivateLifeFile.IsGerman && De != "" ? De : En;
}

public class HomeType : LifeText
{
    public string Id { get; set; } = "";
    public long Rent { get; set; }
    public long Price { get; set; }
    public long Upkeep { get; set; }
    public double Comfort { get; set; }
    public int Children { get; set; }
    public string InfoEn { get; set; } = "";
    public string InfoDe { get; set; } = "";

    public string GetInfo() => PrivateLifeFile.IsGerman && InfoDe != "" ? InfoDe : InfoEn;
}

public class LifeActivity : LifeText
{
    public string Id { get; set; } = "";
    public long Price { get; set; }
    public double Harmony { get; set; }
    public double Meet { get; set; }
    // Also alone, and whoever goes there too often gets a reputation
    public bool IsPub { get; set; }
}

/// <summary>private_life.json</summary>
public class PrivateLifeFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public List<HomeType> Homes { get; set; } = new();
    public List<LifeActivity> Activities { get; set; } = new();
    public List<string> Women { get; set; } = new();
    public List<string> Men { get; set; } = new();
    public List<string> Girls { get; set; } = new();
    public List<string> Boys { get; set; } = new();
    public List<LifeText> Jobs { get; set; } = new();
    public List<LifeText> Hobbies { get; set; } = new();
    public List<ManagerHobby> OwnHobbies { get; set; } = new();
    public List<InvestmentType> Investments { get; set; } = new();
    public List<DonationType> Donations { get; set; } = new();
    public Dictionary<string, List<LifeText>> Texts { get; set; } = new();

    internal static bool IsGerman => Strings.Culture?.TwoLetterISOLanguageName == "de";

    // Without homes and names there is no private life
    public bool IsUsable => Homes.Count > 0 && Women.Count > 0 && Men.Count > 0 && Girls.Count > 0 && Boys.Count > 0;

    /// <summary>A mistake in the file must not stop the game.</summary>
    public static PrivateLifeFile Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<PrivateLifeFile>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
            return new();
        }
    }
}
