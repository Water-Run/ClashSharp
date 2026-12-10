using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;

namespace ClashSharp.Service;

internal sealed partial class ClashDataPackageService
{
    private void ReconcilePendingTransactionUnderLock(
        MutationAdmissionLease? admissionLease)
    {
        DataPackageTransactionManifest? manifest = LoadManifest();
        if (manifest is null)
        {
            CleanupOrphanedTransactionDirectories(activeOperationId: null);
            return;
        }

        ValidateManifest(manifest);
        if (manifest.Phase is DataPackageTransactionPhase.CommitCleanup
            or DataPackageTransactionPhase.RollbackCleanup)
        {
            CleanupTransaction(manifest);
            return;
        }

        if (manifest.Phase == DataPackageTransactionPhase.RollbackApplying
            || manifest.Kind == DataPackageTransactionKind.ResetSettings
                && manifest.Phase == DataPackageTransactionPhase.ResetPrepared)
        {
            Rollback(manifest, admissionLease);
            return;
        }

        try
        {
            if (manifest.Kind == DataPackageTransactionKind.Import)
            {
                ApplyImportForward(manifest, admissionLease);
            }
            else
            {
                ApplyResetForward(manifest, admissionLease);
            }
        }
        catch (Exception forwardFailure) when (ShouldRecoverInProcess(forwardFailure))
        {
            Exception? rollbackFailure = TryRollback(manifest, admissionLease);
            if (rollbackFailure is not null)
            {
                throw new AggregateException(
                    "Pending data transaction could neither complete nor roll back.",
                    forwardFailure,
                    rollbackFailure);
            }

            return;
        }

        // Commit is a durable phase transition. Once recorded, cleanup can be retried but the
        // forward/rollback decision can no longer be reinterpreted.
        CommitTransaction(manifest);
    }

    private void ApplyImportForward(
        DataPackageTransactionManifest manifest,
        MutationAdmissionLease? admissionLease)
    {
        manifest.Phase = DataPackageTransactionPhase.ImportSettingsApplying;
        PersistManifest(manifest);
        ImportSettings(manifest.DesiredSettings!, admissionLease);
        SignalCheckpoint(DataPackageTransactionCheckpoint.ImportSettingsApplied);

        manifest.Phase = DataPackageTransactionPhase.ImportFilesApplying;
        PersistManifest(manifest);
        for (int index = 0; index < manifest.Files.Count; index++)
        {
            ApplyFileForward(manifest, manifest.Files[index], index);
            SignalCheckpoint(DataPackageTransactionCheckpoint.ImportFileApplied);
        }

        manifest.Phase = DataPackageTransactionPhase.ImportApplied;
        PersistManifest(manifest);
        SignalCheckpoint(DataPackageTransactionCheckpoint.TransactionApplied);
    }

    private void ApplyResetForward(
        DataPackageTransactionManifest manifest,
        MutationAdmissionLease? admissionLease)
    {
        if (manifest.DesiredSettings is null)
        {
            throw new InvalidDataException(
                "A reset transaction cannot complete forward before its desired generation is durable.");
        }

        RestoreSettings(manifest.DesiredSettings, admissionLease);
        manifest.Phase = DataPackageTransactionPhase.ResetSettingsApplied;
        PersistManifest(manifest);
    }

    private void ApplyFileForward(
        DataPackageTransactionManifest manifest,
        DataPackageTransactionFile file,
        int index)
    {
        string targetPath = ResolveManifestTargetPath(file.TargetRelativePath);
        EnsureImportTargetIsStillSafe(targetPath);
        if (FileMatches(targetPath, file.StagedLength, file.StagedSha256))
        {
            return;
        }

        if (File.Exists(targetPath))
        {
            bool matchesOriginal = file.HadOriginal
                && FileMatches(targetPath, file.BackupLength, file.BackupSha256!);
            if (!matchesOriginal)
            {
                throw new IOException(
                    $"Import target '{file.TargetRelativePath}' changed outside the pending transaction.");
            }
        }
        else if (Directory.Exists(targetPath))
        {
            throw new IOException(
                $"Import target '{file.TargetRelativePath}' became a directory.");
        }

        string stagedPath = ResolveTransactionRelativePath(file.StagedRelativePath);
        ReplaceTargetDurably(
            manifest.OperationId,
            index,
            stagedPath,
            file.StagedLength,
            file.StagedSha256,
            targetPath);
    }

