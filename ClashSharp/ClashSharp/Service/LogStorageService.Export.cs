using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.Diagnostics;
using ClashSharp.Model;
using ClashSharp.Model.Rules;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Service;

public sealed partial class LogStorageService
{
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

    private static void EnsureExportDestinationHasNoRecoveryFiles(string databasePath)
    {
        if (File.Exists(databasePath + "-wal") || File.Exists(databasePath + "-shm")
            || File.Exists(databasePath + "-journal"))
        {
            throw new IOException("The export destination has SQLite recovery files and cannot be replaced.");
        }
    }
}
