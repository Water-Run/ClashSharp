using ClashSharp.Model;
using ClashSharp.Service;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies raw connection history is bounded while every displayed statistic is retained.</summary>
public sealed partial class LogStorageServiceTests
{
    private static readonly DateTimeOffset RetentionNow = DateTimeOffset.FromUnixTimeSeconds(2_000_000_000);

    /// <summary>
    /// Verifies a retention pass removes only raw connection rows older than the window and leaves traffic
    /// snapshots, aggregates and logs untouched, however old they are.
    /// </summary>
    [Fact]
    public async Task PruneConnectionHistory_RemovesOnlyExpiredRawConnectionRows()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Retention", "initialize", null);
        long expired = (RetentionNow - LogStorageService.ConnectionHistoryRetention - TimeSpan.FromSeconds(1)).ToUnixTimeSeconds();
        long boundary = (RetentionNow - LogStorageService.ConnectionHistoryRetention).ToUnixTimeSeconds();
        InsertConnectionRows(database.Path, expired, 3, "expired.example");
        InsertConnectionRows(database.Path, boundary, 2, "boundary.example");
        InsertConnectionRows(database.Path, RetentionNow.ToUnixTimeSeconds(), 1, "recent.example");
        ExecuteSql(database.Path, $"""
            INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ({expired}, 10, 20);
            INSERT INTO NodeTrafficStats (NodeName, RegionCode, UploadBytes, DownloadBytes, UpdatedAtUnixTime) VALUES ('Node', 'HK', 10, 20, {expired});
            INSERT INTO ProfileTrafficStats (ProfileId, UploadBytes, DownloadBytes, ConnectionCount, UpdatedAtUnixTime) VALUES ('profile-a', 10, 20, 6, {expired});
            INSERT INTO RuleHitStats (RuleName, HitCount, UpdatedAtUnixTime) VALUES ('MATCH', 6, {expired});
            UPDATE Logs SET CreatedAtUnixTime = {expired};
            """);

        long deleted = storage.PruneConnectionHistory(RetentionNow);

