using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Controller groups with a deferred, proxy-only source for validating measured provider members.</summary>
internal readonly record struct TrayProxyData(
    IReadOnlyList<MihomoProxyGroup> Groups,
    Func<CancellationToken, Task<IReadOnlyList<MihomoProviderResource>>>? ReadProviders = null);

/// <summary>Pairs authenticated controller groups with their verified routing mode.</summary>
internal sealed class TrayStatusRuntimeAdapter : ITrayStatusRuntime
{
    private static readonly TimeSpan RuntimeStatusTimeout = TimeSpan.FromMilliseconds(800);
    private readonly Func<CancellationToken, Task<TrayProxyData>> _read;
    private readonly Func<RuntimeConfigurationIntegrityObservation> _observeRuntime;

    internal TrayStatusRuntimeAdapter(
        Func<CancellationToken, Task<TrayProxyData>> read,
        Func<RuntimeConfigurationIntegrityObservation> observeRuntime)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _observeRuntime = observeRuntime ?? throw new ArgumentNullException(nameof(observeRuntime));
    }

    public async Task<TrayStatusRuntimeSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RuntimeConfigurationIntegrityObservation before = await Task
            .Run(_observeRuntime, cancellationToken).ConfigureAwait(false);
        if (!before.IsKnown)
        {
            throw new InvalidOperationException("The runtime configuration is not converged.");
        }

        ClashSharpMode mode = before.AppliedPlan?.Mode ?? ClashSharpMode.Disabled;
        if (mode is ClashSharpMode.Disabled or ClashSharpMode.Faulted)
        {
            return new TrayStatusRuntimeSnapshot(mode, []);
        }

        using CancellationTokenSource timeout = new(RuntimeStatusTimeout);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);
        TrayProxyData data = await _read(linked.Token).ConfigureAwait(false);
        linked.Token.ThrowIfCancellationRequested();
        // A desired preference can lead the running core. Compare the complete applied stamp
        // around controller I/O so an old group's selection cannot describe a new mode/profile.
        RuntimeConfigurationIntegrityObservation after = await Task
            .Run(_observeRuntime, linked.Token).ConfigureAwait(false);
        if (before != after)
        {
            throw new InvalidOperationException("The runtime configuration changed during status sampling.");
        }

        return new TrayStatusRuntimeSnapshot(mode, data.Groups, before.AppliedPlan!.ProfileId, before.RuleFallback, before.StatisticsIdentity)
        {
            ReadProviders = data.ReadProviders is null ? null : async token =>
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(RuntimeStatusTimeout);
                var providers = await data.ReadProviders(deadline.Token).ConfigureAwait(false);
                RuntimeConfigurationIntegrityObservation current = await Task.Run(_observeRuntime, deadline.Token).ConfigureAwait(false);
                deadline.Token.ThrowIfCancellationRequested();
                return before == current ? providers : [];
            },
        };
    }
}
