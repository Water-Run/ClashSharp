using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Settings;

namespace ClashSharp.Service;

internal sealed partial class ClashDataPackageService
{
    private static void WriteBytesDurably(string path, byte[] content)
    {
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidDataException("Data transaction staging directory could not be resolved.");
        }

        Directory.CreateDirectory(directory);
        using FileStream stream = new(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 64 * 1024,
            FileOptions.WriteThrough);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    private static (string Hash, long Length) CopyFileDurably(string sourcePath, string destinationPath)
    {
        EnsureNotReparsePoint(sourcePath, "recovery source");
        string? destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (string.IsNullOrWhiteSpace(destinationDirectory))
        {
            throw new InvalidDataException("Data transaction destination directory could not be resolved.");
        }

        Directory.CreateDirectory(destinationDirectory);
        using FileStream source = new(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);
        using FileStream destination = new(
            destinationPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 64 * 1024,
            FileOptions.WriteThrough);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[64 * 1024];
        long length = 0;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            destination.Write(buffer, 0, read);
            hash.AppendData(buffer, 0, read);
            length += read;
        }

        destination.Flush(flushToDisk: true);
        return (Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), length);
    }

    private static bool FileMatches(string path, long expectedLength, string expectedHash)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        EnsureNotReparsePoint(path, "transaction file");
        FileInfo file = new(path);
        if (file.Length != expectedLength)
        {
            return false;
        }

        using FileStream stream = new(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.SequentialScan);
        string actualHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        return StringComparer.Ordinal.Equals(actualHash, expectedHash);
    }

    private static string ComputeHash(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(static character =>
            character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private void CleanupOrphanedTransactionDirectories(Guid? activeOperationId)
    {
        string root = GetTransactionRoot();
        if (!Directory.Exists(root))
        {
            return;
        }

        EnsureTransactionRoot();
        int entries = 0;
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            if (++entries > MaxTransactionCleanupEntries)
            {
                throw new InvalidDataException("Data transaction cleanup entry limit was exceeded.");
            }

            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            {
                // Never traverse or delete an unproven orphan reparse point.
                continue;
            }

            string name = Path.GetFileName(directory);
            if (Guid.TryParseExact(name, "N", out Guid operationId)
                && operationId != activeOperationId)
            {
                string ownerPath = Path.Combine(directory, OperationOwnerFileName);
                if (File.Exists(ownerPath))
                {
                    try
                    {
                        EnsureOperationDirectoryOwned(operationId);
                        DeleteTransactionDirectory(directory);
                    }
                    catch (Exception exception) when (exception is
                        InvalidDataException or IOException or UnauthorizedAccessException)
                    {
                        // A foreign or damaged GUID directory has no valid ownership proof. Leave
                        // it untouched; it must not block recovery of the active manifest.
                    }
                }
            }
        }

        foreach (string file in Directory.EnumerateFiles(root))
        {
            if (++entries > MaxTransactionCleanupEntries)
            {
                throw new InvalidDataException("Data transaction cleanup entry limit was exceeded.");
            }

            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            string name = Path.GetFileName(file);
            if (!StringComparer.OrdinalIgnoreCase.Equals(name, TransactionManifestFileName)
                && name.StartsWith($".{TransactionManifestFileName}.", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
            }
        }
    }

    private void DeleteOwnedTransactionDirectory(Guid operationId)
    {
        string directory = GetOperationDirectory(operationId);
        if (!Directory.Exists(directory))
        {
            return;
        }

        EnsureOperationDirectoryOwned(operationId);
        DeleteTransactionDirectory(directory);
    }

    private void DeleteTransactionDirectoryForCleanup(DataPackageTransactionManifest manifest)
    {
        string directory = GetOperationDirectory(manifest.OperationId);
        if (!Directory.Exists(directory))
        {
            return;
        }

        string ownerPath = Path.Combine(directory, OperationOwnerFileName);
        if (File.Exists(ownerPath))
        {
            EnsureOperationDirectoryOwned(manifest.OperationId);
            DeleteTransactionDirectory(directory);
            return;
        }

        // A recursive directory deletion can remove the marker before another locked entry makes
        // it fail. In a terminal cleanup phase, the checksum-protected manifest still proves the
        // exact operation directory. Resume only when every survivor has an expected WAL name.
        EnsureNotReparsePoint(directory, "partially cleaned transaction directory");
        if (Directory.EnumerateDirectories(directory).Any())
        {
            throw new InvalidDataException(
                "A partially cleaned data transaction contains an unexpected directory.");
        }

        HashSet<string> expectedNames = new(StringComparer.OrdinalIgnoreCase)
        {
            OperationOwnerFileName,
        };
        foreach (DataPackageTransactionFile file in manifest.Files)
        {
            expectedNames.Add(Path.GetFileName(file.StagedRelativePath));
            if (file.BackupRelativePath is not null)
            {
                expectedNames.Add(Path.GetFileName(file.BackupRelativePath));
            }
        }

        foreach (string file in Directory.EnumerateFiles(directory))
        {
            EnsureNotReparsePoint(file, "partially cleaned transaction file");
            if (!expectedNames.Contains(Path.GetFileName(file)))
            {
                throw new InvalidDataException(
                    "A partially cleaned data transaction contains an unexpected file.");
            }
        }

        DeleteTransactionDirectory(directory);
    }

    private static void DeleteTransactionDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        int entries = 0;
        Stack<string> pending = new();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            string current = pending.Pop();
            EnsureNotReparsePoint(current, "transaction cleanup directory");
            foreach (string file in Directory.EnumerateFiles(current))
            {
                if (++entries > MaxTransactionCleanupEntries)
                {
                    throw new InvalidDataException("Data transaction cleanup entry limit was exceeded.");
                }

                EnsureNotReparsePoint(file, "transaction cleanup file");
            }

            foreach (string child in Directory.EnumerateDirectories(current))
            {
                if (++entries > MaxTransactionCleanupEntries)
                {
                    throw new InvalidDataException("Data transaction cleanup entry limit was exceeded.");
                }

                EnsureNotReparsePoint(child, "transaction cleanup directory");
                pending.Push(child);
            }
        }

        Directory.Delete(directory, recursive: true);
    }
}
