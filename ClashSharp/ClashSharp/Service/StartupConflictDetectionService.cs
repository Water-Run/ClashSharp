using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Live App and authenticated service children excluded from external conflict repair.</summary>
internal readonly record struct StartupCoreOwners(int? AppPid, int? ServicePid, bool Confirmed)
{
    public bool Owns(int pid) => pid > 0 && (pid == AppPid || pid == ServicePid);
}

/// <summary>Host operations used by startup conflict detection and repair.</summary>
internal interface IStartupConflictEnvironment
{
    IReadOnlyList<StartupConflictProcess> GetMihomoProcesses();

    Task<StartupCoreOwners> ObserveCoreOwnersAsync(CancellationToken cancellationToken);

    bool IsLoopbackListenerOwnedBy(int port, int processId);

    IReadOnlyList<string> GetActiveTunInterfaces();

    bool IsMixedPortInUse(int port);

    WindowsProxyState GetWindowsProxyState();

    Task TerminateProcessAsync(
        StartupConflictProcess process,
        CancellationToken cancellationToken);

    Task DisableWindowsProxyAsync(string confirmedServer, CancellationToken cancellationToken);
}

/// <summary>Detects startup conflicts and exposes repair actions for each issue.</summary>
internal sealed class StartupConflictDetectionService
{
    public static StartupConflictDetectionService Instance { get; } = StartupConflictDetectionServiceFactory.CreateDefault();

    private readonly IStartupConflictEnvironment _environment;

    private readonly Func<string, string> _getString;

    public StartupConflictDetectionService(IStartupConflictEnvironment environment)
        : this(environment, key => key)
    {
    }

