using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using ClashSharp.Model;
using ClashSharp.Model.Rules;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

public sealed partial class LogStorageService
{
    /// <summary>Returns long-term traffic statistics and aggregation row counts from SQLite.</summary>
    /// <returns>A <see cref="TrafficStatisticsSummary"/> snapshot for the current database state.</returns>
    public TrafficStatisticsSummary GetTrafficStatisticsSummary()
    {
        using IDisposable operation = _operations.Enter();
        using (ReadSnapshot snapshot = OpenReadSnapshot())
        {
            SqliteConnection connection = snapshot.Connection;
            // One pass over the snapshot table instead of three; it grows for as long as sampling runs.
            (long totalUploadBytes, long totalDownloadBytes, long snapshotCount) = ReadSnapshotTotals(connection);
            long connectionCount = ExecuteScalarLong(connection, "SELECT COUNT(*) FROM Connections;");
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

    private static (long Upload, long Download, long Count) ReadSnapshotTotals(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(SUM(UploadBytes), 0), COALESCE(SUM(DownloadBytes), 0), COUNT(*) FROM TrafficSnapshots;";
        using SqliteDataReader reader = command.ExecuteReader();
        return reader.Read() ? (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)) : (0, 0, 0);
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

        StoreHealthRows(_getHealthProfileId(), null, [new(nodeName.Trim(), regionCode, latencyMilliseconds)], CancellationToken.None);
    }

    void ILogStorage.StoreNodeHealth(string profileId, IReadOnlyList<ProxyNode> nodes, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        if (nodes.Count == 0) { return; }
        string? identity = nodes[0].ConfigurationIdentity;
        if (nodes.Any(node => node.ConfigurationIdentity != identity))
        {
            throw new ArgumentException("Cannot store measurements from different configurations in one batch.", nameof(nodes));
        }

        // The tray only knows the selected node's raw name. Publish that identity when it
        // is unique. For ambiguous members retain provider-specific results and clear
        // any old unqualified measurement instead of showing another provider's delay.
        var rows = new List<NodeHealthRow>(nodes.Count);
        HashSet<string> rawNames = nodes.Select(node => node.Name.Trim()).ToHashSet(StringComparer.Ordinal);
        foreach (var group in nodes.GroupBy(node => node.Name.Trim(), StringComparer.Ordinal))
        {
            ProxyNode first = group.First();
            if (group.Count() == 1)
            {
                rows.Add(new(group.Key, first.Region.RegionCode, first.LatencyMilliseconds,
                    first.ProviderName ?? string.Empty, first.ProviderUpdatedAt?.UtcTicks));
                continue;
            }
            rows.Add(new(group.Key, first.Region.RegionCode, null));
            foreach (ProxyNode node in group.Where(node => node.ProviderName is not null))
            {
                string qualified = $"{node.ProviderName} / {group.Key}";
                if (!rawNames.Contains(qualified))
                {
                    // Qualified labels are for history only, never a match for a selected raw name.
                    rows.Add(new(qualified, node.Region.RegionCode, node.LatencyMilliseconds));
                }
            }
        }
        StoreHealthRows(profileId, identity, rows, cancellationToken);
    }

    private readonly record struct NodeHealthRow(
        string Name, string Region, int? Delay, string? ProviderName = null, long? ProviderUpdatedAtTicks = null);

    private void StoreHealthRows(string profileId, string? identity,
        IReadOnlyList<NodeHealthRow> rows, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_syncLock)
        {
            EnsureInitialized();
            using SqliteConnection connection = OpenConnection();
            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO NodeHealthStats (ProfileId, NodeName, RegionCode, LatencyMilliseconds, UpdatedAtUnixTime, ConfigurationIdentity,
                    ProviderName, ProviderUpdatedAtTicks)
                VALUES ($profileId, $nodeName, $regionCode, $latency, $updatedAt, $identity, $providerName, $providerUpdatedAtTicks)
                ON CONFLICT(ProfileId, NodeName) DO UPDATE SET
                    RegionCode = excluded.RegionCode,
                    LatencyMilliseconds = excluded.LatencyMilliseconds,
                    ConfigurationIdentity = excluded.ConfigurationIdentity,
                    ProviderName = excluded.ProviderName,
                    ProviderUpdatedAtTicks = excluded.ProviderUpdatedAtTicks,
                    UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;
                """;
            command.Parameters.AddWithValue("$profileId", profileId);
            command.Parameters.AddWithValue("$identity", (object?)identity ?? DBNull.Value);
            command.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            SqliteParameter name = command.Parameters.Add("$nodeName", SqliteType.Text);
            SqliteParameter region = command.Parameters.Add("$regionCode", SqliteType.Text);
            SqliteParameter delay = command.Parameters.Add("$latency", SqliteType.Integer);
            SqliteParameter provider = command.Parameters.Add("$providerName", SqliteType.Text);
            SqliteParameter revision = command.Parameters.Add("$providerUpdatedAtTicks", SqliteType.Integer);
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                name.Value = row.Name;
                provider.Value = (object?)row.ProviderName ?? DBNull.Value;
                revision.Value = (object?)row.ProviderUpdatedAtTicks ?? DBNull.Value;
                region.Value = row.Region;
                delay.Value = row.Delay.HasValue ? row.Delay.Value : DBNull.Value;
                command.ExecuteNonQuery();
            }
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
        }
    }

    /// <summary>Gets the latest measured latency for a proxy node.</summary>
    /// <param name="nodeName">Proxy node name. Must not be null.</param>
    /// <returns>Latency in milliseconds, or null when no latency is stored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="nodeName"/> is null.</exception>
    public int? GetNodeLatencyMilliseconds(string nodeName) => ReadNodeLatency(nodeName, null, null)?.Milliseconds;

    NodeLatencyObservation? ILogStorage.ReadNodeLatency(string nodeName, string? appliedProfileId, string? configurationIdentity) =>
        ReadNodeLatency(nodeName, appliedProfileId, configurationIdentity);

    private NodeLatencyObservation? ReadNodeLatency(string nodeName, string? appliedProfileId, string? configurationIdentity)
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
                SELECT LatencyMilliseconds, ProviderName, ProviderUpdatedAtTicks
                FROM NodeHealthStats
                WHERE ProfileId = $profileId AND NodeName = $nodeName
                    AND ($identity IS NULL OR (ConfigurationIdentity = $identity AND ProviderName IS NOT NULL))
                LIMIT 1;
                """;
            command.Parameters.AddWithValue("$profileId", appliedProfileId ?? _getHealthProfileId());
            command.Parameters.AddWithValue("$identity", (object?)configurationIdentity ?? DBNull.Value);
            command.Parameters.AddWithValue("$nodeName", nodeName.Trim());
            using SqliteDataReader reader = command.ExecuteReader();
            if (!reader.Read() || reader.IsDBNull(0)) { return null; }
            return new NodeLatencyObservation(reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetInt64(2));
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
