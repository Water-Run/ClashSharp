using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.Model;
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
    private readonly Func<string> _getHealthProfileId;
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
    internal LogStorageService(string databasePath, Func<string> getActiveProfileId, Func<string>? getHealthProfileId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        _databasePath = Path.GetFullPath(databasePath);
        _getActiveProfileId = getActiveProfileId ?? throw new ArgumentNullException(nameof(getActiveProfileId));
        _getHealthProfileId = getHealthProfileId ?? _getActiveProfileId;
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
        catch (Exception failure) when (failure is SqliteException or IOException or UnauthorizedAccessException)
        {
            // A damaged or full log store must not prevent shutdown or the user's data removal.
            // No writer remains at this point. Count the final loss without logging back to SQLite.
            lock (_pendingGate)
            {
                System.Threading.Interlocked.Add(ref _unwrittenLogEntries, _pendingLogs.Count);
                _pendingLogs.Clear();
                _pendingFailure = null;
            }
            System.Diagnostics.Debug.WriteLine($"Clash# log drain failed during shutdown ({failure.GetType().Name}).");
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
            using (SqliteConnection connection = OpenUnpooledConnection())
            {
                LogStorageSchema.EnsureCreated(connection);
            }
            // Publish only after the schema connection has completed its final WAL checkpoint.
            _isInitialized = true;
        }
    }

    /// <summary>Opens one unpooled connection inside a deferred read transaction without taking the writer monitor.</summary>
    /// <returns>A snapshot owning its connection. Dispose it to end the transaction and close the connection.</returns>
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
    /// transaction (rollback releases the snapshot) and closes the unpooled connection.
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
            try { _transaction.Dispose(); }
            finally { Connection.Dispose(); }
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
        return OpenOwnedConnection(_unpooledConnectionString);
    }

    /// <summary>Opens a SQLite connection to the configured database path.</summary>
    /// <returns>An open <see cref="SqliteConnection"/> instance owned by the caller.</returns>
    private SqliteConnection OpenConnection()
    {
        return OpenOwnedConnection(_connectionString);
    }

    private static SqliteConnection OpenOwnedConnection(string connectionString)
    {
        SqliteConnection connection = new(connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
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

    private string GetActiveProfileId()
    {
        return _getActiveProfileId();
    }

}
