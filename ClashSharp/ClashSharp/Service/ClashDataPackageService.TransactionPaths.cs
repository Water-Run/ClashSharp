using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Settings;

namespace ClashSharp.Service;

internal sealed partial class ClashDataPackageService
{
    private FileStream AcquireTransactionLock()
    {
        Directory.CreateDirectory(_localDataDirectory);
        EnsureNotReparsePoint(_localDataDirectory, "local data directory");
        string lockPath = Path.Combine(_localDataDirectory, TransactionLockFileName);
        EnsureExistingPathIsNotReparsePoint(lockPath, "transaction lock");
        return new FileStream(
            lockPath,
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 1,
            FileOptions.DeleteOnClose | FileOptions.WriteThrough);
    }

    private void EnsureTransactionRoot()
    {
        string root = GetTransactionRoot();
        bool rootAlreadyExisted = Directory.Exists(root);
        EnsureExistingPathIsNotReparsePoint(root, "transaction root");
        Directory.CreateDirectory(root);
        EnsureNotReparsePoint(root, "transaction root");
        string ownerPath = Path.Combine(root, TransactionOwnerFileName);
        if (!File.Exists(ownerPath))
        {
            if (Directory.Exists(ownerPath)
                || rootAlreadyExisted && Directory.EnumerateFileSystemEntries(root).Any())
            {
                throw new InvalidDataException(
                    "The data transaction directory is not owned by Clash#.");
            }

            WriteBytesDurably(ownerPath, StrictUtf8.GetBytes(TransactionOwnerIdentity));
        }

        ValidateOwnerFile(ownerPath, TransactionOwnerIdentity, "transaction root owner");
    }

    private void CreateOwnedOperationDirectory(Guid operationId)
    {
        EnsureTransactionRoot();
        string operationDirectory = GetOperationDirectory(operationId);
        if (Directory.Exists(operationDirectory) || File.Exists(operationDirectory))
        {
            throw new InvalidDataException("The data transaction operation path already exists.");
        }

        Directory.CreateDirectory(operationDirectory);
        bool ownershipEstablished = false;
        try
        {
            EnsureNotReparsePoint(operationDirectory, "transaction staging directory");
            string ownerPath = Path.Combine(operationDirectory, OperationOwnerFileName);
            WriteBytesDurably(ownerPath, StrictUtf8.GetBytes(GetOperationOwnerIdentity(operationId)));
            EnsureOperationDirectoryOwned(operationId);
            ownershipEstablished = true;
        }
        finally
        {
            if (!ownershipEstablished && Directory.Exists(operationDirectory))
            {
                DeleteTransactionDirectory(operationDirectory);
            }
        }
    }

    private void EnsureOperationDirectoryOwned(Guid operationId)
    {
        string operationDirectory = GetOperationDirectory(operationId);
        EnsureNotReparsePoint(operationDirectory, "transaction operation directory");
        ValidateOwnerFile(
            Path.Combine(operationDirectory, OperationOwnerFileName),
            GetOperationOwnerIdentity(operationId),
            "transaction operation owner");
    }

    private static void ValidateOwnerFile(string path, string expectedIdentity, string description)
    {
        EnsureNotReparsePoint(path, description);
        FileInfo ownerFile = new(path);
        if (ownerFile.Length <= 0 || ownerFile.Length > 256)
        {
            throw new InvalidDataException($"Data package {description} is invalid.");
        }

        string identity;
        try
        {
            identity = StrictUtf8.GetString(File.ReadAllBytes(path));
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException($"Data package {description} is invalid.", exception);
        }

        if (!StringComparer.Ordinal.Equals(identity, expectedIdentity))
        {
            throw new InvalidDataException($"Data package {description} is invalid.");
        }
    }

    private static string GetOperationOwnerIdentity(Guid operationId) =>
        $"{TransactionOwnerIdentity}/{operationId:N}";

