using System;
using System.IO;
using System.Threading;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

public sealed partial class LogStorageService
{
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

    // Entries dropped because log storage failed, reported by the next write that succeeds.
    private long _unwrittenLogEntries;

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

            // Losses before the deletion belong to the deleted history too.
            Interlocked.Exchange(ref _unwrittenLogEntries, 0);
        }
    }
}
