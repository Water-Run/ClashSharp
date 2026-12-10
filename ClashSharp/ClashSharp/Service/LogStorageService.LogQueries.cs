using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.Diagnostics;
using ClashSharp.Model;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

public sealed partial class LogStorageService
{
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
}
