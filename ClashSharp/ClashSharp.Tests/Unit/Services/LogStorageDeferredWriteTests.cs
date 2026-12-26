using System.Diagnostics;
using System.Globalization;
using ClashSharp.Model;
using ClashSharp.Service;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies log appends do not wait for maintenance and never lose or reorder accepted entries.</summary>
public sealed partial class LogStorageServiceTests
{
    /// <summary>
    /// Verifies appends during compaction return promptly, stay out of reads until the writer monitor is
    /// free, and are then persisted in order ahead of a later synchronous append.
    /// </summary>
    [Fact]
    public async Task AppendLogDuringCompaction_ReturnsPromptlyAndPersistsInOrderAfterward()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        SeedDeferredWriteLogs(storage);
        Task maintenance;
        using (PinnedCompaction compaction = await PinnedCompaction.StartAsync(storage, database.Path))
        {
            maintenance = compaction.Maintenance;
            Stopwatch elapsed = Stopwatch.StartNew();
            storage.AppendLog("Info", "Deferred", "queued a", null);
            storage.AppendLog("Info", "Deferred", "queued b", null);
            storage.AppendLog("Info", "Deferred", "queued c", "detail");
            elapsed.Stop();

            Assert.False(maintenance.IsCompleted, "The appends must overlap the compaction that holds the writer monitor.");
            Assert.True(elapsed.Elapsed < ForegroundReadDeadline, $"Appends during compaction took {elapsed.Elapsed}.");
            Assert.Equal(20, storage.GetLogs(100).Count);
            Assert.Equal((3, 3L), (storage.CaptureMetrics().PendingLogEntries, storage.CaptureMetrics().DeferredLogEntries));
        }

        await maintenance.WaitAsync(TestTimeouts.Completion);
        await WaitForLogCountAsync(storage, 23);
        Assert.Equal(0, storage.CaptureMetrics().PendingLogEntries);
        storage.AppendLog("Info", "Deferred", "synchronous after", null);

