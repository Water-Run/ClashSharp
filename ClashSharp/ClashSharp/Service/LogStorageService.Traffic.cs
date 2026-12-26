using System;
using System.Collections.Generic;
using System.Threading;
using ClashSharp.Model;
using ClashSharp.Model.Rules;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

public sealed partial class LogStorageService
{
    /// <summary>How long raw per-connection rows are kept; node, profile and rule aggregates are kept indefinitely.</summary>
    internal static readonly TimeSpan ConnectionHistoryRetention = TimeSpan.FromDays(90);

    /// <summary>Minimum spacing between retention passes within one repository lifetime.</summary>
    internal static readonly TimeSpan ConnectionHistoryPruneInterval = TimeSpan.FromHours(6);

    /// <summary>Rows deleted per writer-monitor hold, so other writers interleave with a large backlog.</summary>
    internal const int ConnectionHistoryPruneBatch = 5000;

    /// <summary>Reclaimable space that justifies a compaction after pruning; smaller free space is reused by new rows.</summary>
    internal const long ConnectionHistoryCompactionBytes = 64L * 1024 * 1024;

    private long _prunedConnectionRows;

    /// <summary>Unix time before which no retention pass is due; zero makes the first sample of a lifetime prune.</summary>
    private long _nextConnectionPruneUnixTime;

    /// <summary>Commits core-wide totals and observed connection deltas with their durable baselines.</summary>
    /// <remarks>
    /// A retry or reopened repository cannot count an already committed snapshot twice. After the commit,
    /// the caller's sampling loop also runs a due retention pass, so pruning has the same owner as the
    /// writes that grow the history.
    /// </remarks>
    internal int AppendTrafficSnapshot(MihomoTrafficSnapshot snapshot)
    {
        int inserted = AppendTrafficSnapshotCore(snapshot);
        try
        {
            _ = PruneConnectionHistoryIfDue(DateTimeOffset.UtcNow);
        }
        catch (Exception failure) when (failure is SqliteException or System.IO.IOException or UnauthorizedAccessException)
        {
            // The sample and its baselines already committed. Retention has a separate retry
            // schedule and must not turn a durable sample into a reported failure.
            System.Diagnostics.Debug.WriteLine($"Clash# retention deferred ({failure.GetType().Name}).");
        }
        return inserted;
    }

    /// <summary>Runs a retention pass when none ran in this lifetime within <see cref="ConnectionHistoryPruneInterval"/>.</summary>
    /// <param name="now">Current time; rows older than <see cref="ConnectionHistoryRetention"/> before it are removed.</param>
    /// <returns>The number of raw connection rows deleted, or zero when no pass was due.</returns>
    internal long PruneConnectionHistoryIfDue(DateTimeOffset now)
    {
        long current = now.ToUnixTimeSeconds();
        long due = Volatile.Read(ref _nextConnectionPruneUnixTime);
        long next = current + (long)ConnectionHistoryPruneInterval.TotalSeconds;
        // Only the caller that advances the schedule prunes; concurrent samples skip the pass.
        if (current < due || Interlocked.CompareExchange(ref _nextConnectionPruneUnixTime, next, due) != due)
        {
            return 0;
        }

        try
        {
            return PruneConnectionHistory(now);
        }
        catch
        {
            // Retry failed maintenance after a short delay without racing a newer reservation.
            Interlocked.CompareExchange(ref _nextConnectionPruneUnixTime, current + 60, next);
            throw;
        }
    }

    /// <summary>Deletes raw connection rows older than the retention window and compacts large reclaimed space.</summary>
    /// <param name="now">Current time defining the retention cutoff.</param>
    /// <returns>The number of raw connection rows deleted.</returns>
    /// <remarks>
    /// Only the <c>Connections</c> detail table is pruned. Every displayed statistic comes from the
    /// aggregate tables and traffic snapshots, which are untouched; the visible connection record count
    /// therefore covers the retention window. Each batch takes the writer monitor separately.
    /// </remarks>
    internal long PruneConnectionHistory(DateTimeOffset now)
    {
        using IDisposable operation = _operations.Enter();
        long cutoff = (now - ConnectionHistoryRetention).ToUnixTimeSeconds();
        long deleted = 0;
        int batch;
        do
        {
            lock (_syncLock)
            {
                EnsureInitialized();
                using SqliteConnection connection = OpenConnection();
                batch = ExecuteNonQuery(connection, null,
                    "DELETE FROM Connections WHERE Id IN (SELECT Id FROM Connections WHERE CreatedAtUnixTime < $cutoff ORDER BY CreatedAtUnixTime LIMIT $batch);",
                    ("$cutoff", cutoff), ("$batch", ConnectionHistoryPruneBatch));
            }

            deleted += batch;
            Interlocked.Add(ref _prunedConnectionRows, batch);
        }
        while (batch == ConnectionHistoryPruneBatch);

        if (deleted > 0)
        {
            lock (_syncLock)
            {
                using SqliteConnection connection = OpenConnection();
                long pageSize = ExecuteScalarLong(connection, "PRAGMA page_size;");
                long freePages = ExecuteScalarLong(connection, "PRAGMA freelist_count;");
                long pages = ExecuteScalarLong(connection, "PRAGMA page_count;");
                if (freePages * pageSize >= ConnectionHistoryCompactionBytes && freePages * 4 >= pages)
                {
                    LogStorageMaintenance.Vacuum(connection);
                }
            }
        }

        return deleted;
    }

