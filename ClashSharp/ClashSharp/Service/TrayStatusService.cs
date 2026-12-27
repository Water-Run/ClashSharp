using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Runtime proxy group contract required by <see cref="TrayStatusService"/>.</summary>
internal interface ITrayStatusRuntime
{
    /// <summary>Gets routing mode and groups belonging to one verified runtime generation.</summary>
    Task<TrayStatusRuntimeSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);
}

/// <summary>Proxy selections observed without a concurrent runtime configuration transition.</summary>
internal readonly record struct TrayStatusRuntimeSnapshot(
    ClashSharpMode Mode,
    IReadOnlyList<MihomoProxyGroup> Groups,
    string ProfileId = "",
    string? RuleFallback = null,
    string? ConfigurationIdentity = null)
{
    internal Func<CancellationToken, Task<IReadOnlyList<MihomoProviderResource>>>? ReadProviders { get; init; }
}

/// <summary>Node health contract required by <see cref="TrayStatusService"/>.</summary>
internal interface ITrayStatusHealthStorage
{
    /// <summary>Gets latest measured latency for a node.</summary>
    NodeLatencyObservation? ReadNodeLatency(string nodeName, string profileId, string? configurationIdentity);
}

/// <summary>Builds current tray status snapshots.</summary>
/// <remarks>
/// Invariants: Returned snapshots are non-null value types and safe for display.
/// Thread safety: Depends on injected runtime and storage implementations.
/// Side effects: Reads runtime proxy state and local node health storage.
/// </remarks>
public sealed partial class TrayStatusService
{
    private readonly ITrayStatusRuntime _runtime;

    private readonly ITrayStatusHealthStorage _healthStorage;

    private readonly Func<string, string> _filterText;

    private readonly object _snapshotLock = new();

    private TrayStatusSnapshot _latestSnapshot = TrayStatusSnapshot.Unavailable;

