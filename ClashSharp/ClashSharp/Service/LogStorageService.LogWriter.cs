using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Diagnostics;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

public sealed partial class LogStorageService
{
    /// <summary>Writes one application log record to persistent SQLite storage.</summary>
    /// <param name="level">Log severity level. Must not be null or whitespace.</param>
    /// <param name="source">Log source component. Must not be null or whitespace.</param>
    /// <param name="message">Primary log message. Must not be null or whitespace.</param>
    /// <param name="detail">Optional detail text; may be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="level"/>, <paramref name="source"/>, or <paramref name="message"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="level"/>, <paramref name="source"/>, or <paramref name="message"/> is whitespace.</exception>
    public void AppendLog(string level, string source, string message, string? detail) =>
        AppendLogCore(level, source, message, detail, reportStorageFailure: false);

    /// <inheritdoc />
    public void AppendLogOrThrow(string level, string source, string message, string? detail) =>
        AppendLogCore(level, source, message, detail, reportStorageFailure: true);

    private void AppendLogCore(string level, string source, string message, string? detail, bool reportStorageFailure)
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
        bool entered = draining && !reportStorageFailure
            ? Monitor.TryEnter(_syncLock)
            : Monitor.TryEnter(_syncLock, LogWriterWait);
        if (!entered)
        {
            // A deferred entry lives only in memory until a drain writes it, and the strict caller may be a
            // process that is about to exit; it falls back to its own record instead of waiting.
            if (reportStorageFailure)
            {
                throw new IOException("Log storage is busy; the entry was not written.");
            }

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
            ReportUnwrittenLogEntries();
        }
        catch (Exception failure) when (!reportStorageFailure
            && failure is SqliteException or IOException or UnauthorizedAccessException)
        {
            // Diagnostics must not turn the caller's handled failure into a new one. Callers log from catch
            // blocks, event handlers and startup recovery, so a full disk or a damaged database used to make all
            // of them throw. The entry is dropped and counted; queued entries stay queued for the next write.
            Interlocked.Increment(ref _unwrittenLogEntries);
        }
        finally
        {
            Monitor.Exit(_syncLock);
        }
    }

    /// <summary>Records how many entries were dropped since the last write that succeeded; the caller holds the writer monitor.</summary>
    private void ReportUnwrittenLogEntries()
    {
        long unwritten = Interlocked.Exchange(ref _unwrittenLogEntries, 0);
        if (unwritten == 0)
        {
            return;
        }

        try
        {
            WriteLogs(new PendingLog(
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                "Warning",
                "LogStorage",
                PersistedLogText.Normalize(
                    $"{unwritten.ToString(System.Globalization.CultureInfo.InvariantCulture)} log entries could not be written because log storage failed."),
                string.Empty));
        }
        catch (Exception failure) when (failure is SqliteException or IOException or UnauthorizedAccessException)
        {
            Interlocked.Add(ref _unwrittenLogEntries, unwritten);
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
                // No caller is waiting. Keep the entries; the next synchronous writer retries them (a repeated
                // failure only drops and counts that writer's own entry). Disposal makes a final
                // attempt before recording any loss and releasing the database.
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
}
