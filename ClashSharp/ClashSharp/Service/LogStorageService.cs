using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.Diagnostics;
using ClashSharp.Model;
using ClashSharp.Model.Rules;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

/// <summary>Previews the impact of deleting a filtered set of log records.</summary>
/// <param name="EntryCount">Number of log entries that match the cleanup filter.</param>
/// <param name="EstimatedSizeBytes">Estimated storage occupied by matching entries.</param>
public readonly record struct LogCleanupPreview(long EntryCount, long EstimatedSizeBytes);

/// <summary>Provides SQLite-backed persistence for logs, connection history, and traffic statistics.</summary>
/// <remarks>
/// Invariants: The database schema is created before public operations query or mutate records.
/// Thread safety: Writes, maintenance and export serialize through a private writer monitor. Reads
/// never take it: each read runs in its own deferred WAL transaction, so it sees one committed
/// snapshot across all of its statements and cannot wait behind compaction or a long write. A log
/// append waits briefly for the monitor and otherwise queues its entry (bounded, in order) for a
/// background drain, so callers on the UI thread do not wait for maintenance; queued entries become
/// readable once the monitor is free.
/// Side effects: Creates and mutates a local SQLite database under the application data directory.
/// </remarks>
public sealed partial class LogStorageService : ILogStorage, IAsyncDisposable
{
    private static readonly string[] DatabaseFileSuffixes = ["", "-wal", "-shm", "-journal"];
    private readonly RepositoryOperationLifetime _operations;
    private readonly object _disposalLock = new();
    private readonly string _connectionString;

    /// <summary>Connection string for paths that run concurrently with each other or with the writer.</summary>
    /// <remarks>
    /// Pooled connections are used only under the writer monitor. Concurrent first reads on a fresh pool were
    /// observed receiving a pooled connection another reader was still using ("cannot start a transaction
    /// within a transaction"), so reads and schema creation open their own unpooled connection.
    /// </remarks>
    private readonly string _unpooledConnectionString;
    private Task? _disposeTask;

    /// <summary>Writer monitor serializing this service's SQLite writes, maintenance and export; reads never take it.</summary>
    private readonly object _syncLock = new();

    /// <summary>Guards one-time schema creation for concurrent first readers and writers.</summary>
    /// <remarks>Acquired after <see cref="_syncLock"/> when both are held; it never acquires the writer monitor.</remarks>
    private readonly object _initializationLock = new();

    /// <summary>Absolute path to the SQLite database file cached for this service lifetime.</summary>
    private readonly string _databasePath;

    private readonly Func<string> _getActiveProfileId;
    // A fresh repository lifetime owns its diagnostic entries. Imported, legacy and concurrent
    // writers' rows must never become current diagnostics through coarse timestamp comparisons.
    private readonly string _logSessionEpoch = Guid.NewGuid().ToString("N");

    /// <summary>Maximum log entries held while the writer monitor is busy; a full queue applies backpressure instead of dropping entries.</summary>
    internal const int PendingLogCapacity = 4096;

    /// <summary>How long a log append waits for the writer monitor before deferring its entry.</summary>
    /// <remarks>Ordinary writes hold the monitor for milliseconds; only maintenance and export exceed this.</remarks>
    internal static readonly TimeSpan LogWriterWait = TimeSpan.FromMilliseconds(50);

    /// <summary>Guards <see cref="_pendingLogs"/>, <see cref="_pendingDrain"/> and <see cref="_pendingFailure"/>; never held across SQLite I/O.</summary>
    private readonly object _pendingGate = new();

    /// <summary>Accepted log entries awaiting the writer monitor, oldest first.</summary>
    /// <remarks>Only a holder of <see cref="_syncLock"/> removes entries, and only after their insert commits.</remarks>
    private readonly Queue<PendingLog> _pendingLogs = new();

    /// <summary>The single scheduled drain of <see cref="_pendingLogs"/>; it owns an operation lease until it finishes.</summary>
    private Task? _pendingDrain;

    /// <summary>The last failure of a background drain, which stops rescheduling until a writer succeeds.</summary>
    /// <remarks>The entries stay queued; the next synchronous writer or disposal retries them and receives any repeated failure.</remarks>
    private Exception? _pendingFailure;

    /// <summary>Tracks whether schema creation has completed for this service instance.</summary>
    /// <remarks>Read without a lock on the fast path; written only under <see cref="_initializationLock"/>.</remarks>
    private volatile bool _isInitialized;

    /// <summary>Initializes the storage service and computes the database path.</summary>
    internal LogStorageService(string databasePath, Func<string> getActiveProfileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        _databasePath = Path.GetFullPath(databasePath);
        _getActiveProfileId = getActiveProfileId ?? throw new ArgumentNullException(nameof(getActiveProfileId));
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();
        _unpooledConnectionString = new SqliteConnectionStringBuilder(_connectionString) { Pooling = false }.ToString();
        _operations = new RepositoryOperationLifetime(this);
    }

    /// <summary>Rejects new storage work, drains accepted operations, and releases this database's pooled handles.</summary>
    public ValueTask DisposeAsync()
    {
        lock (_disposalLock)
        {
            _disposeTask ??= DisposeCoreAsync();
            return new ValueTask(_disposeTask);
        }
    }

    private async Task DisposeCoreAsync()
    {
        // Scheduled drains hold operation leases, so retirement also waits for deferred log writes.
        await _operations.DisposeAsync().ConfigureAwait(false);
        try
        {
            // A failed drain, or a deferral that raced retirement, can leave accepted entries behind.
            bool pending;
            lock (_pendingGate) { pending = _pendingLogs.Count > 0; }
            if (pending)
            {
                lock (_syncLock) { WriteLogs(null); }
            }
        }
        finally
        {
            using SqliteConnection poolIdentity = new(_connectionString);
            SqliteConnection.ClearPool(poolIdentity);
        }
    }

    /// <summary>Gets the absolute SQLite database path used by this service.</summary>
    /// <value>Non-null absolute path under the application data directory.</value>
    public string DatabasePath => _databasePath;

