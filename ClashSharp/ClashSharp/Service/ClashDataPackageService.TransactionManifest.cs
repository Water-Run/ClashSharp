using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Settings;

namespace ClashSharp.Service;

internal sealed partial class ClashDataPackageService
{
    private void PersistManifest(DataPackageTransactionManifest manifest)
    {
        manifest.ManifestSha256 = ComputeManifestHash(manifest);
        ValidateManifest(manifest);
        string json = JsonSerializer.Serialize(manifest, TransactionJsonOptions);
        int encodedLength = StrictUtf8.GetByteCount(json) + 1;
        if (encodedLength > MaxTransactionManifestBytes)
        {
            throw new InvalidDataException("Data transaction manifest exceeds the size limit.");
        }

        EnsureTransactionRoot();
        string manifestPath = GetManifestPath();
        EnsureExistingPathIsNotReparsePoint(manifestPath, "transaction manifest");
        DurableAtomicFile.WriteText(manifestPath, json);
        EnsureNotReparsePoint(manifestPath, "transaction manifest");
    }

    private DataPackageTransactionManifest? LoadManifest()
    {
        string manifestPath = GetManifestPath();
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        EnsureTransactionRoot();
        EnsureNotReparsePoint(manifestPath, "transaction manifest");
        FileInfo manifestFile = new(manifestPath);
        if (manifestFile.Length <= 0 || manifestFile.Length > MaxTransactionManifestBytes)
        {
            throw new InvalidDataException("Data transaction manifest has an invalid size.");
        }

        byte[] bytes = File.ReadAllBytes(manifestPath);
        string json;
        try
        {
            json = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Data transaction manifest is not valid UTF-8.", exception);
        }

        DataPackageTransactionManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<DataPackageTransactionManifest>(
                json,
                TransactionJsonOptions)
                ?? throw new InvalidDataException("Data transaction manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Data transaction manifest is invalid.", exception);
        }

