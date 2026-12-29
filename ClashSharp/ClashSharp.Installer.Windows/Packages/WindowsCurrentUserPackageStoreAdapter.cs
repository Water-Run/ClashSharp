using System.Security.Principal;
using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Packages;
using ClashSharp.Installer.Payloads;
using ClashSharp.Installer.Windows.Files;
using ClashSharp.Platform.Regional;

namespace ClashSharp.Installer.Windows.Packages;

/// <summary>
/// Applies exact MSIX registration changes only to the invoking Windows 11 user.
/// </summary>
public sealed class WindowsCurrentUserPackageStoreAdapter : IInstallerPackageStoreAdapter
{
    private readonly IWindowsPackageManagerFacade _packageManager;
    private readonly Func<string?> _currentSid;
    private readonly Action<string> _initializeRegionalDefaults;

    // ERROR_PACKAGE_ALREADY_EXISTS: the same package identity is on the system with different content.
    private const int AlreadyInstalledWithDifferentContent = unchecked((int)0x80073CFB);

    // ERROR_INSTALL_RESOLVE_DEPENDENCY_FAILED: a shared framework vanished during deferred async removal.
    private const int DependencyResolutionFailed = unchecked((int)0x80073CF3);

    /// <summary>Initializes the adapter over the Windows deployment service.</summary>
    public WindowsCurrentUserPackageStoreAdapter()
        : this(new WindowsPackageManagerFacade(), GetCurrentSid, WindowsRegionalDefaults.Initialize)
    {
    }

    internal WindowsCurrentUserPackageStoreAdapter(
        IWindowsPackageManagerFacade packageManager,
        Func<string?> currentSid,
        Action<string>? initializeRegionalDefaults = null)
    {
        ArgumentNullException.ThrowIfNull(packageManager);
        ArgumentNullException.ThrowIfNull(currentSid);
        _packageManager = packageManager;
        _currentSid = currentSid;
        _initializeRegionalDefaults = initializeRegionalDefaults ?? (_ => { });
    }

