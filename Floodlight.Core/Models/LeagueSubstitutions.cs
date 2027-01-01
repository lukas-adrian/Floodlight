using System.ComponentModel.DataAnnotations;

namespace Floodlight.Core.Models;

/// <summary>
/// How often a team may substitute in this league. Leagues without an entry, all older databases and the cups use the usual numbers.
/// </summary>
public class LeagueSubstitutions
{
    public const string TableName = "LeagueSubstitutions";
    public const string TableSql = "CREATE TABLE IF NOT EXISTS \"LeagueSubstitutions\" (\"LeagueId\" INTEGER NOT NULL CONSTRAINT \"PK_LeagueSubstitutions\" PRIMARY KEY, " +
        "\"MaxSubstitutions\" INTEGER NOT NULL, \"MaxWindows\" INTEGER NOT NULL)";

    public const int UsualSubstitutions = 5;
    public const int UsualWindows = 3;

    [Key]
    [System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int LeagueId { get; set; }
    public int MaxSubstitutions { get; set; } = UsualSubstitutions;

    // Stops of the match in which a team may substitute, several players at once count once. 0 = no limit
    public int MaxWindows { get; set; } = UsualWindows;
}