        return manifest;
    }

    private void ValidateManifest(DataPackageTransactionManifest manifest)
    {
        if (manifest.Version != TransactionManifestVersion
            || manifest.OperationId == Guid.Empty
            || !IsSha256(manifest.ManifestSha256)
            || !CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(manifest.ManifestSha256),
                Convert.FromHexString(ComputeManifestHash(manifest)))
            || !Enum.IsDefined(manifest.Kind)
            || !Enum.IsDefined(manifest.Phase)
            || manifest.Files is null
            || manifest.Files.Count > MaxPackageFileCount)
        {
            throw new InvalidDataException("Data transaction manifest metadata is invalid.");
        }

        bool phaseMatchesKind = manifest.Kind switch
        {
            DataPackageTransactionKind.Import => manifest.Phase is
                DataPackageTransactionPhase.ImportPrepared
                or DataPackageTransactionPhase.ImportSettingsApplying
                or DataPackageTransactionPhase.ImportFilesApplying
                or DataPackageTransactionPhase.ImportApplied
                or DataPackageTransactionPhase.RollbackApplying
                or DataPackageTransactionPhase.CommitCleanup
                or DataPackageTransactionPhase.RollbackCleanup,
            DataPackageTransactionKind.ResetSettings => manifest.Phase is
                DataPackageTransactionPhase.ResetPrepared
                or DataPackageTransactionPhase.ResetSettingsApplied
                or DataPackageTransactionPhase.RollbackApplying
                or DataPackageTransactionPhase.CommitCleanup
                or DataPackageTransactionPhase.RollbackCleanup,
            _ => false,
        };
        if (!phaseMatchesKind
            || manifest.Kind == DataPackageTransactionKind.ResetSettings && manifest.Files.Count != 0)
        {
            throw new InvalidDataException("Data transaction manifest phase is invalid.");
        }

        manifest.PreviousSettings = ValidateSettingsGeneration(manifest.PreviousSettings);
        if (manifest.DesiredSettings is not null)
        {
            manifest.DesiredSettings = ValidateSettingsGeneration(manifest.DesiredSettings);
        }

        if (manifest.Kind == DataPackageTransactionKind.Import && manifest.DesiredSettings is null
            || manifest.Kind == DataPackageTransactionKind.ResetSettings
                && manifest.Phase is DataPackageTransactionPhase.ResetSettingsApplied
                    or DataPackageTransactionPhase.CommitCleanup
                && manifest.DesiredSettings is null)
        {
            throw new InvalidDataException("Data transaction manifest has no desired settings generation.");
        }

        HashSet<string> targetPaths = new(StringComparer.OrdinalIgnoreCase);
        long totalStagedBytes = 0;
        long totalBackupBytes = 0;
        for (int index = 0; index < manifest.Files.Count; index++)
        {
            DataPackageTransactionFile file = manifest.Files[index]
                ?? throw new InvalidDataException("Data transaction manifest has a null file target.");
            if (string.IsNullOrWhiteSpace(file.TargetRelativePath)
                || file.TargetRelativePath.Length > MaxTransactionRelativePathChars
                || file.StagedLength < 0
                || file.StagedLength > MaxPackageEntryBytes
                || totalStagedBytes > MaxPackageDecodedBytes - file.StagedLength
                || !IsSha256(file.StagedSha256)
                || !StringComparer.Ordinal.Equals(
                    file.StagedRelativePath,
                    GetExpectedStagedRelativePath(manifest.OperationId, index)))
            {
                throw new InvalidDataException("Data transaction manifest has an invalid staged file.");
            }

            string targetPath = ResolveManifestTargetPath(file.TargetRelativePath);
            string canonicalRelativePath = GetTargetRelativePath(targetPath);
            if (!StringComparer.Ordinal.Equals(canonicalRelativePath, file.TargetRelativePath)
                || !targetPaths.Add(targetPath)
                || IsTransactionInfrastructurePath(targetPath)
                || !IsProxyConfigurationImportPath(targetPath)
                || IsRuntimeOwnedPath(targetPath))
            {
                throw new InvalidDataException("Data transaction manifest has an unsafe target path.");
            }

            totalStagedBytes += file.StagedLength;

            _ = ResolveTransactionRelativePath(file.StagedRelativePath);
            if (file.HadOriginal)
            {
                if (file.BackupLength < 0
                    || file.BackupLength > MaxTransactionBackupFileBytes
                    || totalBackupBytes > MaxTransactionBackupBytes - file.BackupLength
                    || !IsSha256(file.BackupSha256)
                    || !StringComparer.Ordinal.Equals(
                        file.BackupRelativePath,
                        GetExpectedBackupRelativePath(manifest.OperationId, index)))
                {
                    throw new InvalidDataException("Data transaction manifest has an invalid backup file.");
                }

                _ = ResolveTransactionRelativePath(file.BackupRelativePath!);
                totalBackupBytes += file.BackupLength;
            }
            else if (file.BackupRelativePath is not null
                || file.BackupSha256 is not null
                || file.BackupLength != 0)
            {
                throw new InvalidDataException("Data transaction manifest has an unexpected backup file.");
            }
        }

        if (manifest.Phase is not DataPackageTransactionPhase.CommitCleanup
            and not DataPackageTransactionPhase.RollbackCleanup)
        {
            EnsureOperationDirectoryOwned(manifest.OperationId);
        }
    }

    private static string ComputeManifestHash(DataPackageTransactionManifest manifest)
    {
        string previousHash = manifest.ManifestSha256;
        try
        {
            manifest.ManifestSha256 = string.Empty;
            byte[] canonicalBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, TransactionJsonOptions);
            return Convert.ToHexString(SHA256.HashData(canonicalBytes)).ToLowerInvariant();
        }
        finally
        {
            manifest.ManifestSha256 = previousHash;
        }
    }

    private static Dictionary<string, string> ValidateSettingsGeneration(
        Dictionary<string, string>? settings)
    {
        if (settings is null || settings.Count != SettingDescriptors.Length)
        {
            throw new InvalidDataException("Data transaction settings generation is incomplete.");
        }

        Dictionary<string, string> normalized = new(StringComparer.Ordinal);
        foreach (SettingDescriptor descriptor in SettingDescriptors)
        {
            if (!settings.TryGetValue(descriptor.Name, out string? value))
            {
                throw new InvalidDataException("Data transaction settings generation is incomplete.");
            }

            normalized.Add(descriptor.Name, descriptor.Normalize(value));
        }

        return normalized;
    }

    private sealed class DataPackageTransactionManifest
    {
        public int Version { get; set; }

        public string ManifestSha256 { get; set; } = string.Empty;

        public Guid OperationId { get; set; }

        public DataPackageTransactionKind Kind { get; set; }

        public DataPackageTransactionPhase Phase { get; set; }

        public Dictionary<string, string> PreviousSettings { get; set; } = new(StringComparer.Ordinal);

        public Dictionary<string, string>? DesiredSettings { get; set; }

        public List<DataPackageTransactionFile> Files { get; set; } = [];
    }

    private sealed class DataPackageTransactionFile
    {
        public string TargetRelativePath { get; set; } = string.Empty;

        public string StagedRelativePath { get; set; } = string.Empty;

        public string StagedSha256 { get; set; } = string.Empty;

        public long StagedLength { get; set; }

        public bool HadOriginal { get; set; }

        public string? BackupRelativePath { get; set; }

        public string? BackupSha256 { get; set; }

        public long BackupLength { get; set; }
    }
}
