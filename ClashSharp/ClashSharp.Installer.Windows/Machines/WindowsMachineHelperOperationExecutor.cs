using ClashSharp.Installer.Certificates;
using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Machines;
using ClashSharp.Installer.Transactions;
using ClashSharp.Installer.Windows.Certificates;
using ClashSharp.Installer.Windows.Files;
using ClashSharp.Installer.Windows.Packages;

namespace ClashSharp.Installer.Windows.Machines;

internal interface IWindowsMachineHelperMachineOperations
{
    Task PrepareAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        InstallerMachineHelperSessionDisposition disposition,
        CancellationToken cancellationToken);

    Task ApplyAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        InstallerMachineHelperSessionDisposition disposition,
        CancellationToken cancellationToken);

    Task RemoveAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        InstallerMachineHelperSessionDisposition disposition,
        CancellationToken cancellationToken);

    Task VerifyAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        CancellationToken cancellationToken);
}

/// <summary>
/// Reconstructs every operation from the authenticated journal, acquires an independent signed
/// release lease, and composes helper-only certificate ownership, target-user certificate,
/// package-observation, and fixed machine/SCM operations. Read-only preparation checks run before
/// new journal intent and again before service maintenance; committed replays stay observation-only.
/// </summary>
internal sealed class WindowsMachineHelperOperationExecutor
    : IInstallerMachineHelperOperationExecutor, IInstallerMachineHelperPreparationPreflight,
        IInstallerMachineHelperPreparationEvidence, IInstallerMachineHelperOriginalRestoration, IDisposable
{
    private readonly IInstallerReleaseVerifier _releaseVerifier;
    private readonly IInstallerCertificateMutation _certificateMutation;
    private readonly IInstallerCertificateMutationVerifier _certificateVerifier;
    private readonly IInstallerCertificatePreflight _certificatePreflight;
    private readonly IWindowsPackageDeploymentPreflight _packagePreflight;
    private readonly IWindowsTargetUserPackageCommitInspector _packageInspector;
    private readonly IWindowsMachineHelperMachineOperations _machineOperations;
    private readonly WindowsMaintenanceRecoveryCoordinator? _recovery;
    private bool _disposed;

    internal WindowsMachineHelperOperationExecutor(
        IInstallerReleaseVerifier releaseVerifier,
        IInstallerCertificateMutation certificateMutation,
        IInstallerCertificateMutationVerifier certificateVerifier,
        IInstallerCertificatePreflight certificatePreflight,
        IWindowsPackageDeploymentPreflight packagePreflight,
        IWindowsTargetUserPackageCommitInspector packageInspector,
        IWindowsMachineHelperMachineOperations machineOperations,
        WindowsMaintenanceRecoveryCoordinator? recovery = null)
    {
        ArgumentNullException.ThrowIfNull(releaseVerifier);
        ArgumentNullException.ThrowIfNull(certificateMutation);
        ArgumentNullException.ThrowIfNull(certificateVerifier);
        ArgumentNullException.ThrowIfNull(certificatePreflight);
        ArgumentNullException.ThrowIfNull(packagePreflight);
        ArgumentNullException.ThrowIfNull(packageInspector);
        ArgumentNullException.ThrowIfNull(machineOperations);
        _releaseVerifier = releaseVerifier;
        _certificateMutation = certificateMutation;
        _certificateVerifier = certificateVerifier;
        _certificatePreflight = certificatePreflight;
        _packagePreflight = packagePreflight;
        _packageInspector = packageInspector;
        _machineOperations = machineOperations;
        _recovery = recovery;
    }

    internal static WindowsMachineHelperOperationExecutor CreateDefault(
        ReadOnlyMemory<byte> embeddedManifestBytes,
        IInstallerCertificateOwnershipStore certificateOwnershipStore) =>
        CreateDefault(
            embeddedManifestBytes,
            certificateOwnershipStore,
            new WindowsMachineHelperMachineOperations());

    internal static WindowsMachineHelperOperationExecutor CreateDefault(
        ReadOnlyMemory<byte> embeddedManifestBytes,
        IInstallerCertificateOwnershipStore certificateOwnershipStore,
        IWindowsMachineHelperMachineOperations machineOperations) =>
        CreateDefaultCore(
            embeddedManifestBytes,
            certificateOwnershipStore,
            machineOperations);

    public async Task VerifyPreparationAsync(
        InstallerMachineHelperCommand command,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(command);
        InstallerRequest request = RequestFrom(command.ToDurableState().Journal);
        if (command.Verb != InstallerMachineHelperVerb.Prepare)
        {
            throw new InstallerProtocolException("installer.machine_helper.preflight_command_invalid");
        }

        await using IInstallerReleaseLease release = await _releaseVerifier
            .VerifyAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new InstallerProtocolException("installer.release.lease_missing");
        ValidateRelease(request, release);
        if (request.Operation == InstallerOperation.Uninstall)
        {
            await _certificatePreflight.VerifyCanUninstallAsync(request, release, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _certificatePreflight.VerifyCanInstallAsync(request, release, cancellationToken).ConfigureAwait(false);
            await _packagePreflight.VerifyCanDeployAsync(request, release, cancellationToken).ConfigureAwait(false);
        }
        await release.ReverifyAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task CapturePreparationEvidenceAsync(InstallerMachineHelperCommand command, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_recovery is null) { return; }
        InstallerRequest request = RequestFrom(command.ToDurableState().Journal);
        await using IInstallerReleaseLease release = await _releaseVerifier.VerifyAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new InstallerProtocolException("installer.release.lease_missing");
        ValidateRelease(request, release);
        await _recovery.CaptureInitialAsync(command, release, cancellationToken).ConfigureAwait(false);
        await release.ReverifyAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task ExecuteOriginalRestorationAsync(InstallerMachineHelperCommand command,
        InstallerMachineHelperSessionDisposition disposition, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Enum.IsDefined(disposition)) { throw new InstallerProtocolException("installer.machine_helper.disposition_invalid"); }
        if (_recovery is null) { throw new InstallerProtocolException("installer.recovery.capability_unavailable"); }
        InstallerRequest request = RequestFrom(command.ToDurableState().Journal);
        await using IInstallerReleaseLease release = await _releaseVerifier.VerifyAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new InstallerProtocolException("installer.release.lease_missing");
        ValidateRelease(request, release);
        await _recovery.ExecuteOriginalAsync(command, release, disposition, cancellationToken).ConfigureAwait(false);
        await release.ReverifyAsync(request, CancellationToken.None).ConfigureAwait(false);
    }

    public async Task ExecuteAsync(
        InstallerMachineHelperCommand command,
        InstallerMachineHelperSessionDisposition disposition,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.IsDefined(disposition))
        {
            throw new InstallerProtocolException(
                "installer.machine_helper.disposition_invalid");
        }

        InstallerTransactionSnapshot state = command.ToDurableState();
        InstallerRequest request = RequestFrom(state.Journal);
        cancellationToken.ThrowIfCancellationRequested();
        await using IInstallerReleaseLease release = await _releaseVerifier
            .VerifyAsync(request, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InstallerProtocolException(
                "installer.release.lease_missing");
        ValidateRelease(request, release);

        switch (command.Verb)
        {
            case InstallerMachineHelperVerb.ContinueCandidate:
                await _certificatePreflight.VerifyCanInstallAsync(request, release, cancellationToken).ConfigureAwait(false);
                await _packagePreflight.VerifyCanDeployAsync(request, release, cancellationToken).ConfigureAwait(false);
                if (_recovery is not null) { await _recovery.BeforeOrdinaryAsync(command, disposition, cancellationToken).ConfigureAwait(false); }
                // An interrupted preservation may already have restored the service while the
                // public journal is still MachineReserved. Re-establish preparation before the
                // parent receives permission to deploy the candidate package.
                await _machineOperations.PrepareAsync(request, release, InstallerMachineHelperSessionDisposition.Execute, cancellationToken).ConfigureAwait(false);
                break;
            case InstallerMachineHelperVerb.Prepare:
                if (request.Operation == InstallerOperation.Uninstall)
                {
                    // Re-read ownership even when resuming an already-authorized removal.
                    await _certificatePreflight.VerifyCanUninstallAsync(request, release, cancellationToken).ConfigureAwait(false);
                }
                else if (request.Operation is InstallerOperation.Install or InstallerOperation.Repair
                    && disposition == InstallerMachineHelperSessionDisposition.Execute)
                {
                    await _certificatePreflight.VerifyCanInstallAsync(request, release, cancellationToken)
                        .ConfigureAwait(false);
                    await _packagePreflight.VerifyCanDeployAsync(request, release, cancellationToken)
                        .ConfigureAwait(false);
                }
                if (_recovery is not null)
                {
                    await _recovery.BeforeOrdinaryAsync(command, disposition, cancellationToken).ConfigureAwait(false);
                }
                await _machineOperations
                    .PrepareAsync(request, release, disposition, cancellationToken)
                    .ConfigureAwait(false);
                if (request.Operation is InstallerOperation.Install or InstallerOperation.Repair)
                {
                    await ApplyOrVerifyCertificateAsync(
                            request,
                            release,
                            disposition,
                            cancellationToken)
                        .ConfigureAwait(false);
                }
                break;
            case InstallerMachineHelperVerb.CommitPackage:
                if (_recovery is not null) { await _recovery.BeforeOrdinaryAsync(command, disposition, cancellationToken).ConfigureAwait(false); }
                await VerifyPackageCommitAsync(
                        request,
                        release,
                        disposition,
                        cancellationToken)
                    .ConfigureAwait(false);
                break;
            case InstallerMachineHelperVerb.Apply:
                if (_recovery is not null) { await _recovery.BeforeOrdinaryAsync(command, disposition, cancellationToken).ConfigureAwait(false); }
                await _machineOperations
                    .ApplyAsync(request, release, disposition, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case InstallerMachineHelperVerb.Remove:
                await _certificatePreflight.VerifyCanUninstallAsync(request, release, cancellationToken).ConfigureAwait(false);
                if (_recovery is not null) { await _recovery.BeforeOrdinaryAsync(command, disposition, cancellationToken).ConfigureAwait(false); }
                await _machineOperations
                    .RemoveAsync(request, release, disposition, cancellationToken)
                    .ConfigureAwait(false);
                break;
            case InstallerMachineHelperVerb.Verify:
            case InstallerMachineHelperVerb.Clear:
                await VerifyFinalStateAsync(request, release, cancellationToken)
                    .ConfigureAwait(false);
                if (command.Verb == InstallerMachineHelperVerb.Clear && _recovery is not null)
                {
                    await _recovery.BeforeCandidateClearAsync(command, cancellationToken).ConfigureAwait(false);
                }
                break;
            default:
                throw new InstallerProtocolException(
                    "installer.machine_helper.verb_invalid");
        }

        await release.ReverifyAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task VerifyPackageCommitAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        InstallerMachineHelperSessionDisposition disposition,
        CancellationToken cancellationToken)
    {
        _packageInspector.Verify(request, release.Manifest, cancellationToken);
        if (request.Operation is InstallerOperation.Install or InstallerOperation.Repair)
        {
            await _certificateVerifier
                .VerifyAppliedAsync(request, release, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await ApplyOrVerifyCertificateAsync(
                request,
                release,
                disposition,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task VerifyFinalStateAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        CancellationToken cancellationToken)
    {
        await _machineOperations
            .VerifyAsync(request, release, cancellationToken)
            .ConfigureAwait(false);
        _packageInspector.Verify(request, release.Manifest, cancellationToken);
        await _certificateVerifier
            .VerifyAppliedAsync(request, release, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task ApplyOrVerifyCertificateAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        InstallerMachineHelperSessionDisposition disposition,
        CancellationToken cancellationToken)
    {
        if (disposition == InstallerMachineHelperSessionDisposition.Execute)
        {
            await _certificateMutation
                .ApplyAsync(request, release, cancellationToken)
                .ConfigureAwait(false);
        }

        await _certificateVerifier
            .VerifyAppliedAsync(request, release, cancellationToken)
            .ConfigureAwait(false);
    }

    internal static WindowsMachineHelperOperationExecutor CreateWithRecovery(ReadOnlyMemory<byte> embeddedManifestBytes,
        IInstallerCertificateOwnershipStore certificateOwnershipStore, WindowsMachineHelperRecoveryAuthority authority) =>
        CreateDefaultCore(embeddedManifestBytes, certificateOwnershipStore, new WindowsMachineHelperMachineOperations(), authority);

    private static WindowsMachineHelperOperationExecutor CreateDefaultCore(
        ReadOnlyMemory<byte> embeddedManifestBytes,
        IInstallerCertificateOwnershipStore certificateOwnershipStore,
        IWindowsMachineHelperMachineOperations machineOperations,
        WindowsMachineHelperRecoveryAuthority? authority = null)
    {
        ArgumentNullException.ThrowIfNull(certificateOwnershipStore);
        var certificateStore = new WindowsTargetUserCertificateStoreAdapter();
        var userMutation = new DurableInstallerCertificateMutation(
            certificateOwnershipStore,
            certificateStore);
        WindowsMachineCertificatePersistence persistence = WindowsMachineCertificatePersistence.CreateDefault();
        var machineMutation = new DurableInstallerMachineCertificateMutation(persistence,
            new WindowsMachineCertificateStoreAdapter(), new WindowsMachineCertificateReferences());
        var certificateMutation = new WindowsInstallerCertificateMutations(userMutation, machineMutation, persistence);
        WindowsMaintenanceRecoveryCoordinator? recovery = null;
        try
        {
            if (authority is not null)
            {
                var originalTrust = new WindowsMaintenanceTrustStateReader(certificateOwnershipStore, persistence,
                    certificateStore, new WindowsMachineCertificateStoreAdapter());
                var originalSessions = new WindowsMaintenanceOriginalSessionFactory(
                    (WindowsMachineHelperMachineOperations)machineOperations, originalTrust, authority.Machine, authority.Application, authority.Transactions);
                recovery = new WindowsMaintenanceRecoveryCoordinator(
                    WindowsMaintenanceRecoveryStore.CreateDefault(authority.Machine, authority.Application, authority.Transactions),
                    authority.Transactions, originalSessions);
            }
            return new WindowsMachineHelperOperationExecutor(
                new WindowsInstallerReleaseVerifier(embeddedManifestBytes),
                certificateMutation,
                certificateMutation,
                certificateMutation,
                new WindowsPackageDeploymentPreflight(new WindowsInstalledPackageFootprintCatalog(), new WindowsPackageFootprintReader()),
                new WindowsTargetUserPackageCommitInspector(
                    new WindowsPackageManagerFacade()),
                machineOperations, recovery);
        }
        catch
        {
            try { recovery?.Dispose(); }
            finally { certificateMutation.Dispose(); }
            throw;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            try { _recovery?.Dispose(); }
            finally { (_certificateMutation as IDisposable)?.Dispose(); }
        }
    }

    private static InstallerRequest RequestFrom(InstallerTransactionJournal journal)
    {
        journal.Validate();
        var request = new InstallerRequest(
            journal.Operation,
            journal.TargetSid,
            journal.AllowReassociation,
            journal.ExpectedPackageVersion,
            journal.InstallerPayloadSha256)
        {
            InstallTransparentProxyService = journal.InstallTransparentProxyService,
            KeepPackageCertificates = journal.KeepPackageCertificates,
        };
        request.Validate();
        return request;
    }

    private static void ValidateRelease(
        InstallerRequest request,
        IInstallerReleaseLease release)
    {
        ArgumentNullException.ThrowIfNull(release);
        release.Release.Validate();
        release.Manifest.Validate();
        if (!release.Manifest.Matches(release.Release)
            || !string.Equals(
                request.ExpectedPackageVersion,
                release.Release.ExpectedPackageVersion,
                StringComparison.Ordinal)
            || !string.Equals(
                request.InstallerPayloadSha256,
                release.Release.InstallerPayloadSha256,
                StringComparison.Ordinal))
        {
            throw new InstallerProtocolException(
                "installer.release.identity_mismatch");
        }
    }

}
