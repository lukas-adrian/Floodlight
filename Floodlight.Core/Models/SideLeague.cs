using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Floodlight.Core.Models;

/// <summary>
/// Marks a league that is only there in the background: a few clubs for the European cups, without matches,
/// table and transfers. Every league can be one, it only needs an entry here. See SideLeagueService.
/// </summary>
public class SideLeague
{
    public const string TableName = "SideLeagues";
    public const string TableSql = "CREATE TABLE IF NOT EXISTS \"SideLeagues\" (\"LeagueId\" INTEGER NOT NULL CONSTRAINT \"PK_SideLeagues\" PRIMARY KEY, \"Places\" INTEGER NOT NULL, \"Strength\" REAL NOT NULL)";

    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int LeagueId { get; set; }

    // So many clubs can play in the European cups every season
    public int Places { get; set; }

    // Usual average of the players, the clubs return to it after good and bad years
    public double Strength { get; set; }
}
