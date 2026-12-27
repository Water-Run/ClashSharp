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

        using SqliteCommand command = connection.CreateCommand();
        ExecuteNonQuery(command, "PRAGMA journal_mode=WAL;");
        // Take the writer reservation before inspecting columns. A failed migration rolls
        // back every schema edit, leaving the original data readable for the next attempt.
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);
        command.Transaction = transaction;
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS Logs (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, Level TEXT NOT NULL, Source TEXT NOT NULL, Message TEXT NOT NULL, Detail TEXT NULL);");
        EnsureColumn(command, "Logs", "SessionEpoch", "TEXT NULL");
        ExecuteNonQuery(command, "CREATE INDEX IF NOT EXISTS IX_Logs_CreatedAtUnixTime ON Logs (CreatedAtUnixTime);");
        ExecuteNonQuery(command, "CREATE INDEX IF NOT EXISTS IX_Logs_SessionEpoch_Id ON Logs (SessionEpoch, Id);");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS Connections (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, ProcessName TEXT NULL, Host TEXT NOT NULL, RuleName TEXT NULL, ProxyName TEXT NULL, UploadBytes INTEGER NOT NULL DEFAULT 0, DownloadBytes INTEGER NOT NULL DEFAULT 0);");
        ExecuteNonQuery(command, "CREATE INDEX IF NOT EXISTS IX_Connections_CreatedAtUnixTime ON Connections (CreatedAtUnixTime);");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS TrafficSnapshots (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL);");
        // Recent-traffic tiles, trigger context and date cleanup filter snapshots by time; without this index each
        // of them scans the whole sampling history, which grows by one row per sampling interval.
        ExecuteNonQuery(command, "CREATE INDEX IF NOT EXISTS IX_TrafficSnapshots_CreatedAtUnixTime ON TrafficSnapshots (CreatedAtUnixTime);");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS TrafficDetailGaps (Id INTEGER PRIMARY KEY CHECK (Id = 1), SampleCount INTEGER NOT NULL);");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS TrafficCounterState (Id INTEGER PRIMARY KEY CHECK (Id = 1), Epoch TEXT NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL);");
        EnsureColumn(command, "TrafficCounterState", "ProfileIdentity", "TEXT NULL");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS TrafficConnectionCounters (ConnectionId TEXT NOT NULL, StartedAtTicks INTEGER NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL, PRIMARY KEY (ConnectionId, StartedAtTicks));");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS ProfileTrafficStats (ProfileId TEXT PRIMARY KEY, UploadBytes INTEGER NOT NULL DEFAULT 0, DownloadBytes INTEGER NOT NULL DEFAULT 0, ConnectionCount INTEGER NOT NULL DEFAULT 0, UpdatedAtUnixTime INTEGER NOT NULL);");
        EnsureColumn(command, "ProfileTrafficStats", "ConnectionCount", "INTEGER NOT NULL DEFAULT 0");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS NodeTrafficStats (NodeName TEXT PRIMARY KEY, RegionCode TEXT NULL, UploadBytes INTEGER NOT NULL DEFAULT 0, DownloadBytes INTEGER NOT NULL DEFAULT 0, UpdatedAtUnixTime INTEGER NOT NULL);");
        EnsureScopedNodeHealth(command);
        // A pre-upgrade result remains in history but cannot describe the currently observed runtime.
        EnsureColumn(command, "NodeHealthStats", "ConfigurationIdentity", "TEXT NULL");
        // NULL is an older or ambiguous source. An empty name denotes a static node.
        EnsureColumn(command, "NodeHealthStats", "ProviderName", "TEXT NULL");
        EnsureColumn(command, "NodeHealthStats", "ProviderUpdatedAtTicks", "INTEGER NULL");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS RuleHitStats (RuleName TEXT PRIMARY KEY, HitCount INTEGER NOT NULL DEFAULT 0, UpdatedAtUnixTime INTEGER NOT NULL);");
        ExecuteNonQuery(command, "CREATE TABLE IF NOT EXISTS ObservedRuleHits (ConfigurationIdentity TEXT NOT NULL, RuleKey TEXT NOT NULL, HitCount INTEGER NOT NULL, UpdatedAtUnixTime INTEGER NOT NULL, PRIMARY KEY (ConfigurationIdentity, RuleKey));");
        transaction.Commit();
    }

    // Old measurements have no reliable profile identity. Keep them under the unassigned scope.
    private static void EnsureScopedNodeHealth(SqliteCommand command)
    {
        const string create = """
            CREATE TABLE IF NOT EXISTS NodeHealthStats (
                ProfileId TEXT NOT NULL DEFAULT '', NodeName TEXT NOT NULL, RegionCode TEXT NULL,
                LatencyMilliseconds INTEGER NULL, UpdatedAtUnixTime INTEGER NOT NULL, PRIMARY KEY (ProfileId, NodeName));
            """;
        ExecuteNonQuery(command, create);
        command.CommandText = "SELECT count(*) FROM pragma_table_info('NodeHealthStats') WHERE name='ProfileId' COLLATE NOCASE;";
        if ((long)command.ExecuteScalar()! != 0) { return; }

        ExecuteNonQuery(command, "ALTER TABLE NodeHealthStats RENAME TO NodeHealthStatsLegacy;");
        ExecuteNonQuery(command, create);
        ExecuteNonQuery(command, """
            INSERT INTO NodeHealthStats (NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime)
                SELECT NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime FROM NodeHealthStatsLegacy;
            DROP TABLE NodeHealthStatsLegacy;
            """);
    }

    private static void ExecuteNonQuery(SqliteCommand command, string sql)
    {
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>Only trusted schema constants are supplied for table names and column definitions.</summary>
    private static void EnsureColumn(SqliteCommand command, string tableName, string columnName, string definition)
    {
        command.CommandText = $"PRAGMA table_info({tableName});";
        using (SqliteDataReader reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (StringComparer.OrdinalIgnoreCase.Equals(reader.GetString(1), columnName)) { return; }
            }
        }

        ExecuteNonQuery(command, $"ALTER TABLE {tableName} ADD COLUMN {columnName} {definition};");
    }
}
