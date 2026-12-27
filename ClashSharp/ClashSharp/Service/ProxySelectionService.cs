using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

/// <summary>Restores profile choices inside an already-admitted runtime activation transaction.</summary>
internal interface INetworkTakeoverProxySelections
{
    Task RestoreAsync(RuntimeConfigurationActivationPlan plan, CancellationToken cancellationToken);
}

/// <summary>Persists acknowledged selections and reapplies them across App/service owner changes.</summary>
internal sealed partial class ProxySelectionService : IProxySelectionService
{
    private readonly IProxySelectionStore _store;
    private readonly Func<CancellationToken, Task<IReadOnlyList<MihomoProxyGroup>>> _getGroups;
    private readonly Func<string, string, CancellationToken, Task> _select;
    private readonly Func<string, CancellationToken, Task>? _clearFixed;
    private readonly Func<RuntimeConfigurationIntegrityObservation> _observeRuntime;
    private readonly IProfileCatalogMutationCoordinator _mutations;
    private readonly Func<string>? _readRuntime;

    public ProxySelectionService(
        IProxySelectionStore store,
        Func<CancellationToken, Task<IReadOnlyList<MihomoProxyGroup>>> getGroups,
        Func<string, string, CancellationToken, Task> select,
        Func<RuntimeConfigurationIntegrityObservation> observeRuntime,
        IProfileCatalogMutationCoordinator mutations,
        Func<string>? readRuntime = null,
        Func<string, CancellationToken, Task>? clearFixed = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _getGroups = getGroups ?? throw new ArgumentNullException(nameof(getGroups));
        _select = select ?? throw new ArgumentNullException(nameof(select));
        _clearFixed = clearFixed;
        _observeRuntime = observeRuntime ?? throw new ArgumentNullException(nameof(observeRuntime));
        _mutations = mutations ?? throw new ArgumentNullException(nameof(mutations));
        _readRuntime = readRuntime;
    }

    public Task SelectAsync(string groupName, string proxyName, CancellationToken cancellationToken)
    {
        ProxySelectionStore.ValidateName(proxyName);
        return ChangeAsync(groupName, proxyName, cancellationToken);
    }

    public Task ClearFixedAsync(string groupName, CancellationToken cancellationToken) =>
        ChangeAsync(groupName, null, cancellationToken);