        Assert.Equal(3, deleted);
        Assert.Equal(["boundary.example", "boundary.example", "recent.example"], ReadConnectionHosts(database.Path));
        TrafficStatisticsSummary summary = storage.GetTrafficStatisticsSummary();
        Assert.Equal(1, summary.SnapshotCount);
        Assert.Equal(10, summary.TotalUploadBytes);
        Assert.Equal(1, summary.NodeCount);
        Assert.Equal(1, summary.ProfileCount);
        Assert.Equal(1, summary.RuleCount);
        Assert.Equal(3, summary.ConnectionCount);
        Assert.Single(storage.GetLogs(10));
    }

    /// <summary>Verifies a backlog larger than one batch is removed completely across separate writer holds.</summary>
    [Fact]
    public async Task PruneConnectionHistory_RemovesABacklogLargerThanOneBatch()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Retention", "initialize", null);
        int backlog = (LogStorageService.ConnectionHistoryPruneBatch * 2) + 17;
        InsertConnectionRows(database.Path, 1_000_000_000, backlog, "old.example");
        InsertConnectionRows(database.Path, RetentionNow.ToUnixTimeSeconds(), 1, "recent.example");

        Assert.Equal(backlog, storage.PruneConnectionHistory(RetentionNow));
        Assert.Equal(backlog, storage.CaptureMetrics().PrunedConnectionRows);

        Assert.Equal(["recent.example"], ReadConnectionHosts(database.Path));
        Assert.Equal(0, storage.PruneConnectionHistory(RetentionNow));
    }

    /// <summary>Verifies passes are spaced by the prune interval within one repository lifetime.</summary>
    [Fact]
    public async Task PruneConnectionHistoryIfDue_RunsOncePerInterval()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Retention", "initialize", null);
        long expired = (RetentionNow - LogStorageService.ConnectionHistoryRetention).ToUnixTimeSeconds() - 1;
        InsertConnectionRows(database.Path, expired, 2, "first.example");

        Assert.Equal(2, storage.PruneConnectionHistoryIfDue(RetentionNow));

        InsertConnectionRows(database.Path, expired, 1, "second.example");
        DateTimeOffset beforeInterval = RetentionNow + LogStorageService.ConnectionHistoryPruneInterval - TimeSpan.FromSeconds(1);
        Assert.Equal(0, storage.PruneConnectionHistoryIfDue(beforeInterval));
        Assert.Equal(["second.example"], ReadConnectionHosts(database.Path));
        Assert.Equal(1, storage.PruneConnectionHistoryIfDue(RetentionNow + LogStorageService.ConnectionHistoryPruneInterval));
        Assert.Empty(ReadConnectionHosts(database.Path));
    }

    [Fact]
    public async Task FailedRetentionDoesNotFailCommittedSampleAndRetriesBeforeTheNormalInterval()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Retention", "initialize", null);
        InsertConnectionRows(database.Path, 1_000_000_000, 1, "expired.example");
        using SqliteConnection connection = new($"Data Source={database.Path};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "CREATE TRIGGER reject_cleanup BEFORE DELETE ON Connections BEGIN SELECT RAISE(ABORT, 'refused'); END;";
        command.ExecuteNonQuery();
        storage.AppendTrafficSnapshot(new MihomoTrafficSnapshot(Guid.NewGuid(), 100, 200, []));
        Assert.Equal(1, storage.GetTrafficStatisticsSummary().SnapshotCount);
        Assert.Single(ReadConnectionHosts(database.Path));
        command.CommandText = "DROP TRIGGER reject_cleanup;";
        command.ExecuteNonQuery();
        Assert.Equal(1, storage.PruneConnectionHistoryIfDue(DateTimeOffset.UtcNow.AddMinutes(2)));
    }

    /// <summary>Verifies the sampling write path runs the first retention pass of a lifetime itself.</summary>
    [Fact]
    public async Task AppendTrafficSnapshot_RunsTheFirstRetentionPassOfALifetime()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Retention", "initialize", null);
        long expired = (DateTimeOffset.UtcNow - LogStorageService.ConnectionHistoryRetention).ToUnixTimeSeconds() - 3600;
        InsertConnectionRows(database.Path, expired, 4, "expired.example");

        storage.AppendTrafficSnapshot(new MihomoTrafficSnapshot(Guid.NewGuid(), 100, 200, []));

        Assert.Empty(ReadConnectionHosts(database.Path));
        Assert.Equal(1, storage.GetTrafficStatisticsSummary().SnapshotCount);
    }

    /// <summary>Verifies a large reclaimed backlog is compacted, shrinking the database file.</summary>
    [Fact]
    public async Task PruneConnectionHistory_CompactsWhenTheReclaimedSpaceIsLarge()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Retention", "initialize", null);
        InsertConnectionRows(database.Path, 1_000_000_000, 160_000, new string('h', 480) + ".example");
        long before = new FileInfo(database.Path).Length;
        Assert.True(before > LogStorageService.ConnectionHistoryCompactionBytes, $"Seeded database is only {before} bytes.");

        Assert.Equal(160_000, storage.PruneConnectionHistory(RetentionNow));

        long after = new FileInfo(database.Path).Length;
        Assert.True(after < before / 4, $"Database stayed at {after} of {before} bytes after pruning.");
    }

    private static void InsertConnectionRows(string path, long createdAt, int count, string host)
    {
        using SqliteConnection connection = new($"Data Source={path};Pooling=False");
        connection.Open();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO Connections (CreatedAtUnixTime, ProcessName, Host, RuleName, ProxyName, UploadBytes, DownloadBytes) VALUES ($createdAt, 'app.exe', $host, 'MATCH', 'Node', 1, 2);";
        insert.Parameters.AddWithValue("$createdAt", createdAt);
        insert.Parameters.AddWithValue("$host", host);
        for (int index = 0; index < count; index++)
        {
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void ExecuteSql(string path, string sql)
    {
        using SqliteConnection connection = new($"Data Source={path};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string[] ReadConnectionHosts(string path)
    {
        using SqliteConnection connection = new($"Data Source={path};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Host FROM Connections ORDER BY CreatedAtUnixTime, Id;";
        using SqliteDataReader reader = command.ExecuteReader();
        List<string> hosts = [];
        while (reader.Read()) { hosts.Add(reader.GetString(0)); }
        return [.. hosts];
    }

}