    /// <summary>Initializes a tray status service.</summary>
    internal TrayStatusService(
        ITrayStatusRuntime runtime,
        ITrayStatusHealthStorage healthStorage,
        Func<string, string> filterText)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _healthStorage = healthStorage ?? throw new ArgumentNullException(nameof(healthStorage));
        _filterText = filterText ?? throw new ArgumentNullException(nameof(filterText));
    }

    /// <summary>Gets a best-effort snapshot of current tray status details.</summary>
    /// <returns>Current status, or <see cref="TrayStatusSnapshot.Unavailable"/> when runtime state is unavailable.</returns>
    public async Task<TrayStatusSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        TrayStatusSnapshot snapshot;
        try
        {
            TrayStatusRuntimeSnapshot runtime = await _runtime
                .GetSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            string? nodeName = ResolveCurrentNode(runtime);
            if (string.IsNullOrWhiteSpace(nodeName))
            {
                snapshot = TrayStatusSnapshot.Unavailable;
            }
            else
            {
                snapshot = new TrayStatusSnapshot(
                    _filterText(nodeName),
                    nodeName is "DIRECT" or "REJECT" or "REJECT-DROP"
                        ? null
                        : await ReadLatencyAsync(runtime, nodeName, cancellationToken).ConfigureAwait(false))
                {
                    IsRuleFallback = runtime.Mode == ClashSharpMode.RuleTakeover && runtime.RuleFallback is not null,
                };
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            snapshot = TrayStatusSnapshot.Unavailable;
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException)
        {
            snapshot = TrayStatusSnapshot.Unavailable;
        }

        lock (_snapshotLock)
        {
            _latestSnapshot = snapshot;
            return snapshot;
        }
    }

    /// <summary>Gets the latest completed snapshot without performing controller I/O.</summary>
    public TrayStatusSnapshot GetLatestSnapshot()
    {
        lock (_snapshotLock)
        {
            return _latestSnapshot;
        }
    }

    private async Task<int?> ReadLatencyAsync(TrayStatusRuntimeSnapshot runtime, string name, CancellationToken cancellationToken)
    {
        if (_healthStorage.ReadNodeLatency(name, runtime.ProfileId, runtime.ConfigurationIdentity) is not { } sample)
        {
            return null;
        }

        if (sample.ProviderName == string.Empty) { return sample.Milliseconds; }
        if (sample.ProviderName is null || runtime.ReadProviders is null) { return null; }

        // A raw group selection does not identify a provider. Require a unique live member
        // and match its revision even when the profile and YAML generation did not change.
        try
        {
            var providers = await runtime.ReadProviders(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            bool found = false;
            foreach (var provider in providers)
            {
                if (provider.Kind != MihomoProviderKind.Proxy || provider.Members is null) { continue; }
                foreach (var member in provider.Members)
                {
                    if (member.Name != name) { continue; }
                    if (found || provider.Name != sample.ProviderName
                        || provider.UpdatedAt?.UtcTicks != sample.ProviderUpdatedAtTicks
                        || (sample.ProviderUpdatedAtTicks is null or 0
                            && !string.Equals(provider.VehicleType, "Inline", StringComparison.OrdinalIgnoreCase)))
                    {
                        return null;
                    }
                    found = true;
                }
            }
            return found ? sample.Milliseconds : null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && exception is
            InvalidOperationException or TimeoutException or IOException or InvalidDataException
            or System.Net.Http.HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            // Source metadata can be unavailable even when the selected node is known.
            return null;
        }
    }

    private static string? ResolveCurrentNode(TrayStatusRuntimeSnapshot runtime)
    {
        if (runtime.Mode == ClashSharpMode.Standby
            || runtime.Mode == ClashSharpMode.RuleTakeover
            && StringComparer.Ordinal.Equals(runtime.ProfileId, ProfileCatalogIds.BuiltInDirect))
        {
            return "DIRECT";
        }

        if (runtime.Mode is not (ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover))
        {
            return null;
        }

        MihomoProxyGroup? selected = null;
        if (runtime.Mode == ClashSharpMode.RuleTakeover && runtime.RuleFallback is { Length: > 0 } fallback)
        {
            foreach (MihomoProxyGroup group in runtime.Groups)
            {
                if (group.Name == fallback) { selected = group; break; }
            }
            if (selected is null) { return fallback; }
        }
        else { selected = SelectPrimaryGroup(runtime.Groups, runtime.Mode); }
        HashSet<string> visited = new(StringComparer.Ordinal);
        while (selected is MihomoProxyGroup group)
        {
            if (!visited.Add(group.Name) || string.IsNullOrWhiteSpace(group.CurrentSelection))
            {
                return null;
            }

            string selection = group.CurrentSelection;
            selected = null;
            foreach (MihomoProxyGroup candidate in runtime.Groups)
            {
                if (StringComparer.Ordinal.Equals(candidate.Name, selection))
                {
                    selected = candidate;
                    break;
                }
            }

            if (selected is null)
            {
                return selection;
            }
        }

        return null;
    }

    private static MihomoProxyGroup? SelectPrimaryGroup(
        IReadOnlyList<MihomoProxyGroup> groups,
        ClashSharpMode mode)
    {
        MihomoProxyGroup? firstSelectableGroup = null;
        foreach (MihomoProxyGroup group in groups)
        {
            bool isGlobal = StringComparer.Ordinal.Equals(group.Name, "GLOBAL");
            if (mode == ClashSharpMode.FullTakeover)
            {
                if (isGlobal) { return group; }
                continue;
            }

            // GLOBAL is inactive in rule mode and must not become a fallback status source.
            if (isGlobal) { continue; }
            if (string.IsNullOrWhiteSpace(group.CurrentSelection))
            {
                continue;
            }

            firstSelectableGroup ??= group;
            if (StringComparer.OrdinalIgnoreCase.Equals(group.Name, "Proxy"))
            {
                return group;
            }
        }

        return firstSelectableGroup;
    }
}