    private string GetTransactionRoot()
    {
        string root = Path.GetFullPath(Path.Combine(_localDataDirectory, TransactionDirectoryName));
        EnsurePathWithinLocalData(root);
        return root;
    }

    private string GetManifestPath() => Path.Combine(GetTransactionRoot(), TransactionManifestFileName);

    private string GetOperationDirectory(Guid operationId) =>
        Path.Combine(GetTransactionRoot(), operationId.ToString("N"));

    private bool IsTransactionInfrastructurePath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string lockPath = Path.GetFullPath(Path.Combine(_localDataDirectory, TransactionLockFileName));
        string transactionRoot = Path.GetFullPath(GetTransactionRoot());
        return StringComparer.OrdinalIgnoreCase.Equals(fullPath, lockPath)
            || StringComparer.OrdinalIgnoreCase.Equals(fullPath, transactionRoot)
            || fullPath.StartsWith(EnsureTrailingSeparator(transactionRoot), StringComparison.OrdinalIgnoreCase);
    }

    private static string GetExpectedStagedRelativePath(Guid operationId, int index) =>
        $"{operationId:N}/payload-{index:D8}.new";

    private static string GetExpectedBackupRelativePath(Guid operationId, int index) =>
        $"{operationId:N}/backup-{index:D8}.old";

    private string ResolveTransactionRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)
            || relativePath.Length > MaxTransactionRelativePathChars
            || Path.IsPathRooted(relativePath)
            || relativePath.Contains('\0', StringComparison.Ordinal))
        {
            throw new InvalidDataException("Data transaction manifest has an unsafe recovery path.");
        }

        string root = EnsureTrailingSeparator(GetTransactionRoot());
        string fullPath = Path.GetFullPath(Path.Combine(
            root,
            relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Data transaction manifest has an unsafe recovery path.");
        }

        EnsurePathHasNoReparsePoints(Path.TrimEndingDirectorySeparator(root), fullPath);
        return fullPath;
    }

    private string ResolveManifestTargetPath(string relativePath)
    {
        string targetPath = ResolveImportFilePath(relativePath);
        EnsurePathWithinLocalData(targetPath);
        return targetPath;
    }

    private string GetTargetRelativePath(string targetPath)
    {
        EnsurePathWithinLocalData(targetPath);
        string relativePath = Path.GetRelativePath(_localDataDirectory, targetPath).Replace('\\', '/');
        if (relativePath.Length > MaxTransactionRelativePathChars)
        {
            throw new InvalidDataException("Data package target path exceeds the transaction limit.");
        }

        return relativePath;
    }

    private void EnsurePathWithinLocalData(string path)
    {
        string root = EnsureTrailingSeparator(Path.GetFullPath(_localDataDirectory));
        string fullPath = Path.GetFullPath(path);
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Data transaction path escapes the local data directory.");
        }
    }

    private void EnsureImportTargetIsStillSafe(string targetPath)
    {
        string root = EnsureTrailingSeparator(Path.GetFullPath(_localDataDirectory));
        EnsurePathWithinLocalData(targetPath);
        EnsureImportPathHasNoReparsePoints(root, targetPath);
    }

    private static void EnsurePathHasNoReparsePoints(string root, string targetPath)
    {
        string relativePath = Path.GetRelativePath(root, targetPath);
        string currentPath = root;
        foreach (string segment in relativePath.Split(
            Path.DirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries))
        {
            currentPath = Path.Combine(currentPath, segment);
            try
            {
                EnsureNotReparsePoint(currentPath, "transaction recovery path");
            }
            catch (FileNotFoundException)
            {
                break;
            }
            catch (DirectoryNotFoundException)
            {
                break;
            }
        }
    }

    private static void EnsureExistingPathIsNotReparsePoint(string path, string description)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            EnsureNotReparsePoint(path, description);
        }
    }

    private static void EnsureNotReparsePoint(string path, string description)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"Data package {description} cannot be a reparse point.");
        }
    }
}
