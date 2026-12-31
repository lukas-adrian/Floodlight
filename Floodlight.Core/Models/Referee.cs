using System.Text.Json;

namespace Floodlight.Core.Models;

/// <summary>Values of referees.json.</summary>
public class RefereeRules
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public int PerCountry { get; set; } = 14;
    public int Rejections { get; set; } = 2;
    public double[] StrictnessChances { get; set; } = [1];
    public double[] Strictness { get; set; } = [1];
    public double[] QualityChances { get; set; } = [1];
    public double[] Errors { get; set; } = [0];
    public double CancelledErrors { get; set; }
    public double PenaltyErrors { get; set; }
    public double RedErrors { get; set; }
    public double Cancelled { get; set; }
    public double VideoMisses { get; set; }
    public double[] HomeLean { get; set; } = [0];
    public double Anger { get; set; }
    public Dictionary<string, int> VideoLeagues { get; set; } = new();
    public int VideoCupTeams { get; set; }

    // Reason why the file could not be read, otherwise empty
    public string Error { get; private set; } = "";

    /// <summary>A mistake in the file must not stop the game, all referees are usual and faultless then.</summary>
    public static RefereeRules Load(string path)
    {
        try
        {
            var rules = JsonSerializer.Deserialize<RefereeRules>(File.ReadAllText(path), Options) ?? new();
            if (new[] { rules.StrictnessChances, rules.Strictness, rules.QualityChances, rules.Errors, rules.HomeLean }.Any(a => a is not { Length: > 0 }))
                throw new JsonException("A list is empty.");
            return rules;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new RefereeRules { Error = $"{Path.GetFileName(path)}: {ex.Message}" };
        }
    }

    /// <summary>Value for 1 to 5, a shorter list ends with its last value.</summary>
    public static double Get(double[] values, int step) => values[Math.Clamp(step - 1, 0, values.Length - 1)];
}

public class Referee
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime Born { get; set; }
    // 1 = lets everything go, 5 = very strict
    public int Strictness { get; set; } = 3;
    // Stars, 1 to 5
    public int Quality { get; set; } = 3;
    // Percent more cards for the guests
    public double HomeLean { get; set; }
    // Season in which the club has rejected this referee
    public int? RejectedIn { get; set; }

    public int GetAge(DateTime today) => today.Year - Born.Year - (today.DayOfYear < Born.DayOfYear ? 1 : 0);
}

/// <summary>All referees and the one of the next match, part of TransferState.</summary>
public class RefereeState
{
    // Country code and its referees
    public Dictionary<string, List<Referee>> Pools { get; set; } = new();
    public int NextId { get; set; } = 1;
    // Chosen for the match of this day
    public DateTime? Date { get; set; }
    public int RefereeId { get; set; }
    // Rejections in this season
    public int Year { get; set; }
    public int Rejections { get; set; }
}

/// <summary>Mistake that everybody saw in the replay. IsForHome = the home team had the advantage.</summary>
public record RefereeMistake(int Minute, bool IsForHome, string Text);

/// <summary>Referee of one match with everything the engine needs.</summary>
public class MatchReferee
{
    public required Referee Referee { get; init; }
    public required RefereeRules Rules { get; init; }
    public bool HasVideo { get; init; }
    // Nobody plays at home
    public bool IsNeutral { get; set; }
    // True for the home team, false for the guests, null if nobody has rejected this referee
    public bool? AngryAtHome { get; init; }

    private double GetAnger(bool isHome) => AngryAtHome == isHome ? 1 + Rules.Anger / 100 : 1;

    private double HomeLean => IsNeutral ? 0 : Referee.HomeLean;

    /// <summary>Cards for this team compared to the usual number.</summary>
    public double GetCardFactor(bool isHome) =>
        RefereeRules.Get(Rules.Strictness, Referee.Strictness) * (1 + HomeLean / 100 * (isHome ? -1 : 1)) * GetAnger(isHome);

    /// <summary>Penalties for this team. Who gives many cards also gives more penalties, but not in the same measure.</summary>
    public double GetPenaltyFactor(bool isHome) =>
        (1 + (RefereeRules.Get(Rules.Strictness, Referee.Strictness) - 1) / 2) * (1 + HomeLean / 200 * (isHome ? 1 : -1)) / GetAnger(isHome);

    /// <summary>Chance that a decision is wrong in the end.</summary>
    public double GetErrorChance(double times) =>
        Math.Min(0.6, RefereeRules.Get(Rules.Errors, Referee.Quality) * times) * (HasVideo ? Rules.VideoMisses / 100 : 1);
}