    // Configuration identities whose observed rule hits are kept; see AppendTrafficSnapshotCore.
    internal const int RetainedRuleHitIdentities = 4;

    private int AppendTrafficSnapshotCore(MihomoTrafficSnapshot snapshot)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Epoch == Guid.Empty || snapshot.UploadTotalBytes < 0 || snapshot.DownloadTotalBytes < 0)
        {
            throw new ArgumentException("The traffic snapshot counters are invalid.", nameof(snapshot));
        }

        string profileId = snapshot.ProfileId ?? GetActiveProfileId();
        lock (_syncLock)
        {
            EnsureInitialized();
            using SqliteConnection connection = OpenConnection();
            using SqliteTransaction transaction = connection.BeginTransaction();
            string epoch = snapshot.Epoch.ToString("D");
            (string? previousEpoch, long previousUpload, long previousDownload, string? previousIdentity) = ReadTrafficBaseline(connection, transaction);
            bool sameEpoch = StringComparer.Ordinal.Equals(epoch, previousEpoch);
            string identity = snapshot.ConfigurationIdentity ?? profileId;
            // A counter interval spanning a configuration change has no provable per-profile split.
            string attributedProfile = !sameEpoch || StringComparer.Ordinal.Equals(previousIdentity, identity) ? profileId : "unknown";
            long upload = CounterDelta(snapshot.UploadTotalBytes, previousUpload, sameEpoch);
            long download = CounterDelta(snapshot.DownloadTotalBytes, previousDownload, sameEpoch);
            Dictionary<(string Id, long StartedAt), (long Upload, long Download)> previous = sameEpoch
                ? ReadConnectionBaselines(connection, transaction)
                : [];
            // Retain only current connection identities, never hosts or process names, in the checkpoint.
            if (snapshot.ConnectionsComplete || !sameEpoch)
            {
                ExecuteNonQuery(connection, transaction, "DELETE FROM TrafficConnectionCounters;");
            }
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!snapshot.ConnectionsComplete)
            {
                ExecuteNonQuery(connection, transaction, "INSERT INTO TrafficDetailGaps (Id, SampleCount) VALUES (1, 1) ON CONFLICT(Id) DO UPDATE SET SampleCount = SampleCount + 1;");
            }
            int insertedCount = 0;
            int newConnectionCount = 0;
            HashSet<(string, long)> seen = [];
            foreach (ActiveConnection row in snapshot.ConnectionsComplete ? snapshot.Connections : [])
            {
                (string Id, long StartedAt) key = (row.Id, row.StartedAt.UtcTicks);
                if (!seen.Add(key) || row.UploadBytes < 0 || row.DownloadBytes < 0)
                {
                    throw new ArgumentException("The traffic snapshot connections are invalid.", nameof(snapshot));
                }

                bool observedBefore = previous.TryGetValue(key, out var baseline);
                long connectionUpload = CounterDelta(row.UploadBytes, baseline.Upload, observedBefore);
                long connectionDownload = CounterDelta(row.DownloadBytes, baseline.Download, observedBefore);
                ExecuteNonQuery(connection, transaction,
                    "INSERT INTO TrafficConnectionCounters (ConnectionId, StartedAtTicks, UploadBytes, DownloadBytes) VALUES ($id, $startedAt, $upload, $download);",
                    ("$id", row.Id), ("$startedAt", row.StartedAt.UtcTicks),
                    ("$upload", row.UploadBytes), ("$download", row.DownloadBytes));
                if (!observedBefore)
                {
                    newConnectionCount++;
                    UpsertRuleHit(connection, transaction, row.RawRuleDisplay, 1, now);
                    if (snapshot.ConfigurationIdentity is { Length: > 0 } configurationIdentity && configurationIdentity != "unknown")
                    {
                        ExecuteNonQuery(connection, transaction,
                            "INSERT INTO ObservedRuleHits (ConfigurationIdentity, RuleKey, HitCount, UpdatedAtUnixTime) VALUES ($identity, $rule, 1, $now) ON CONFLICT(ConfigurationIdentity, RuleKey) DO UPDATE SET HitCount = HitCount + 1, UpdatedAtUnixTime = excluded.UpdatedAtUnixTime;",
                            ("$identity", configurationIdentity), ("$rule", RuleObservationKey.Create(row.RuleName, row.RulePayload)), ("$now", now));
                    }
                }

                if (!observedBefore || connectionUpload > 0 || connectionDownload > 0)
                {
                    insertedCount += ExecuteNonQuery(connection, transaction,
                        """
                        INSERT INTO Connections (CreatedAtUnixTime, ProcessName, Host, RuleName, ProxyName, UploadBytes, DownloadBytes)
                        VALUES ($createdAt, $process, $host, $rule, $proxy, $upload, $download);
                        """,
                        ("$createdAt", now), ("$process", row.ProcessName), ("$host", row.Host),
                        ("$rule", row.RawRuleDisplay), ("$proxy", row.ProxyName),
                        ("$upload", connectionUpload), ("$download", connectionDownload));
                    UpsertNodeTraffic(connection, transaction, row.ProxyName, connectionUpload, connectionDownload, now);
                }
            }

            if (upload > 0 || download > 0 || newConnectionCount > 0)
            {
                ExecuteNonQuery(connection, transaction,
                    "INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ($createdAt, $upload, $download);",
                    ("$createdAt", now), ("$upload", upload), ("$download", download));
                UpsertProfileTraffic(connection, transaction, attributedProfile, upload, download, newConnectionCount, now);
            }

            if (snapshot.ConfigurationIdentity is { Length: > 0 } currentIdentity && currentIdentity != "unknown"
                && !StringComparer.Ordinal.Equals(previousIdentity, currentIdentity))
            {
                // Rule hits are read only for the active configuration identity, and every runtime apply
                // makes a new one, so rows of older identities were never read or removed. The current one
                // and the most recently added few stay, so a rollback still finds its counts. Row ids order
                // the identities; update times cannot, because several applies can share one second.
                ExecuteNonQuery(connection, transaction,
                    """
                    DELETE FROM ObservedRuleHits WHERE ConfigurationIdentity <> $current AND ConfigurationIdentity NOT IN (
                        SELECT ConfigurationIdentity FROM ObservedRuleHits GROUP BY ConfigurationIdentity
                        ORDER BY MAX(rowid) DESC LIMIT $keep);
                    """,
                    ("$current", currentIdentity),
                    ("$keep", RetainedRuleHitIdentities));
            }

            ExecuteNonQuery(connection, transaction,
                """
                INSERT INTO TrafficCounterState (Id, Epoch, UploadBytes, DownloadBytes, ProfileIdentity) VALUES (1, $epoch, $upload, $download, $identity)
                ON CONFLICT(Id) DO UPDATE SET Epoch = excluded.Epoch, UploadBytes = excluded.UploadBytes, DownloadBytes = excluded.DownloadBytes, ProfileIdentity = excluded.ProfileIdentity;
                """,
                ("$epoch", epoch), ("$upload", snapshot.UploadTotalBytes), ("$download", snapshot.DownloadTotalBytes), ("$identity", identity));
            transaction.Commit();
            return insertedCount;
        }
    }

    private static long CounterDelta(long current, long previous, bool sameEpoch) =>
        sameEpoch && current >= previous ? current - previous : current;

    private static (string? Epoch, long Upload, long Download, string? Identity) ReadTrafficBaseline(
        SqliteConnection connection, SqliteTransaction transaction)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Epoch, UploadBytes, DownloadBytes, ProfileIdentity FROM TrafficCounterState WHERE Id = 1;";
        using SqliteDataReader reader = command.ExecuteReader();
        return reader.Read() ? (reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.IsDBNull(3) ? null : reader.GetString(3)) : (null, 0, 0, null);
    }

    private static Dictionary<(string Id, long StartedAt), (long Upload, long Download)> ReadConnectionBaselines(
        SqliteConnection connection, SqliteTransaction transaction)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT ConnectionId, StartedAtTicks, UploadBytes, DownloadBytes FROM TrafficConnectionCounters;";
        using SqliteDataReader reader = command.ExecuteReader();
        Dictionary<(string, long), (long, long)> counters = [];
        while (reader.Read())
        {
            counters.Add((reader.GetString(0), reader.GetInt64(1)), (reader.GetInt64(2), reader.GetInt64(3)));
        }

        return counters;
    }
}
