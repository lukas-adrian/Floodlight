using System.Text.Json;

namespace Floodlight.Core.Models;

/// <summary>Television contract of the managed club, or an offer. Without one the league pays the usual amount.</summary>
public class TvContract
{
    public string Station { get; set; } = "";
    public int TeamId { get; set; }
    // It ends if the club leaves this league
    public int LeagueId { get; set; }
    public long Fixed { get; set; }
    // For the first place, the last one gets nothing of it
    public long PlaceMoney { get; set; }
    // Year in which the contract ends on June 30th
    public int Until { get; set; }

    // Negotiation, see DealTalk. The limit is for a place in the middle, 0 in saves from before
    public long Limit { get; set; }
    public int Patience { get; set; } = 4;
    // The last demand of the player, null before the first talk
    public long? DemandedFixed { get; set; }
    public long DemandedPlace { get; set; }
    public int DemandedYears { get; set; }

    /// <summary>Per season. place = 1 for the first and 0 for the last.</summary>
    public double GetAmount(double place) => Fixed + PlaceMoney * place;
}

public class TvOfferKind
{
    public double Fixed { get; set; }
    public double Place { get; set; }
    public int Years { get; set; } = 1;
}

/// <summary>Television contracts and prizes of the national cups, from income.json.</summary>
public class IncomeRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public List<string> Stations { get; set; } = new();
    public List<string> Sponsors { get; set; } = new();
    public List<TvOfferKind> Television { get; set; } = new();
    public double CupFinal { get; set; }
    public double OtherCups { get; set; }

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, there are no offers and no national prizes then.</summary>
    public static IncomeRules Load(string path)
    {
        try
        {
            var rules = JsonSerializer.Deserialize<IncomeRules>(File.ReadAllText(path), Options) ?? new();
            rules.Television.RemoveAll(k => k.Years < 1 || k.Fixed < 0 || k.Place < 0);
            return rules;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new IncomeRules { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }
}
