using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

public enum StaffPost
{
    Assistant,
    Keeper,
    Fitness,
    Doctor,
    Physio,
    Youth,
    Scout
}

public class StaffPostRules
{
    public StaffPost Post { get; set; }
    // Percent of the usual wages of the squad, for three stars
    public double Wage { get; set; }
    public double Effect { get; set; }
    public double Injuries { get; set; }
}

/// <summary>Read from staff.json. Made to be changed by hand.</summary>
public class StaffRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    public List<double> Chances { get; set; } = new();
    public int Candidates { get; set; } = 3;
    public int CourseWeeks { get; set; } = 12;
    public double CourseCosts { get; set; } = 50;
    public double CourseChance { get; set; } = 70;
    public int Retirement { get; set; } = 67;
    // Own players at the end of their career. The chance grows with every year at the club
    public double FormerChance { get; set; } = 5;
    public double FormerChancePerYear { get; set; } = 8;
    // From here on the manager can promise a post
    public int PromiseAge { get; set; } = 31;
    public int PromiseYears { get; set; } = 5;
    public double FormerDiscount { get; set; } = 15;
    public int FormerMonths { get; set; } = 4;
    public List<StaffPostRules> Posts { get; set; } = new();
    public List<Dictionary<string, string>> Quirks { get; set; } = new();

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, there is no staff then and nothing changes.</summary>
    public static StaffRules Load(string path)
    {
        try
        {
            var rules = JsonSerializer.Deserialize<StaffRules>(File.ReadAllText(path), Options) ?? new();
            rules.Posts = rules.Posts.DistinctBy(p => p.Post).ToList();
            return rules;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new StaffRules { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    public string GetQuirk(int index)
    {
        if (index < 0 || index >= Quirks.Count) return "";
        var texts = Quirks[index];
        return texts.TryGetValue(Strings.Culture?.TwoLetterISOLanguageName ?? "en", out var text) ? text : texts.GetValueOrDefault("en", "");
    }
}

public class StaffMember
{
    public StaffPost Post { get; set; }
    public string Name { get; set; } = "";
    public DateTime Born { get; set; }
    // 1 to 5
    public int Stars { get; set; }
    // Per season
    public long Wage { get; set; }
    // The contract ends on 30 June of this year
    public int Until { get; set; }
    public int Quirk { get; set; }
    public DateTime? CourseUntil { get; set; }
    // Only for former players of this club: the last year on the pitch, and how long they wait for an offer
    public int? PlayedUntil { get; set; }
    public DateTime? WaitsUntil { get; set; }

    public int GetAge(DateTime today) => today.Year - Born.Year - (today.DayOfYear < Born.DayOfYear ? 1 : 0);
}

/// <summary>Trainers and helpers of the club, part of ClubStadium.</summary>
public class ClubStaff
{
    public const int UsualStars = 3;

    public List<StaffMember> Members { get; set; } = new();
    public List<StaffMember> Candidates { get; set; } = new();
    // Month of the candidates, year * 12 + month
    public int MarketMonth { get; set; }
    // The office extends contracts on its own
    public bool ExtendsAlone { get; set; } = true;
    // First year at the club by player. null = nobody has counted yet
    public Dictionary<int, int>? Since { get; set; }
    // Players who can surely work here after their career
    public HashSet<int> Promises { get; set; } = new();
    // Not seen by the manager yet
    public List<Farewell> Farewells { get; set; } = new();

    public StaffMember? Get(StaffPost post) => Members.FirstOrDefault(m => m.Post == post);

    /// <summary>1 with five stars, 0 with three, -1 with one star or with nobody. During a course one star is missing.</summary>
    public double GetQuality(StaffPost post)
    {
        int stars = Get(post) is { } member ? member.Stars - (member.CourseUntil != null ? 1 : 0) : 1;
        return (Math.Clamp(stars, 1, 5) - UsualStars) / 2.0;
    }
}
