using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Provides settings required by Windows-native diagnostics.</summary>
internal interface IWindowsDiagnosticSettings
{
    /// <summary>Reads the actual runtime and listener; desired preferences never authorize environment writes.</summary>
    Task<NetworkStateSnapshot> ReadNetworkAsync(CancellationToken cancellationToken);

    /// <summary>Gets whether the registered default distribution is conclusively WSL1.</summary>
    bool IsDefaultWslVersionOne => false;

    /// <summary>Checks registration for the interactive user, independent of any exemption left behind.</summary>
    bool IsPackageRegistered(string packageFamilyName);
}

/// <summary>Reads and writes user-level environment variables for Windows-native diagnostics.</summary>
internal interface IWindowsDiagnosticEnvironment
{
    /// <summary>Gets one user-level environment variable.</summary>
    WindowsDiagnosticEnvironmentValue GetUserEnvironmentVariable(string name);

    /// <summary>Sets or clears one user-level environment variable.</summary>
    void SetUserEnvironmentVariable(string name, WindowsDiagnosticEnvironmentValue value);
}

/// <summary>Runs external Windows diagnostic processes.</summary>
internal interface IWindowsDiagnosticProcessRunner
{
    /// <summary>Runs a process with the supplied arguments and timeout.</summary>
    Task<WindowsDiagnosticProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

/// <summary>Captured process result.</summary>
/// <param name="ExitCode">Process exit code.</param>
/// <param name="Output">Standard output text; never null.</param>
/// <param name="Error">Standard error text; never null.</param>
internal readonly record struct WindowsDiagnosticProcessResult(int ExitCode, string Output, string Error);

/// <summary>Provides independent WSL, terminal, and Microsoft Store network diagnostics, apply, and reset actions.</summary>
/// <remarks>
/// Invariants: Each target diagnosis reports its own readiness; WSL repair also writes proxy environment variables required by WSLENV bridging.
/// Thread safety: Apply and reset transactions are serialized per service instance; process launches are delegated to an injected runner.
/// Side effects: Apply and reset methods may update user environment variables or Microsoft Store loopback exemptions through injected dependencies.
/// </remarks>
public sealed partial class WindowsNetworkDiagnosticService
{
    /// <summary>Microsoft Store package family name used by CheckNetIsolation.</summary>
    private const string MicrosoftStorePackageFamilyName = "Microsoft.WindowsStore_8wekyb3d8bbwe";

    /// <summary>WSLENV token set used to bridge proxy variables into WSL distributions.</summary>
    private static readonly string[] WslEnvProxyTokens = ["HTTP_PROXY/u", "HTTPS_PROXY/u", "ALL_PROXY/u", "NO_PROXY/u"];

    /// <summary>Loopback hosts excluded from terminal and WSL proxy routing.</summary>
    private static readonly string[] LoopbackHosts = ["localhost", "127.0.0.1", "::1"];

    /// <summary>User environment variables written by terminal and WSL repair actions.</summary>
    private static readonly string[] ProxyEnvironmentVariableNames = ["HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY"];

    private readonly IWindowsDiagnosticSettings _settings;

    private readonly IWindowsDiagnosticEnvironment _environment;

    private readonly IWindowsDiagnosticProcessRunner _processRunner;

    private readonly IWindowsDiagnosticMutationJournalStore _mutationJournal;

    private readonly Func<string, string> _getString;
    private readonly MutationAdmissionBarrier? _admission;
    private readonly bool _allowPersistentRepairs;

    /// <summary>Serializes journal-backed apply and reset transactions.</summary>
    private readonly SemaphoreSlim _mutationGate = new(1, 1);

    /// <summary>Initializes the Windows network diagnostic service.</summary>
    internal WindowsNetworkDiagnosticService(
        IWindowsDiagnosticSettings settings,
        IWindowsDiagnosticEnvironment environment,
        IWindowsDiagnosticProcessRunner processRunner,
        IWindowsDiagnosticMutationJournalStore mutationJournal,
        Func<string, string> getString,
        MutationAdmissionBarrier? admission = null,
        bool allowPersistentRepairs = true)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _mutationJournal = mutationJournal ?? throw new ArgumentNullException(nameof(mutationJournal));
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        _admission = admission;
        _allowPersistentRepairs = allowPersistentRepairs;
    }

