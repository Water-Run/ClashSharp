using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using ClashSharp.Model;
using ClashSharp.Service;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies storage reads use independent WAL snapshots instead of waiting for the writer monitor.</summary>
public sealed partial class LogStorageServiceTests
{
    private static readonly TimeSpan ForegroundReadDeadline = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Verifies every read entry point returns complete data within the foreground deadline while a
    /// compaction holds the writer monitor, and that the reads really overlapped that maintenance.
    /// </summary>
    [Fact]
    public async Task ReadsDuringCompaction_CompleteWithoutWaitingForTheWriterMonitor()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        for (int index = 0; index < 20; index++)
        {
            storage.AppendLog("Info", "Isolation", "entry " + index.ToString(CultureInfo.InvariantCulture), null);
        }

        // A reader pinned on WAL frames makes the compaction's truncating checkpoint wait for it while
        // the service holds its writer monitor: a deterministic window of maintenance in progress.
        using SqliteConnection pinned = new($"Data Source={database.Path}");
        pinned.Open();
        SqliteTransaction pin = pinned.BeginTransaction(deferred: true);
        using (SqliteCommand touch = pinned.CreateCommand())
        {
            touch.CommandText = "SELECT COUNT(*) FROM Logs;";
            Assert.Equal(20L, Convert.ToInt64(touch.ExecuteScalar(), CultureInfo.InvariantCulture));
        }

        object writerMonitor = ReadWriterMonitor(storage);
        Task maintenance = Task.Run(() => storage.CleanupToLogCount(1000));
        try
        {
            await WaitUntilMonitorIsHeldAsync(writerMonitor, maintenance);

            Stopwatch elapsed = Stopwatch.StartNew();
            IReadOnlyList<LogRecord> logs = storage.GetLogs(100);
            IReadOnlyList<LogRecord> recent = storage.GetRecentLogs("Isolation", 5);
            LogStorageSummary summary = storage.GetStorageSummary();
            TrafficStatisticsSummary traffic = storage.GetTrafficStatisticsSummary();
            IReadOnlyList<string> sources = storage.GetLogSources();
            long clearPreview = storage.PreviewClearAll();
            LogCleanupPreview filteredPreview = storage.PreviewLogCleanup(source: "Isolation");
            IReadOnlyList<StoredLogRecord> history = storage.ReadLogHistorySummaries(10, null, null, null, CancellationToken.None);
            IReadOnlyDictionary<string, long> ruleHits = storage.GetRuleHitCounts();
            elapsed.Stop();

            Assert.False(maintenance.IsCompleted, "The reads must overlap the compaction that holds the writer monitor.");
            Assert.True(elapsed.Elapsed < ForegroundReadDeadline, $"Reads during compaction took {elapsed.Elapsed}.");
            Assert.Equal(20, logs.Count);
            Assert.Equal("entry 19", recent[0].Message);
            Assert.Equal(20, summary.LogCount);
            Assert.Equal(0, traffic.SnapshotCount);
            Assert.Equal(["Isolation"], sources);
            Assert.Equal(20, clearPreview);
            Assert.Equal(20, filteredPreview.EntryCount);
            Assert.Equal(10, history.Count);
            Assert.Empty(ruleHits);
        }
        finally
        {
            pin.Dispose();
            pinned.Close();
        }