        string[] newest = [.. storage.GetLogs(4, source: "Deferred").Select(log => log.Message)];
        Assert.Equal(["synchronous after", "queued c", "queued b", "queued a"], newest);
        Assert.Equal("detail", storage.GetLogs(4, source: "Deferred")[1].Detail);
        Assert.Equal(24, storage.GetStorageSummary().LogCount);
    }

    /// <summary>
    /// Simulates a startup diagnostic arriving while maintenance holds the writer monitor. A queued entry lives
    /// only in memory, and the process recording a terminating failure may exit next, so the strict append
    /// reports the busy store at once and lets the caller write its own fallback record.
    /// </summary>
    [Fact]
    public async Task StrictAppendDuringCompaction_ReportsTheBusyStoreInsteadOfQueuing()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        SeedDeferredWriteLogs(storage);
        Task maintenance;
        using (PinnedCompaction compaction = await PinnedCompaction.StartAsync(storage, database.Path))
        {
            maintenance = compaction.Maintenance;
            Stopwatch elapsed = Stopwatch.StartNew();

            Assert.Throws<IOException>(() => storage.AppendLogOrThrow("Error", "ApplicationLifecycle", "terminating", null));

            Assert.True(elapsed.Elapsed < ForegroundReadDeadline, $"The strict append waited {elapsed.Elapsed}.");
            Assert.Equal(0, storage.CaptureMetrics().PendingLogEntries);
            Assert.False(maintenance.IsCompleted);
        }

        await maintenance.WaitAsync(TestTimeouts.Completion);
    }

    /// <summary>
    /// Verifies a full queue makes the next append wait for the writer monitor instead of dropping it,
    /// and that every accepted entry is persisted once maintenance ends.
    /// </summary>
    [Fact]
    public async Task FullDeferredQueue_AppliesBackpressureWithoutDroppingEntries()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        SeedDeferredWriteLogs(storage);
        Task maintenance;
        Task overflow;
        using (PinnedCompaction compaction = await PinnedCompaction.StartAsync(storage, database.Path))
        {
            maintenance = compaction.Maintenance;
            for (int index = 0; index < LogStorageService.PendingLogCapacity; index++)
            {
                storage.AppendLog("Info", "Backpressure", "queued " + index.ToString(CultureInfo.InvariantCulture), null);
            }

            overflow = Task.Run(() => storage.AppendLog("Info", "Backpressure", "overflow", null));
            Assert.False(await Task.WhenAny(overflow, Task.Delay(TimeSpan.FromMilliseconds(300))) == overflow,
                "An append beyond the queue capacity must wait for the writer monitor.");
            Assert.False(maintenance.IsCompleted);
        }

        await Task.WhenAll(maintenance, overflow).WaitAsync(TestTimeouts.Completion);
        Assert.Equal(20 + LogStorageService.PendingLogCapacity + 1, storage.GetStorageSummary().LogCount);
        Assert.Equal("overflow", storage.GetLogs(1, source: "Backpressure")[0].Message);
    }

    /// <summary>
    /// Verifies a synchronous append made while entries are still queued writes those entries first, so
    /// insertion order matches acceptance order even when the drain has not run yet.
    /// </summary>
    [Fact]
    public async Task SynchronousAppendWhileEntriesAreQueued_WritesTheQueuedEntriesFirst()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Seed", "initialize", null);
        object monitor = ReadWriterMonitor(storage);
        using ManualResetEventSlim held = new();
        using ManualResetEventSlim queued = new();
        Exception? holderFailure = null;
        // The monitor is thread-affine and reentrant: the holder keeps the drain waiting, then appends itself.
        Thread holder = new(() =>
        {
            lock (monitor)
            {
                held.Set();
                if (!queued.Wait(TestTimeouts.Completion))
                {
                    holderFailure = new TimeoutException("The queued appends never finished.");
                    return;
                }

                try
                {
                    storage.AppendLog("Info", "Order", "synchronous", null);
                }
                catch (Exception failure)
                {
                    holderFailure = failure;
                }
            }
        });
        holder.Start();
        Assert.True(held.Wait(TestTimeouts.Completion));

        storage.AppendLog("Info", "Order", "queued 1", null);
        storage.AppendLog("Info", "Order", "queued 2", null);
        queued.Set();
        Assert.True(holder.Join(TestTimeouts.Completion));

        Assert.Null(holderFailure);
        await WaitForLogCountAsync(storage, 4);
        Assert.Equal(["queued 1", "queued 2", "synchronous"], ReadMessagesInInsertionOrder(database.Path, "Order"));
    }

    private static string[] ReadMessagesInInsertionOrder(string path, string source)
    {
        using SqliteConnection connection = new($"Data Source={path};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Message FROM Logs WHERE Source = $source ORDER BY Id;";
        command.Parameters.AddWithValue("$source", source);
        using SqliteDataReader reader = command.ExecuteReader();
        List<string> messages = [];
        while (reader.Read()) { messages.Add(reader.GetString(0)); }
        return [.. messages];
    }

    /// <summary>Verifies disposal waits for deferred entries and leaves every accepted entry on disk.</summary>
    [Fact]
    public async Task DisposeAfterDeferral_WritesEveryAcceptedEntry()
    {
        using TempDatabase database = new();
        LogStorageService storage = new(database.Path, static () => "profile-a");
        SeedDeferredWriteLogs(storage);
        Task maintenance;
        using (PinnedCompaction compaction = await PinnedCompaction.StartAsync(storage, database.Path))
        {
            maintenance = compaction.Maintenance;
            for (int index = 0; index < 50; index++)
            {
                storage.AppendLog("Info", "Dispose", "queued " + index.ToString(CultureInfo.InvariantCulture), null);
            }
        }

        await maintenance.WaitAsync(TestTimeouts.Completion);
        await storage.DisposeAsync().AsTask().WaitAsync(TestTimeouts.Completion);

        using SqliteConnection connection = new($"Data Source={database.Path};Pooling=False");
        connection.Open();
        using SqliteCommand count = connection.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM Logs WHERE Source = 'Dispose';";
        Assert.Equal(50L, Convert.ToInt64(count.ExecuteScalar(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task FailedDeferredDrainDoesNotPreventDatabaseRemoval()
    {
        using TempDatabase database = new();
        LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Setup", "initialized", null);
        using (SqliteConnection connection = new($"Data Source={database.Path};Pooling=False"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "CREATE TRIGGER refuse BEFORE INSERT ON Logs BEGIN SELECT RAISE(ABORT, 'refused'); END;";
            command.ExecuteNonQuery();
        }

        object monitor = ReadWriterMonitor(storage);
        lock (monitor)
        {
            Thread writer = new(() => storage.AppendLog("Info", "Deferred", "pending", null));
            writer.Start();
            Assert.True(writer.Join(TestTimeouts.Completion));
            Assert.Equal(1, storage.CaptureMetrics().PendingLogEntries);
        }
        await storage.DisposeAsync().AsTask().WaitAsync(TestTimeouts.Completion);
        File.Delete(database.Path);
        Assert.False(File.Exists(database.Path));
    }

    private static async Task WaitForLogCountAsync(LogStorageService storage, long expected)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (storage.GetStorageSummary().LogCount < expected)
        {
            Assert.True(waited.Elapsed < TestTimeouts.Completion, "Deferred log entries were never written.");
            await Task.Delay(10);
        }
    }

    private static void SeedDeferredWriteLogs(LogStorageService storage)
    {
        for (int index = 0; index < 20; index++)
        {
            storage.AppendLog("Info", "Seed", "entry " + index.ToString(CultureInfo.InvariantCulture), null);
        }
    }

    /// <summary>Holds a WAL reader so a compaction keeps the writer monitor until the scope is disposed.</summary>
    private sealed class PinnedCompaction : IDisposable
    {
        private readonly SqliteConnection _reader;
        private readonly SqliteTransaction _snapshot;

        private PinnedCompaction(SqliteConnection reader, SqliteTransaction snapshot, Task maintenance)
        {
            _reader = reader;
            _snapshot = snapshot;
            Maintenance = maintenance;
        }

        public Task Maintenance { get; }

        public static async Task<PinnedCompaction> StartAsync(LogStorageService storage, string path)
        {
            SqliteConnection reader = new($"Data Source={path}");
            reader.Open();
            SqliteTransaction snapshot = reader.BeginTransaction(deferred: true);
            using (SqliteCommand touch = reader.CreateCommand())
            {
                touch.CommandText = "SELECT COUNT(*) FROM Logs;";
                _ = touch.ExecuteScalar();
            }

            Task maintenance = Task.Run(() => storage.CleanupToLogCount(1_000_000));
            await WaitUntilMonitorIsHeldAsync(ReadWriterMonitor(storage), maintenance);
            return new PinnedCompaction(reader, snapshot, maintenance);
        }

        public void Dispose()
        {
            _snapshot.Dispose();
            _reader.Dispose();
        }
    }
}
