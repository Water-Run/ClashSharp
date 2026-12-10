using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Settings;

namespace ClashSharp.Service;

/// <summary>Observable durable cuts used only to simulate a process crash in transaction tests.</summary>
internal enum DataPackageTransactionCheckpoint
{
    ManifestPersisted = 0,
    ImportSettingsApplied = 1,
    ImportFileApplied = 2,
    TransactionApplied = 3,
    ResetMutationCompleted = 4,
    ResetSettingsApplied = 5,
    RollbackPersisted = 6,
    RollbackFileApplied = 7,
    TransactionCleanupStarting = 8,
    TransactionPayloadCleanupCompleted = 9,
}

/// <summary>Marks an injected failure as an abrupt process stop that must bypass in-process rollback.</summary>
internal sealed class DataPackageSimulatedCrashException(string message) : Exception(message);

/// <summary>
/// A retained settings/files generation whose external activation can still be committed or rolled back.
/// </summary>
internal sealed class DataPackageTransactionReceipt : IAsyncDisposable
{
    private readonly Func<bool, CancellationToken, Task> _complete;
    private readonly SemaphoreSlim _decisionGate = new(1, 1);
    private IDisposable? _transactionLease;
    private int _decision;
    private bool _completed;
    private bool _disposed;

    internal DataPackageTransactionReceipt(
        Guid operationId,
        IDisposable transactionLease,
        Func<bool, CancellationToken, Task> complete)
    {
        OperationId = operationId;
        _transactionLease = transactionLease ?? throw new ArgumentNullException(nameof(transactionLease));
        _complete = complete ?? throw new ArgumentNullException(nameof(complete));
    }

    public Guid OperationId { get; }

    public Task CommitAsync(CancellationToken cancellationToken) =>
        CompleteAsync(decision: 1, rollback: false, cancellationToken);

    public Task RollbackAsync(CancellationToken cancellationToken) =>
        CompleteAsync(decision: 2, rollback: true, cancellationToken);

    private async Task CompleteAsync(int decision, bool rollback, CancellationToken cancellationToken)
    {
        await _decisionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_decision != 0 && _decision != decision)
            {
                throw new InvalidOperationException(
                    "A data package transaction cannot change its completion decision.");
            }

            if (_completed)
            {
                return;
            }

            ObjectDisposedException.ThrowIf(_disposed, this);

            _decision = decision;
            await _complete(rollback, cancellationToken).ConfigureAwait(false);
            _completed = true;
            ReleaseTransactionLease();
        }
        finally
        {
            _decisionGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _decisionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ReleaseTransactionLease();
        }
        finally
        {
            _decisionGate.Release();
        }
    }

    private void ReleaseTransactionLease()
    {
        IDisposable? lease = Interlocked.Exchange(ref _transactionLease, null);
        lease?.Dispose();
    }
}

internal sealed partial class ClashDataPackageService
{
    private const int TransactionManifestVersion = 2;
    private const string TransactionDirectoryName = ".clashsharp-data-package-transaction";
    private const string TransactionLockFileName = ".clashsharp-data-package-transaction.lock";
    private const string TransactionManifestFileName = "manifest.json";
    private const string TransactionOwnerFileName = ".owner";
    private const string TransactionOwnerIdentity = "ClashSharp.DataPackageTransaction/1";
    private const string OperationOwnerFileName = ".operation-owner";
    private const int MaxTransactionManifestBytes = 16 * 1024 * 1024;
    private const int MaxTransactionRelativePathChars = 1024;
    private const long MaxTransactionBackupFileBytes = 64L * 1024 * 1024;
    private const long MaxTransactionBackupBytes = 256L * 1024 * 1024;
    private const int MaxTransactionCleanupEntries = (MaxPackageFileCount * 4) + 128;

    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    private static readonly JsonSerializerOptions TransactionJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
    };

    private readonly Action<DataPackageTransactionCheckpoint>? _checkpoint;