        await maintenance.WaitAsync(TestTimeouts.Completion);
        Assert.Equal(20, storage.GetLogs(100).Count);
    }

    /// <summary>
    /// Verifies concurrent first operations create the schema exactly once; racing initializers would
    /// otherwise both add the same migrated column and one would fail.
    /// </summary>
    [Fact]
    public async Task ConcurrentFirstReads_CreateTheSchemaOnceAndAllSucceed()
    {
        for (int round = 0; round < 200; round++)
        {
            using TempDatabase database = new();
            await using LogStorageService storage = new(database.Path, static () => "profile-a");
            const int concurrency = 16;
            using Barrier start = new(concurrency);
            int entered = 0;
            // A pool worker blocked on the barrier cannot run the remaining readers.
            // Give each synchronous read a dedicated worker and verify that all really start together.
            Task<int>[] reads = [.. Enumerable.Range(0, concurrency).Select(index => Task.Factory.StartNew(() =>
            {
                if (!start.SignalAndWait(TestTimeouts.Completion))
                {
                    throw new TimeoutException("The reader start barrier did not fill.");
                }
                Interlocked.Increment(ref entered);
                return index % 2 == 0 ? storage.GetLogs(5).Count : storage.GetLogSources().Count;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];

            int[] counts;
            try { counts = await Task.WhenAll(reads).WaitAsync(TestTimeouts.Completion); }
            catch (TimeoutException failure)
            {
                throw new TimeoutException($"Round {round}: {Volatile.Read(ref entered)} readers entered SQLite, {reads.Count(task => task.IsCompleted)} returned.", failure);
            }

            Assert.All(counts, count => Assert.Equal(0, count));
            storage.AppendLog("Info", "Isolation", "after concurrent initialization", null);
            Assert.Single(storage.GetLogs(5));
        }
    }

    /// <summary>
    /// Verifies size cleanup still compacts while foreground reads run continuously: the truncating
    /// checkpoint waits briefly for in-flight snapshots instead of reporting the storage as in use.
    /// </summary>
    [Fact]
    public async Task CleanupToSize_SucceedsWhileForegroundReadsRunContinuously()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        SeedSizeCleanupHistory(storage, database.Path);
        long target = storage.GetStorageSummary().DatabaseSizeBytes / 2;
        using CancellationTokenSource stop = new();
        int completedReads = 0;
        Task readers = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                Assert.NotEmpty(storage.GetLogs(50));
                _ = storage.GetTrafficStatisticsSummary();
                Interlocked.Increment(ref completedReads);
            }
        });

        try
        {
            storage.CleanupToSize(target);
        }
        finally
        {
            await stop.CancelAsync();
            await readers.WaitAsync(TestTimeouts.Completion);
        }

        Assert.True(storage.GetStorageSummary().DatabaseSizeBytes <= target);
        Assert.True(Volatile.Read(ref completedReads) > 0);
    }

    /// <summary>
    /// Verifies concurrent readers and a writer never share a database connection: each read opens its own
    /// transaction on a connection no other operation is using at the same time.
    /// </summary>
    [Fact]
    public async Task ConcurrentReadsAndWrites_NeverShareAConnection()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Stress", "initialize", null);
        using Barrier start = new(9);
        Task writer = Task.Run(() =>
        {
            start.SignalAndWait(TestTimeouts.Completion);
            for (int index = 0; index < 400; index++)
            {
                storage.AppendLog("Info", "Stress", "write " + index.ToString(CultureInfo.InvariantCulture), null);
            }
        });
        Task[] readers = [.. Enumerable.Range(0, 8).Select(reader => Task.Run(() =>
        {
            start.SignalAndWait(TestTimeouts.Completion);
            for (int index = 0; index < 400; index++)
            {
                _ = reader % 2 == 0 ? storage.GetLogs(20).Count : storage.GetStorageSummary().LogCount;
            }
        }))];

        await Task.WhenAll([writer, .. readers]).WaitAsync(TestTimeouts.Completion);

        Assert.Equal(401, storage.GetStorageSummary().LogCount);
    }

    private static object ReadWriterMonitor(LogStorageService storage)
    {
        FieldInfo field = typeof(LogStorageService).GetField("_syncLock", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The storage writer monitor field was renamed; update this test.");
        return field.GetValue(storage) ?? throw new InvalidOperationException("The storage writer monitor is missing.");
    }

    private static async Task WaitUntilMonitorIsHeldAsync(object monitor, Task owner)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (waited.Elapsed < TestTimeouts.Completion)
        {
            Assert.False(owner.IsCompleted, "Maintenance finished before it was observed holding the writer monitor.");
            if (!Monitor.TryEnter(monitor))
            {
                return;
            }

            Monitor.Exit(monitor);
            await Task.Delay(5);
        }

        throw new TimeoutException("Maintenance never held the storage writer monitor.");
    }
}