    private Exception? TryRollback(
        DataPackageTransactionManifest manifest,
        MutationAdmissionLease? admissionLease)
    {
        try
        {
            manifest.Phase = DataPackageTransactionPhase.RollbackApplying;
            PersistManifest(manifest);
            SignalCheckpoint(DataPackageTransactionCheckpoint.RollbackPersisted);
            Rollback(manifest, admissionLease);
            return null;
        }
        catch (Exception rollbackFailure) when (ShouldRecoverInProcess(rollbackFailure))
        {
            return rollbackFailure;
        }
    }

    private void Rollback(
        DataPackageTransactionManifest manifest,
        MutationAdmissionLease? admissionLease)
    {
        RestoreSettings(manifest.PreviousSettings, admissionLease);
        for (int index = manifest.Files.Count - 1; index >= 0; index--)
        {
            RollbackFile(manifest, manifest.Files[index], index);
            SignalCheckpoint(DataPackageTransactionCheckpoint.RollbackFileApplied);
        }

        manifest.Phase = DataPackageTransactionPhase.RollbackCleanup;
        PersistManifest(manifest);
        CleanupTransaction(manifest);
    }

    private void RollbackFile(
        DataPackageTransactionManifest manifest,
        DataPackageTransactionFile file,
        int index)
    {
        string targetPath = ResolveManifestTargetPath(file.TargetRelativePath);
        EnsureImportTargetIsStillSafe(targetPath);
        if (file.HadOriginal)
        {
            if (FileMatches(targetPath, file.BackupLength, file.BackupSha256!))
            {
                return;
            }

            if (File.Exists(targetPath)
                && !FileMatches(targetPath, file.StagedLength, file.StagedSha256))
            {
                throw new IOException(
                    $"Import target '{file.TargetRelativePath}' changed outside the pending rollback.");
            }

            string backupPath = ResolveTransactionRelativePath(file.BackupRelativePath!);
            ReplaceTargetDurably(
                manifest.OperationId,
                index,
                backupPath,
                file.BackupLength,
                file.BackupSha256!,
                targetPath);
            return;
        }

        if (!File.Exists(targetPath))
        {
            if (Directory.Exists(targetPath))
            {
                throw new IOException(
                    $"Import target '{file.TargetRelativePath}' became a directory.");
            }

            return;
        }

        if (!FileMatches(targetPath, file.StagedLength, file.StagedSha256))
        {
            throw new IOException(
                $"Import target '{file.TargetRelativePath}' changed outside the pending rollback.");
        }

        File.Delete(targetPath);
    }

    private void ReplaceTargetDurably(
        Guid operationId,
        int index,
        string sourcePath,
        long expectedLength,
        string expectedHash,
        string targetPath)
    {
        if (!FileMatches(sourcePath, expectedLength, expectedHash))
        {
            throw new InvalidDataException("A data transaction recovery payload is missing or corrupted.");
        }

        string? targetDirectory = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            throw new InvalidDataException("A data transaction target directory could not be resolved.");
        }

        Directory.CreateDirectory(targetDirectory);
        EnsureImportTargetIsStillSafe(targetPath);
        string temporaryPath = Path.Combine(
            targetDirectory,
            $".{Path.GetFileName(targetPath)}.data-transaction-{operationId:N}-{index:D8}.tmp");
        EnsurePathWithinLocalData(temporaryPath);
        EnsureExistingPathIsNotReparsePoint(temporaryPath, "replacement sidecar");
        try
        {
            (string copiedHash, long copiedLength) = CopyFileDurably(sourcePath, temporaryPath);
            if (copiedLength != expectedLength
                || !StringComparer.Ordinal.Equals(copiedHash, expectedHash))
            {
                throw new IOException("A data transaction recovery payload changed while it was copied.");
            }

            File.Move(temporaryPath, targetPath, overwrite: true);
            if (!FileMatches(targetPath, expectedLength, expectedHash))
            {
                throw new IOException("A data transaction target did not match its committed generation.");
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                EnsureNotReparsePoint(temporaryPath, "replacement sidecar");
                File.Delete(temporaryPath);
            }
        }
    }
}
