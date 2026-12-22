using System;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

/// <summary>Creates and migrates the SQLite schema used by <see cref="LogStorageService"/>.</summary>
/// <remarks>
/// Invariants: Schema operations are idempotent and safe to run on every storage initialization.
/// Thread safety: Stateless methods are safe for concurrent calls when callers provide independent connections.
/// Side effects: Mutates the SQLite database attached to the supplied connection.
/// </remarks>
internal static class LogStorageSchema
{
    /// <summary>Ensures all log storage tables, indexes, and lightweight migrations exist.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> is null.</exception>
    public static void EnsureCreated(SqliteConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        ExecuteNonQuery(connection, "PRAGMA journal_mode=WAL;");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS Logs (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, Level TEXT NOT NULL, Source TEXT NOT NULL, Message TEXT NOT NULL, Detail TEXT NULL);");
        EnsureColumn(connection, "Logs", "SessionEpoch", "TEXT NULL");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS IX_Logs_CreatedAtUnixTime ON Logs (CreatedAtUnixTime);");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS IX_Logs_SessionEpoch_Id ON Logs (SessionEpoch, Id);");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS Connections (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, ProcessName TEXT NULL, Host TEXT NOT NULL, RuleName TEXT NULL, ProxyName TEXT NULL, UploadBytes INTEGER NOT NULL DEFAULT 0, DownloadBytes INTEGER NOT NULL DEFAULT 0);");
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS IX_Connections_CreatedAtUnixTime ON Connections (CreatedAtUnixTime);");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS TrafficSnapshots (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL);");
        // Recent-traffic tiles, trigger context and date cleanup filter snapshots by time; without this index each
        // of them scans the whole sampling history, which grows by one row per sampling interval.
        ExecuteNonQuery(connection, "CREATE INDEX IF NOT EXISTS IX_TrafficSnapshots_CreatedAtUnixTime ON TrafficSnapshots (CreatedAtUnixTime);");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS TrafficDetailGaps (Id INTEGER PRIMARY KEY CHECK (Id = 1), SampleCount INTEGER NOT NULL);");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS TrafficCounterState (Id INTEGER PRIMARY KEY CHECK (Id = 1), Epoch TEXT NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL);");
        EnsureColumn(connection, "TrafficCounterState", "ProfileIdentity", "TEXT NULL");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS TrafficConnectionCounters (ConnectionId TEXT NOT NULL, StartedAtTicks INTEGER NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL, PRIMARY KEY (ConnectionId, StartedAtTicks));");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS ProfileTrafficStats (ProfileId TEXT PRIMARY KEY, UploadBytes INTEGER NOT NULL DEFAULT 0, DownloadBytes INTEGER NOT NULL DEFAULT 0, ConnectionCount INTEGER NOT NULL DEFAULT 0, UpdatedAtUnixTime INTEGER NOT NULL);");
        EnsureColumn(connection, "ProfileTrafficStats", "ConnectionCount", "INTEGER NOT NULL DEFAULT 0");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS NodeTrafficStats (NodeName TEXT PRIMARY KEY, RegionCode TEXT NULL, UploadBytes INTEGER NOT NULL DEFAULT 0, DownloadBytes INTEGER NOT NULL DEFAULT 0, UpdatedAtUnixTime INTEGER NOT NULL);");
        EnsureScopedNodeHealth(connection);
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS RuleHitStats (RuleName TEXT PRIMARY KEY, HitCount INTEGER NOT NULL DEFAULT 0, UpdatedAtUnixTime INTEGER NOT NULL);");
        ExecuteNonQuery(connection, "CREATE TABLE IF NOT EXISTS ObservedRuleHits (ConfigurationIdentity TEXT NOT NULL, RuleKey TEXT NOT NULL, HitCount INTEGER NOT NULL, UpdatedAtUnixTime INTEGER NOT NULL, PRIMARY KEY (ConfigurationIdentity, RuleKey));");
    }

    // Old measurements have no reliable profile identity. Preserve them for retention and
    // export under an unassigned scope, never attribute them to the currently selected user profile.
    private static void EnsureScopedNodeHealth(SqliteConnection connection)
    {
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM pragma_table_info('NodeHealthStats') WHERE name='ProfileId';";
        bool hasProfile = (long)command.ExecuteScalar()! != 0;
        if (!hasProfile)
        {
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS NodeHealthStats (
                    NodeName TEXT PRIMARY KEY, RegionCode TEXT NULL, LatencyMilliseconds INTEGER NULL, UpdatedAtUnixTime INTEGER NOT NULL);
                ALTER TABLE NodeHealthStats RENAME TO NodeHealthStatsLegacy;
                CREATE TABLE NodeHealthStats (
                    ProfileId TEXT NOT NULL DEFAULT '', NodeName TEXT NOT NULL, RegionCode TEXT NULL,
                    LatencyMilliseconds INTEGER NULL, UpdatedAtUnixTime INTEGER NOT NULL, PRIMARY KEY (ProfileId, NodeName));
                INSERT INTO NodeHealthStats (NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime)
                    SELECT NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime FROM NodeHealthStatsLegacy;
                DROP TABLE NodeHealthStatsLegacy;
                """;
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>Executes a schema non-query SQL command.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="sql">SQL command text. Must not be null.</param>
    /// <returns>The number of rows affected by the command.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="sql"/> is null.</exception>
    private static int ExecuteNonQuery(SqliteConnection connection, string sql)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(sql);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteNonQuery();
    }

    /// <summary>Ensures an existing SQLite table contains a column added by newer schema versions.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="tableName">Trusted internal table name. Must not be null.</param>
    /// <param name="columnName">Trusted internal column name. Must not be null.</param>
    /// <param name="definition">Trusted internal column definition. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="tableName"/>, <paramref name="columnName"/>, or <paramref name="definition"/> is null.</exception>
    private static void EnsureColumn(SqliteConnection connection, string tableName, string columnName, string definition)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(tableName);
        ArgumentNullException.ThrowIfNull(columnName);
        ArgumentNullException.ThrowIfNull(definition);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({tableName});";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(reader.GetString(1), columnName))
            {
                return;
            }
        }

        ExecuteNonQuery(connection, $"ALTER TABLE {tableName} ADD COLUMN {columnName} {definition};");
    }
}
