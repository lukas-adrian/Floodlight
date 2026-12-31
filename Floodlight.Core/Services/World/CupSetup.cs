using System.Text.Json;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>Rules of all cups, read from cups.json. The editor can change them for one database.</summary>
public class CupSetup
{
    public List<CupRules> Cups { get; set; } = new();

    public static CupSetup Load(string path) => WorldJson.Load<CupSetup>(path);

    /// <summary>The cups of one database, also those that are not played.</summary>
    public static CupSetup Load(bool isInvented, IEnumerable<CupChange> changes)
    {
        var setup = Load(PathService.CupsPath);
        if (isInvented)
        {
            var names = InventedWorld.Load(PathService.InventedNamesPath).Cups;
            foreach (var rules in setup.Cups) rules.Name = names.GetValueOrDefault(rules.Id, rules.Name);
        }
        foreach (var change in changes)
        {
            int index = setup.Cups.FindIndex(c => c.Id == change.CupId);
            if (CupRules.FromJson(change.Json) is not { } rules) continue;
            if (index >= 0) setup.Cups[index] = rules;
            // A cup that is only in this database
            else setup.Cups.Add(rules);
        }
        return setup;
    }

    /// <summary>A national supercup needs at least one of its cups.</summary>
    public List<CupRules> GetPlayed()
    {
        var played = Cups.Where(c => !c.IsOff).ToList();
        played.RemoveAll(c => c.Supercup.Count > 0 && !played.Any(o => c.Supercup.Contains(o.Id)));
        return played;
    }

    /// <summary>True if there are enough clubs from leagues in the background for all European cups.</summary>
    public bool HasSideLeagues(int clubs)
    {
        var european = Cups.Where(c => c is { IsOff: false, Country: null, Supercup.Count: 0 }).ToList();
        return european.All(c => c.WithSideLeagues != null) && clubs >= european.Sum(c => c.WithSideLeagues!.SideTeams + c.WithSideLeagues.QualifyingSideTeams);
    }
}

public class CupRules
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    // Null = European
    public string? Country { get; set; }
    // The editor can leave out a cup
    public bool IsOff { get; set; }
    // False = a draw is decided on penalties at once
    public bool ExtraTime { get; set; } = true;
    public bool LowerTierHome { get; set; }
    public List<CupRoundRules> Rounds { get; set; } = new();
    // Cups whose last winners play in this supercup. In a national one also the best clubs of the league
    public List<string> Supercup { get; set; } = new();

    // Only European cups: matchdays of the league phase and places per country
    public List<CupDate> LeaguePhase { get; set; } = new();
    public Dictionary<string, int> Places { get; set; } = new();
    // Countries of Places that may be missing in a database. Their places go to the others
    public List<string> Optional { get; set; } = new();
    public CupQualifying? Qualifying { get; set; }
    // Cups whose last winner has a safe place
    public List<string> Holders { get; set; } = new();
    // Direct places for clubs from leagues in the background
    public int SideTeams { get; set; }
    // Used instead if the database has enough of these clubs
    public CupSidePlaces? WithSideLeagues { get; set; }

    public List<CupRoundRules> GetRounds(bool hasSides) => hasSides ? WithSideLeagues?.Rounds ?? Rounds : Rounds;

    /// <summary>Places per country and for the clubs from the background.</summary>
    public (Dictionary<string, int> Direct, int SideDirect, Dictionary<string, int> Qualifying, int SideQualifying) GetPlaces(bool hasSides) =>
        hasSides && WithSideLeagues is { } other ? (other.Places, other.SideTeams, other.QualifyingPlaces, other.QualifyingSideTeams)
            : (Places, SideTeams, Qualifying?.Places ?? new(), Qualifying?.SideTeams ?? 0);

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>Null if it cannot be read, then the usual rules are used.</summary>
    public static CupRules? FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<CupRules>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Other places for a European cup with clubs from leagues in the background.</summary>
public class CupSidePlaces
{
    public Dictionary<string, int> Places { get; set; } = new();
    public int SideTeams { get; set; }
    public Dictionary<string, int> QualifyingPlaces { get; set; } = new();
    public int QualifyingSideTeams { get; set; }
    // Null = the same rounds
    public List<CupRoundRules>? Rounds { get; set; }
}

/// <summary>One round with home and away before the league phase of a European cup.</summary>
public class CupQualifying
{
    public string Name { get; set; } = "Qualification";
    public List<CupDate> Dates { get; set; } = new();
    public Dictionary<string, int> Places { get; set; } = new();
    // Places for clubs from leagues in the background
    public int SideTeams { get; set; }
    // Id of the cup in which the losers go on, null = they are out
    public string? LosersTo { get; set; }
}

public class CupRoundRules
{
    public string Name { get; set; } = "";
    // Two dates = home and away
    public List<CupDate> Dates { get; set; } = new();
    public List<CupEntry> Entries { get; set; } = new();
    // Null = like the cup
    public bool? ExtraTime { get; set; }
    public bool Neutral { get; set; }
    public bool Seeded { get; set; }
    // First round after a league phase, the best teams of the table skip it
    public bool Playoff { get; set; }
}

/// <summary>The n-th weekday of a month. Different weeks never fall on the same day.</summary>
public class CupDate
{
    public int Month { get; set; }
    public int Week { get; set; }
    public string Day { get; set; } = nameof(DayOfWeek.Wednesday);

    /// <summary>year = year in which the season starts.</summary>
    public DateTime GetDate(int year) =>
        SeasonCalendar.GetNthDayOfMonth(Month >= 7 ? year : year + 1, Month, Week, Enum.Parse<DayOfWeek>(Day));
}

/// <summary>Teams of a league tier that join in a round, by their place in the last season.</summary>
public class CupEntry
{
    public int Tier { get; set; }
    public int From { get; set; } = 1;
    public int To { get; set; } = 99;
}
