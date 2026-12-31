using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Floodlight.Core.Services.World;

/// <summary>
/// The year in which a game with this database begins, always on July 1st. SQLite has a free number for such things in every file,
/// so it is also in copies and data sets. 0 = nobody has set it.
/// </summary>
public static class WorldYear
{
    public const int Usual = 2025;
    public const int First = 1950;
    public const int Last = 2100;

    public static DateTime GetStart(int year) => new(year, 7, 1);

    /// <summary>Usual for a database without a year.</summary>
    public static int Read(SqliteConnection connection) => Convert.ToInt32(Scalar(connection, "PRAGMA user_version")) is >= First and <= Last and var year ? year : Usual;

    public static int Read(string path)
    {
        using var connection = WorldLibrary.OpenReadOnly(path);
        return Read(connection);
    }

    /// <summary>Average age of the players at the start of this year.</summary>
    public static double GetAverageAge(string path, int year)
    {
        using var connection = WorldLibrary.OpenReadOnly(path);
        return Scalar(connection, $"SELECT AVG((julianday('{year}-07-01') - julianday(DateOfBirth)) / 365.25) FROM Players") is double age ? age : 0;
    }

    public static void Write(string path, int year)
    {
        using var connection = Open(path);
        Execute(connection, null, $"PRAGMA user_version = {year}");
    }

    /// <summary>Contracts always move with the start. The players only do if they shall keep their age.</summary>
    public static void Move(string path, int year, bool keepsAge)
    {
        if (year is < First or > Last) throw new ArgumentOutOfRangeException(nameof(year));
        using var connection = Open(path);
        int years = year - Read(connection);
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, $"UPDATE Players SET ContractValidUntil = ContractValidUntil + ({years}) WHERE ContractValidUntil > 0");
        if (keepsAge)
            Execute(connection, transaction, $"UPDATE Players SET DateOfBirth = strftime('%Y-%m-%d 00:00:00', DateOfBirth, '{years.ToString("+0;-0;+0", CultureInfo.InvariantCulture)} years') WHERE julianday(DateOfBirth) IS NOT NULL");
        Execute(connection, transaction, $"PRAGMA user_version = {year}");
        transaction.Commit();
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = connection.CreateCommand();
        (command.CommandText, command.Transaction) = (sql, transaction);
        command.ExecuteNonQuery();
    }
}
