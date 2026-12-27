using ClashSharp.Installer.Contracts;

namespace ClashSharp.Installer.Runtime;

/// <summary>
/// Bridges the WPF shell to a trusted backend that owns security-sensitive request construction.
/// The presentation layer never supplies a SID, release hash, or package identity.
/// </summary>
public interface IInstallerRuntime
{
    /// <summary>Returns immutable facts that decide whether a user action may be enabled.</summary>
    Task<InstallerRuntimeReadiness> InspectReadinessAsync(CancellationToken cancellationToken);

    /// <summary>Executes the exact release and target resolved by the trusted runtime.</summary>
    Task<InstallerExecutionResult> ExecuteAsync(
        InstallerOperation operation,
        IProgress<InstallerProgress> progress,
        CancellationToken cancellationToken);
}

/// <summary>One visible prerequisite in the migration/readiness report.</summary>
/// <param name="Name">Localized capability name.</param>
/// <param name="Detail">Concise readiness detail.</param>
/// <param name="IsReady">Whether this prerequisite is independently proven.</param>
public sealed record InstallerCapabilityStatus(string Name, string Detail, bool IsReady)
{
    /// <summary>Gets an accessible state string for the capability.</summary>
    public string StateText => IsReady ? "已就绪" : "未就绪";
}

/// <summary>The only product-card states accepted from trusted installed-state inspection.</summary>
public enum InstallerProductState
{
    /// <summary>No target-user package is installed; the only mutation is Install.</summary>
    Available,

    /// <summary>The target-user package is installed; Repair and Uninstall are available.</summary>
    Installed,

    /// <summary>An exact durable transaction must resume before ordinary maintenance.</summary>
    RecoveryRequired,
}

/// <summary>Fail-closed snapshot consumed by the WPF shell.</summary>
/// <param name="CanExecute">Whether mutation controls may be enabled.</param>
/// <param name="DiagnosticCode">Stable diagnostic code suitable for support workflows.</param>
/// <param name="StatusTitle">Localized high-level status.</param>
/// <param name="StatusDetail">Localized explanation that does not expose raw exceptions.</param>
/// <param name="DisplayVersion">Trusted release version, or a migration placeholder.</param>
/// <param name="ProductState">One of the three fixed product-card states.</param>
/// <param name="RecoveryOperation">Exact operation only when a durable recovery is required.</param>
/// <param name="AllowedOperations">
/// Exact ordered operations authorized by the trusted runtime; empty when execution is blocked.
/// </param>
/// <param name="Capabilities">Independently evaluated prerequisites.</param>
public sealed record InstallerRuntimeReadiness(
    bool CanExecute,
    string DiagnosticCode,
    string StatusTitle,
    string StatusDetail,
    string DisplayVersion,
    InstallerProductState ProductState,
    InstallerOperation? RecoveryOperation,
    IReadOnlyList<InstallerOperation> AllowedOperations,
    IReadOnlyList<InstallerCapabilityStatus> Capabilities)
{
    /// <summary>Gets separately managed Store registration facts, if present.</summary>
    public InstallerStoreRegistration? Store { get; init; }

    /// <summary>Whether the verified maintenance action installs a newer package version.</summary>
    public bool IsUpgrade { get; init; }

    /// <summary>Whether this exact pending repair permits an independently checked preservation attempt.</summary>
    public bool CanRestoreOriginal { get; init; }

    /// <summary>Whether user-only setup can be completed for the exact installed release.</summary>
    public bool PendingUserPreferences { get; init; }
}
