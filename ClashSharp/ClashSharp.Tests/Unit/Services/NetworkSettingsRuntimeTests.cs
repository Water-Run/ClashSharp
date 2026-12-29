extern alias ClashSharpUi;

using System.Globalization;
using System.Net;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Infrastructure.Settings;
using ClashSharp.Model;
using ClashSharp.Settings;
using ClashSharp.Tests.Integration;
using ClashSharp.Tests.Unit.Settings;
using Host = ClashSharpUi::ClashSharp;
using NetworkSettingsConfiguration = ClashSharpUi::ClashSharp.Hosting.Settings.NetworkSettingsConfiguration;
using RuntimeConfigurationActivationPlan = ClashSharpUi::ClashSharp.Service.RuntimeConfigurationActivationPlan;
using RuntimeConfigurationIntegrityObservation = ClashSharpUi::ClashSharp.Service.RuntimeConfigurationIntegrityObservation;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies actual production network observation and transaction code with isolated operating-system ports.</summary>
public sealed class NetworkSettingsRuntimeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GenerationProfileRuntime_RefreshesAnHttpSourceAndRejectsAnEmptyRoute(bool automatic)
    {
        await using DataGenerationTestDirectory directory = new();
        var generation = directory.CreateGeneration(1);
        JsonSettingsRepository repository = new(generation, SettingsRegistry.Default);
        Assert.True((await repository.SaveAsync(SettingsEnvelopeTestData.CreateMatchingEnvelope(), 0, default)).IsSucceeded);
        MutationAdmissionBarrier admission = new();
        await using SettingsAuthoritySession session = new(repository, SettingsRegistry.Default, admission);
        NativePorts ports = new()
        {
            DataGenerationId = generation.GenerationId,
            ServiceStatus = new(true, false, "idle") { IsScmRunning = true },
        };
        var handler = new ProviderReply();
        using var transport = new Host.Service.SubscriptionHttpTransport(handler, new HttpClientHandler(), new WebProxy());
        var config = new Host.Service.CoreConfigurationService(Path.Combine(generation.RootPath, "mihomo"), new RejectLegacySettings(),
            new FixedControllerCredentialProvider(), new EmptyMetrics(), new Validator(), static key => key, generation.GenerationId, transport);
        var runtime = new Host.Hosting.Data.GenerationProfileRuntime(session, config, ports.WindowsProxy);
        runtime.BindTakeover(ports.Takeover);
        const string profile = """
            proxy-providers:
              Remote: { type: http, url: https://provider.example/nodes, interval: 600 }
            proxy-groups: [{name: Main, type: select, use: [Remote]}]
            rules: ['MATCH,Main']
            """;
        var imported = await config.ImportProfileConfigurationAsync("subscription-office", "Office", profile, default);
        var network = new NetworkSettingsConfiguration(ClashSharpMode.RuleTakeover, "subscription-office", true, 18489);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(config, network, default);
        var initial = config.ObserveRuntimeConfigurationIntegrity();
        var originalSource = await File.ReadAllTextAsync(imported.ConfigPath);
        DateTimeOffset tick = DateTimeOffset.UtcNow;
        Host.Service.TunProviderRefresh ReadRequest()
        {
            tick = tick.AddHours(1);
            return automatic
                ? Assert.IsType<Host.Service.TunProviderRefresh>(config.GetDueTunProviderRefresh(tick))
                : new("Remote", initial.StatisticsIdentity);
        }
        int writes = ports.Writes;
        Assert.True(await runtime.RefreshTunProvidersAsync(ReadRequest(), default));
        Assert.Equal(writes, ports.Writes);
        Assert.Equal(initial, config.ObserveRuntimeConfigurationIntegrity());

        handler.Content = "proxies: [{name: Lost, type: direct}]";
        await Assert.ThrowsAsync<Host.Model.SubscriptionRouteLossException>(() =>
            runtime.RefreshTunProvidersAsync(ReadRequest(), default));
        Assert.Equal(writes, ports.Writes);
        Assert.Equal(initial, config.ObserveRuntimeConfigurationIntegrity());

        handler.Content = "proxies: [{name: New, type: http, server: 127.0.0.1, port: 8051}]";
        var last = ReadRequest();
        Assert.True(await runtime.RefreshTunProvidersAsync(last, default));
        Assert.False(await runtime.RefreshTunProvidersAsync(last, default));
        Assert.Equal(4, handler.Requests);
        Assert.NotEqual(initial.StatisticsIdentity, config.ObserveRuntimeConfigurationIntegrity().StatisticsIdentity);
        Assert.Equal(originalSource, await File.ReadAllTextAsync(imported.ConfigPath));
        Assert.Equal(network, await ports.Takeover.ObserveNetworkSettingsAsync(config.ObserveRuntimeConfigurationIntegrity,
            ports.WindowsProxy.ObserveOwnership, default));
    }

    private sealed class ProviderReply : HttpMessageHandler
    {
        internal string Content { get; set; } = "proxies: [{name: Old, type: http, server: 127.0.0.1, port: 8041}]";
        internal int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Content) });
        }
    }

    [Fact]
    public async Task GenerationProfileRuntime_PreservesTheInstalledNetworkAndLivePermissionAfterAFailedSettingsBatch()
    {
        await using DataGenerationTestDirectory directory = new();
        var generation = directory.CreateGeneration(1);
        JsonSettingsRepository repository = new(generation, SettingsRegistry.Default);
        Assert.True((await repository.SaveAsync(SettingsEnvelopeTestData.CreateMatchingEnvelope(), 0, CancellationToken.None)).IsSucceeded);
        MutationAdmissionBarrier admission = new();
        await using SettingsAuthoritySession session = new(repository, SettingsRegistry.Default, admission);
        NativePorts ports = new() { DataGenerationId = generation.GenerationId };
        var configuration = CreateConfiguration(Path.Combine(generation.RootPath, "mihomo"), generationId: generation.GenerationId);
        const string original = "proxies: []\nrules: ['MATCH,DIRECT']\n";
        await configuration.ImportProfileConfigurationAsync("local-a", "A", original, CancellationToken.None);
        NetworkSettingsConfiguration installed = new(ClashSharpMode.RuleTakeover, "local-a", false, 18395);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, installed, CancellationToken.None);
        using (MutationAdmissionLease lease = admission.AcquireOrdinary())
        {
            SettingValueChange[] changes =
            [
                new(SettingsRegistry.Keys.CurrentMode, SettingsRegistry.Default.Get("CurrentMode").Normalize("FullTakeover").Value!),
                new(SettingsRegistry.Keys.MixedPort, SettingsRegistry.Default.Get("MixedPort").Normalize("18999").Value!),
            ];
            SettingsAuthorityResult changed = await session.ChangeAdmittedAsync(changes, Guid.NewGuid(), lease, CancellationToken.None);
            var batch = Assert.Single(changed.Envelope!.PendingApplications);
            SettingsAuthorityResult failed = await session.ApplyBatchAdmittedAsync(batch.BatchId, batch.AttemptId,
                new RejectNetworkChange(installed), SettingsApplicationPhase.Live, lease, CancellationToken.None);
            Assert.Equal(SettingsAuthorityStatus.ApplicationFailed, failed.Status);
        }
        long failedRevision = session.Snapshot.EnvelopeRevision;
        Host.Hosting.Data.GenerationProfileRuntime runtime = new(session, configuration, ports.WindowsProxy);
        runtime.BindTakeover(ports.Takeover);

        Assert.True((await runtime.ImportAndApplyProfileAsync(
            "local-a", "A", "proxies: []\nrules: ['MATCH,DIRECT']\n# refreshed\n", CancellationToken.None)).IsApplied);
        Assert.Equal(installed, await ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal("local-a", await runtime.ReadActiveProfileIdAsync("failed-target", CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => runtime.ImportProfileContentAsync(
            "local-a", "Unauthorized", original, false, () => false,
            _ => throw new InvalidOperationException("Inactive import must not execute."), CancellationToken.None));
        Assert.Equal(failedRevision, session.Snapshot.EnvelopeRevision);
        Assert.Equal(SettingsApplicationBatchState.Failed, Assert.Single(session.Snapshot.PendingApplications).State);
    }

    private sealed class RejectNetworkChange(NetworkSettingsConfiguration installed) : ISettingsApplicationParticipant
    {
        public SettingApplicationKind ApplicationKind => SettingApplicationKind.Network;
        public Task ApplyAsync(SettingsApplicationRequest request, MutationAdmissionLease lease, CancellationToken token) =>
            Task.FromException(new InvalidOperationException("Isolated occupied target port."));
        public Task<SettingsApplicationObservation> ProbeAsync(SettingsApplicationRequest request, MutationAdmissionLease lease, CancellationToken token)
        {
            SettingValueChange[] values = request.Values.Keys.Select(key => new SettingValueChange(key,
                SettingsRegistry.Default.Get(key.Value).NormalizeValue(
                    key == SettingsRegistry.Keys.CurrentMode ? (object)installed.Mode : installed.MixedPort).Value!)).ToArray();
            return Task.FromResult(new SettingsApplicationObservation(
                request.Generation, request.Batch.BatchId, request.Batch.AttemptId, values));
        }
    }

    [Fact]
    public async Task ObservedProfileActivation_PreservesTheInstalledModeAndPort()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        var configuration = CreateConfiguration(directory.RootPath);
        const string content = "proxies: []\nrules: ['MATCH,DIRECT']\n";
        await configuration.ImportProfileConfigurationAsync("local-a", "A", content, CancellationToken.None);
        await configuration.ImportProfileConfigurationAsync("local-b", "B", content, CancellationToken.None);
        NetworkSettingsConfiguration installed = new(ClashSharpMode.RuleTakeover, "local-a", false, 18391);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, installed, CancellationToken.None);

        Assert.True((await ports.Takeover.ApplyProfileConfigurationAsync(
            configuration, "local-b", ports.WindowsProxy.ObserveOwnership, CancellationToken.None)).IsApplied);
        var observed = await ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None);

        Assert.Equal(new NetworkSettingsConfiguration(installed.Mode, "local-b", false, installed.MixedPort), observed);
    }

    [Theory]
    [InlineData(ClashSharpMode.Disabled, false)]
    [InlineData(ClashSharpMode.Standby, false)]
    [InlineData(ClashSharpMode.RuleTakeover, false)]
    [InlineData(ClashSharpMode.FullTakeover, false)]
    [InlineData(ClashSharpMode.RuleTakeover, true)]
    public async Task IdenticalActiveRefreshRechecksOwnershipWithoutRestartingOrRewritingTheProxy(ClashSharpMode mode, bool tun)
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        if (tun) { ports.ServiceStatus = new(true, false, "idle") { IsScmRunning = true }; }
        var configuration = CreateConfiguration(directory.RootPath);
        const string original = "proxies: []\nrules: ['MATCH,DIRECT']\n";
        const string id = "subscription-a";
        await configuration.ImportProfileConfigurationAsync(id, "A", original, default);
        var plan = new NetworkSettingsConfiguration(mode, id, tun, 18392);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, plan, default);
        var baseline = configuration.ObserveRuntimeConfigurationIntegrity();
        int writes = ports.Writes;
        int checks = ports.ReadinessCalls;
        int registryWrites = ports.Registry.Writes;
        var result = await ports.Takeover.ImportObservedProfileContentAsync(
            configuration, id, "Renamed", original, null, ports.WindowsProxy.ObserveOwnership, default);
        Assert.True(result.IsApplied && result.WasActive);
        Assert.Equal("Renamed", result.Profile.ProfileName);
        Assert.Equal(baseline, configuration.ObserveRuntimeConfigurationIntegrity());
        Assert.Equal(writes, ports.Writes);
        Assert.Equal(registryWrites, ports.Registry.Writes);
        if (mode != ClashSharpMode.Disabled) { Assert.True(ports.ReadinessCalls >= checks + 2); }

        result = await ports.Takeover.ImportObservedProfileContentAsync(configuration, id, "Renamed",
            "proxies: []\nrules: ['MATCH,REJECT']\n", null, ports.WindowsProxy.ObserveOwnership, default);
        Assert.True(result.IsApplied);
        Assert.True(ports.Writes > writes);
        Assert.Equal(baseline.AppliedGeneration + 1, configuration.ObserveRuntimeConfigurationIntegrity().AppliedGeneration);
    }

    [Theory]
    [InlineData("proxy")]
    [InlineData("core")]
    [InlineData("file")]
    public async Task IdenticalActiveRefreshRejectsDriftDuringTheSecondObservation(string changed)
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        var configuration = CreateConfiguration(directory.RootPath);
        const string original = "proxies: []\nrules: ['MATCH,DIRECT']\n";
        const string id = "subscription-a";
        await configuration.ImportProfileConfigurationAsync(id, "A", original, default);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration,
            new(ClashSharpMode.RuleTakeover, id, false, 18392), default);
        int writes = ports.Writes;
        int probes = 0;
        ports.OnReadiness = () =>
        {
            if (++probes != 2) { return; }
            if (changed == "core") { ports.CoreRunning = false; }
            else if (changed == "proxy") { ports.Proxy = new(true, "external.invalid:8000"); }
            else { File.AppendAllText(configuration.GetState().ConfigPath, "# external change"); }
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ImportObservedProfileContentAsync(
            configuration, id, "A", "# source change only\n" + original, null, ports.WindowsProxy.ObserveOwnership, default));
        Assert.Equal(2, probes);
        Assert.Equal(writes, ports.Writes);
        Assert.Equal(original, await configuration.ReadImportedProfileConfigurationAsync(id, default));
    }

    [Fact]
    public async Task ObservedSourceEdit_RequiresLivePermissionAndFailsClosedForUnknownOwnership()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        var configuration = CreateConfiguration(directory.RootPath);
        const string original = "proxies: []\nrules: ['MATCH,DIRECT']\n";
        await configuration.ImportProfileConfigurationAsync("local-a", "A", original, CancellationToken.None);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(
            configuration, new(ClashSharpMode.RuleTakeover, "local-a", false, 18392), CancellationToken.None);
        int writes = ports.Writes;
        int checks = 0;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ports.Takeover.ImportObservedProfileContentAsync(
            configuration, "local-a", "Changed", "rules: ['MATCH,REJECT']\n",
            () => { ++checks; return false; }, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));

        Assert.Equal(1, checks);
        Assert.Equal(original, await configuration.ReadImportedProfileConfigurationAsync("local-a", CancellationToken.None));
        Assert.Equal(writes, ports.Writes);
        ports.OwnerKnown = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ImportObservedProfileContentAsync(
            configuration, "local-a", "Changed", "rules: ['MATCH,REJECT']\n",
            () => true, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal(original, await configuration.ReadImportedProfileConfigurationAsync("local-a", CancellationToken.None));
    }

    [Fact]
    public async Task NativeStateSnapshot_UsesTheProxyObservationThatWasValidated()
    {
        NativePorts ports = new();
        ports.Proxy = new(true, "other-proxy:8080");
        ports.Journal.Current = null;
        RuntimeConfigurationIntegrityObservation empty = new(true, null, null, null);
        var state = await ports.Takeover.ObserveNetworkStateAsync(() => empty,
            ports.WindowsProxy.ObserveOwnership, CancellationToken.None);
        Assert.Equal(ClashSharpMode.Disabled, state.Mode);
        Assert.True(state.SystemProxyEnabled);
        Assert.False(state.TransparentProxyEnabled);
        Assert.Equal(0, ports.Writes);
    }

    [Fact]
    public async Task NativeStateSnapshot_DoesNotMixAProxyChangeAfterTheLastValidatedRead()
    {
        NativePorts ports = new();
        ports.Journal.Current = null;
        RuntimeConfigurationIntegrityObservation empty = new(true, null, null, null);
        int reads = 0;
        var state = await ports.Takeover.ObserveNetworkStateAsync(() =>
        {
            if (++reads == 2)
            {
                ports.Registry.Current = ports.Registry.Current with { ProxyEnable = new(true, 1) };
            }
            return empty;
        }, ports.WindowsProxy.ObserveOwnership, CancellationToken.None);
        Assert.True(ports.WindowsProxy.GetCurrentState().IsEnabled);
        Assert.False(state.SystemProxyEnabled);
        Assert.Equal(ClashSharpMode.Disabled, state.Mode);
    }

    [Fact]
    public async Task ColdStartup_SavedActiveConfigurationWithReleasedOwnersCanResumeWithoutLegacySettings()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        var configuration = CreateConfiguration(directory.RootPath);
        NetworkSettingsConfiguration target = new(ClashSharpMode.RuleTakeover, "builtin-direct", false, 18381);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, target, CancellationToken.None);
        var before = configuration.ObserveRuntimeConfigurationIntegrity();
        ports.CoreRunning = false;
        ports.Proxy = new(false, string.Empty);
        int writes = ports.Writes;
        Host.Hosting.Settings.NetworkSettingsRuntime reopened = new(configuration, ports.Takeover, ports.WindowsProxy);

        var inactive = await reopened.ReadConfigurationAsync(CancellationToken.None);

        Assert.Equal(ClashSharpMode.Disabled, inactive.Mode);
        Assert.Equal(target.ProfileId, inactive.ProfileId);
        Assert.Equal(target.MixedPort, inactive.MixedPort);
        Assert.Equal(before, configuration.ObserveRuntimeConfigurationIntegrity());
        Assert.Equal(writes, ports.Writes);
        await reopened.ApplyConfigurationAsync(target, CancellationToken.None);
        Assert.Equal(target, await reopened.ReadConfigurationAsync(CancellationToken.None));
        Assert.True(ports.CoreRunning);
    }

    [Theory]
    [InlineData("unknown-core")]
    [InlineData("unknown-service")]
    [InlineData("owned-proxy")]
    [InlineData("owner-returned")]
    public async Task ColdStartup_IncompleteOrChangingReleaseEvidenceNeverClaimsAnInactiveBaseline(string failure)
    {
        NativePorts ports = new();
        RuntimeConfigurationIntegrityObservation integrity = new(true,
            new(ClashSharpMode.RuleTakeover, false, 18382, "builtin-direct"), 7, new string('a', 64));
        if (failure == "unknown-core") { ports.OwnerKnown = false; }
        if (failure == "unknown-service") { ports.ServiceStatus = Host.Model.MihomoServiceStatus.Unknown("unavailable"); }
        if (failure == "owned-proxy") { ports.Proxy = new(true, "127.0.0.1:18382"); }
        if (failure == "owner-returned") { ports.OnServiceRead = count => { if (count == 2) { ports.CoreRunning = true; } }; }

        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
            () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal(0, ports.Writes);
    }

    [Theory]
    [InlineData(ClashSharpMode.RuleTakeover)]
    [InlineData(ClashSharpMode.FullTakeover)]
    [InlineData(ClashSharpMode.Disabled)]
    public async Task ExhaustedServiceRuntime_CanBeReobservedAndExplicitlyRecoveredOrDisabled(ClashSharpMode mode)
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new() { ServiceStatus = new(true, false, "deployed") { IsScmRunning = true } };
        var configuration = CreateConfiguration(directory.RootPath);
        NetworkSettingsConfiguration original = new(ClashSharpMode.RuleTakeover, "builtin-direct", true, 18385);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, original, CancellationToken.None);
        ports.ServiceStatus = ports.ServiceStatus with
        {
            IsRunning = false,
            IsScmRunning = true,
            ProtocolVersion = ClashSharp.ServiceProtocol.MihomoServiceIpcProtocol.CurrentVersion,
            ChildState = ClashSharp.ServiceProtocol.MihomoServiceChildState.Faulted,
            ChildProcessId = null,
            IpcFailureCode = "service.child.restart_exhausted",
        };
        int writes = ports.Writes;
        Host.Hosting.Settings.NetworkSettingsRuntime runtime = new(configuration, ports.Takeover, ports.WindowsProxy);

        NetworkSettingsConfiguration inactive = await runtime.ReadConfigurationAsync(CancellationToken.None);

        Assert.Equal(ClashSharpMode.Disabled, inactive.Mode);
        Assert.Equal(writes, ports.Writes);
        NetworkSettingsConfiguration target = new(mode, original.ProfileId, true, original.MixedPort);
        await runtime.ApplyConfigurationAsync(target, CancellationToken.None);
        Assert.Equal(target, await runtime.ReadConfigurationAsync(CancellationToken.None));
        Assert.Equal(mode != ClashSharpMode.Disabled, ports.ServiceStatus.HasRunningChild);
        Assert.False(ports.CoreRunning);
    }

    [Fact]
    public async Task Restore_UsesTheOriginalConfigurationStoreAfterAnotherDirectoryTakesOver()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService baselineStore = CreateConfiguration(Path.Combine(directory.RootPath, "baseline"));
        Host.Service.CoreConfigurationService candidateStore = CreateConfiguration(Path.Combine(directory.RootPath, "candidate"));
        Host.Hosting.Settings.NetworkSettingsRuntime baseline = new(baselineStore, ports.Takeover, ports.WindowsProxy);
        NetworkSettingsConfiguration original = new(ClashSharpMode.RuleTakeover, "builtin-direct", false, 18371);
        NetworkSettingsConfiguration candidate = new(ClashSharpMode.RuleTakeover, "builtin-direct", false, 18372);
        await baseline.ApplyConfigurationAsync(original, CancellationToken.None);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(candidateStore, candidate, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => baseline.ReadConfigurationAsync(CancellationToken.None));

        await baseline.RestoreConfigurationAsync(original, CancellationToken.None);

        Assert.Equal(original, await baseline.ReadConfigurationAsync(CancellationToken.None));
        Assert.Equal("127.0.0.1:18371", ports.Proxy.ProxyServer);
        Assert.Equal(18371, baselineStore.ObserveRuntimeConfigurationIntegrity().AppliedPlan!.MixedPort);
        Assert.Equal(18372, candidateStore.ObserveRuntimeConfigurationIntegrity().AppliedPlan!.MixedPort);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restore_ReinstallsBaselineWhenTheCandidateIsNotObservableAndVerifiesLostReplies(bool loseReply)
    {
        NetworkSettingsConfiguration target = new(ClashSharpMode.Disabled, "baseline", true, 23456);
        NetworkSettingsConfiguration? observed = null;
        Host.Hosting.Settings.NetworkSettingsRuntime runtime = new(
            _ => observed is null ? Task.FromException<NetworkSettingsConfiguration>(new IOException("another generation owns the core")) : Task.FromResult(observed),
            (configuration, _) =>
            {
                observed = new(configuration.Mode, configuration.ProfileId, configuration.EffectiveTunEnabled, configuration.MixedPort);
                return loseReply ? Task.FromException(new IOException("lost reply")) : Task.CompletedTask;
            });
        await Assert.ThrowsAsync<IOException>(() => runtime.ReadConfigurationAsync(CancellationToken.None));

        await runtime.RestoreConfigurationAsync(target, CancellationToken.None);

        Assert.Equal(target, await runtime.ReadConfigurationAsync(CancellationToken.None));
    }

    [Fact]
    public async Task FailedRestore_RemainsUnresolvedUntilTheExactCapturedTargetIsObserved()
    {
        NetworkSettingsConfiguration target = new(ClashSharpMode.RuleTakeover, "baseline", false, 23456);
        NetworkSettingsConfiguration observed = new(ClashSharpMode.RuleTakeover, "candidate", false, 34567);
        Host.Hosting.Settings.NetworkSettingsRuntime runtime = new(_ => Task.FromResult(observed),
            (_, _) => Task.FromException(new IOException("restore failed")));
        await Assert.ThrowsAsync<AggregateException>(() => runtime.RestoreConfigurationAsync(target, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.ReadConfigurationAsync(CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.RecoverConfigurationAsync(CancellationToken.None));
        observed = target;
        await runtime.RecoverConfigurationAsync(CancellationToken.None);
        Assert.Equal(target, await runtime.ReadConfigurationAsync(CancellationToken.None));
    }

    [Fact]
    public async Task EmptyRuntime_RequiresReleasedOwnershipAndAllowsUnownedProxyWithoutCreatingStorage()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        NetworkSettingsConfiguration observed = await ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None);
        Assert.Equal(new NetworkSettingsConfiguration(ClashSharpMode.Disabled, "builtin-direct", false, 10000), observed);
        Assert.False(Directory.Exists(directory.RootPath));
        Assert.Equal(0, ports.Writes);
        ports.Proxy = new(true, "other-proxy:8080");
        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        ports.Journal.Current = null;
        Assert.Equal(observed, await ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.True(ports.Proxy.IsEnabled);
        Assert.Equal(0, ports.Writes);
    }

    [Fact]
    public async Task ExplicitProfileTransaction_DoesNotReadLegacySettingsAndExposesVerifiedGenerationHash()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        NetworkSettingsConfiguration target = new(ClashSharpMode.RuleTakeover, "builtin-direct", false, 18301);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, target, CancellationToken.None);
        RuntimeConfigurationIntegrityObservation integrity = configuration.ObserveRuntimeConfigurationIntegrity();
        Assert.True(integrity.IsKnown);
        Assert.Equal(1, integrity.AppliedGeneration);
        Assert.NotNull(integrity.AppliedContentHash);
        Assert.Equal(64, integrity.AppliedContentHash.Length);
        NetworkSettingsConfiguration observed = await ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None);
        Assert.Equal(target, observed);
        Assert.Equal(integrity.AppliedGeneration, ports.LastReadinessGeneration);
        Assert.Equal(integrity.AppliedContentHash, ports.LastReadinessHash);
        Assert.True(ports.CoreRunning);
        Assert.Equal(new Host.Model.WindowsProxyState(true, "127.0.0.1:18301"), ports.Proxy);
    }

    [Theory]
    [InlineData(ClashSharpMode.Disabled)]
    [InlineData(ClashSharpMode.Standby)]
    [InlineData(ClashSharpMode.RuleTakeover)]
    public async Task RestoredProfile_ReplacesVerifiedPreviousGenerationAndCanRestoreBaseline(ClashSharpMode mode)
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        Host.Hosting.Settings.NetworkSettingsRuntime runtime = new(configuration, ports.Takeover, ports.WindowsProxy);
        NetworkSettingsConfiguration baseline = new(mode, "builtin-direct", false, 18315);
        await runtime.ApplyConfigurationAsync(baseline, CancellationToken.None);
        string profilePath = configuration.GetProfileConfigurationPath("restored-profile");
        Directory.CreateDirectory(Path.GetDirectoryName(profilePath)!);
        await File.WriteAllTextAsync(profilePath, "proxies: []\nproxy-groups: []\nrules:\n  - MATCH,DIRECT\n");

        NetworkSettingsConfiguration restored = new(mode, "restored-profile", false, 18316);
        await runtime.ApplyConfigurationAsync(restored, CancellationToken.None);
        Assert.Equal(restored, await runtime.ReadConfigurationAsync(CancellationToken.None));
        Assert.Equal("restored-profile", configuration.ObserveRuntimeConfigurationIntegrity().AppliedPlan!.ProfileId);
        Assert.Equal(mode != ClashSharpMode.Disabled, ports.CoreRunning);
        Assert.Equal(mode == ClashSharpMode.RuleTakeover, ports.Proxy.IsEnabled);

        await runtime.ApplyConfigurationAsync(baseline, CancellationToken.None);
        Assert.Equal(baseline, await runtime.ReadConfigurationAsync(CancellationToken.None));
        Assert.Equal("builtin-direct", configuration.ObserveRuntimeConfigurationIntegrity().AppliedPlan!.ProfileId);
    }

    [Fact]
    public async Task ModifiedConfigOrAppliedSnapshot_CannotProvideGenerationEvidence()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration,
            new(ClashSharpMode.Disabled, "builtin-direct", false, 18302), CancellationToken.None);
        string path = Path.Combine(directory.RootPath, "config.yaml");
        string original = await File.ReadAllTextAsync(path);
        await File.AppendAllTextAsync(path, "\n# isolated tamper\n");
        RuntimeConfigurationIntegrityObservation invalid = configuration.ObserveRuntimeConfigurationIntegrity();
        Assert.False(invalid.IsKnown);
        Assert.Null(invalid.AppliedGeneration);
        Assert.Null(invalid.AppliedContentHash);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        await File.WriteAllTextAsync(path, original);
        Assert.True(configuration.ObserveRuntimeConfigurationIntegrity().IsKnown);
        string snapshot = Assert.Single(Directory.GetFiles(Path.Combine(directory.RootPath, "runtime-generations"), "*.yaml"));
        await File.AppendAllTextAsync(snapshot, "\n# isolated snapshot tamper\n");
        Assert.False(configuration.ObserveRuntimeConfigurationIntegrity().IsKnown);
    }

    [Fact]
    public async Task MissingTunService_FailsBeforeConfigurationOrProxyEffects()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        InvalidOperationException failure = await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            ports.Takeover.ApplyNetworkSettingsConfigurationAsync(
                configuration,
                new(ClashSharpMode.RuleTakeover, "builtin-direct", true, 18303),
                CancellationToken.None));
        Assert.Equal("service.provisioning.association_missing", ClashSharp.Diagnostics.RuntimeDiagnosticCode.Extract(failure));
        Assert.False(Directory.Exists(directory.RootPath));
        Assert.Equal(0, ports.Writes);
        Assert.False(ports.CoreRunning);
    }

    [Fact]
    public async Task ProtocolIncompatibleTunHost_RejectsWithStableCodeBeforePromotion()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new()
        {
            ServiceStatus = new(true, false, "protocol mismatch")
            {
                IsScmRunning = true,
                ProtocolVersion = ClashSharp.ServiceProtocol.MihomoServiceIpcProtocol.CurrentVersion - 1,
                IpcFailureCode = Host.Model.RuntimeFailureDiagnostics.ServiceProtocolIncompatible,
            },
        };
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);

        InvalidOperationException failure = await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            ports.Takeover.ApplyNetworkSettingsConfigurationAsync(
                configuration,
                new(ClashSharpMode.RuleTakeover, "builtin-direct", true, 18309),
                CancellationToken.None));

        Assert.Equal(
            Host.Model.RuntimeFailureDiagnostics.ServiceProtocolIncompatible,
            ClashSharp.Diagnostics.RuntimeDiagnosticCode.Extract(failure));
        Assert.False(Directory.Exists(directory.RootPath));
        Assert.Equal(0, ports.Writes);
        Assert.False(ports.CoreRunning);
    }

    [Theory]
    [InlineData(ClashSharpMode.RuleTakeover)]
    [InlineData(ClashSharpMode.FullTakeover)]
    public async Task StoppedTunHost_RejectsBeforePromotionAndStillAllowsDisableAndSystemProxy(ClashSharpMode mode)
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new()
        {
            RequireRunningServiceHost = true,
            ServiceStatus = new(true, false, "idle host")
            {
                IsScmRunning = true,
                ProtocolVersion = ClashSharp.ServiceProtocol.MihomoServiceIpcProtocol.CurrentVersion,
                ServiceSessionId = Guid.NewGuid(),
                ChildState = ClashSharp.ServiceProtocol.MihomoServiceChildState.Stopped,
            },
        };
        var configuration = CreateConfiguration(directory.RootPath);
        Host.Hosting.Settings.NetworkSettingsRuntime runtime = new(configuration, ports.Takeover, ports.WindowsProxy);
        NetworkSettingsConfiguration target = new(mode, "builtin-direct", true, 18386);
        await runtime.ApplyConfigurationAsync(target, CancellationToken.None);
        var before = configuration.ObserveRuntimeConfigurationIntegrity();
        string manifest = await File.ReadAllTextAsync(Path.Combine(directory.RootPath, "config.runtime-state.json"));
        string yaml = await File.ReadAllTextAsync(Path.Combine(directory.RootPath, "config.yaml"));
        ports.ServiceStatus = new(true, false, "host stopped") { IpcFailureCode = "service.unavailable" };
        int writes = ports.Writes;
        Assert.Equal(ClashSharpMode.Disabled, (await runtime.ReadConfigurationAsync(CancellationToken.None)).Mode);

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => runtime.ApplyConfigurationAsync(target, CancellationToken.None));

        Assert.Equal(writes, ports.Writes);
        Assert.Equal(before, configuration.ObserveRuntimeConfigurationIntegrity());
        Assert.Equal(manifest, await File.ReadAllTextAsync(Path.Combine(directory.RootPath, "config.runtime-state.json")));
        Assert.Equal(yaml, await File.ReadAllTextAsync(Path.Combine(directory.RootPath, "config.yaml")));
        Assert.Equal(ClashSharpMode.Disabled, (await runtime.ReadConfigurationAsync(CancellationToken.None)).Mode);
        await runtime.ApplyConfigurationAsync(new(ClashSharpMode.Disabled, target.ProfileId, true, target.MixedPort), CancellationToken.None);
        Assert.False(ports.CoreRunning);
        Assert.False(ports.Proxy.IsEnabled);
        NetworkSettingsConfiguration fallback = new(mode, target.ProfileId, false, target.MixedPort);
        await runtime.ApplyConfigurationAsync(fallback, CancellationToken.None);
        Assert.Equal(fallback, await runtime.ReadConfigurationAsync(CancellationToken.None));
        Assert.True(ports.CoreRunning);
        Assert.True(ports.Proxy.IsEnabled);
        Assert.False(ports.ServiceStatus.IsScmRunning);
    }

    [Theory]
    [InlineData("unknown-service")]
    [InlineData("missing-owner")]
    [InlineData("unknown-app-owner")]
    [InlineData("controller-mismatch")]
    [InlineData("wrong-proxy-port")]
    [InlineData("owner-lost-during-readiness")]
    [InlineData("generation-changed")]
    public async Task IndependentRuntimeMismatch_RefusesAppliedObservation(string failure)
    {
        NativePorts ports = new() { CoreRunning = true, Proxy = new(true, "127.0.0.1:18304") };
        RuntimeConfigurationIntegrityObservation integrity = new(true,
            new(ClashSharpMode.RuleTakeover, false, 18304, "builtin-direct"), 7, new string('a', 64));
        switch (failure)
        {
            case "unknown-service": ports.ServiceStatus = Host.Model.MihomoServiceStatus.Unknown("isolated unknown"); break;
            case "missing-owner": ports.CoreRunning = false; break;
            case "unknown-app-owner": ports.OwnerKnown = false; break;
            case "controller-mismatch": ports.Ready = false; break;
            case "wrong-proxy-port": ports.Proxy = new(true, "127.0.0.1:9999"); break;
            case "owner-lost-during-readiness": ports.OnReadiness = () => ports.CoreRunning = false; break;
            case "generation-changed": ports.OnReadiness = () => integrity = integrity with { AppliedGeneration = 8 }; break;
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
            () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal(0, ports.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ServiceTun_RequiresExactSessionGenerationAndNoAppOwner(bool staleGeneration)
    {
        NativePorts ports = new();
        RuntimeConfigurationIntegrityObservation integrity = new(true,
            new(ClashSharpMode.FullTakeover, true, 18305, "builtin-direct"), 9, new string('b', 64));
        ports.ServiceStatus = new(true, true, "isolated ready")
        {
            ServiceSessionId = Guid.NewGuid(),
            ActiveGeneration = staleGeneration ? 8 : 9,
            ActiveConfigurationHash = integrity.AppliedContentHash,
        };
        if (staleGeneration)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
                () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        }
        else
        {
            NetworkSettingsConfiguration result = await ports.Takeover.ObserveNetworkSettingsAsync(() => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None);
            Assert.True(result.EffectiveTunEnabled);
            ports.CoreRunning = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
                () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        }
        Assert.Equal(0, ports.Writes);
    }

    [Theory]
    [InlineData("bypass")]
    [InlineData("pac")]
    [InlineData("server-kind")]
    [InlineData("journal-missing")]
    [InlineData("journal-pending")]
    [InlineData("journal-invalid")]
    [InlineData("journal-unreadable")]
    public async Task SystemProxyProbe_RejectsTupleOrOwnershipDriftWithoutRegistryWrites(string drift)
    {
        NativePorts ports = new() { CoreRunning = true };
        ports.WindowsProxy.EnableProxy("127.0.0.1:18312");
        RuntimeConfigurationIntegrityObservation integrity = new(true,
            new(ClashSharpMode.RuleTakeover, false, 18312, "builtin-direct"), 11, new string('c', 64));
        Assert.Equal(18312, (await ports.Takeover.ObserveNetworkSettingsAsync(
            () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None)).MixedPort);
        switch (drift)
        {
            case "bypass": ports.Registry.Current = ports.Registry.Current with { ProxyOverride = new(true, "*") }; break;
            case "pac": ports.Registry.Current = ports.Registry.Current with { AutoConfigUrl = new(true, "https://external.example/pac") }; break;
            case "server-kind":
                ports.Registry.Current = ports.Registry.Current with
                { ProxyServer = new(true, "127.0.0.1:18312", Host.Service.WindowsProxyStringKind.ExpandString) }; break;
            case "journal-missing": ports.Journal.Current = null; break;
            case "journal-pending":
                ports.Journal.Current = ports.Journal.Current! with
                { Phase = Host.Service.WindowsProxyMutationPhase.Applying, PendingApplied = ports.Registry.Current }; break;
            case "journal-invalid": ports.Journal.Current = ports.Journal.Current! with { SchemaVersion = 999 }; break;
            case "journal-unreadable": ports.Journal.Failure = new IOException("isolated journal read failure"); break;
        }
        int writes = ports.Registry.Writes;
        Assert.True(ports.Proxy.IsEnabled);
        Assert.Equal("127.0.0.1:18312", ports.Proxy.ProxyServer);
        await Assert.ThrowsAnyAsync<Exception>(() => ports.Takeover.ObserveNetworkSettingsAsync(
            () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal(writes, ports.Registry.Writes);
        Assert.Equal(0, ports.Writes);
    }

    [Theory]
    [InlineData(ClashSharpMode.Disabled, false)]
    [InlineData(ClashSharpMode.Standby, false)]
    [InlineData(ClashSharpMode.FullTakeover, true)]
    public async Task ReleasingOwnedProxy_RestoresAndObservesEnabledThirdPartyBaseline(ClashSharpMode mode, bool tun)
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.WindowsProxyRegistrySnapshot baseline = new(new(true, 1), new(true, "corporate.example:8080"),
            new(true, "intranet.example"), new(true, "https://corporate.example/pac"));
        ports.Registry.Current = baseline;
        ports.ServiceStatus = new(true, false, "isolated installed") { IsScmRunning = true };
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration,
            new(ClashSharpMode.RuleTakeover, "builtin-direct", false, 18313), CancellationToken.None);
        Assert.NotNull(ports.Journal.Current);
        NetworkSettingsConfiguration target = new(mode, "builtin-direct", tun, 18313);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration, target, CancellationToken.None);
        Assert.Equal(baseline, ports.Registry.Current);
        Assert.Null(ports.Journal.Current);
        int writes = ports.Registry.Writes;
        Assert.Equal(target, await ports.Takeover.ObserveNetworkSettingsAsync(
            configuration.ObserveRuntimeConfigurationIntegrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal(writes, ports.Registry.Writes);
        Assert.True(ports.Proxy.IsEnabled);
    }

    [Fact]
    public async Task ServiceSessionChangedDuringReadiness_RejectsEvenWithSameGenerationAndHash()
    {
        NativePorts ports = new();
        RuntimeConfigurationIntegrityObservation integrity = new(true,
            new(ClashSharpMode.FullTakeover, true, 18314, "builtin-direct"), 12, new string('d', 64));
        ports.ServiceStatus = new(true, true, "isolated ready")
        { ServiceSessionId = Guid.NewGuid(), ActiveGeneration = 12, ActiveConfigurationHash = integrity.AppliedContentHash };
        ports.OnReadiness = () => ports.ServiceStatus = ports.ServiceStatus with { ServiceSessionId = Guid.NewGuid() };
        await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ObserveNetworkSettingsAsync(
            () => integrity, ports.WindowsProxy.ObserveOwnership, CancellationToken.None));
        Assert.Equal(0, ports.Writes);
    }

    [Fact]
    public async Task JournalPathOccupiedByDirectory_IsUnknownOwnershipInsteadOfReleased()
    {
        await using DataGenerationTestDirectory directory = new();
        Directory.CreateDirectory(directory.RootPath);
        ProxyRegistry registry = new();
        Host.Service.WindowsProxyService proxy = new(registry,
            new Host.Service.WindowsProxyMutationJournalFileStore(directory.RootPath));
        Assert.Throws<UnauthorizedAccessException>(() => proxy.ObserveOwnership());
        Assert.Equal(0, registry.Writes);
    }

    [Fact]
    public async Task AbsentJournalAndParentDirectory_CanProveNoOwnershipWithoutCreatingStorage()
    {
        await using DataGenerationTestDirectory directory = new();
        ProxyRegistry registry = new();
        Host.Service.WindowsProxyService proxy = new(registry,
            new Host.Service.WindowsProxyMutationJournalFileStore(Path.Combine(directory.RootPath, "journal.json")));
        Assert.True(proxy.ObserveOwnership().HasReleasedOwnership);
        Assert.False(Directory.Exists(directory.RootPath));
        Assert.Equal(0, registry.Writes);
    }

    [Theory]
    [InlineData("validation")]
    [InlineData("activation")]
    [InlineData("readiness")]
    [InlineData("commit")]
    public async Task FatalRuntimeGraph_PreservesOriginalAndDurableDesiredWithoutCompensation(string stage)
    {
        await using DataGenerationTestDirectory directory = new();
        Validator validator = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath, validator);
        FaultRuntime runtime = new();
        await configuration.ApplyRuntimeConfigurationAsync("builtin-direct", ClashSharpMode.Standby, false, 18306, runtime, CancellationToken.None);
        Exception fatal = new OperationCanceledException("isolated fatal wrapper", Activator.CreateInstance<OutOfMemoryException>());
        if (stage == "validation") { validator.Failure = fatal; }
        else { runtime.Failure = fatal; runtime.Stage = stage; }
        int appliedBefore = runtime.Applies;
        Assert.Same(fatal, await Assert.ThrowsAsync<OperationCanceledException>(() => configuration.ApplyRuntimeConfigurationAsync(
            "builtin-direct", ClashSharpMode.Standby, false, 18307, runtime, CancellationToken.None)));
        Assert.Equal(appliedBefore + (stage == "validation" ? 0 : 1), runtime.Applies);
        Assert.Equal(1, runtime.Deactivations);
        Host.Service.RuntimeConfigurationGenerationState retained = await configuration.GetRuntimeGenerationStateAsync(CancellationToken.None);
        Assert.Equal(1, retained.AppliedGeneration);
        Assert.Equal(2, retained.DesiredGeneration);
        Assert.False(configuration.ObserveRuntimeConfigurationIntegrity().IsKnown);
        if (stage == "validation") { Assert.Single(Directory.GetFiles(directory.RootPath, "config.yaml.runtime-staging.*")); }
    }

    [Fact]
    public async Task FatalRollbackGraph_EscapesInsteadOfReturningRecoverableFailure()
    {
        await using DataGenerationTestDirectory directory = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        FaultRuntime runtime = new();
        await configuration.ApplyRuntimeConfigurationAsync("builtin-direct", ClashSharpMode.Standby, false, 18308, runtime, CancellationToken.None);
        Exception fatal = new AggregateException(Activator.CreateInstance<OutOfMemoryException>());
        runtime.Stage = "activation";
        runtime.Failure = new IOException("isolated activation failure");
        runtime.RollbackFailure = fatal;
        Assert.Same(fatal, await Assert.ThrowsAsync<AggregateException>(() => configuration.ApplyRuntimeConfigurationAsync(
            "builtin-direct", ClashSharpMode.Standby, false, 18309, runtime, CancellationToken.None)));
        Assert.Equal(3, runtime.Applies);
        Assert.Equal(1, runtime.Deactivations);
        Assert.False(configuration.ObserveRuntimeConfigurationIntegrity().IsKnown);
    }

    [Fact]
    public async Task FatalControllerGraph_IsNotRetriedByReadinessLoop()
    {
        await using DataGenerationTestDirectory directory = new();
        NativePorts ports = new();
        Host.Service.CoreConfigurationService configuration = CreateConfiguration(directory.RootPath);
        await ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration,
            new(ClashSharpMode.Standby, "builtin-direct", false, 18310), CancellationToken.None);
        Exception fatal = new InvalidOperationException("isolated controller wrapper", Activator.CreateInstance<OutOfMemoryException>());
        int readsBefore = ports.ReadinessCalls;
        ports.ReadinessFailure = fatal;
        Assert.Same(fatal, await Assert.ThrowsAsync<InvalidOperationException>(() => ports.Takeover.ApplyNetworkSettingsConfigurationAsync(configuration,
            new(ClashSharpMode.Standby, "builtin-direct", false, 18311), CancellationToken.None)));
        Assert.Equal(readsBefore + 1, ports.ReadinessCalls);
        Assert.False(configuration.ObserveRuntimeConfigurationIntegrity().IsKnown);
    }

    private static Host.Service.CoreConfigurationService CreateConfiguration(string path, Validator? validator = null, Guid? generationId = null) =>
        new(path, new RejectLegacySettings(), new FixedControllerCredentialProvider(), new EmptyMetrics(), validator ?? new Validator(), key => key,
            dataGenerationId: generationId);

    private sealed class RejectLegacySettings : Host.Service.ICoreConfigurationSettings
    {
        public bool TransparentProxyEnabled => throw new InvalidOperationException("Legacy preferences must not be read.");
        public int MixedPort => throw new InvalidOperationException("Legacy preferences must not be read.");
        public string ActiveProfileId => throw new InvalidOperationException("Legacy preferences must not be read.");
    }
    private sealed class EmptyMetrics : Host.Service.ICoreConfigurationProfileMetrics
    {
        public int CountNodes(string configurationText) => 0;
        public int CountRules(string configurationText) => 0;
    }
    private sealed class Validator : Host.Service.ICoreConfigurationValidator
    {
        public Task ValidateRuntimeAsync(string workingDirectory, string configurationPath, CancellationToken cancellationToken) =>
            ValidateAsync(workingDirectory, configurationPath, cancellationToken);

        public Exception? Failure { get; set; }
        public Task ValidateAsync(string workingDirectory, string configurationPath, CancellationToken cancellationToken) =>
            Failure is null ? Task.CompletedTask : Task.FromException(Failure);
    }

    private sealed class FaultRuntime : Host.Service.ICoreConfigurationRuntime
    {
        public int Applies { get; private set; }
        public int Deactivations { get; private set; }
        public string? Stage { get; set; }
        public Exception? Failure { get; set; }
        public Exception? RollbackFailure { get; set; }
        public Task ApplyAsync(Host.Model.CoreConfigurationState configuration, long generation,
            RuntimeConfigurationActivationPlan plan, CancellationToken cancellationToken)
        {
            ++Applies;
            Exception? failure = generation == 1 && Applies > 1 ? RollbackFailure : Stage == "activation" ? Failure : null;
            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }
        public Task<bool> WaitUntilReadyAsync(long generation, string configurationHash, RuntimeConfigurationActivationPlan plan, CancellationToken cancellationToken) =>
            Stage == "readiness" && Failure is not null ? Task.FromException<bool>(Failure) : Task.FromResult(true);
        public Task CommitAsync(long generation, RuntimeConfigurationActivationPlan plan, CancellationToken cancellationToken) =>
            Stage == "commit" && Failure is not null ? Task.FromException(Failure) : Task.CompletedTask;
        public Task DeactivateAsync(CancellationToken cancellationToken) { ++Deactivations; return Task.CompletedTask; }
    }

    private sealed class NativePorts : Host.Service.INetworkTakeoverCoreConfiguration, Host.Service.INetworkTakeoverCore,
        Host.Service.INetworkTakeoverWindowsProxy, Host.Service.INetworkTakeoverMihomoService,
        Host.Service.INetworkTakeoverProxyRecovery, Host.Service.INetworkTakeoverReadiness
    {
        public Guid? DataGenerationId { get; set; }
        public NativePorts()
        {
            WindowsProxy = new(Registry, Journal);
            Takeover = new(this, this, this, this, this, this, key => key);
        }
        public Host.Service.NetworkTakeoverService Takeover { get; }
        public ProxyRegistry Registry { get; } = new();
        public ProxyJournal Journal { get; } = new();
        public Host.Service.WindowsProxyService WindowsProxy { get; }
        public Host.Model.WindowsProxyState Proxy
        {
            get => WindowsProxy.GetCurrentState();
            set
            {
                Registry.Current = new(new(true, value.IsEnabled ? 1 : 0), new(true, value.ProxyServer ?? string.Empty),
                    new(true, "<local>"), new(false, null, Host.Service.WindowsProxyStringKind.None));
                Journal.Current = value.IsEnabled ? new(Host.Service.WindowsProxyMutationJournal.CurrentSchemaVersion,
                    Registry.Current, Registry.Current) : null;
            }
        }
        public Host.Model.MihomoServiceStatus ServiceStatus { get; set; } = new(false, false, "isolated missing");
        public bool CoreRunning { get; set; }
        public bool OwnerKnown { get; set; } = true;
        public bool Ready { get; set; } = true;
        public bool RequireRunningServiceHost { get; set; }
        public int Writes { get; private set; }
        public Action? OnReadiness { get; set; }
        public long LastReadinessGeneration { get; private set; }
        public string? LastReadinessHash { get; private set; }
        public int ReadinessCalls { get; private set; }
        public Exception? ReadinessFailure { get; set; }
        public Action<int>? OnServiceRead { get; set; }
        private int _serviceReads;
        bool Host.Service.INetworkTakeoverCore.IsRunning => CoreRunning;
        bool Host.Service.INetworkTakeoverCore.IsOwnershipKnown => OwnerKnown;
        public void Restart(Host.Model.CoreConfigurationState configurationState) { ++Writes; CoreRunning = true; }
        public void Stop() { ++Writes; CoreRunning = false; }
        public void DisableProxy() { ++Writes; WindowsProxy.DisableProxy(); }
        public void EnableProxy(string proxyServer) { ++Writes; WindowsProxy.EnableProxy(proxyServer); }
        public string BuildLoopbackProxyServer(int mixedPort) => "127.0.0.1:" + mixedPort.ToString(CultureInfo.InvariantCulture);
        public Task<Host.Model.MihomoServiceStatus> GetStatusAsync(CancellationToken cancellationToken)
        {
            OnServiceRead?.Invoke(++_serviceReads);
            return Task.FromResult(ServiceStatus);
        }
        public Task<Host.Model.MihomoServiceStatus> StopAsync(CancellationToken cancellationToken)
        {
            ++Writes;
            ServiceStatus = new(ServiceStatus.IsInstalled, false, "isolated stopped")
            {
                IsScmRunning = ServiceStatus.IsScmRunning,
                ProtocolVersion = ClashSharp.ServiceProtocol.MihomoServiceIpcProtocol.CurrentVersion,
                ServiceSessionId = ServiceStatus.ServiceSessionId ?? Guid.NewGuid(),
                ChildState = ClashSharp.ServiceProtocol.MihomoServiceChildState.Stopped,
            };
            return Task.FromResult(ServiceStatus);
        }
        public Task<Host.Model.MihomoServiceStatus> RestartAsync(Host.Model.CoreConfigurationState configuration,
            long generation, string configurationHash, CancellationToken cancellationToken)
        {
            Assert.Equal(DataGenerationId, configuration.DataGenerationId);
            return RestartAsync(generation, configurationHash, cancellationToken);
        }
        public Task<Host.Model.MihomoServiceStatus> RestartAsync(long generation, string configurationHash, CancellationToken cancellationToken)
        {
            if (RequireRunningServiceHost && !ServiceStatus.IsScmRunning)
            {
                return Task.FromResult(ServiceStatus with { IpcFailureCode = "service.unavailable" });
            }
            ++Writes;
            ServiceStatus = new(true, true, "isolated running")
            {
                ServiceSessionId = Guid.NewGuid(),
                ActiveGeneration = generation,
                ActiveConfigurationHash = configurationHash,
                ActiveDataGenerationId = DataGenerationId,
            };
            return Task.FromResult(ServiceStatus);
        }
        public Task<bool> MatchesRuntimeConfigurationAsync(RuntimeConfigurationActivationPlan plan, long generation, string configurationHash,
            Host.Model.MihomoServiceStatus observedServiceStatus, CancellationToken cancellationToken)
        {
            ++ReadinessCalls;
            LastReadinessGeneration = generation;
            LastReadinessHash = configurationHash;
            OnReadiness?.Invoke();
            return ReadinessFailure is null ? Task.FromResult(Ready) : Task.FromException<bool>(ReadinessFailure);
        }
        public Task<Host.Service.RuntimeConfigurationTransactionResult> ApplyConfigurationAsync(ClashSharpMode mode, bool transparentProxyEnabled,
            int mixedPort, Host.Service.ICoreConfigurationRuntime runtime, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The explicit settings path must not use legacy configuration selection.");
    }

    private sealed class ProxyRegistry : Host.Service.IWindowsProxyRegistryStore
    {
        public void SetManualProxyEnabled(string expectedServer, bool enabled) =>
            throw new InvalidOperationException("Changing a mode cannot disable an external manual proxy.");

        public Host.Service.WindowsProxyRegistrySnapshot Current { get; set; } = new(new(true, 0),
            new(false, null, Host.Service.WindowsProxyStringKind.None), new(false, null, Host.Service.WindowsProxyStringKind.None),
            new(false, null, Host.Service.WindowsProxyStringKind.None));
        public int Writes { get; private set; }
        public Host.Service.WindowsProxyRegistrySnapshot Read() => Current;
        public void Write(Host.Service.WindowsProxyRegistrySnapshot snapshot) { ++Writes; Current = snapshot; }
    }

    private sealed class ProxyJournal : Host.Service.IWindowsProxyMutationJournalStore
    {
        public Host.Service.WindowsProxyMutationJournal? Current { get; set; }
        public Exception? Failure { get; set; }
        public Host.Service.WindowsProxyMutationJournal? Read() => Failure is null ? Current : throw Failure;
        public void Write(Host.Service.WindowsProxyMutationJournal journal) => Current = journal;
        public void Clear() => Current = null;
    }
}
