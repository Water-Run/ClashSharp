using System;
using System.Globalization;
using ClashSharp.Service;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Tests SQLite schema creation for log storage.</summary>
/// <remarks>
/// Invariants: Tests use in-memory SQLite databases and do not mutate user data.
/// Thread safety: Each test owns its SQLite connection.
/// Side effects: Creates in-memory SQLite tables only.
/// </remarks>
public sealed class LogStorageSchemaTests
{
    [Fact]
    public void LegacyNodeHealth_MigratesOnceAndRemainsUnassigned()
    {
        using SqliteConnection connection = OpenInMemoryConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE NodeHealthStats (NodeName TEXT PRIMARY KEY, RegionCode TEXT, LatencyMilliseconds INTEGER, UpdatedAtUnixTime INTEGER);
            INSERT INTO NodeHealthStats VALUES ('Exit', 'HK', 42, 1710000000);
            """;
        command.ExecuteNonQuery();
        LogStorageSchema.EnsureCreated(connection);
        LogStorageSchema.EnsureCreated(connection);
        command.CommandText = "SELECT LatencyMilliseconds FROM NodeHealthStats WHERE ProfileId = '' AND NodeName = 'Exit';";
        Assert.Equal(42L, command.ExecuteScalar());
        command.CommandText = "INSERT INTO NodeHealthStats (ProfileId, NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime) VALUES ('profile', 'Exit', 'JP', 10, 1710000001);";
        Assert.Equal(1, command.ExecuteNonQuery());
    }

    [Fact]
    public void ExistingProfileHealthMigratesWithoutClaimingTheCurrentGeneration()
    {
        using SqliteConnection connection = OpenInMemoryConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE NodeHealthStats (ProfileId TEXT, NodeName TEXT, RegionCode TEXT, LatencyMilliseconds INTEGER,
                UpdatedAtUnixTime INTEGER, PRIMARY KEY (ProfileId, NodeName));
            INSERT INTO NodeHealthStats VALUES ('a', 'Exit', 'HK', 42, 1710000000);
            """;
        command.ExecuteNonQuery();
        LogStorageSchema.EnsureCreated(connection);
        LogStorageSchema.EnsureCreated(connection);
        command.CommandText = "SELECT LatencyMilliseconds FROM NodeHealthStats WHERE ProfileId='a' AND ConfigurationIdentity IS NULL;";
        Assert.Equal(42L, command.ExecuteScalar());
    }

