using System.ComponentModel.DataAnnotations;

namespace Floodlight.Core.Models;

/// <summary>
/// A cup that the editor has changed in this database, with all its rules. It goes before cups.json.
/// Older databases do not have the table.
/// </summary>
public class CupChange
{
    public const string TableName = "CupChanges";
    public const string TableSql = "CREATE TABLE IF NOT EXISTS \"CupChanges\" (\"CupId\" TEXT NOT NULL CONSTRAINT \"PK_CupChanges\" PRIMARY KEY, \"Json\" TEXT NOT NULL)";

    [Key]
    public string CupId { get; set; } = "";
    public string Json { get; set; } = "";
}
