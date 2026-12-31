using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Floodlight.Core.Models;

/// <summary>The numbers are stored in the database.</summary>
public enum TieKind
{
    Derby = 0,
    Rival = 1,
    // A big match without hate
    Special = 2,
    Friend = 3
}

/// <summary>
/// What two clubs are to each other. Only set by hand, never from the distance between the towns.
/// Older databases do not have the table.
/// </summary>
public class ClubTie
{
    public const string TableName = "ClubTies";
    public const string TableSql = "CREATE TABLE IF NOT EXISTS \"ClubTies\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_ClubTies\" PRIMARY KEY AUTOINCREMENT, " +
                                   "\"FirstId\" INTEGER NOT NULL, \"SecondId\" INTEGER NOT NULL, \"Kind\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL)";

    [Key]
    public int Id { get; set; }
    // Both are 0 in one row that only says: this database has its own list, even if nothing else is in it
    public int FirstId { get; set; }
    public int SecondId { get; set; }
    public TieKind Kind { get; set; }
    // Name of the match, may be empty
    public string Name { get; set; } = "";

    [NotMapped] public bool IsMark => FirstId == 0 && SecondId == 0;
    [NotMapped] public bool IsHeated => Kind is TieKind.Derby or TieKind.Rival;

    public bool Has(int teamId) => FirstId == teamId || SecondId == teamId;
    public int GetOther(int teamId) => FirstId == teamId ? SecondId : FirstId;
}

/// <summary>All pairs of a game world.</summary>
public class ClubTies
{
    private record KnownTie(string First, string Second, TieKind Kind = TieKind.Derby, string Name = "");

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Dictionary<(int, int), ClubTie> _pairs = new();

    public ClubTies(IEnumerable<ClubTie>? ties = null)
    {
        foreach (var tie in ties ?? []) if (!tie.IsMark) _pairs[GetKey(tie.FirstId, tie.SecondId)] = tie;
    }

    private static (int, int) GetKey(int first, int second) => first < second ? (first, second) : (second, first);

    public ClubTie? Get(Team first, Team second) => _pairs.GetValueOrDefault(GetKey(first.Id, second.Id));

    public List<ClubTie> GetAll(Team team) => _pairs.Values.Where(t => t.Has(team.Id)).OrderBy(t => t.Kind).ToList();

    /// <summary>The pairs from club_ties.json that are in this database. The clubs are found by words of their names.</summary>
    public static List<ClubTie> LoadKnown(string path, IEnumerable<Team> teams)
    {
        List<KnownTie> known;
        try
        {
            known = JsonSerializer.Deserialize<List<KnownTie>>(File.ReadAllText(path), Options) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
        var clubs = teams.Where(t => t.FirstTeamId == null).Select(t => (Team: t, Words: GetWords(t.Name))).Where(c => !c.Words.Overlaps(["ii", "b"])).ToList();
        int? Find(string names)
        {
            foreach (string name in names.Split('|'))
            {
                var words = GetWords(name);
                // Two clubs with these words: better none than the wrong one
                if (clubs.Where(c => words.IsSubsetOf(c.Words)).Take(2).ToList() is [var club]) return club.Team.Id;
            }
            return null;
        }
        var result = new List<ClubTie>();
        foreach (var tie in known)
            if (Find(tie.First) is { } first && Find(tie.Second) is { } second && first != second)
                result.Add(new ClubTie { FirstId = first, SecondId = second, Kind = tie.Kind, Name = tie.Name });
        return result;
    }

    private static HashSet<string> GetWords(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name.Normalize(NormalizationForm.FormD).ToLowerInvariant())
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) text.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    }
}