    [Fact]
    public void FailedLateMigration_RollsBackAllSchemaEditsAndAllowsARetry()
    {
        using SqliteConnection connection = OpenInMemoryConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Logs (Id INTEGER PRIMARY KEY, CreatedAtUnixTime INTEGER, Level TEXT, Source TEXT, Message TEXT, Detail TEXT);
            INSERT INTO Logs VALUES (1, 1, 'Info', 'test', 'preserved', NULL);
            CREATE TABLE NodeHealthStats (NodeName TEXT PRIMARY KEY, LatencyMilliseconds INTEGER, UpdatedAtUnixTime INTEGER);
            INSERT INTO NodeHealthStats VALUES ('Exit', 39, 123);
            """;
        command.ExecuteNonQuery();

        Assert.Throws<SqliteException>(() => LogStorageSchema.EnsureCreated(connection));
        Assert.False(ColumnExists(connection, "Logs", "SessionEpoch"));
        Assert.False(TableExists(connection, "NodeHealthStatsLegacy"));
        Assert.False(TableExists(connection, "Connections"));
        command.CommandText = "SELECT Message FROM Logs WHERE Id=1;";
        Assert.Equal("preserved", command.ExecuteScalar());
        command.CommandText = "SELECT LatencyMilliseconds FROM NodeHealthStats WHERE NodeName='Exit';";
        Assert.Equal(39L, command.ExecuteScalar());

        command.CommandText = "ALTER TABLE NodeHealthStats ADD COLUMN RegionCode TEXT;";
        command.ExecuteNonQuery();
        LogStorageSchema.EnsureCreated(connection);
        Assert.True(ColumnExists(connection, "Logs", "SessionEpoch"));
        command.CommandText = "SELECT LatencyMilliseconds FROM NodeHealthStats WHERE ProfileId='' AND NodeName='Exit';";
        Assert.Equal(39L, command.ExecuteScalar());
    }

    /// <summary>Verifies schema creation creates every table used by log storage.</summary>
    [Fact]
    public void EnsureCreated_EmptyDatabase_CreatesExpectedTables()
    {
        using SqliteConnection connection = OpenInMemoryConnection();

        LogStorageSchema.EnsureCreated(connection);

        Assert.True(TableExists(connection, "Logs"));
        Assert.True(TableExists(connection, "Connections"));
        Assert.True(TableExists(connection, "TrafficSnapshots"));
        Assert.True(TableExists(connection, "ProfileTrafficStats"));
        Assert.True(TableExists(connection, "NodeTrafficStats"));
        Assert.True(TableExists(connection, "NodeHealthStats"));
        Assert.True(TableExists(connection, "RuleHitStats"));
    }

    /// <summary>
    /// Verifies every time-filtered history query seeks an index instead of scanning tables that grow with
    /// each sampling interval, including on databases created before the snapshot index existed.
    /// </summary>
    [Theory]
    [InlineData("SELECT COALESCE(SUM(UploadBytes + DownloadBytes), 0) FROM TrafficSnapshots WHERE CreatedAtUnixTime >= 1;")]
    [InlineData("SELECT COUNT(*) FROM TrafficSnapshots WHERE CreatedAtUnixTime < 1;")]
    [InlineData("DELETE FROM TrafficSnapshots WHERE CreatedAtUnixTime < 1;")]
    [InlineData("SELECT COUNT(*) FROM Connections WHERE CreatedAtUnixTime < 1;")]
    [InlineData("SELECT COUNT(*) FROM Logs WHERE CreatedAtUnixTime < 1;")]
    public void EnsureCreated_TimeFilteredHistoryQueriesUseAnIndex(string sql)
    {
        using SqliteConnection connection = OpenInMemoryConnection();
        using (SqliteCommand legacy = connection.CreateCommand())
        {
            legacy.CommandText = "CREATE TABLE TrafficSnapshots (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, UploadBytes INTEGER NOT NULL, DownloadBytes INTEGER NOT NULL);";
            legacy.ExecuteNonQuery();
        }

        LogStorageSchema.EnsureCreated(connection);

        using SqliteCommand plan = connection.CreateCommand();
        plan.CommandText = "EXPLAIN QUERY PLAN " + sql;
        using SqliteDataReader reader = plan.ExecuteReader();
        List<string> details = [];
        while (reader.Read()) { details.Add(reader.GetString(3)); }
        Assert.Contains(details, detail => detail.Contains("USING", StringComparison.Ordinal)
            && detail.Contains("INDEX IX_", StringComparison.Ordinal));
        Assert.DoesNotContain(details, detail => detail.StartsWith("SCAN ", StringComparison.Ordinal));
    }

    /// <summary>Verifies schema creation is idempotent on an already initialized database.</summary>
    [Fact]
    public void EnsureCreated_ExistingDatabase_IsIdempotent()
    {
        using SqliteConnection connection = OpenInMemoryConnection();

        LogStorageSchema.EnsureCreated(connection);
        LogStorageSchema.EnsureCreated(connection);

        Assert.True(ColumnExists(connection, "ProfileTrafficStats", "ConnectionCount"));
        Assert.True(ColumnExists(connection, "Logs", "SessionEpoch"));
    }

    [Fact]
    public void EnsureCreated_LegacyLogsKeepTheirRowsAndAcceptOldWritersWithoutASession()
    {
        using SqliteConnection connection = OpenInMemoryConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Logs (Id INTEGER PRIMARY KEY AUTOINCREMENT, CreatedAtUnixTime INTEGER NOT NULL, Level TEXT NOT NULL, Source TEXT NOT NULL, Message TEXT NOT NULL, Detail TEXT NULL); INSERT INTO Logs (CreatedAtUnixTime, Level, Source, Message) VALUES (1, 'Info', 'Legacy', 'preserved');";
        command.ExecuteNonQuery();

        LogStorageSchema.EnsureCreated(connection);
        LogStorageSchema.EnsureCreated(connection);

        command.CommandText = "SELECT Message FROM Logs WHERE Id = 1 AND SessionEpoch IS NULL;";
        Assert.Equal("preserved", command.ExecuteScalar());
        command.CommandText = "INSERT INTO Logs (CreatedAtUnixTime, Level, Source, Message) VALUES (2, 'Info', 'Legacy', 'old writer'); SELECT COUNT(*) FROM Logs WHERE SessionEpoch IS NULL;";
        Assert.Equal(2L, command.ExecuteScalar());
    }

    /// <summary>Verifies older profile traffic tables are migrated with the connection count column.</summary>
    [Fact]
    public void EnsureCreated_LegacyProfileTrafficTable_AddsConnectionCountColumn()
    {
        using SqliteConnection connection = OpenInMemoryConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE ProfileTrafficStats (
                ProfileId TEXT PRIMARY KEY,
                UploadBytes INTEGER NOT NULL DEFAULT 0,
                DownloadBytes INTEGER NOT NULL DEFAULT 0,
                UpdatedAtUnixTime INTEGER NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        LogStorageSchema.EnsureCreated(connection);

        Assert.True(ColumnExists(connection, "ProfileTrafficStats", "ConnectionCount"));
    }

    /// <summary>Opens an in-memory SQLite connection for one test.</summary>
    /// <returns>An open in-memory SQLite connection owned by the caller.</returns>
    private static SqliteConnection OpenInMemoryConnection()
    {
        SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    /// <summary>Returns whether a SQLite table exists.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="tableName">Table name to check. Must not be null.</param>
    /// <returns>True when the table exists.</returns>
    private static bool TableExists(SqliteConnection connection, string tableName)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(tableName);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", tableName);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Returns whether a SQLite table contains a column.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="tableName">Table name to inspect. Must not be null.</param>
    /// <param name="columnName">Column name to find. Must not be null.</param>
    /// <returns>True when the column exists.</returns>
    private static bool ColumnExists(SqliteConnection connection, string tableName, string columnName)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(tableName);
        ArgumentNullException.ThrowIfNull(columnName);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({tableName});";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(reader.GetString(1), columnName))
            {
                return true;
            }
        }

        return false;
    }
}
