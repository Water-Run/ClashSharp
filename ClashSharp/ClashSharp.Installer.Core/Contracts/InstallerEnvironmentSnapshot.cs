namespace ClashSharp.Installer.Contracts;

/// <summary>Contains immutable preflight facts used to authorize an installer request.</summary>
/// <param name="IsSupported">Whether the operating environment meets minimum requirements.</param>
/// <param name="InstalledPackageVersion">Canonical installed package version, when present.</param>
/// <param name="IsApplicationRunning">Whether the target package currently owns a running process.</param>
/// <param name="BlockingDiagnosticCode">Stable blocking reason when the environment is unsupported.</param>
public sealed record InstallerEnvironmentSnapshot(
    bool IsSupported,
    string? InstalledPackageVersion,
    bool IsApplicationRunning,
    string? BlockingDiagnosticCode)
{
    /// <summary>Gets the separate current-user Store registration, never an installer-owned version.</summary>
    public InstallerStoreRegistration? Store { get; init; }

    /// <summary>Allows removal of the exact standalone registration, including its interrupted cleanup.</summary>
    public string? DistributionBlock(InstallerOperation operation, bool continuingUninstall = false)
    {
        if (Store is null || operation == InstallerOperation.Uninstall
            && (InstalledPackageVersion is not null || continuingUninstall))
        {
            return null;
        }

        return InstalledPackageVersion is null ? "installer.package.store_managed" : "installer.package.channels_conflict";
    }
}

/// <summary>Read-only facts from a separately identified and verified Store registration.</summary>
/// <param name="Version">Canonical package version as installed, including the Store revision.</param>
/// <param name="IsHealthy">Whether Windows reports a healthy, usable package.</param>
/// <param name="IsPreview">Whether the internal installer found the isolated test package.</param>
public sealed record InstallerStoreRegistration(string Version, bool IsHealthy, bool IsPreview);