#if UNIT_TESTS
    /// <summary>
    /// Resets persisted settings through the same durable generation boundary used by package imports.
    /// A crash before the reset generation is recorded rolls back; a crash afterwards completes it.
    /// </summary>
    public async Task ResetSettingsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DataPackageTransactionReceipt receipt = BeginResetSettings();
        try
        {
            await receipt.CommitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            await receipt.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Applies default settings while retaining a durable rollback generation.</summary>
    internal DataPackageTransactionReceipt BeginResetSettings()
    {
        return BeginResetSettingsCore(admissionLease: null);
    }
#endif

    /// <summary>Applies defaults under the caller's already-drained settings lease.</summary>
    internal DataPackageTransactionReceipt BeginResetSettingsAdmitted(
        MutationAdmissionLease admissionLease)
    {
        ArgumentNullException.ThrowIfNull(admissionLease);
        return BeginResetSettingsCore(admissionLease);
    }

    /// <summary>Resets the startup group while retaining the full rollback snapshot under exclusive admission.</summary>
    internal DataPackageTransactionReceipt BeginResetStartupSettingsAdmitted(
        MutationAdmissionLease admissionLease)
    {
        ArgumentNullException.ThrowIfNull(admissionLease);
        if (!admissionLease.IsExclusive)
        {
            throw new ArgumentException("A retained startup reset requires exclusive admission.", nameof(admissionLease));
        }

        return BeginResetSettingsCore(admissionLease, SettingsResetScope.Startup);
    }

    /// <summary>Resets one network group under exclusive admission, retaining its complete rollback generation.</summary>
    internal DataPackageTransactionReceipt BeginResetNetworkSettingsAdmitted(
        MutationAdmissionLease admissionLease,
        SettingsResetScope scope,
        bool transparentProxyEnabled)
    {
        ArgumentNullException.ThrowIfNull(admissionLease);
        if (scope is not (SettingsResetScope.Proxy or SettingsResetScope.TransparentProxy))
        {
            throw new ArgumentOutOfRangeException(nameof(scope), "Only one network settings group can be reset.");
        }

        if (!admissionLease.IsExclusive)
        {
            throw new ArgumentException("A retained network reset requires exclusive admission.", nameof(admissionLease));
        }

        return BeginResetSettingsCore(admissionLease, scope, transparentProxyEnabled);
    }

    private DataPackageTransactionReceipt BeginResetSettingsCore(
        MutationAdmissionLease? admissionLease,
        SettingsResetScope scope = SettingsResetScope.All,
        bool? transparentProxyEnabled = null)
    {
        FileStream transactionLock = AcquireTransactionLock();
        bool leaseTransferred = false;
        try
        {
            ReconcilePendingTransactionUnderLock(admissionLease);

            Dictionary<string, string> previousSettings = CaptureSettings();
            Guid operationId = Guid.NewGuid();
            CreateOwnedOperationDirectory(operationId);
            DataPackageTransactionManifest manifest = new()
            {
                Version = TransactionManifestVersion,
                OperationId = operationId,
                Kind = DataPackageTransactionKind.ResetSettings,
                Phase = DataPackageTransactionPhase.ResetPrepared,
                PreviousSettings = previousSettings,
                DesiredSettings = null,
                Files = [],
            };

            PersistManifest(manifest);
            SignalCheckpoint(DataPackageTransactionCheckpoint.ManifestPersisted);
            try
            {
                WriteSettings(admissionLease, settings =>
                {
                    if (scope != SettingsResetScope.All)
                    {
                        // Registry metadata supplies defaults; the existing admitted editor remains
                        // the sole writer. Replay uses the complete desired snapshot in this manifest.
                        foreach (SettingDefinition definition in SettingsRegistry.Default
                            .GetResetDefinitions(scope))
                        {
                            SettingDescriptor descriptor = SettingDescriptors.Single(
                                item => item.Name == definition.Key.Value);
                            descriptor.Write(settings, definition.DefaultValue.CanonicalText);
                        }

                        if (transparentProxyEnabled is bool supportedDefault)
                        {
                            // The service capability bounds the TUN default. Persist that decision
                            // in the same batch so replay never has to reinterpret current capability.
                            settings.TransparentProxyEnabled = supportedDefault;
                        }
                    }
                    else
                    {
                        settings.ResetAllSettings();
                    }
                });
                SignalCheckpoint(DataPackageTransactionCheckpoint.ResetMutationCompleted);

                manifest.DesiredSettings = CaptureSettings();
                manifest.Phase = DataPackageTransactionPhase.ResetSettingsApplied;
                PersistManifest(manifest);
                SignalCheckpoint(DataPackageTransactionCheckpoint.ResetSettingsApplied);
            }
            catch (Exception resetFailure) when (ShouldRecoverInProcess(resetFailure))
            {
                Exception? rollbackFailure = TryRollback(manifest, admissionLease);
                if (rollbackFailure is not null)
                {
                    throw new AggregateException(
                        "Settings reset failed and its durable snapshot could not be restored.",
                        resetFailure,
                        rollbackFailure);
                }

                throw;
            }

            DataPackageTransactionReceipt receipt = CreateReceipt(
                manifest.OperationId,
                transactionLock,
                admissionLease);
            leaseTransferred = true;
            return receipt;
        }
        finally
        {
            if (!leaseTransferred)
            {
                transactionLock.Dispose();
            }
        }
    }

#if UNIT_TESTS
    /// <summary>Completes or rolls back a retained package/reset transaction after an abnormal exit.</summary>
    public Task ReconcilePendingTransactionAsync(CancellationToken cancellationToken)
    {
        return ReconcilePendingTransactionCoreAsync(admissionLease: null, cancellationToken);
    }
#endif

    /// <summary>Reconciles a pending package transaction under an exclusive recovery lease.</summary>
    internal Task ReconcilePendingTransactionAdmittedAsync(
        MutationAdmissionLease admissionLease,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(admissionLease);
        return ReconcilePendingTransactionCoreAsync(admissionLease, cancellationToken);
    }

    private Task ReconcilePendingTransactionCoreAsync(
        MutationAdmissionLease? admissionLease,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using FileStream transactionLock = AcquireTransactionLock();
        cancellationToken.ThrowIfCancellationRequested();
        ReconcilePendingTransactionUnderLock(admissionLease);
        return Task.CompletedTask;
    }

    private async Task<DataPackageTransactionReceipt> BeginValidatedImportAsync(
        IReadOnlyList<ImportFilePayload> files,
        IReadOnlyDictionary<string, string> importedSettings,
        MutationAdmissionLease? admissionLease,
        CancellationToken cancellationToken)
    {
        FileStream transactionLock = AcquireTransactionLock();
        bool leaseTransferred = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReconcilePendingTransactionUnderLock(admissionLease);

            Dictionary<string, string> previousSettings = CaptureSettings();
            Dictionary<string, string> desiredSettings = new(previousSettings, StringComparer.Ordinal);
            foreach ((string name, string value) in importedSettings)
            {
                desiredSettings[name] = value;
            }

            DataPackageTransactionManifest manifest = await PrepareImportAsync(
                files,
                previousSettings,
                desiredSettings,
                cancellationToken).ConfigureAwait(false);

            // The manifest is the forward decision. Cancellation after this cut would strand a half
            // generation in a live process, so the transaction now must reach forward or rollback.
            SignalCheckpoint(DataPackageTransactionCheckpoint.ManifestPersisted);
            try
            {
                ApplyImportForward(manifest, admissionLease);
            }
            catch (Exception importFailure) when (ShouldRecoverInProcess(importFailure))
            {
                Exception? rollbackFailure = TryRollback(manifest, admissionLease);
                if (rollbackFailure is not null)
                {
                    throw new AggregateException(
                        "Data package import failed and durable rollback could not restore one consistent generation.",
                        importFailure,
                        rollbackFailure);
                }

                throw;
            }

            DataPackageTransactionReceipt receipt = CreateReceipt(
                manifest.OperationId,
                transactionLock,
                admissionLease);
            leaseTransferred = true;
            return receipt;
        }
        finally
        {
            if (!leaseTransferred)
            {
                transactionLock.Dispose();
            }
        }
    }

    private async Task<DataPackageTransactionManifest> PrepareImportAsync(
        IReadOnlyList<ImportFilePayload> files,
        Dictionary<string, string> previousSettings,
        Dictionary<string, string> desiredSettings,
        CancellationToken cancellationToken)
    {
        Guid operationId = Guid.NewGuid();
        string operationDirectory = GetOperationDirectory(operationId);
        CreateOwnedOperationDirectory(operationId);

        List<DataPackageTransactionFile> transactionFiles = [];
        long totalBackupBytes = 0;
        bool manifestPersisted = false;
        try
        {
            for (int index = 0; index < files.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ImportFilePayload file = files[index];
                string targetRelativePath = GetTargetRelativePath(file.TargetPath);
                string stagedRelativePath = GetExpectedStagedRelativePath(operationId, index);
                string stagedPath = ResolveTransactionRelativePath(stagedRelativePath);
                WriteBytesDurably(stagedPath, file.Content);

                bool hadOriginal = File.Exists(file.TargetPath);
                if (Directory.Exists(file.TargetPath))
                {
                    throw new InvalidDataException(
                        $"Data package target '{targetRelativePath}' is an existing directory.");
                }

                string? backupRelativePath = null;
                string? backupHash = null;
                long backupLength = 0;
                if (hadOriginal)
                {
                    EnsureImportTargetIsStillSafe(file.TargetPath);
                    long originalLength = new FileInfo(file.TargetPath).Length;
                    if (originalLength > MaxTransactionBackupFileBytes
                        || totalBackupBytes > MaxTransactionBackupBytes - originalLength)
                    {
                        throw new InvalidDataException(
                            "Data package recovery backup budget was exceeded.");
                    }

                    totalBackupBytes += originalLength;
                    backupRelativePath = GetExpectedBackupRelativePath(operationId, index);
                    string backupPath = ResolveTransactionRelativePath(backupRelativePath);
                    (backupHash, backupLength) = CopyFileDurably(file.TargetPath, backupPath);
                    if (backupLength != originalLength)
                    {
                        throw new IOException(
                            $"Import target '{targetRelativePath}' changed while its recovery backup was captured.");
                    }
                }

                transactionFiles.Add(new DataPackageTransactionFile
                {
                    TargetRelativePath = targetRelativePath,
                    StagedRelativePath = stagedRelativePath,
                    StagedSha256 = ComputeHash(file.Content),
                    StagedLength = file.Content.LongLength,
                    HadOriginal = hadOriginal,
                    BackupRelativePath = backupRelativePath,
                    BackupSha256 = backupHash,
                    BackupLength = backupLength,
                });
            }

            DataPackageTransactionManifest manifest = new()
            {
                Version = TransactionManifestVersion,
                OperationId = operationId,
                Kind = DataPackageTransactionKind.Import,
                Phase = DataPackageTransactionPhase.ImportPrepared,
                PreviousSettings = previousSettings,
                DesiredSettings = desiredSettings,
                Files = transactionFiles,
            };
            PersistManifest(manifest);
            manifestPersisted = true;
            return manifest;
        }
        finally
        {
            if (!manifestPersisted)
            {
                DeleteOwnedTransactionDirectory(operationId);
            }
        }
    }

    private DataPackageTransactionReceipt CreateReceipt(
        Guid operationId,
        IDisposable transactionLease,
        MutationAdmissionLease? admissionLease) =>
        new(operationId, transactionLease, (rollback, cancellationToken) =>
            CompleteRetainedTransactionUnderLockAsync(
                operationId,
                rollback,
                admissionLease,
                cancellationToken));

    private Task CompleteRetainedTransactionUnderLockAsync(
        Guid operationId,
        bool rollback,
        MutationAdmissionLease? admissionLease,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DataPackageTransactionManifest manifest = LoadManifest()
            ?? throw new InvalidOperationException("The retained data package transaction no longer exists.");
        ValidateManifest(manifest);
        if (manifest.OperationId != operationId)
        {
            throw new InvalidOperationException(
                "A different data package transaction owns the retained recovery state.");
        }

        if (rollback)
        {
            if (manifest.Phase == DataPackageTransactionPhase.CommitCleanup)
            {
                throw new InvalidOperationException(
                    "A committed data package transaction can no longer be rolled back.");
            }

            if (manifest.Phase == DataPackageTransactionPhase.RollbackCleanup)
            {
                CleanupTransaction(manifest);
            }
            else
            {
                manifest.Phase = DataPackageTransactionPhase.RollbackApplying;
                PersistManifest(manifest);
                SignalCheckpoint(DataPackageTransactionCheckpoint.RollbackPersisted);
                Rollback(manifest, admissionLease);
            }
        }
        else
        {
            if (manifest.Phase is DataPackageTransactionPhase.RollbackApplying
                or DataPackageTransactionPhase.RollbackCleanup)
            {
                throw new InvalidOperationException(
                    "A rolling-back data package transaction can no longer be committed.");
            }

            if (manifest.Phase == DataPackageTransactionPhase.CommitCleanup)
            {
                CleanupTransaction(manifest);
            }
            else if (IsForwardApplied(manifest))
            {
                CommitTransaction(manifest);
            }
            else
            {
                throw new InvalidOperationException(
                    "The data package transaction has not reached its forward-applied phase.");
            }
        }

        return Task.CompletedTask;
    }

    private static bool IsForwardApplied(DataPackageTransactionManifest manifest) =>
        manifest.Kind switch
        {
            DataPackageTransactionKind.Import =>
                manifest.Phase == DataPackageTransactionPhase.ImportApplied,
            DataPackageTransactionKind.ResetSettings =>
                manifest.Phase == DataPackageTransactionPhase.ResetSettingsApplied,
            _ => false,
        };

    private void CommitTransaction(DataPackageTransactionManifest manifest)
    {
        manifest.Phase = DataPackageTransactionPhase.CommitCleanup;
        PersistManifest(manifest);
        CleanupTransaction(manifest);
    }

    private void CleanupTransaction(DataPackageTransactionManifest manifest)
    {
        SignalCheckpoint(DataPackageTransactionCheckpoint.TransactionCleanupStarting);
        DeleteTransactionDirectoryForCleanup(manifest);
        SignalCheckpoint(DataPackageTransactionCheckpoint.TransactionPayloadCleanupCompleted);
        CleanupOrphanedTransactionDirectories(activeOperationId: null);
        string manifestPath = GetManifestPath();
        if (File.Exists(manifestPath))
        {
            EnsureNotReparsePoint(manifestPath, "transaction manifest");
            File.Delete(manifestPath);
        }
    }

    private void SignalCheckpoint(DataPackageTransactionCheckpoint checkpoint) => _checkpoint?.Invoke(checkpoint);

    private static bool ShouldRecoverInProcess(Exception exception) =>
        exception is not DataPackageSimulatedCrashException
        && !ExceptionGraphClassifier.IsProcessFatal(exception);

    private enum DataPackageTransactionKind
    {
        Import = 0,
        ResetSettings = 1,
    }

    private enum DataPackageTransactionPhase
    {
        ImportPrepared = 0,
        ImportSettingsApplying = 1,
        ImportFilesApplying = 2,
        ImportApplied = 3,
        ResetPrepared = 4,
        ResetSettingsApplied = 5,
        RollbackApplying = 6,
        CommitCleanup = 7,
        RollbackCleanup = 8,
    }
}