    /// <inheritdoc />
    public Task<InstallerInstalledPackage?> InspectAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        CancellationToken cancellationToken)
    {
        ValidateBoundary(request, release, cancellationToken);
        try
        {
            InstallerInstalledPackage? installed =
                WindowsPackageRegistrationInspector.Inspect(
                    _packageManager,
                    string.Empty,
                    release.Manifest);
            if (request.Operation != InstallerOperation.Uninstall)
            {
                WindowsStoreRegistrationInspector.RequireStandalone(_packageManager, string.Empty, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<InstallerInstalledPackage?>(installed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (InstallerProtocolException)
        {
            throw;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            throw new InstallerProtocolException(
                "installer.package.inspection_failed",
                exception);
        }
    }

    /// <inheritdoc />
    public async Task DeployAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        CancellationToken cancellationToken)
    {
        WindowsInstallerReleaseLease windowsLease = ValidateBoundary(
            request,
            release,
            cancellationToken);
        if (request.Operation is not (InstallerOperation.Install or InstallerOperation.Repair))
        {
            throw new InstallerProtocolException("installer.package.operation_invalid");
        }

        WindowsLockedPayloadFile primary = windowsLease.RequireFile(
            release.Manifest.Files.Single(static file =>
                file.Role == InstallerPayloadFileRole.PrimaryPackage));
        Dictionary<string, InstallerPayloadFileEntry> filesByPath = release.Manifest.Files
            .ToDictionary(static file => file.Path, StringComparer.Ordinal);
        Uri[] dependencies = release.Manifest.Dependencies
            .Select(dependency => filesByPath.TryGetValue(
                    dependency.Path,
                    out InstallerPayloadFileEntry? entry)
                ? LocalFileUri(windowsLease.RequireFile(entry))
                : throw new InstallerProtocolException(
                    "installer.release.locked_file_set_invalid"))
            .ToArray();
        var deployment = new WindowsPackageDeploymentRequest(
            LocalFileUri(primary),
            dependencies,
            AllowUnsigned: false,
            DeferRegistrationWhenPackagesAreInUse: false,
            DeveloperMode: false,
            ForceAppShutdown: false,
            ForceTargetAppShutdown: false,
            ForceUpdateFromAnyVersion: false,
            InstallAllResources: false,
            RequiredContentGroupOnly: false,
            RetainFilesOnFailure: false,
            StageInPlace: false);

        await windowsLease.ReverifyAsync(request, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            _ = await InspectAsync(request, release, cancellationToken).ConfigureAwait(false);
            // PackageManager cannot reliably cancel an operation already handed to AppXSVC.
            // Await its terminal state so the caller cannot release the file lease too early.
            try
            {
                await _packageManager.DeployAsync(deployment).ConfigureAwait(false);
            }
            catch (Exception exception) when (IsRecoverable(exception)
                && exception.HResult == AlreadyInstalledWithDifferentContent && dependencies.Length > 0)
            {
                // AppX refuses to re-add a framework already on the system under another signature
                // (Store servicing re-signs frameworks). Preflight has proven any such copy carries the
                // same payload files, so let Windows resolve the dependency from it. A primary-package
                // conflict fails again here and is reported as a content conflict.
                _ = await InspectAsync(request, release, cancellationToken).ConfigureAwait(false);
                try
                {
                    await _packageManager.DeployAsync(deployment with { DependencyPackageUris = [] }).ConfigureAwait(false);
                }
                catch (Exception retryException) when (IsRecoverable(retryException)
                    && retryException.HResult == DependencyResolutionFailed)
                {
                    // Windows's deferred async removal can finish deleting the shared framework
                    // between the 0x80073CFB refusal and the dependency-free retry. Re-verify
                    // registration and retry once with the bundled dependencies restored.
                    await windowsLease.ReverifyAsync(request, cancellationToken).ConfigureAwait(false);
                    _ = await InspectAsync(request, release, cancellationToken).ConfigureAwait(false);
                    await _packageManager.DeployAsync(deployment).ConfigureAwait(false);
                }
            }

            if (request.Operation == InstallerOperation.Install)
            {
                _initializeRegionalDefaults(release.Manifest.PackageIdentity.PackageFamilyName);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (InstallerProtocolException)
        {
            throw;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            throw new InstallerProtocolException(
                exception.HResult == AlreadyInstalledWithDifferentContent
                    ? "installer.package.content_conflict"
                    : "installer.package.deployment_failed",
                exception);
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(
        InstallerRequest request,
        IInstallerReleaseLease release,
        InstallerInstalledPackage installedPackage,
        CancellationToken cancellationToken)
    {
        WindowsInstallerReleaseLease windowsLease = ValidateBoundary(
            request,
            release,
            cancellationToken);
        ArgumentNullException.ThrowIfNull(installedPackage);
        if (request.Operation != InstallerOperation.Uninstall)
        {
            throw new InstallerProtocolException("installer.package.operation_invalid");
        }

        if (!installedPackage.MatchesReleaseFamily(release.Manifest))
        {
            throw new InstallerProtocolException(
                "installer.package.installed_identity_mismatch");
        }

        await windowsLease.ReverifyAsync(request, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        InstallerInstalledPackage? current = await InspectAsync(request, release, cancellationToken).ConfigureAwait(false);
        if (current?.PackageFullName != installedPackage.PackageFullName)
        {
            throw new InstallerProtocolException("installer.package.installed_identity_mismatch");
        }
        try
        {
            // Removal has the same AppXSVC cancellation semantics as deployment.
            await _packageManager
                .RemoveAsync(installedPackage.PackageFullName)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            throw new InstallerProtocolException(
                "installer.package.removal_failed",
                exception);
        }
    }

    private WindowsInstallerReleaseLease ValidateBoundary(
        InstallerRequest request,
        IInstallerReleaseLease release,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(release);
        request.Validate();
        release.Release.Validate();
        release.Manifest.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
            || !Environment.Is64BitOperatingSystem
            || !Environment.Is64BitProcess)
        {
            throw new InstallerProtocolException("installer.package.platform_unsupported");
        }

        if (release is not WindowsInstallerReleaseLease windowsLease
            || !release.Manifest.Matches(release.Release))
        {
            throw new InstallerProtocolException("installer.release.windows_lease_required");
        }

        windowsLease.RequireRequest(request);
        if (!string.Equals(_currentSid(), request.TargetSid, StringComparison.Ordinal))
        {
            throw new InstallerProtocolException("installer.package.target_user_mismatch");
        }

        return windowsLease;
    }

    private static Uri LocalFileUri(WindowsLockedPayloadFile file)
    {
        var uri = new Uri(file.FullPath, UriKind.Absolute);
        if (!uri.IsFile)
        {
            throw new InstallerProtocolException("installer.package.payload_uri_invalid");
        }

        return uri;
    }

    private static string? GetCurrentSid()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        return identity.User?.Value;
    }

    private static bool IsRecoverable(Exception exception) =>
        !ClashSharp.Installer.Contracts.InstallerExceptionPolicy.IsProcessFatal(exception);
}