    public StartupConflictDetectionService(IStartupConflictEnvironment environment, Func<string, string> getString)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
    }

    private async Task<IReadOnlyList<StartupConflictIssue>> ProbeAsync(
        int mixedPort,
        CancellationToken cancellationToken)
    {
        if (mixedPort is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(mixedPort), "Port must be in the range [1, 65535].");
        }

        cancellationToken.ThrowIfCancellationRequested();
        List<StartupConflictIssue> issues = [];
        IReadOnlyList<StartupConflictProcess> candidates = _environment.GetMihomoProcesses();
        cancellationToken.ThrowIfCancellationRequested();
        StartupCoreOwners owners = candidates.Count == 0
            ? default
            : await _environment.ObserveCoreOwnersAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<StartupConflictProcess> processes = candidates
            .Where(process => !owners.Owns(process.ProcessId)).ToArray();
        if (processes.Count > 0)
        {
            issues.Add(new StartupConflictIssue(
                StartupConflictKind.ExternalMihomoProcess,
                _getString("StartupConflict.Mihomo.Title"),
                string.Format(CultureInfo.CurrentCulture, _getString("StartupConflict.Mihomo.Description"), processes.Count),
                _getString("StartupConflict.Mihomo.Repair"),
                token => TerminateExternalMihomoProcessesAsync(processes, token))
            {
                DiagnosticCode = "tun.conflict.external_mihomo",
                TitleSource = new("StartupConflict.Mihomo.Title"),
                DescriptionSource = new("StartupConflict.Mihomo.Description", processes.Count),
                RepairTextSource = new("StartupConflict.Mihomo.Repair"),
            });
        }

        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<string> activeTunInterfaces = _environment.GetActiveTunInterfaces();
        cancellationToken.ThrowIfCancellationRequested();
        if (activeTunInterfaces.Count > 0)
        {
            issues.Add(new StartupConflictIssue(
                StartupConflictKind.ActiveTunInterface,
                _getString("StartupConflict.Tun.Title"),
                string.Format(
                    CultureInfo.CurrentCulture,
                    _getString("StartupConflict.Tun.Description"),
                    string.Join(", ", activeTunInterfaces)))
            {
                DiagnosticCode = RuntimeFailureDiagnostics.TunConflict,
                TitleSource = new("StartupConflict.Tun.Title"),
                DescriptionSource = new("StartupConflict.Tun.Description", string.Join(", ", activeTunInterfaces)),
            });
        }

        if (_environment.IsMixedPortInUse(mixedPort) && !IsOwnedListener(mixedPort, owners))
        {
            cancellationToken.ThrowIfCancellationRequested();
            issues.Add(new StartupConflictIssue(
                StartupConflictKind.MixedPortOccupied,
                _getString("StartupConflict.Port.Title"),
                string.Format(CultureInfo.CurrentCulture, _getString("StartupConflict.Port.Description"), mixedPort),
                _getString("StartupConflict.Port.Repair"),
                token => RecheckPortAsync(mixedPort, token))
            {
                DiagnosticCode = RuntimeFailureDiagnostics.MixedPortOccupied,
                TitleSource = new("StartupConflict.Port.Title"),
                DescriptionSource = new("StartupConflict.Port.Description", mixedPort),
                RepairTextSource = new("StartupConflict.Port.Repair"),
            });
        }

        cancellationToken.ThrowIfCancellationRequested();
        WindowsProxyState proxyState = _environment.GetWindowsProxyState();
        cancellationToken.ThrowIfCancellationRequested();
        if (proxyState.IsEnabled && !ProxyUsesTargetPort(proxyState.ProxyServer, mixedPort))
        {
            issues.Add(new StartupConflictIssue(
                StartupConflictKind.WindowsProxyWrongPort,
                _getString("StartupConflict.Proxy.Title"),
                string.Format(CultureInfo.CurrentCulture, _getString("StartupConflict.Proxy.Description"), proxyState.ProxyServer, mixedPort),
                _getString("StartupConflict.Proxy.Repair"),
                token => DisableWindowsProxyAsync(proxyState, token))
            {
                DiagnosticCode = "route.system_proxy_mismatch",
                TitleSource = new("StartupConflict.Proxy.Title"),
                DescriptionSource = new("StartupConflict.Proxy.Description", proxyState.ProxyServer, mixedPort),
                RepairTextSource = new("StartupConflict.Proxy.Repair"),
            });
        }

        return issues;
    }

    private bool IsOwnedListener(int port, StartupCoreOwners owners) =>
        (owners.AppPid is > 0 && _environment.IsLoopbackListenerOwnedBy(port, owners.AppPid.Value))
        || (owners.ServicePid is > 0 && _environment.IsLoopbackListenerOwnedBy(port, owners.ServicePid.Value));

    private async Task<StartupConflictRepairResult> RecheckPortAsync(int port, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool occupied = await Task.Run(() => _environment.IsMixedPortInUse(port), cancellationToken)
            .WaitAsync(cancellationToken);
        if (occupied)
        {
            StartupCoreOwners owners = await _environment.ObserveCoreOwnersAsync(cancellationToken);
            occupied = !IsOwnedListener(port, owners);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new StartupConflictRepairResult(
            !occupied,
            _getString(occupied ? "StartupConflict.Port.RepairFailed" : "StartupConflict.Port.Available"))
        { MessageSource = new(occupied ? "StartupConflict.Port.RepairFailed" : "StartupConflict.Port.Available") };
    }

    /// <summary>Runs host process, socket, and registry probes away from the UI startup context.</summary>
    public Task<IReadOnlyList<StartupConflictIssue>> CheckConflictsAsync(
        int mixedPort,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task<IReadOnlyList<StartupConflictIssue>> probeTask = Task.Run(
            () => ProbeAsync(mixedPort, cancellationToken),
            CancellationToken.None);
        return probeTask.WaitAsync(cancellationToken);
    }

    private async Task<StartupConflictRepairResult> TerminateExternalMihomoProcessesAsync(
        IReadOnlyList<StartupConflictProcess> processes,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (StartupConflictProcess process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                StartupCoreOwners owners = await _environment.ObserveCoreOwnersAsync(cancellationToken);
                if (!owners.Confirmed || owners.Owns(process.ProcessId))
                {
                    return new StartupConflictRepairResult(false, _getString("StartupConflict.Status.Failed"))
                    { MessageSource = new("StartupConflict.Status.Failed") };
                }

                await _environment.TerminateProcessAsync(process, cancellationToken);
            }

            return new StartupConflictRepairResult(true, _getString("StartupConflict.Mihomo.RepairSucceeded"))
            { MessageSource = new("StartupConflict.Mihomo.RepairSucceeded") };
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or UnauthorizedAccessException
            or Win32Exception)
        {
            return new StartupConflictRepairResult(false, _getString("StartupConflict.Status.Failed"))
            { MessageSource = new("StartupConflict.Status.Failed") };
        }
    }

    private async Task<StartupConflictRepairResult> DisableWindowsProxyAsync(
        WindowsProxyState confirmed, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_environment.GetWindowsProxyState() != confirmed)
            {
                return RepairFailed();
            }

            await _environment.DisableWindowsProxyAsync(confirmed.ProxyServer, cancellationToken);
            if (_environment.GetWindowsProxyState().IsEnabled)
            {
                return RepairFailed();
            }

            return new StartupConflictRepairResult(true, _getString("StartupConflict.Proxy.RepairSucceeded"))
            { MessageSource = new("StartupConflict.Proxy.RepairSucceeded") };
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException
            or Win32Exception or System.IO.IOException or System.IO.InvalidDataException)
        {
            return RepairFailed();
        }

        StartupConflictRepairResult RepairFailed() => new(false, _getString("StartupConflict.Status.Failed"))
        { MessageSource = new("StartupConflict.Status.Failed") };
    }

    private static bool ProxyUsesTargetPort(string proxyServer, int mixedPort)
    {
        return WindowsProxyEndpointMatcher.ContainsLoopbackEndpointWithPort(proxyServer, mixedPort);
    }

}