    /// <summary>Returns storage size and primary record counts from the SQLite database.</summary>
    /// <returns>A <see cref="LogStorageSummary"/> snapshot for the current database state.</returns>
    public LogStorageSummary GetStorageSummary()
    {
        using IDisposable operation = _operations.Enter();
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            long logCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM Logs;");
            long connectionCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM Connections;");
            long databaseSize = LogStorageFootprint.CalculateBytes(_databasePath);

            return new LogStorageSummary(_databasePath, databaseSize, logCount, connectionCount);
        }
    }

    /// <summary>Returns long-term traffic statistics and aggregation row counts from SQLite.</summary>
    /// <returns>A <see cref="TrafficStatisticsSummary"/> snapshot for the current database state.</returns>
    public TrafficStatisticsSummary GetTrafficStatisticsSummary()
    {
        using IDisposable operation = _operations.Enter();
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            long totalUploadBytes = ExecuteScalarLong(connection, "SELECT COALESCE(SUM(UploadBytes), 0) FROM TrafficSnapshots;");
            long totalDownloadBytes = ExecuteScalarLong(connection, "SELECT COALESCE(SUM(DownloadBytes), 0) FROM TrafficSnapshots;");
            long connectionCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM Connections;");
            long snapshotCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM TrafficSnapshots;");
            long profileCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM ProfileTrafficStats;");
            long nodeCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM NodeTrafficStats;");
            long nodeHealthCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM NodeHealthStats;");
            long ruleCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM RuleHitStats;");

            return new TrafficStatisticsSummary(
                totalUploadBytes,
                totalDownloadBytes,
                connectionCount,
                snapshotCount,
                profileCount,
                nodeCount,
                nodeHealthCount,
                ruleCount,
                ExecuteScalarLong(connection, "SELECT COALESCE(SUM(SampleCount), 0) FROM TrafficDetailGaps;"));
        }
    }

    /// <summary>Returns combined upload and download bytes from traffic snapshots at or after <paramref name="cutoff"/>.</summary>
    /// <param name="cutoff">Inclusive lower bound for traffic snapshots.</param>
    /// <returns>Total recent traffic bytes.</returns>
    public long GetTrafficBytesSince(DateTimeOffset cutoff)
    {
        using IDisposable operation = _operations.Enter();
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT COALESCE(SUM(UploadBytes + DownloadBytes), 0) FROM TrafficSnapshots WHERE CreatedAtUnixTime >= $cutoff;";
            command.Parameters.AddWithValue("$cutoff", cutoff.ToUnixTimeSeconds());
            object? result = command.ExecuteScalar();
            return result is null || result == DBNull.Value ? 0 : Convert.ToInt64(result, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Returns traffic aggregation rows grouped by profile.</summary>
    /// <param name="limit">Maximum number of rows to return; must be greater than zero.</param>
    /// <returns>Profile traffic rows ordered by total traffic descending.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than or equal to zero.</exception>
    public IReadOnlyList<TrafficStatisticRow> GetProfileTrafficRows(int limit)
    {
        using IDisposable operation = _operations.Enter();
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be greater than zero.");
        }

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT ProfileId, UploadBytes, DownloadBytes, ConnectionCount, UpdatedAtUnixTime
                FROM ProfileTrafficStats
                ORDER BY (UploadBytes + DownloadBytes) DESC, UpdatedAtUnixTime DESC
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);
            return ReadTrafficStatisticRows(command);
        }
    }

    /// <summary>Returns traffic aggregation rows grouped by day.</summary>
    /// <param name="limit">Maximum number of rows to return; must be greater than zero.</param>
    /// <returns>Daily traffic rows ordered from newest to oldest.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than or equal to zero.</exception>
    public IReadOnlyList<TrafficStatisticRow> GetDailyTrafficRows(int limit)
    {
        using IDisposable operation = _operations.Enter();
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be greater than zero.");
        }

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            // Fast path: group only the samples of the last limit + 1 days, read through the time index. The
            // window may start mid-day, but only its oldest group can be partial, and this result is used only
            // when it holds more than limit groups, so that group is always the one LIMIT drops.
            using (SqliteCommand recent = connection.CreateCommand())
            {
                recent.CommandText = RecentDailyTrafficSql;
                recent.Parameters.AddWithValue("$windowSeconds", (limit + 1L) * 86_400);
                recent.Parameters.AddWithValue("$limit", limit + 1);
                IReadOnlyList<TrafficStatisticRow> rows = ReadTrafficStatisticRows(recent);
                if (rows.Count > limit)
                {
                    return [.. rows.Take(limit)];
                }
            }

            // Gaps left fewer days with samples in the window; the full grouping is the exact answer.
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT
                    strftime('%Y-%m-%d', CreatedAtUnixTime, 'unixepoch', 'localtime') AS DayLabel,
                    COALESCE(SUM(UploadBytes), 0) AS UploadBytes,
                    COALESCE(SUM(DownloadBytes), 0) AS DownloadBytes,
                    COUNT(*) AS SampleCount,
                    MAX(CreatedAtUnixTime) AS UpdatedAtUnixTime
                FROM TrafficSnapshots
                GROUP BY DayLabel
                ORDER BY UpdatedAtUnixTime DESC
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);
            return ReadTrafficStatisticRows(command);
        }
    }

    /// <summary>Groups snapshots no older than <c>$windowSeconds</c> before the newest sample by local day.</summary>
    internal const string RecentDailyTrafficSql = """
        SELECT
            strftime('%Y-%m-%d', CreatedAtUnixTime, 'unixepoch', 'localtime') AS DayLabel,
            COALESCE(SUM(UploadBytes), 0) AS UploadBytes,
            COALESCE(SUM(DownloadBytes), 0) AS DownloadBytes,
            COUNT(*) AS SampleCount,
            MAX(CreatedAtUnixTime) AS UpdatedAtUnixTime
        FROM TrafficSnapshots
        WHERE CreatedAtUnixTime >= (SELECT MAX(CreatedAtUnixTime) - $windowSeconds FROM TrafficSnapshots)
        GROUP BY DayLabel
        ORDER BY UpdatedAtUnixTime DESC
        LIMIT $limit;
        """;

    /// <summary>Returns traffic aggregation rows grouped by proxy node.</summary>
    /// <param name="limit">Maximum number of rows to return; must be greater than zero.</param>
    /// <returns>Node traffic rows ordered by total traffic descending.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than or equal to zero.</exception>
    public IReadOnlyList<TrafficStatisticRow> GetNodeTrafficRows(int limit)
    {
        using IDisposable operation = _operations.Enter();
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be greater than zero.");
        }

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT NodeName, UploadBytes, DownloadBytes, 0 AS SampleCount, UpdatedAtUnixTime
                FROM NodeTrafficStats
                ORDER BY (UploadBytes + DownloadBytes) DESC, UpdatedAtUnixTime DESC
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);
            return ReadTrafficStatisticRows(command);
        }
    }

    /// <summary>Upserts one node latency measurement into SQLite.</summary>
    /// <param name="nodeName">Node name. Must not be null or whitespace.</param>
    /// <param name="regionCode">Node region code. Must not be null.</param>
    /// <param name="latencyMilliseconds">Measured latency in milliseconds; null when the probe failed or was unavailable.</param>
    /// <exception cref="ArgumentNullException"><paramref name="nodeName"/> or <paramref name="regionCode"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="nodeName"/> is whitespace.</exception>
    public void UpsertNodeHealth(string nodeName, string regionCode, int? latencyMilliseconds)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(nodeName);
        ArgumentNullException.ThrowIfNull(regionCode);

        if (string.IsNullOrWhiteSpace(nodeName))
        {
            throw new ArgumentException("Node name must not be whitespace.", nameof(nodeName));
        }

        lock (_syncLock)
        {
            EnsureInitialized();

            long updatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using SqliteConnection connection = OpenConnection();
            ExecuteNonQuery(
                connection,
                null,
                """
                INSERT INTO NodeHealthStats (NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime)
                VALUES ($nodeName, $regionCode, $latency, $updatedAt)
                ON CONFLICT(NodeName) DO UPDATE SET
                    RegionCode = excluded.RegionCode,
                    LatencyMilliseconds = excluded.LatencyMilliseconds,
                    UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
                """,
                ("$nodeName", nodeName),
                ("$regionCode", regionCode),
                ("$latency", latencyMilliseconds.HasValue ? latencyMilliseconds.Value : DBNull.Value),
                ("$updatedAt", updatedAt));

            ExecuteNonQuery(
                connection,
                null,
                """
                INSERT INTO NodeTrafficStats (NodeName, RegionCode, UploadBytes, DownloadBytes, UpdatedAtUnixTime)
                VALUES ($nodeName, $regionCode, 0, 0, $updatedAt)
                ON CONFLICT(NodeName) DO UPDATE SET
                    RegionCode = excluded.RegionCode,
                    UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
                """,
                ("$nodeName", nodeName),
                ("$regionCode", regionCode),
                ("$updatedAt", updatedAt));
        }
    }

    /// <summary>Gets the latest measured latency for a proxy node.</summary>
    /// <param name="nodeName">Proxy node name. Must not be null.</param>
    /// <returns>Latency in milliseconds, or null when no latency is stored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="nodeName"/> is null.</exception>
    public int? GetNodeLatencyMilliseconds(string nodeName)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(nodeName);

        if (string.IsNullOrWhiteSpace(nodeName))
        {
            return null;
        }

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT LatencyMilliseconds
                FROM NodeHealthStats
                WHERE NodeName = $nodeName
                LIMIT 1;
                """;
            command.Parameters.AddWithValue("$nodeName", nodeName.Trim());
            object? result = command.ExecuteScalar();
            return result is null or DBNull ? null : Convert.ToInt32(result, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Ensures rule hit rows exist for the provided rules without changing existing counts.</summary>
    /// <param name="rules">Rule rows to register. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
    public void EnsureRuleHitRows(IEnumerable<RulePreview> rules)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(rules);

        lock (_syncLock)
        {
            EnsureInitialized();

            long updatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using SqliteConnection connection = OpenConnection();
            foreach (RulePreview rule in rules)
            {
                string ruleName = BuildRuleName(rule);
                if (string.IsNullOrWhiteSpace(ruleName))
                {
                    continue;
                }

                ExecuteNonQuery(
                    connection,
                    null,
                    """
                    INSERT INTO RuleHitStats (RuleName, HitCount, UpdatedAtUnixTime)
                    VALUES ($ruleName, 0, $updatedAt)
                    ON CONFLICT(RuleName) DO NOTHING;
                    """,
                    ("$ruleName", ruleName),
                    ("$updatedAt", updatedAt));
            }
        }
    }

    /// <summary>Increments one rule hit counter.</summary>
    /// <param name="ruleName">Rule key such as "DOMAIN-SUFFIX,example.com,PROXY". Must not be null or whitespace.</param>
    /// <param name="increment">Positive hit increment.</param>
    /// <exception cref="ArgumentNullException"><paramref name="ruleName"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="ruleName"/> is whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="increment"/> is less than or equal to zero.</exception>
    public void IncrementRuleHit(string ruleName, long increment = 1)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(ruleName);

        if (string.IsNullOrWhiteSpace(ruleName))
        {
            throw new ArgumentException("Rule name must not be whitespace.", nameof(ruleName));
        }

        if (increment <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(increment), "Increment must be greater than zero.");
        }

        lock (_syncLock)
        {
            EnsureInitialized();

            long updatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using SqliteConnection connection = OpenConnection();
            ExecuteNonQuery(
                connection,
                null,
                """
                INSERT INTO RuleHitStats (RuleName, HitCount, UpdatedAtUnixTime)
                VALUES ($ruleName, $increment, $updatedAt)
                ON CONFLICT(RuleName) DO UPDATE SET
                    HitCount = RuleHitStats.HitCount + excluded.HitCount,
                    UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
                """,
                ("$ruleName", ruleName.Trim()),
                ("$increment", increment),
                ("$updatedAt", updatedAt));
        }
    }

    /// <summary>Appends active mihomo connection rows and updates traffic aggregation tables.</summary>
    /// <param name="connections">Active connection rows to persist. Must not be null.</param>
    /// <returns>Number of connection rows inserted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connections"/> is null.</exception>
    public int AppendConnectionSnapshot(IEnumerable<ActiveConnection> connections)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(connections);

        IReadOnlyList<ActiveConnection> snapshot = connections as IReadOnlyList<ActiveConnection>
            ?? connections.ToList();
        string activeProfileId = GetActiveProfileId();

        lock (_syncLock)
        {
            EnsureInitialized();

            long createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long totalUploadBytes = 0;
            long totalDownloadBytes = 0;
            int insertedCount = 0;

            using SqliteConnection connection = OpenConnection();
            using SqliteTransaction transaction = connection.BeginTransaction();
            foreach (ActiveConnection activeConnection in snapshot)
            {
                totalUploadBytes += activeConnection.UploadBytes;
                totalDownloadBytes += activeConnection.DownloadBytes;
                insertedCount += ExecuteNonQuery(
                    connection,
                    transaction,
                    """
                    INSERT INTO Connections (CreatedAtUnixTime, ProcessName, Host, RuleName, ProxyName, UploadBytes, DownloadBytes)
                    VALUES ($createdAt, $processName, $host, $ruleName, $proxyName, $uploadBytes, $downloadBytes);
                    """,
                    ("$createdAt", createdAt),
                    ("$processName", activeConnection.ProcessName),
                    ("$host", activeConnection.Host),
                    ("$ruleName", activeConnection.RawRuleDisplay),
                    ("$proxyName", activeConnection.ProxyName),
                    ("$uploadBytes", activeConnection.UploadBytes),
                    ("$downloadBytes", activeConnection.DownloadBytes));

                UpsertNodeTraffic(connection, transaction, activeConnection.ProxyName, activeConnection.UploadBytes, activeConnection.DownloadBytes, createdAt);
                UpsertRuleHit(connection, transaction, activeConnection.RawRuleDisplay, 1, createdAt);
            }

            ExecuteNonQuery(
                connection,
                transaction,
                "INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ($createdAt, $uploadBytes, $downloadBytes);",
                ("$createdAt", createdAt),
                ("$uploadBytes", totalUploadBytes),
                ("$downloadBytes", totalDownloadBytes));
            UpsertProfileTraffic(
                connection,
                transaction,
                activeProfileId,
                totalUploadBytes,
                totalDownloadBytes,
                insertedCount,
                createdAt);
            transaction.Commit();

            return insertedCount;
        }
    }

    /// <summary>Returns all stored rule hit counts keyed by rule name.</summary>
    /// <returns>Dictionary of rule hit counts.</returns>
    public IReadOnlyDictionary<string, long> GetRuleHitCounts()
    {
        using IDisposable operation = _operations.Enter();
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT RuleName, HitCount FROM RuleHitStats;";

            Dictionary<string, long> hitCounts = new(StringComparer.Ordinal);
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                hitCounts[reader.GetString(0)] = reader.GetInt64(1);
            }

            return hitCounts;
        }
    }

    /// <summary>Writes one application log record to persistent SQLite storage.</summary>
    /// <param name="level">Log severity level. Must not be null or whitespace.</param>
    /// <param name="source">Log source component. Must not be null or whitespace.</param>
    /// <param name="message">Primary log message. Must not be null or whitespace.</param>
    /// <param name="detail">Optional detail text; may be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="level"/>, <paramref name="source"/>, or <paramref name="message"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="level"/>, <paramref name="source"/>, or <paramref name="message"/> is whitespace.</exception>
    public void AppendLog(string level, string source, string message, string? detail)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(level))
        {
            throw new ArgumentException("Log level must not be whitespace.", nameof(level));
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("Log source must not be whitespace.", nameof(source));
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("Log message must not be whitespace.", nameof(message));
        }

        // All producers, including runtime/HTTP errors, cross the same boundary before SQL persistence.
        string safeLevel = PersistedLogText.Normalize(level);
        string safeSource = PersistedLogText.Normalize(source);
        string safeMessage = PersistedLogText.Normalize(message);
        string safeDetail = PersistedLogText.Normalize(detail ?? string.Empty);

        PendingLog entry = new(DateTimeOffset.UtcNow.ToUnixTimeSeconds(), safeLevel, safeSource, safeMessage, safeDetail);
        bool draining;
        lock (_pendingGate) { draining = _pendingDrain is not null; }

        // A scheduled drain means maintenance held the monitor: take it only if it is free right now,
        // otherwise join the queue without waiting again. A free monitor keeps read-your-writes.
        bool entered = draining ? Monitor.TryEnter(_syncLock) : Monitor.TryEnter(_syncLock, LogWriterWait);
        if (!entered)
        {
            if (TryDeferLog(entry))
            {
                return;
            }

            // Full queue or retiring lifetime: wait like an ordinary writer rather than drop the entry.
            Monitor.Enter(_syncLock);
        }

        try
        {
            WriteLogs(entry);
        }
        finally
        {
            Monitor.Exit(_syncLock);
        }
    }

    /// <summary>Writes queued entries in order, then <paramref name="entry"/>, in one transaction.</summary>
    /// <param name="entry">The caller's entry, or null when only draining the queue.</param>
    /// <remarks>
    /// The caller holds <see cref="_syncLock"/>. Writing the queue first keeps a deferred entry ahead of
    /// every later synchronous one. Entries leave the queue only after the transaction commits, so a
    /// failure keeps them for the next writer and reaches this caller instead of being discarded.
    /// </remarks>
    private void WriteLogs(PendingLog? entry)
    {
        EnsureInitialized();
        PendingLog[] queued;
        lock (_pendingGate) { queued = [.. _pendingLogs]; }
        if (queued.Length == 0 && entry is null)
        {
            return;
        }

        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO Logs (CreatedAtUnixTime, Level, Source, Message, Detail, SessionEpoch) VALUES ($createdAt, $level, $source, $message, $detail, $session);";
        SqliteParameter createdAt = insert.Parameters.Add("$createdAt", SqliteType.Integer);
        SqliteParameter level = insert.Parameters.Add("$level", SqliteType.Text);
        SqliteParameter source = insert.Parameters.Add("$source", SqliteType.Text);
        SqliteParameter message = insert.Parameters.Add("$message", SqliteType.Text);
        SqliteParameter detail = insert.Parameters.Add("$detail", SqliteType.Text);
        insert.Parameters.AddWithValue("$session", _logSessionEpoch);
        void Insert(PendingLog log)
        {
            createdAt.Value = log.CreatedAtUnixTime;
            level.Value = log.Level;
            source.Value = log.Source;
            message.Value = log.Message;
            detail.Value = log.Detail;
            insert.ExecuteNonQuery();
        }

        foreach (PendingLog log in queued) { Insert(log); }
        if (entry is { } own) { Insert(own); }
        transaction.Commit();
        lock (_pendingGate)
        {
            for (int index = 0; index < queued.Length; index++) { _pendingLogs.Dequeue(); }
            if (queued.Length > 0) { _pendingFailure = null; }
        }
    }

    /// <summary>Queues an entry while the writer monitor is busy and ensures one drain owns writing it.</summary>
    /// <returns>False when the queue is full or the lifetime is retiring; the caller then writes synchronously.</returns>
    private bool TryDeferLog(PendingLog entry)
    {
        lock (_pendingGate)
        {
            if (_pendingLogs.Count >= PendingLogCapacity)
            {
                return false;
            }

            if (_pendingDrain is null && !TryScheduleDrain())
            {
                return false;
            }

            _pendingLogs.Enqueue(entry);
            Interlocked.Increment(ref _deferredLogEntries);
            return true;
        }
    }

    /// <summary>Starts the background drain under an operation lease; the caller holds <see cref="_pendingGate"/>.</summary>
    /// <returns>False when retirement has begun and no new lease is available.</returns>
    private bool TryScheduleDrain()
    {
        IDisposable lease;
        try
        {
            lease = _operations.Enter();
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        // Owned through the lease (disposal waits for it) and published as the single active drain.
        Task drain = Task.Run(() => DrainPendingLogs(lease));
        _pendingDrain = drain;
        return true;
    }

    /// <summary>Waits for the writer monitor off the caller's thread and writes every queued entry.</summary>
    /// <param name="lease">Operation lease that keeps disposal waiting until this drain finishes.</param>
    private void DrainPendingLogs(IDisposable lease)
    {
        using (lease)
        {
            try
            {
                lock (_syncLock) { WriteLogs(null); }
            }
            catch (Exception failure) when (failure is SqliteException or IOException or UnauthorizedAccessException
                or InvalidOperationException)
            {
                // No caller is waiting. Keep the entries; the next synchronous writer retries and
                // receives any repeated failure, and disposal makes a final attempt that propagates.
                lock (_pendingGate) { _pendingFailure = failure; }
            }
            finally
            {
                lock (_pendingGate)
                {
                    _pendingDrain = null;
                    // An entry queued after this drain's write but before this point still needs an owner.
                    // If retirement has begun no lease is available; disposal then writes the remainder itself.
                    if (_pendingLogs.Count > 0 && _pendingFailure is null && !TryScheduleDrain())
                    {
                        _pendingDrain = null;
                    }
                }
            }
        }
    }

    /// <summary>Counters describing log storage maintenance and deferred writes in one repository lifetime.</summary>
    /// <param name="PendingLogEntries">Accepted log entries still waiting for the writer monitor.</param>
    /// <param name="DeferredLogEntries">Log entries queued because maintenance held the writer monitor.</param>
    /// <param name="SizeCleanupCompactions">Compactions run by size cleanup.</param>
    /// <param name="PrunedConnectionRows">Raw connection rows removed by the retention window.</param>
    internal readonly record struct LogStorageMetrics(
        int PendingLogEntries, long DeferredLogEntries, long SizeCleanupCompactions, long PrunedConnectionRows);

    /// <summary>One normalized log entry captured when it was appended.</summary>
    private readonly record struct PendingLog(long CreatedAtUnixTime, string Level, string Source, string Message, string Detail);

    /// <summary>Returns the newest log records up to <paramref name="limit"/>.</summary>
    /// <param name="limit">Maximum number of records to return; must be greater than zero.</param>
    /// <returns>A read-only list of newest log records ordered from newest to oldest.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than or equal to zero.</exception>
    public IReadOnlyList<LogRecord> GetRecentLogs(int limit)
    {
        using IDisposable operation = _operations.Enter();
        return GetRecentLogs(limit, source: null);
    }

    /// <summary>Returns the newest log records for one source up to <paramref name="limit"/>.</summary>
    /// <param name="source">Log source to filter by. Must not be null or whitespace.</param>
    /// <param name="limit">Maximum number of records to return; must be greater than zero.</param>
    /// <returns>A read-only list of newest log records ordered from newest to oldest.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> is whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than or equal to zero.</exception>
    public IReadOnlyList<LogRecord> GetRecentLogs(string source, int limit)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        return GetRecentLogs(limit, source.Trim());
    }

    /// <summary>Returns newest log records matching optional visible-field filters.</summary>
    /// <param name="limit">Maximum number of records to return; must be greater than zero.</param>
    /// <param name="source">Optional exact log source/category filter.</param>
    /// <param name="level">Optional exact log level filter.</param>
    /// <param name="searchText">Optional text searched across level, source, message, and detail.</param>
    /// <returns>Matching log records ordered from newest to oldest.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is less than or equal to zero.</exception>
    public IReadOnlyList<LogRecord> GetLogs(int limit, string? source = null, string? level = null, string? searchText = null)
    {
        using IDisposable operation = _operations.Enter();
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be greater than zero.");
        }

        string? normalizedSource = NormalizeOptionalFilter(source);
        string? normalizedLevel = NormalizeOptionalFilter(level);
        string? normalizedSearchText = NormalizeOptionalFilter(searchText);

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            List<string> predicates = [];

            if (normalizedSource is not null)
            {
                predicates.Add("Source = $source");
                command.Parameters.AddWithValue("$source", normalizedSource);
            }

            if (normalizedLevel is not null)
            {
                predicates.Add("Level = $level");
                command.Parameters.AddWithValue("$level", normalizedLevel);
            }

            if (normalizedSearchText is not null)
            {
                predicates.Add("(Level LIKE $search ESCAPE '\\' OR Source LIKE $search ESCAPE '\\' OR Message LIKE $search ESCAPE '\\' OR Detail LIKE $search ESCAPE '\\')");
                command.Parameters.AddWithValue("$search", $"%{EscapeLikePattern(normalizedSearchText)}%");
            }

            string whereClause = predicates.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", predicates);
            command.CommandText = "SELECT CreatedAtUnixTime, Level, Source, Message, Detail FROM Logs" + whereClause + " ORDER BY CreatedAtUnixTime DESC, Id DESC LIMIT $limit;";
            command.Parameters.AddWithValue("$limit", limit);

            return ReadLogRecords(command);
        }
    }

    /// <summary>Returns a cleanup preview for logs matching optional level and source filters.</summary>
    public LogCleanupPreview PreviewLogCleanup(string? level = null, string? source = null)
    {
        using IDisposable operation = _operations.Enter();
        string? normalizedLevel = NormalizeOptionalFilter(level);
        string? normalizedSource = NormalizeOptionalFilter(source);

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            long matchingCount = CountLogs(connection, normalizedLevel, normalizedSource);
            long totalLogCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM Logs;");
            long databaseSize = LogStorageFootprint.CalculateBytes(_databasePath);
            long estimatedSize = totalLogCount <= 0
                ? 0
                : Math.Max(1, (long)Math.Round(databaseSize * (matchingCount / (double)totalLogCount)));

            return new LogCleanupPreview(matchingCount, matchingCount == 0 ? 0 : estimatedSize);
        }
    }

    /// <summary>Deletes logs matching optional level and source filters and compacts the database.</summary>
    public long CleanupLogs(string? level = null, string? source = null)
    {
        using IDisposable operation = _operations.Enter();
        string? normalizedLevel = NormalizeOptionalFilter(level);
        string? normalizedSource = NormalizeOptionalFilter(source);

        lock (_syncLock)
        {
            EnsureInitialized();

            using SqliteConnection connection = OpenConnection();
            using SqliteCommand command = connection.CreateCommand();
            List<string> predicates = AddLogFilterPredicates(command, normalizedLevel, normalizedSource);
            command.CommandText = "DELETE FROM Logs" + (predicates.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", predicates)) + ";";
            long deleted = command.ExecuteNonQuery();
            LogStorageMaintenance.Vacuum(connection);
            return deleted;
        }
    }

    /// <summary>Returns all distinct log sources/categories ordered for filter display.</summary>
    /// <returns>Distinct source names; never null.</returns>
    public IReadOnlyList<string> GetLogSources()
    {
        using IDisposable operation = _operations.Enter();
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT DISTINCT Source FROM Logs ORDER BY Source COLLATE NOCASE ASC;";

            List<string> sources = [];
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!reader.IsDBNull(0))
                {
                    sources.Add(reader.GetString(0));
                }
            }

            return sources;
        }
    }

    /// <summary>Exports the current SQLite database to a consistent standalone snapshot.</summary>
    /// <param name="destinationPath">Destination SQLite file path. Must not be null or whitespace.</param>
    /// <exception cref="ArgumentException"><paramref name="destinationPath"/> is null, empty, or points to the live database.</exception>
    public void ExportDatabase(string destinationPath)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        string fullDestinationPath = Path.GetFullPath(destinationPath);
        if (DatabaseFileSuffixes.Any(suffix =>
            StringComparer.OrdinalIgnoreCase.Equals(fullDestinationPath, _databasePath + suffix)))
        {
            throw new ArgumentException("Export destination must be different from the live database and its recovery files.", nameof(destinationPath));
        }

        string? destinationDirectory = Path.GetDirectoryName(fullDestinationPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        lock (_syncLock)
        {
            EnsureInitialized();
            EnsureExportDestinationHasNoRecoveryFiles(fullDestinationPath);
            string stagingPath = fullDestinationPath + ".staging." + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream reservation = new(stagingPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                using (SqliteConnection sourceConnection = OpenConnection())
                using (SqliteConnection destinationConnection = new(new SqliteConnectionStringBuilder
                {
                    DataSource = stagingPath,
                    Mode = SqliteOpenMode.ReadWrite,
                    Pooling = false,
                }.ToString()))
                {
                    destinationConnection.Open();
                    sourceConnection.BackupDatabase(destinationConnection);
                    using SqliteCommand verify = destinationConnection.CreateCommand();
                    verify.CommandText = "PRAGMA journal_mode=DELETE;";
                    if (!string.Equals(verify.ExecuteScalar() as string, "delete", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException("The exported database could not be made self-contained.");
                    }
                    verify.CommandText = "PRAGMA quick_check;";
                    if (!string.Equals(verify.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("The exported database failed its integrity check.");
                    }
                }

                // Keep the prior backup intact until a complete, closed snapshot can be published.
                bool replaceExisting = File.Exists(fullDestinationPath);
                EnsureExportDestinationHasNoRecoveryFiles(fullDestinationPath);
                File.Move(stagingPath, fullDestinationPath, overwrite: replaceExisting);
            }
            finally
            {
                File.Delete(stagingPath);
                File.Delete(stagingPath + "-wal");
                File.Delete(stagingPath + "-shm");
                File.Delete(stagingPath + "-journal");
            }
        }
    }

    private IReadOnlyList<LogRecord> GetRecentLogs(int limit, string? source)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be greater than zero.");
        }

        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = string.IsNullOrWhiteSpace(source)
                ? "SELECT CreatedAtUnixTime, Level, Source, Message, Detail FROM Logs ORDER BY CreatedAtUnixTime DESC, Id DESC LIMIT $limit;"
                : "SELECT CreatedAtUnixTime, Level, Source, Message, Detail FROM Logs WHERE Source = $source ORDER BY CreatedAtUnixTime DESC, Id DESC LIMIT $limit;";
            command.Parameters.AddWithValue("$limit", limit);
            if (!string.IsNullOrWhiteSpace(source))
            {
                command.Parameters.AddWithValue("$source", source);
            }

            return ReadLogRecords(command);
        }
    }

    /// <summary>Reads log records from a command selecting CreatedAt, Level, Source, Message, and Detail.</summary>
    /// <param name="command">Prepared command. Must not be null.</param>
    /// <returns>Read-only log record list.</returns>
    private static IReadOnlyList<LogRecord> ReadLogRecords(SqliteCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        using SqliteDataReader reader = command.ExecuteReader();
        List<LogRecord> records = [];
        while (reader.Read())
        {
            records.Add(new LogRecord(
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? string.Empty : reader.GetString(4)));
        }

        return records;
    }

    private static string? NormalizeOptionalFilter(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static long CountLogs(SqliteConnection connection, string? level, string? source)
    {
        using SqliteCommand command = connection.CreateCommand();
        List<string> predicates = AddLogFilterPredicates(command, level, source);
        command.CommandText = "SELECT COUNT(*) FROM Logs" + (predicates.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", predicates)) + ";";
        object? result = command.ExecuteScalar();
        return result is null || result == DBNull.Value ? 0 : Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    private static List<string> AddLogFilterPredicates(SqliteCommand command, string? level, string? source)
    {
        List<string> predicates = [];
        if (level is not null)
        {
            predicates.Add("Level = $level");
            command.Parameters.AddWithValue("$level", level);
        }

        if (source is not null)
        {
            predicates.Add("Source = $source");
            command.Parameters.AddWithValue("$source", source);
        }

        return predicates;
    }

    private static string EscapeLikePattern(string value)
    {
        return value.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
    }

    private static void EnsureExportDestinationHasNoRecoveryFiles(string databasePath)
    {
        if (File.Exists(databasePath + "-wal") || File.Exists(databasePath + "-shm")
            || File.Exists(databasePath + "-journal"))
        {
            throw new IOException("The export destination has SQLite recovery files and cannot be replaced.");
        }
    }

    /// <summary>Deletes records older than <paramref name="cutoff"/> and compacts the database.</summary>
    /// <param name="cutoff">Exclusive upper bound for records to delete; must be a valid timestamp.</param>
    public void CleanupBefore(DateTimeOffset cutoff)
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            EnsureInitialized();

            using SqliteConnection connection = OpenConnection();
            using SqliteTransaction transaction = connection.BeginTransaction();
            long cutoffUnixTime = cutoff.ToUnixTimeSeconds();

            ExecuteNonQuery(connection, transaction, "DELETE FROM Logs WHERE CreatedAtUnixTime < $cutoff;", ("$cutoff", cutoffUnixTime));
            ExecuteNonQuery(connection, transaction, "DELETE FROM Connections WHERE CreatedAtUnixTime < $cutoff;", ("$cutoff", cutoffUnixTime));
            ExecuteNonQuery(connection, transaction, "DELETE FROM TrafficSnapshots WHERE CreatedAtUnixTime < $cutoff;", ("$cutoff", cutoffUnixTime));
            ExecuteNonQuery(connection, transaction, "DELETE FROM RuleHitStats WHERE UpdatedAtUnixTime < $cutoff;", ("$cutoff", cutoffUnixTime));
            ExecuteNonQuery(connection, transaction, "DELETE FROM ObservedRuleHits WHERE UpdatedAtUnixTime < $cutoff;", ("$cutoff", cutoffUnixTime));
            ExecuteNonQuery(connection, transaction, "DELETE FROM NodeHealthStats WHERE UpdatedAtUnixTime < $cutoff;", ("$cutoff", cutoffUnixTime));
            transaction.Commit();
            LogStorageMaintenance.Vacuum(connection);
        }
    }

    /// <summary>Deletes old records until the database is below <paramref name="targetSizeBytes"/> when possible.</summary>
    /// <param name="targetSizeBytes">Desired maximum database size in bytes; must be zero or greater.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetSizeBytes"/> is negative.</exception>
    public void CleanupToSize(long targetSizeBytes)
    {
        using IDisposable operation = _operations.Enter();
        if (targetSizeBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetSizeBytes), "Target size must be zero or greater.");
        }

        lock (_syncLock)
        {
            EnsureInitialized();
            if (LogStorageFootprint.CalculateBytes(_databasePath) <= targetSizeBytes)
            {
                return;
            }

            // Free pages and WAL content may account for the entire excess; reclaim them before deleting history.
            using SqliteConnection connection = OpenConnection();
            CompactForSizeCleanup(connection);
            if (LogStorageFootprint.CalculateBytes(_databasePath) <= targetSizeBytes)
            {
                return;
            }
        }

        DeleteOldestHistoryUntilEstimatedSize(targetSizeBytes);

        lock (_syncLock)
        {
            using SqliteConnection connection = OpenConnection();
            CompactForSizeCleanup(connection);
            long currentSize = LogStorageFootprint.CalculateBytes(_databasePath);
            // The estimate bounds the compacted size from above, so this exact loop normally does nothing; it
            // keeps the result guaranteed if a compaction ever lands above the estimate.
            while (currentSize > targetSizeBytes)
            {
                long rowCount = CountHistoryRows(connection);
                if (rowCount == 0)
                {
                    break;
                }

                // Estimate from the current excess, limiting each pass to 10% of remaining history and 5,000 rows.
                // Recheck actual compacted bytes after every batch because record sizes need not be uniform.
                double estimatedRows = Math.Ceiling(rowCount * ((double)(currentSize - targetSizeBytes) / currentSize));
                int batchSize = (int)Math.Clamp(Math.Min(estimatedRows, Math.Ceiling(rowCount / 10d)), 1, 5000);
                if (LogStorageMaintenance.DeleteOldestHistoryBatch(connection, batchSize) == 0)
                {
                    break;
                }

                CompactForSizeCleanup(connection);
                currentSize = LogStorageFootprint.CalculateBytes(_databasePath);
            }
        }
    }

    /// <summary>Deletes the oldest history against a compaction-free size estimate, one writer hold per batch.</summary>
    /// <param name="targetSizeBytes">Footprint the following compaction must reach.</param>
    /// <remarks>
    /// Live pages (<c>page_count - freelist_count</c>) bound the compacted database from above, and deleting the
    /// oldest rows frees mostly whole pages, so stopping at the estimate removes at most a few rows more than
    /// necessary while needing no compaction per batch. Batch sizes divide the excess by the average bytes per
    /// history row; that average also carries index and aggregate pages, which keeps each batch conservative.
    /// Releasing the monitor between batches lets sampling and log writes continue during a long cleanup.
    /// </remarks>
    private void DeleteOldestHistoryUntilEstimatedSize(long targetSizeBytes)
    {
        long remainingRows;
        lock (_syncLock)
        {
            using SqliteConnection connection = OpenConnection();
            remainingRows = CountHistoryRows(connection);
        }

        while (remainingRows > 0)
        {
            lock (_syncLock)
            {
                using SqliteConnection connection = OpenConnection();
                long pageSize = ExecuteScalarLong(connection, "PRAGMA page_size;");
                long liveBytes = (ExecuteScalarLong(connection, "PRAGMA page_count;")
                    - ExecuteScalarLong(connection, "PRAGMA freelist_count;")) * pageSize;
                string sharedMemoryPath = _databasePath + "-shm";
                long estimate = liveBytes + (File.Exists(sharedMemoryPath) ? new FileInfo(sharedMemoryPath).Length : 0);
                if (estimate <= targetSizeBytes)
                {
                    return;
                }

                double bytesPerRow = Math.Max(1d, (double)liveBytes / remainingRows);
                int batchSize = (int)Math.Clamp(Math.Ceiling((estimate - targetSizeBytes) / bytesPerRow), 1, 5000);
                int deleted = LogStorageMaintenance.DeleteOldestHistoryBatch(connection, batchSize);
                if (deleted == 0)
                {
                    return;
                }

                remainingRows -= deleted;
            }
        }
    }

    private static long CountHistoryRows(SqliteConnection connection) => ExecuteScalarLong(connection,
        "SELECT (SELECT COUNT(*) FROM Logs) + (SELECT COUNT(*) FROM Connections) + (SELECT COUNT(*) FROM TrafficSnapshots);");

    /// <summary>Captures maintenance and deferred-write counters for diagnostics.</summary>
    /// <returns>Counters for this repository lifetime; they contain no log content.</returns>
    internal LogStorageMetrics CaptureMetrics()
    {
        int pending;
        lock (_pendingGate) { pending = _pendingLogs.Count; }
        return new(pending, Interlocked.Read(ref _deferredLogEntries), Interlocked.Read(ref _sizeCleanupCompactions),
            Interlocked.Read(ref _prunedConnectionRows));
    }

    private long _deferredLogEntries;

    /// <summary>Gets how many compactions size cleanup has run in this repository lifetime.</summary>
    /// <remarks>A cleanup normally compacts twice, before and after deleting; a per-batch compaction rewrote the whole database each time.</remarks>
    internal long SizeCleanupCompactionCount => Interlocked.Read(ref _sizeCleanupCompactions);

    private long _sizeCleanupCompactions;

    private void CompactForSizeCleanup(SqliteConnection connection)
    {
        Interlocked.Increment(ref _sizeCleanupCompactions);
        if (!LogStorageMaintenance.TryVacuumForSizeCleanup(connection))
        {
            throw new IOException("Log storage is in use and cannot be compacted. Close other database readers and retry.");
        }
    }

    /// <summary>Keeps the newest <paramref name="maxLogCount"/> log records and compacts the database.</summary>
    /// <param name="maxLogCount">Maximum number of log records to keep; must be zero or greater.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLogCount"/> is negative.</exception>
    public void CleanupToLogCount(long maxLogCount)
    {
        using IDisposable operation = _operations.Enter();
        if (maxLogCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLogCount), "Maximum log count must be zero or greater.");
        }

        lock (_syncLock)
        {
            EnsureInitialized();

            using SqliteConnection connection = OpenConnection();
            ExecuteNonQuery(
                connection,
                null,
                "DELETE FROM Logs WHERE Id NOT IN (SELECT Id FROM Logs ORDER BY CreatedAtUnixTime DESC, Id DESC LIMIT $count);",
                ("$count", maxLogCount));
            LogStorageMaintenance.Vacuum(connection);
        }
    }

    /// <summary>Deletes all persistent log, connection, traffic, and rule-hit records and compacts the database.</summary>
    /// <remarks>Retains only live counter baselines so the next sample cannot restore already cleared history.</remarks>
    public void ClearAll()
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            EnsureInitialized();

            using SqliteConnection connection = OpenConnection();
            using SqliteTransaction transaction = connection.BeginTransaction();
            ExecuteNonQuery(connection, transaction, "DELETE FROM Logs;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM Connections;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM TrafficSnapshots;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM TrafficDetailGaps;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM ProfileTrafficStats;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM NodeTrafficStats;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM NodeHealthStats;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM RuleHitStats;");
            ExecuteNonQuery(connection, transaction, "DELETE FROM ObservedRuleHits;");
            transaction.Commit();
            LogStorageMaintenance.Vacuum(connection);
        }
    }

    /// <summary>Forgets schema initialization after the database file has been deleted externally.</summary>
    internal void ResetAfterDataDeletion()
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            lock (_initializationLock)
            {
                _isInitialized = false;
            }

            // Entries accepted before the deletion belong to the deleted database; writing them into
            // the recreated file would restore history the user removed.
            lock (_pendingGate)
            {
                _pendingLogs.Clear();
                _pendingFailure = null;
            }
        }
    }

    /// <summary>Ensures the SQLite database schema exists before any data operation runs.</summary>
    /// <remarks>Safe for concurrent readers and writers; the schema is created at most once per reset.</remarks>
    private void EnsureInitialized()
    {
        if (_isInitialized)
        {
            return;
        }

        lock (_initializationLock)
        {
            if (_isInitialized)
            {
                return;
            }

            EnsureDatabaseDirectoryExists();
            using SqliteConnection connection = OpenUnpooledConnection();
            LogStorageSchema.EnsureCreated(connection);
            _isInitialized = true;
        }
    }

    /// <summary>Opens one pooled connection inside a deferred read transaction without taking the writer monitor.</summary>
    /// <returns>A snapshot owning its connection; dispose it to end the transaction and return the connection.</returns>
    private ReadSnapshot OpenReadSnapshot()
    {
        EnsureInitialized();
        SqliteConnection connection = OpenUnpooledConnection();
        try
        {
            return new ReadSnapshot(connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Owns one connection and its deferred read transaction for a single read operation.</summary>
    /// <remarks>
    /// In WAL mode the first statement pins a committed snapshot that later statements share, so a
    /// multi-query summary stays internally consistent while writers commit. Commands created from
    /// <see cref="Connection"/> join the transaction automatically. Disposal ends the read-only
    /// transaction (rollback releases the snapshot) and returns the connection to the pool.
    /// </remarks>
    private sealed class ReadSnapshot : IDisposable
    {
        private readonly SqliteTransaction _transaction;

        internal ReadSnapshot(SqliteConnection connection)
        {
            Connection = connection;
            _transaction = connection.BeginTransaction(deferred: true);
        }

        /// <summary>Gets the open connection whose commands read the pinned snapshot.</summary>
        internal SqliteConnection Connection { get; }

        public void Dispose()
        {
            _transaction.Dispose();
            Connection.Dispose();
        }
    }

    private void EnsureDatabaseDirectoryExists()
    {
        string? dataDirectory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrWhiteSpace(dataDirectory))
        {
            Directory.CreateDirectory(dataDirectory);
        }
    }

    /// <summary>Opens a connection that no other operation can receive from the pool.</summary>
    /// <returns>An open connection owned by the caller.</returns>
    private SqliteConnection OpenUnpooledConnection()
    {
        SqliteConnection connection = new(_unpooledConnectionString);
        connection.Open();
        return connection;
    }

    /// <summary>Opens a SQLite connection to the configured database path.</summary>
    /// <returns>An open <see cref="SqliteConnection"/> instance owned by the caller.</returns>
    private SqliteConnection OpenConnection()
    {
        SqliteConnection connection = new(_connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>Executes a non-query SQL command with optional transaction and parameters.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="transaction">Optional active transaction for the command.</param>
    /// <param name="sql">SQL command text. Must not be null.</param>
    /// <param name="parameters">Command parameters as name-value pairs; may be empty.</param>
    /// <returns>The number of rows affected by the command.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="sql"/> is null.</exception>
    private static int ExecuteNonQuery(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object Value)[] parameters)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(sql);

        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;

        foreach ((string name, object value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command.ExecuteNonQuery();
    }

    /// <summary>Executes a scalar SQL command and converts the result to a 64-bit integer.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="sql">Scalar SQL command text. Must not be null.</param>
    /// <returns>The scalar result converted to <see cref="long"/>; zero when the result is null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="sql"/> is null.</exception>
    /// <exception cref="FormatException">The returned scalar value cannot be converted to a 64-bit integer.</exception>
    private static long ExecuteScalarLong(SqliteConnection connection, string sql)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(sql);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        object? result = command.ExecuteScalar();
        return result is null || result == DBNull.Value ? 0 : Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    /// <summary>Reads traffic statistic rows from a command returning label, upload, download, sample count, and update time columns.</summary>
    /// <param name="command">Prepared command to execute. Must not be null.</param>
    /// <returns>Read-only traffic statistic rows.</returns>
    private static IReadOnlyList<TrafficStatisticRow> ReadTrafficStatisticRows(SqliteCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        List<TrafficStatisticRow> rows = [];
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new TrafficStatisticRow(
                reader.IsDBNull(0) ? string.Empty : reader.GetString(0),
                reader.IsDBNull(1) ? 0 : reader.GetInt64(1),
                reader.IsDBNull(2) ? 0 : reader.GetInt64(2),
                reader.IsDBNull(3) ? 0 : reader.GetInt64(3),
                DateTimeOffset.FromUnixTimeSeconds(reader.IsDBNull(4) ? 0 : reader.GetInt64(4))));
        }

        return rows;
    }

    /// <summary>Upserts node traffic counters inside an existing transaction.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="transaction">Active SQLite transaction. Must not be null.</param>
    /// <param name="nodeName">Node name. Must not be null.</param>
    /// <param name="uploadBytes">Uploaded bytes to add.</param>
    /// <param name="downloadBytes">Downloaded bytes to add.</param>
    /// <param name="updatedAt">Updated timestamp in Unix seconds.</param>
    private static void UpsertNodeTraffic(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string nodeName,
        long uploadBytes,
        long downloadBytes,
        long updatedAt)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(nodeName);

        string normalizedNodeName = string.IsNullOrWhiteSpace(nodeName) ? "DIRECT" : nodeName.Trim();
        ExecuteNonQuery(
            connection,
            transaction,
            """
            INSERT INTO NodeTrafficStats (NodeName, RegionCode, UploadBytes, DownloadBytes, UpdatedAtUnixTime)
            VALUES ($nodeName, NULL, $uploadBytes, $downloadBytes, $updatedAt)
            ON CONFLICT(NodeName) DO UPDATE SET
                UploadBytes = NodeTrafficStats.UploadBytes + excluded.UploadBytes,
                DownloadBytes = NodeTrafficStats.DownloadBytes + excluded.DownloadBytes,
                UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
            """,
            ("$nodeName", normalizedNodeName),
            ("$uploadBytes", Math.Max(0, uploadBytes)),
            ("$downloadBytes", Math.Max(0, downloadBytes)),
            ("$updatedAt", updatedAt));
    }

    /// <summary>Upserts profile traffic counters inside an existing transaction.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="transaction">Active SQLite transaction. Must not be null.</param>
    /// <param name="profileId">Profile identifier. Must not be null.</param>
    /// <param name="uploadBytes">Uploaded bytes to add.</param>
    /// <param name="downloadBytes">Downloaded bytes to add.</param>
    /// <param name="connectionCount">Connection count to add.</param>
    /// <param name="updatedAt">Updated timestamp in Unix seconds.</param>
    private static void UpsertProfileTraffic(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string profileId,
        long uploadBytes,
        long downloadBytes,
        long connectionCount,
        long updatedAt)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(profileId);

        string normalizedProfileId = string.IsNullOrWhiteSpace(profileId) ? ProfileCatalogIds.BuiltInDirect : profileId.Trim();
        ExecuteNonQuery(
            connection,
            transaction,
            """
            INSERT INTO ProfileTrafficStats (ProfileId, UploadBytes, DownloadBytes, ConnectionCount, UpdatedAtUnixTime)
            VALUES ($profileId, $uploadBytes, $downloadBytes, $connectionCount, $updatedAt)
            ON CONFLICT(ProfileId) DO UPDATE SET
                UploadBytes = ProfileTrafficStats.UploadBytes + excluded.UploadBytes,
                DownloadBytes = ProfileTrafficStats.DownloadBytes + excluded.DownloadBytes,
                ConnectionCount = ProfileTrafficStats.ConnectionCount + excluded.ConnectionCount,
                UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
            """,
            ("$profileId", normalizedProfileId),
            ("$uploadBytes", Math.Max(0, uploadBytes)),
            ("$downloadBytes", Math.Max(0, downloadBytes)),
            ("$connectionCount", Math.Max(0, connectionCount)),
            ("$updatedAt", updatedAt));
    }

    /// <summary>Upserts rule hit counters inside an existing transaction.</summary>
    /// <param name="connection">Open SQLite connection. Must not be null.</param>
    /// <param name="transaction">Active SQLite transaction. Must not be null.</param>
    /// <param name="ruleName">Rule key. Must not be null.</param>
    /// <param name="increment">Hit increment.</param>
    /// <param name="updatedAt">Updated timestamp in Unix seconds.</param>
    private static void UpsertRuleHit(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string ruleName,
        long increment,
        long updatedAt)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(ruleName);

        if (string.IsNullOrWhiteSpace(ruleName))
        {
            return;
        }

        ExecuteNonQuery(
            connection,
            transaction,
            """
            INSERT INTO RuleHitStats (RuleName, HitCount, UpdatedAtUnixTime)
            VALUES ($ruleName, $increment, $updatedAt)
            ON CONFLICT(RuleName) DO UPDATE SET
                HitCount = RuleHitStats.HitCount + excluded.HitCount,
                UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
            """,
            ("$ruleName", ruleName.Trim()),
            ("$increment", Math.Max(1, increment)),
            ("$updatedAt", updatedAt));
    }

    /// <summary>Builds the stable rule name used by SQLite rule-hit counters.</summary>
    /// <param name="rule">Rule row to convert.</param>
    /// <returns>Stable rule name.</returns>
    private static string BuildRuleName(RulePreview rule)
    {
        return RuleObservationKey.Create(rule.RuleType, rule.Payload);
    }

    private string GetActiveProfileId()
    {
        return _getActiveProfileId();
    }

    /// <summary>Reads canonical rule-condition hits from one installed configuration, excluding ambiguous legacy rows.</summary>
    /// <param name="configurationIdentity">Identity carried by the sampled runtime configuration.</param>
    /// <returns>Detached condition counters for this identity.</returns>
    public IReadOnlyDictionary<string, long> GetRuleHitCounts(string configurationIdentity)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationIdentity);
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT RuleKey, HitCount FROM ObservedRuleHits WHERE ConfigurationIdentity = $identity;";
            command.Parameters.AddWithValue("$identity", configurationIdentity);
            using SqliteDataReader reader = command.ExecuteReader();
            Dictionary<string, long> counts = new(StringComparer.Ordinal);
            while (reader.Read()) { counts.Add(reader.GetString(0), reader.GetInt64(1)); }
            return counts;
        }
    }

}