    private Task ChangeAsync(string groupName, string? proxyName, CancellationToken cancellationToken)
    {
        ProxySelectionStore.ValidateName(groupName);
        // Profile activation, import/reset, shutdown, and node choice share admission and ordering.
        return _mutations.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) =>
            {
                return Task.Run(async () =>
                {
                    await SelectCoreAsync(groupName, proxyName, token).ConfigureAwait(false);
                    return true;
                }, token);
            },
            cancellationToken);
    }

    /// <summary>Reads detached live groups only while the same verified runtime owns the controller.</summary>
    /// <remarks>The caller must retain its admission lease and data-generation pin for this read.</remarks>
    internal async Task<ProxyGroupSnapshot?> ReadGroupsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RuntimeConfigurationIntegrityObservation before = _observeRuntime();
        if (!before.IsKnown || before.AppliedPlan is not { Mode: not ClashSharpMode.Disabled } plan)
        {
            return null;
        }

        IReadOnlyList<MihomoProxyGroup> groups = await _getGroups(cancellationToken).ConfigureAwait(false);
        if (groups.Count > MihomoServiceIpcProtocol.MaximumControllerProxyGroups) { return null; }
        // Apply the same bounds on both local-controller and service-controller reads. Besides
        // keeping responses bounded, this ensures every discovered name can be selected intact.
        MihomoServiceIpcProxyRuntimeSnapshot bounded = new()
        {
            Groups = groups.Select(group => new MihomoServiceIpcProxyGroup
            {
                Name = group.Name,
                Type = group.Type,
                CurrentSelection = group.CurrentSelection,
                FixedSelection = group.FixedSelection,
                Candidates = group.Candidates
            }).ToArray()
        };
        if (bounded.Validate() is not null) { return null; }
        MihomoProxyGroup[] snapshot = groups.Select(group => group with
        {
            Candidates = Array.AsReadOnly(group.Candidates.ToArray())
        }).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        return before == _observeRuntime() ? new(plan.ProfileId, Array.AsReadOnly(snapshot)) : null;
    }

    private async Task SelectCoreAsync(string groupName, string? proxyName, CancellationToken cancellationToken)
    {
        RuntimeConfigurationIntegrityObservation before = _observeRuntime();
        if (!before.IsKnown || before.AppliedPlan is not { Mode: not ClashSharpMode.Disabled } plan)
        {
            throw new InvalidOperationException("The active proxy profile is unavailable.");
        }

        // Reject a corrupt persistence document before changing the live core.
        _ = _store.Read(plan.ProfileId);
        IReadOnlyList<MihomoProxyGroup> groups = await _getGroups(cancellationToken).ConfigureAwait(false);
        MihomoProxyGroup group = groups.FirstOrDefault(candidate =>
            StringComparer.Ordinal.Equals(candidate.Name, groupName));
        if (group.Name is null || (group.Type != "Selector" && !group.SupportsPinning)
            || (group.SupportsPinning && _clearFixed is null)
            || (proxyName is null ? !group.SupportsPinning : !group.Candidates.Contains(proxyName, StringComparer.Ordinal)))
        {
            throw new InvalidOperationException("The requested proxy is not in the current strategy group.");
        }

        if (before != _observeRuntime())
        {
            throw new InvalidOperationException("The active proxy profile changed before selection.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await ApplyAndVerifyAsync(group, proxyName, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (before != _observeRuntime())
            {
                throw new InvalidOperationException("The active proxy profile changed during selection.");
            }

            if (proxyName is null) { _store.Remove(plan.ProfileId, groupName); }
            else { _store.Save(plan.ProfileId, groupName, proxyName); }
        }
        catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
        {
            try
            {
                if (before != _observeRuntime())
                {
                    throw new InvalidOperationException("The previous runtime no longer owns the selection.");
                }

                // The failed request may already have reached mihomo. Compensate and verify even
                // for caller cancellation, without allowing cancellation to strand a new choice.
                using CancellationTokenSource rollback = new(TimeSpan.FromSeconds(5));
                // "now" can be a transient winner. Restoring it with PUT would silently pin an automatic group.
                await ApplyAndVerifyAsync(group, StoredChoice(group), rollback.Token).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure) when (!ExceptionGraphClassifier.IsProcessFatal(rollbackFailure))
            {
                throw new InvalidOperationException("Proxy selection rollback could not be verified.",
                    new AggregateException(failure, rollbackFailure));
            }

            if (failure is OperationCanceledException) { throw; }
            throw new InvalidOperationException("The proxy choice could not be saved; the previous choice was restored.", failure);
        }
    }

    public async Task RestoreAsync(RuntimeConfigurationActivationPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Mode == ClashSharpMode.Disabled) { return; }
        IReadOnlyDictionary<string, string> saved = _store.Read(plan.ProfileId);
        IReadOnlyList<MihomoProxyGroup> groups = await _getGroups(cancellationToken).ConfigureAwait(false);
        ProfileRoutePolicy? policy = _readRuntime is null ? null : ProfileRoutePolicy.Parse(_readRuntime());
        List<(MihomoProxyGroup Group, string? Choice)> changed = [];
        // The implicit GLOBAL choice can depend on the live winner of a nested automatic
        // group. Clear inherited pins before consulting the winner, regardless of JSON order.
        foreach (MihomoProxyGroup group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!group.SupportsPinning) { continue; }
            string? selection = SavedMember(group, saved);
            if (StoredChoice(group) == selection) { continue; }
            await ApplyChoiceAsync(group.Name, selection, cancellationToken).ConfigureAwait(false);
            changed.Add((group, selection));
        }
        if (changed.Count != 0 && policy is not null && plan.Mode == ClashSharpMode.FullTakeover
            && groups.Any(group => group.Name == "GLOBAL" && group.Type == "Selector" && SavedMember(group, saved) is null))
        {
            groups = await ReadRestoredGroupsAsync(changed, cancellationToken).ConfigureAwait(false);
            changed.Clear();
        }

        Dictionary<string, MihomoProxyGroup> byName = groups.ToDictionary(group => group.Name, StringComparer.Ordinal);
        foreach (MihomoProxyGroup group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (group.Type != "Selector" || group.Candidates.Count == 0) { continue; }
            // The core cache keys by group name rather than profile. Resolve defaults from
            // the just-promoted runtime, including during rollback, never from a stale source.
            string selection = SavedMember(group, saved)
                ?? policy?.InitialSelection(group, plan, byName, saved) ?? group.Candidates[0];
            if (group.CurrentSelection == selection) { continue; }
            await ApplyChoiceAsync(group.Name, selection, cancellationToken).ConfigureAwait(false);
            changed.Add((group, selection));
        }
        if (changed.Count > 0) { await ReadRestoredGroupsAsync(changed, cancellationToken).ConfigureAwait(false); }
    }

    private static string? SavedMember(MihomoProxyGroup group, IReadOnlyDictionary<string, string> saved) =>
        saved.TryGetValue(group.Name, out string? choice) && group.Candidates.Contains(choice, StringComparer.Ordinal)
            ? choice : null;

    private async Task<IReadOnlyList<MihomoProxyGroup>> ReadRestoredGroupsAsync(
        List<(MihomoProxyGroup Group, string? Choice)> changed, CancellationToken cancellationToken)
    {
        IReadOnlyList<MihomoProxyGroup> restored = await _getGroups(cancellationToken).ConfigureAwait(false);
        foreach (var (group, choice) in changed)
        {
            if (!ConfirmsChoice(restored, group, choice))
            {
                throw new InvalidOperationException("The controller did not restore a saved proxy choice.");
            }
        }
        return restored;
    }

    private static string? StoredChoice(MihomoProxyGroup group) => group.SupportsPinning
        ? (group.FixedSelection == string.Empty ? null : group.FixedSelection)
        : group.CurrentSelection;

    private static bool ConfirmsChoice(IReadOnlyList<MihomoProxyGroup> groups, MihomoProxyGroup original, string? choice) =>
        groups.Any(group => group.Name == original.Name && group.Type == original.Type
            && group.SupportsPinning == original.SupportsPinning && StoredChoice(group) == choice);

    private Task ApplyChoiceAsync(string groupName, string? proxyName, CancellationToken cancellationToken) =>
        proxyName is not null ? _select(groupName, proxyName, cancellationToken)
            : (_clearFixed ?? throw new InvalidOperationException("Automatic proxy selection is unavailable."))(groupName, cancellationToken);

    private async Task ApplyAndVerifyAsync(MihomoProxyGroup group, string? proxyName, CancellationToken cancellationToken)
    {
        await ApplyChoiceAsync(group.Name, proxyName, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<MihomoProxyGroup> groups = await _getGroups(cancellationToken).ConfigureAwait(false);
        if (!ConfirmsChoice(groups, group, proxyName))
        {
            throw new InvalidOperationException("The controller did not confirm the requested proxy choice.");
        }
    }
}
