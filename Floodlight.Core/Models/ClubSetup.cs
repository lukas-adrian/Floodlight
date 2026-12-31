using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Floodlight.Core.Models;

/// <summary>
/// What the editor has changed for a club in this database: colours, stadium and board.
/// It goes before the files club_looks.json, club_stadiums.json and club_boards.json. Older databases do not have the table.
/// </summary>
public class ClubSetup
{
    public const string TableName = "ClubSetups";
    public const string TableSql = "CREATE TABLE IF NOT EXISTS \"ClubSetups\" (\"TeamId\" INTEGER NOT NULL CONSTRAINT \"PK_ClubSetups\" PRIMARY KEY, " +
                                   "\"LookJson\" TEXT NULL, \"StadiumJson\" TEXT NULL, \"Board\" REAL NULL)";

    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int TeamId { get; set; }
    public string? LookJson { get; set; }
    public string? StadiumJson { get; set; }
    // 0 = powder keg, 5 = loyal
    public double? Board { get; set; }

    private ClubLook? _look;
    private StadiumStart? _stadium;

    // The look is needed for every picture, so it is only read once. Set the whole object to change it
    [NotMapped]
    public ClubLook? Look
    {
        get => _look ??= Read<ClubLook>(LookJson);
        set => (_look, LookJson) = (value, value == null ? null : JsonSerializer.Serialize(value, Options));
    }

    [NotMapped]
    public StadiumStart? Stadium
    {
        get => _stadium ??= Read<StadiumStart>(StadiumJson);
        set => (_stadium, StadiumJson) = (value, value == null ? null : JsonSerializer.Serialize(value, Options));
    }

    public static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Options), Options)!;

    private static T? Read<T>(string? json) where T : class
    {
        if (json == null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            // Then the club gets the usual values
            return null;
        }
    }
}