    /// <summary>Diagnoses one Windows-native network target.</summary>
    /// <param name="target">Diagnostic target.</param>
    /// <param name="cancellationToken">Cancels external process checks.</param>
    /// <returns>Diagnostic result for <paramref name="target"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not supported.</exception>
    public Task<WindowsDiagnosticResult> DiagnoseAsync(WindowsDiagnosticTarget target, CancellationToken cancellationToken)
    {
        return target switch
        {
            WindowsDiagnosticTarget.Wsl => DiagnoseWslAsync(cancellationToken),
            WindowsDiagnosticTarget.Terminal => DiagnoseTerminalAsync(cancellationToken),
            WindowsDiagnosticTarget.MicrosoftStore => DiagnoseMicrosoftStoreAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported Windows diagnostic target."),
        };
    }

    /// <summary>Applies one Windows-native network repair action.</summary>
    /// <param name="target">Diagnostic target to apply.</param>
    /// <param name="cancellationToken">Cancels external process actions.</param>
    /// <returns>Diagnostic result after the apply action.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not supported.</exception>
    public async Task<WindowsDiagnosticResult> ApplyAsync(WindowsDiagnosticTarget target, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_allowPersistentRepairs) { return Status(target, false, "Settings.WindowsNative.StoreDescription"); }
        using MutationAdmissionLease? lease = _admission?.AcquireOrdinary(cancellationToken);
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lease?.RevocationToken ?? default);
        cancellationToken = lifetime.Token;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (target is WindowsDiagnosticTarget.Wsl or WindowsDiagnosticTarget.Terminal)
            {
                if (target == WindowsDiagnosticTarget.Wsl && !await IsWslAvailableAsync(cancellationToken).ConfigureAwait(false))
                {
                    return Status(target, false, "WindowsDiagnostic.Wsl.Unavailable");
                }
                NetworkStateSnapshot network = await _settings.ReadNetworkAsync(cancellationToken).ConfigureAwait(false);
                if (RuntimeIssue(target, network) is { } unavailable) { return unavailable; }
                if (network.TransparentProxyEnabled)
                {
                    ResetEnvironmentMutations(WindowsDiagnosticMutationOwner.Terminal | WindowsDiagnosticMutationOwner.Wsl, includeWslBridge: true);
                    return Status(target, true, "WindowsDiagnostic.Network.Transparent");
                }
                if (target == WindowsDiagnosticTarget.Wsl && await ReadWslModeIssueAsync(cancellationToken).ConfigureAwait(false) is { } modeIssue)
                {
                    return Status(target, false, modeIssue);
                }
                ApplyEnvironmentMutations(target == WindowsDiagnosticTarget.Wsl ? WindowsDiagnosticMutationOwner.Wsl : WindowsDiagnosticMutationOwner.Terminal,
                    target == WindowsDiagnosticTarget.Wsl, BuildLocalProxyUrl(network));
                return await DiagnoseAsync(target, cancellationToken).ConfigureAwait(false);
            }
            switch (target)
            {
                case WindowsDiagnosticTarget.MicrosoftStore:
                    return await ApplyOwnedMicrosoftStoreLoopbackAsync(cancellationToken).ConfigureAwait(false);
                default:
                    throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported Windows diagnostic target.");
            }
        }
        finally
        {
            _mutationGate.Release();
        }
    }

    /// <summary>Resets one Windows-native network repair action.</summary>
    /// <param name="target">Diagnostic target to reset.</param>
    /// <param name="cancellationToken">Cancels external process actions.</param>
    /// <returns>Diagnostic result after the reset action.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not supported.</exception>
    public async Task<WindowsDiagnosticResult> ResetAsync(WindowsDiagnosticTarget target, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_allowPersistentRepairs) { return Status(target, false, "Settings.WindowsNative.StoreDescription"); }
        using MutationAdmissionLease? lease = _admission?.AcquireOrdinary(cancellationToken);
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lease?.RevocationToken ?? default);
        cancellationToken = lifetime.Token;
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            switch (target)
            {
                case WindowsDiagnosticTarget.Wsl:
                    ResetEnvironmentMutations(WindowsDiagnosticMutationOwner.Wsl, includeWslBridge: true);
                    return await DiagnoseWslAsync(cancellationToken).ConfigureAwait(false);
                case WindowsDiagnosticTarget.Terminal:
                    ResetEnvironmentMutations(WindowsDiagnosticMutationOwner.Terminal, includeWslBridge: false);
                    return await DiagnoseTerminalAsync(cancellationToken).ConfigureAwait(false);
                case WindowsDiagnosticTarget.MicrosoftStore:
                    return await ResetOwnedMicrosoftStoreLoopbackAsync(cancellationToken).ConfigureAwait(false);
                default:
                    throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported Windows diagnostic target.");
            }
        }
        finally
        {
            _mutationGate.Release();
        }
    }

    /// <summary>Retires all owned native repairs before data removal can destroy their recovery journal.</summary>
    internal async Task RestoreForDataRemovalAsync(CancellationToken cancellationToken)
    {
        using MutationAdmissionLease lease = (_admission ?? throw new InvalidOperationException("Native recovery has no shutdown authority."))
            .AcquireShutdownMaintenance();
        await RestoreOwnedChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs in the registered package before Setup removes LocalState, without starting the application host.</summary>
    internal static async Task RestoreUserNetworkForRemovalAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WindowsProxyService.Instance.RestoreOwnedProxy();
        await WindowsNetworkDiagnosticServiceFactory.CreateDefault().RestoreOwnedChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RestoreOwnedChangesAsync(CancellationToken cancellationToken)
    {
        await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ResetEnvironmentMutations(WindowsDiagnosticMutationOwner.Terminal | WindowsDiagnosticMutationOwner.Wsl, includeWslBridge: true);
            if (_mutationJournal.Read().MicrosoftStore is not null)
            {
                _ = await ResetOwnedMicrosoftStoreLoopbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            if (!_mutationJournal.Read().IsEmpty) { throw new IOException("Native network restoration still owns pending changes."); }
        }
        finally { _mutationGate.Release(); }
    }

    private async Task<bool> IsWslAvailableAsync(CancellationToken cancellationToken)
    {
        WindowsDiagnosticProcessResult available = await _processRunner.RunAsync("wsl.exe", ["--status"],
            TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        return available.ExitCode == 0;
    }

    /// <summary>Checks runtime ownership, Linux networking mode and the explicitly configured bridge.</summary>
    private async Task<WindowsDiagnosticResult> DiagnoseWslAsync(CancellationToken cancellationToken)
    {
        if (!await IsWslAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            return Status(WindowsDiagnosticTarget.Wsl, false, "WindowsDiagnostic.Wsl.Unavailable");
        }
        NetworkStateSnapshot network = await _settings.ReadNetworkAsync(cancellationToken).ConfigureAwait(false);
        if (RuntimeIssue(WindowsDiagnosticTarget.Wsl, network) is { } issue) { return issue; }
        if (network.TransparentProxyEnabled) { return TransparentStatus(WindowsDiagnosticTarget.Wsl); }
        if (await ReadWslModeIssueAsync(cancellationToken).ConfigureAwait(false) is { } modeIssue)
        {
            return Status(WindowsDiagnosticTarget.Wsl, false, modeIssue);
        }
        bool hasBridge = ContainsAllWslEnvTokens(GetEnvironment("WSLENV"));
        bool healthy = hasBridge && IsProxyEnvironmentConfigured(BuildLocalProxyUrl(network));
        return Status(WindowsDiagnosticTarget.Wsl, healthy, healthy ? "WindowsDiagnostic.Wsl.Ready"
            : hasBridge ? "WindowsDiagnostic.Wsl.ProxyEnvironmentMissing" : "WindowsDiagnostic.Wsl.BridgeMissing");
    }

    private async Task<string?> ReadWslModeIssueAsync(CancellationToken cancellationToken)
    {
        if (_settings.IsDefaultWslVersionOne) { return null; }
        WindowsDiagnosticProcessResult result = await _processRunner.RunAsync("wsl.exe", ["--exec", "wslinfo", "--networking-mode"],
            TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        string mode = result.Output.Replace("\0", string.Empty, StringComparison.Ordinal).TrimStart('\uFEFF').Trim().ToLowerInvariant();
        if (result.ExitCode == 0 && mode is "mirrored" or "wsl1") { return null; }
        return result.ExitCode == 0 && mode == "nat" ? "WindowsDiagnostic.Wsl.NatUnsupported" : "WindowsDiagnostic.Wsl.NetworkModeUnknown";
    }

    private async Task<WindowsDiagnosticResult> DiagnoseTerminalAsync(CancellationToken cancellationToken)
    {
        NetworkStateSnapshot network = await _settings.ReadNetworkAsync(cancellationToken).ConfigureAwait(false);
        if (RuntimeIssue(WindowsDiagnosticTarget.Terminal, network) is { } issue) { return issue; }
        if (network.TransparentProxyEnabled) { return TransparentStatus(WindowsDiagnosticTarget.Terminal); }
        bool healthy = IsProxyEnvironmentConfigured(BuildLocalProxyUrl(network));
        return Status(WindowsDiagnosticTarget.Terminal, healthy, healthy ? "WindowsDiagnostic.Terminal.Ready"
            : "WindowsDiagnostic.Terminal.ProxyEnvironmentMissing", BuildProxyEnvironmentDetail());
    }

    private WindowsDiagnosticResult? RuntimeIssue(WindowsDiagnosticTarget target, NetworkStateSnapshot network) =>
        !network.IsKnown ? Status(target, false, "WindowsDiagnostic.Network.Unknown")
        : !network.CoreRunning || network.Mode is ClashSharpMode.Disabled or ClashSharpMode.Faulted
            || network.MixedPort is < 1 or > 65535 ? Status(target, false, "WindowsDiagnostic.Network.Inactive") : null;

    private WindowsDiagnosticResult TransparentStatus(WindowsDiagnosticTarget target)
    {
        bool pending = _mutationJournal.Read().EnvironmentVariables.Count != 0;
        return Status(target, !pending, pending ? "WindowsDiagnostic.Network.TransparentResetRequired" : "WindowsDiagnostic.Network.Transparent");
    }

    private WindowsDiagnosticResult Status(WindowsDiagnosticTarget target, bool healthy, string key, string detail = "") =>
        new(target, target switch
        {
            WindowsDiagnosticTarget.Terminal => GetString("WindowsDiagnostic.Target.Terminal"),
            WindowsDiagnosticTarget.Wsl => "WSL",
            WindowsDiagnosticTarget.MicrosoftStore => "Microsoft Store",
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        }, healthy,
            GetString(key), detail)
        { MessageResourceKey = key };

    /// <summary>Diagnoses Microsoft Store loopback exemption state.</summary>
    /// <param name="cancellationToken">Cancels the CheckNetIsolation process.</param>
    /// <returns>Microsoft Store diagnostic result.</returns>
    private async Task<WindowsDiagnosticResult> DiagnoseMicrosoftStoreAsync(CancellationToken cancellationToken)
    {
        if (!_settings.IsPackageRegistered(MicrosoftStorePackageFamilyName)) { return StoreUnavailable(); }
        WindowsDiagnosticProcessResult result = await _processRunner
            .RunAsync("CheckNetIsolation.exe", ["LoopbackExempt", "-s"], TimeSpan.FromSeconds(5), cancellationToken)
            .ConfigureAwait(false);
        bool isHealthy = result.ExitCode == 0 && HasStoreExemption(result.Output);
        string messageKey = result.ExitCode != 0 ? "Diagnostic.Failed.Diagnose" : isHealthy
            ? "WindowsDiagnostic.MicrosoftStore.Ready"
            : "WindowsDiagnostic.MicrosoftStore.LoopbackMissing";
        string message = GetString(messageKey);
        string detail = FormattableString.Invariant($"CheckNetIsolation exit={result.ExitCode}");

        return new WindowsDiagnosticResult(WindowsDiagnosticTarget.MicrosoftStore, "Microsoft Store", isHealthy, message, detail) { MessageResourceKey = messageKey };
    }

    private WindowsDiagnosticResult StoreUnavailable() =>
        new(WindowsDiagnosticTarget.MicrosoftStore, "Microsoft Store", false,
            GetString("WindowsDiagnostic.MicrosoftStore.Unavailable"), string.Empty)
        { MessageResourceKey = "WindowsDiagnostic.MicrosoftStore.Unavailable" };

    private static bool HasStoreExemption(string output)
    {
        // CheckNetIsolation labels are localized. Match a complete package family, not
        // a substring of another package identity or an arbitrary diagnostic message.
        string text = output.Replace("\0", string.Empty, StringComparison.Ordinal);
        return Array.Exists(text.Split([' ', '\t', '\r', '\n', ':', '=', '：'], StringSplitOptions.RemoveEmptyEntries),
            token => token.Equals(MicrosoftStorePackageFamilyName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Captures and applies environment mutations owned by one diagnostic target.</summary>
    private void ApplyEnvironmentMutations(WindowsDiagnosticMutationOwner owner, bool includeWslBridge, string proxyUrl)
    {
        WindowsDiagnosticMutationJournal journal = _mutationJournal.Read();
        Dictionary<string, WindowsDiagnosticEnvironmentMutation> mutations = new(
            journal.EnvironmentVariables,
            StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> names = includeWslBridge ? [.. ProxyEnvironmentVariableNames, "WSLENV"] : ProxyEnvironmentVariableNames;
        foreach (string name in names)
        {
            WindowsDiagnosticEnvironmentValue current = _environment.GetUserEnvironmentVariable(name);
            WindowsDiagnosticEnvironmentValue desired = name switch
            {
                "WSLENV" => new(BuildWslEnvironmentValue(current.Text ?? string.Empty), current.Expandable),
                "NO_PROXY" => new(AddLoopbackExclusions(current.Text ?? string.Empty), current.Expandable),
                _ => new(proxyUrl),
            };
            mutations.TryGetValue(name, out WindowsDiagnosticEnvironmentMutation? existing);
            WindowsDiagnosticEnvironmentValue baseline = existing is not null && IsOwnedEnvironmentValue(current, existing)
                ? new(existing.BaselineValue, existing.BaselineExpandable) : current;
            mutations[name] = new WindowsDiagnosticEnvironmentMutation(
                baseline.Text is not null, baseline.Text, current.Text,
                (existing?.Owners ?? WindowsDiagnosticMutationOwner.None) | owner,
                WindowsDiagnosticMutationPhase.Applying, desired.Text,
                baseline.Expandable, current.Expandable, desired.Expandable);
        }

        WindowsDiagnosticMutationJournal plannedJournal = journal with { EnvironmentVariables = mutations };

        // Persist every prior/pending pair before the first environment variable changes.
        _mutationJournal.Write(plannedJournal);

        foreach (string name in names)
        {
            WindowsDiagnosticEnvironmentMutation mutation = mutations[name];
            if (_environment.GetUserEnvironmentVariable(name) != new WindowsDiagnosticEnvironmentValue(mutation.AppliedValue, mutation.AppliedExpandable))
            {
                throw new IOException("The environment changed during the repair.");
            }
            _environment.SetUserEnvironmentVariable(name, new(mutation.PendingAppliedValue, mutation.PendingExpandable));
        }

        foreach (string name in names)
        {
            WindowsDiagnosticEnvironmentMutation mutation = mutations[name];
            if (_environment.GetUserEnvironmentVariable(name) != new WindowsDiagnosticEnvironmentValue(mutation.PendingAppliedValue, mutation.PendingExpandable))
            {
                throw new IOException("An applied environment value could not be verified.");
            }
            mutations[name] = mutation with
            {
                AppliedValue = mutation.PendingAppliedValue,
                AppliedExpandable = mutation.PendingExpandable,
                Phase = WindowsDiagnosticMutationPhase.Applied,
                PendingAppliedValue = null,
                PendingExpandable = false,
            };
        }

        _mutationJournal.Write(journal with { EnvironmentVariables = mutations });
    }

    /// <summary>Restores environment baselines only while Clash# still owns the last applied values.</summary>
    private void ResetEnvironmentMutations(WindowsDiagnosticMutationOwner owner, bool includeWslBridge)
    {
        WindowsDiagnosticMutationJournal journal = _mutationJournal.Read();
        Dictionary<string, WindowsDiagnosticEnvironmentMutation> mutations = new(
            journal.EnvironmentVariables,
            StringComparer.OrdinalIgnoreCase);
        List<string> names = [.. ProxyEnvironmentVariableNames];
        if (includeWslBridge)
        {
            names.Add("WSLENV");
        }

        foreach (string name in names)
        {
            if (!mutations.TryGetValue(name, out WindowsDiagnosticEnvironmentMutation? mutation)
                || (mutation.Owners & owner) == 0)
            {
                continue;
            }

            WindowsDiagnosticMutationOwner remainingOwners = mutation.Owners & ~owner;
            if (remainingOwners != WindowsDiagnosticMutationOwner.None)
            {
                WindowsDiagnosticEnvironmentValue remainingOwnerValue = _environment.GetUserEnvironmentVariable(name);
                mutations[name] = FinalizeObservedEnvironmentMutation(
                    mutation,
                    remainingOwnerValue,
                    remainingOwners);
                continue;
            }

            WindowsDiagnosticEnvironmentValue currentValue = _environment.GetUserEnvironmentVariable(name);
            if (IsOwnedEnvironmentValue(currentValue, mutation))
            {
                WindowsDiagnosticEnvironmentValue baseline = new(mutation.BaselineValue, mutation.BaselineExpandable);
                _environment.SetUserEnvironmentVariable(name, baseline);
                if (_environment.GetUserEnvironmentVariable(name) != baseline)
                {
                    throw new IOException("A restored environment value could not be verified.");
                }
            }

            mutations.Remove(name);
        }

        _mutationJournal.Write(journal with { EnvironmentVariables = mutations });
    }

    /// <summary>Returns whether a value matches either durable side of an in-flight apply.</summary>
    private static bool IsOwnedEnvironmentValue(
        WindowsDiagnosticEnvironmentValue currentValue,
        WindowsDiagnosticEnvironmentMutation mutation)
    {
        return currentValue == new WindowsDiagnosticEnvironmentValue(mutation.AppliedValue, mutation.AppliedExpandable)
            || mutation.Phase == WindowsDiagnosticMutationPhase.Applying
                && currentValue == new WindowsDiagnosticEnvironmentValue(mutation.PendingAppliedValue, mutation.PendingExpandable);
    }

    /// <summary>Collapses an in-flight value while another diagnostic owner remains.</summary>
    private static WindowsDiagnosticEnvironmentMutation FinalizeObservedEnvironmentMutation(
        WindowsDiagnosticEnvironmentMutation mutation,
        WindowsDiagnosticEnvironmentValue currentValue,
        WindowsDiagnosticMutationOwner remainingOwners)
    {
        if (mutation.Phase != WindowsDiagnosticMutationPhase.Applying)
        {
            return mutation with { Owners = remainingOwners };
        }

        bool pending = currentValue == new WindowsDiagnosticEnvironmentValue(mutation.PendingAppliedValue, mutation.PendingExpandable)
            || mutation.AppliedValue is null;
        return mutation with
        {
            AppliedValue = pending ? mutation.PendingAppliedValue! : mutation.AppliedValue,
            AppliedExpandable = pending ? mutation.PendingExpandable : mutation.AppliedExpandable,
            Owners = remainingOwners,
            Phase = WindowsDiagnosticMutationPhase.Applied,
            PendingAppliedValue = null,
            PendingExpandable = false,
        };
    }

    /// <summary>Keep local and corporate exclusions in force while the repair is active.</summary>
    private static string AddLoopbackExclusions(string currentValue)
    {
        List<string> tokens = [.. currentValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        foreach (string host in LoopbackHosts)
        {
            if (!tokens.Exists(value => StringComparer.OrdinalIgnoreCase.Equals(value, host)))
            {
                tokens.Add(host);
            }
        }
        return string.Join(',', tokens);
    }

    /// <summary>Each proxy variable must have only one bridge direction and no path conversion.</summary>
    private static string BuildWslEnvironmentValue(string currentValue)
    {
        List<string> tokens = [.. currentValue.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        tokens.RemoveAll(IsWslProxyToken);
        tokens.AddRange(WslEnvProxyTokens);

        return string.Join(':', tokens);
    }

    private static bool IsWslProxyToken(string token)
    {
        int separator = token.IndexOf('/');
        string name = separator < 0 ? token : token[..separator];
        return Array.Exists(ProxyEnvironmentVariableNames, variable => StringComparer.OrdinalIgnoreCase.Equals(variable, name));
    }

    /// <summary>Applies Microsoft Store loopback exemption through CheckNetIsolation.</summary>
    /// <param name="cancellationToken">Cancels the CheckNetIsolation process.</param>
    /// <exception cref="InvalidOperationException">CheckNetIsolation exits unsuccessfully.</exception>
    private async Task ApplyMicrosoftStoreLoopbackAsync(CancellationToken cancellationToken)
    {
        WindowsDiagnosticProcessResult result = await _processRunner
            .RunAsync(
                "CheckNetIsolation.exe",
                ["LoopbackExempt", "-a", "-n=" + MicrosoftStorePackageFamilyName],
                TimeSpan.FromSeconds(10),
                cancellationToken)
            .ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error);
        }
    }

    /// <summary>Removes Microsoft Store loopback exemption through CheckNetIsolation.</summary>
    /// <param name="cancellationToken">Cancels the CheckNetIsolation process.</param>
    /// <exception cref="InvalidOperationException">CheckNetIsolation exits unsuccessfully.</exception>
    private async Task ResetMicrosoftStoreLoopbackAsync(CancellationToken cancellationToken)
    {
        WindowsDiagnosticProcessResult result = await _processRunner
            .RunAsync(
                "CheckNetIsolation.exe",
                ["LoopbackExempt", "-d", "-n=" + MicrosoftStorePackageFamilyName],
                TimeSpan.FromSeconds(10),
                cancellationToken)
            .ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error);
        }
    }

    /// <summary>Captures Store exemption baseline before applying the Clash#-owned state.</summary>
    private async Task<WindowsDiagnosticResult> ApplyOwnedMicrosoftStoreLoopbackAsync(CancellationToken cancellationToken)
    {
        if (!_settings.IsPackageRegistered(MicrosoftStorePackageFamilyName)) { return StoreUnavailable(); }
        WindowsDiagnosticMutationJournal journal = _mutationJournal.Read();
        bool currentState = await GetMicrosoftStoreLoopbackStateAsync(cancellationToken).ConfigureAwait(false);
        bool baselineState = journal.MicrosoftStore is { } existing
            && IsOwnedMicrosoftStoreState(currentState, existing)
                ? existing.BaselinePresent
                : currentState;
        WindowsDiagnosticStoreMutation mutation = new(
            baselineState,
            currentState,
            WindowsDiagnosticMutationPhase.Applying,
            PendingAppliedPresent: true);

        // Persist the recovery proof before CheckNetIsolation changes the exemption.
        _mutationJournal.Write(journal with { MicrosoftStore = mutation });
        if (!currentState)
        {
            await ApplyMicrosoftStoreLoopbackAsync(cancellationToken).ConfigureAwait(false);
            if (!await GetMicrosoftStoreLoopbackStateAsync(CancellationToken.None).ConfigureAwait(false))
            {
                throw new IOException("The requested Store exemption could not be verified.");
            }
        }

        _mutationJournal.Write(journal with
        {
            MicrosoftStore = mutation with
            {
                AppliedPresent = true,
                Phase = WindowsDiagnosticMutationPhase.Applied,
                PendingAppliedPresent = null,
            },
        });

        return await DiagnoseMicrosoftStoreAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Restores Store exemption baseline only while the last Clash#-applied state remains present.</summary>
    private async Task<WindowsDiagnosticResult> ResetOwnedMicrosoftStoreLoopbackAsync(CancellationToken cancellationToken)
    {
        WindowsDiagnosticMutationJournal journal = _mutationJournal.Read();
        if (journal.MicrosoftStore is not { } mutation)
        {
            return await DiagnoseMicrosoftStoreAsync(cancellationToken).ConfigureAwait(false);
        }

        bool currentState = await GetMicrosoftStoreLoopbackStateAsync(cancellationToken).ConfigureAwait(false);
        if (IsOwnedMicrosoftStoreState(currentState, mutation) && currentState != mutation.BaselinePresent)
        {
            if (mutation.BaselinePresent)
            {
                await ApplyMicrosoftStoreLoopbackAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await ResetMicrosoftStoreLoopbackAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        bool verified = await GetMicrosoftStoreLoopbackStateAsync(CancellationToken.None).ConfigureAwait(false);
        if (IsOwnedMicrosoftStoreState(currentState, mutation) && verified != mutation.BaselinePresent)
        {
            throw new IOException("The restored Store exemption could not be verified.");
        }
        _mutationJournal.Write(journal with { MicrosoftStore = null });
        return await DiagnoseMicrosoftStoreAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns whether the Store state matches the prior or pending owned state.</summary>
    private static bool IsOwnedMicrosoftStoreState(
        bool currentState,
        WindowsDiagnosticStoreMutation mutation)
    {
        return currentState == mutation.AppliedPresent
            || mutation.Phase == WindowsDiagnosticMutationPhase.Applying
                && currentState == mutation.PendingAppliedPresent;
    }

    /// <summary>Reads the Microsoft Store loopback exemption state and requires a successful system query.</summary>
    private async Task<bool> GetMicrosoftStoreLoopbackStateAsync(CancellationToken cancellationToken)
    {
        WindowsDiagnosticProcessResult result = await _processRunner
            .RunAsync("CheckNetIsolation.exe", ["LoopbackExempt", "-s"], TimeSpan.FromSeconds(5), cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error);
        }

        return HasStoreExemption(result.Output);
    }

    private static string BuildLocalProxyUrl(NetworkStateSnapshot network) =>
        string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{network.MixedPort}");

    private string GetString(string key)
    {
        return _getString(key);
    }

    private string GetEnvironment(string name)
    {
        WindowsDiagnosticEnvironmentValue value = _environment.GetUserEnvironmentVariable(name);
        return value.Expandable ? Environment.ExpandEnvironmentVariables(value.Text!) : value.Text ?? string.Empty;
    }

    /// <summary>Returns whether user-level proxy environment variables match the configured Clash# endpoint.</summary>
    /// <param name="proxyUrl">Expected local proxy URL. Must not be null.</param>
    /// <returns>True when HTTP, HTTPS, ALL, and NO_PROXY values are configured for Clash#.</returns>
    private bool IsProxyEnvironmentConfigured(string proxyUrl)
    {
        ArgumentNullException.ThrowIfNull(proxyUrl);

        string httpProxy = GetEnvironment("HTTP_PROXY");
        string httpsProxy = GetEnvironment("HTTPS_PROXY");
        string allProxy = GetEnvironment("ALL_PROXY");
        string noProxy = GetEnvironment("NO_PROXY");

        return StringComparer.OrdinalIgnoreCase.Equals(httpProxy, proxyUrl)
            && StringComparer.OrdinalIgnoreCase.Equals(httpsProxy, proxyUrl)
            && StringComparer.OrdinalIgnoreCase.Equals(allProxy, proxyUrl)
            && ContainsNoProxyLoopback(noProxy);
    }

    /// <summary>Only records presence. User endpoints can contain credentials and private hosts.</summary>
    private string BuildProxyEnvironmentDetail()
    {
        return string.Join("; ", Array.ConvertAll(ProxyEnvironmentVariableNames,
            name => name + (string.IsNullOrEmpty(GetEnvironment(name)) ? "=unset" : "=set")));
    }

    /// <summary>Returns whether NO_PROXY contains the loopback exclusions required by Clash#.</summary>
    /// <param name="noProxy">NO_PROXY value. Must not be null.</param>
    /// <returns>True when localhost, IPv4 loopback, and IPv6 loopback are excluded.</returns>
    private static bool ContainsNoProxyLoopback(string noProxy)
    {
        ArgumentNullException.ThrowIfNull(noProxy);

        string[] tokens = noProxy.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return !Array.Exists(tokens, token => token == "*")
            && Array.TrueForAll(LoopbackHosts, host => Array.Exists(tokens, token => StringComparer.OrdinalIgnoreCase.Equals(token, host)));
    }

    /// <summary>Returns whether WSLENV contains all proxy bridge tokens.</summary>
    /// <param name="wslEnv">WSLENV value. Must not be null.</param>
    /// <returns>True when all required tokens are present.</returns>
    private static bool ContainsAllWslEnvTokens(string wslEnv)
    {
        ArgumentNullException.ThrowIfNull(wslEnv);

        string[] tokens = wslEnv.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (Array.FindAll(tokens, IsWslProxyToken).Length != WslEnvProxyTokens.Length) { return false; }
        foreach (string token in WslEnvProxyTokens)
        {
            if (!Array.Exists(tokens, value => StringComparer.OrdinalIgnoreCase.Equals(value, token)))
            {
                return false;
            }
        }

        return true;
    }
}
