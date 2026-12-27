using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Tests.Unit.AppServices;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for proxy latency measurement orchestration.</summary>
public sealed class ProxyLatencyServiceTests
{
    [Fact]
    public async Task HealthIsStoredForTheAppliedProfileAndNeverReusedOnADifferentGeneration()
    {
        var observed = new RuntimeConfigurationIntegrityObservation(true, new(ClashSharpMode.Standby, false, 7890, "applied"),
            1, new string('a', 64))
        { DataGenerationId = Guid.NewGuid() };
        var storage = new FakeProxyLatencyStorage();
        var probe = new FakeProxyLatencyProbe { LatencyMilliseconds = 21 };
        int reads = 0;
        var service = new ProxyLatencyService(storage, probe, getProfileId: () => "desired",
            observeRuntime: () => { Interlocked.Increment(ref reads); return observed; });
        var node = CreateNode("Same", "HTTP", "one.example.invalid", 80) with { ConfigurationIdentity = observed.StatisticsIdentity };
        await service.TestNodesAsync([node], default);
        Assert.Equal("applied", storage.Profile);
        Assert.Equal(21, service.ApplyLastMeasurement(node).LatencyMilliseconds);
        Assert.Equal(2, reads);
        observed = observed with { AppliedGeneration = 2 };
        Assert.Null(service.ApplyLastMeasurement(node with { ConfigurationIdentity = observed.StatisticsIdentity }).LatencyMilliseconds);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.TestNodesAsync([node], default));
        Assert.Single(probe.Requests);
        Assert.Single(storage.Entries);
    }

    [Fact]
    public async Task FreshInstallationUsesTheBuiltInIdentityForItsDirectRow()
    {
        var storage = new FakeProxyLatencyStorage();
        var service = new ProxyLatencyService(storage, new FakeProxyLatencyProbe(),
            observeRuntime: static () => RuntimeConfigurationIntegrityObservation.Inactive);
        await service.TestNodesAsync([CreateNode("Direct", "DIRECT", string.Empty, null)], default);
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, storage.Profile);
        Assert.Equal(0, Assert.Single(storage.Entries).LatencyMilliseconds);
    }

    [Fact]
    public async Task GenerationChangeDuringTheBatchDiscardsAllResultsEvenWithTheSameProfile()
    {
        var observed = new RuntimeConfigurationIntegrityObservation(true, new(ClashSharpMode.Standby, false, 7890, "same"),
            1, new string('b', 64))
        { DataGenerationId = Guid.NewGuid() };
        var storage = new FakeProxyLatencyStorage();
        var probe = new FakeProxyLatencyProbe { OnProbe = () => observed = observed with { DataGenerationId = Guid.NewGuid() } };
        var service = new ProxyLatencyService(storage, probe, observeRuntime: () => observed);
        var node = CreateNode("Same", "HTTP", "one.example.invalid", 80) with { ConfigurationIdentity = observed.StatisticsIdentity };
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.TestNodesAsync([node], default));
        Assert.Single(probe.Requests);
        Assert.Empty(storage.Entries);
        Assert.False(service.ApplyLastMeasurement(node).WasLatencyTested);
    }

    [Fact]
    public async Task ANewProviderSnapshotDoesNotInheritLatencyFromAnOlderMemberWithTheSameName()
    {
        var source = new MihomoProviderResource("Office", MihomoProviderKind.Proxy, "HTTP", string.Empty, 1, DateTimeOffset.UnixEpoch)
        { Members = [new("A", "http")] };
        var node = CreateNode("Office", "PROVIDER/HTTP", string.Empty, null);
        var service = new ProxyLatencyService(new FakeProxyLatencyStorage(), new FakeProxyLatencyProbe());
        var first = Assert.Single(ProxyNode.ExpandProviderMembers([node], [source]));
        await service.TestNodesAsync([first], default);
        Assert.True(service.ApplyLastMeasurement(first).WasLatencyTested);
        var next = Assert.Single(ProxyNode.ExpandProviderMembers([node], [source with { UpdatedAt = DateTimeOffset.UnixEpoch.AddMinutes(1) }]));
        Assert.False(service.ApplyLastMeasurement(next).WasLatencyTested);
    }

    [Fact]
    public async Task RuntimeProviderMembersAreScopedAndMeasuredWithoutSendingTheSubscriptionUrl()
    {
        await using LoopbackHttpServer server = new((c, _) => c.Request.Url!.AbsolutePath == "/providers/proxies"
            ? Reply.TextAsync(c, 200, """
                {"providers":{"Office A":{"name":"Office A","vehicleType":"HTTP","proxies":[
                    {"name":"Alpha","type":"Shadowsocks"},{"name":"Beta","type":"Hysteria2"}]}}}
                """, "application/json")
            : Reply.TextAsync(c, 200, "{\"delay\":56}", "application/json"));
        using HttpClient client = new(new HttpClientHandler { UseProxy = false });
        var controller = new MihomoControllerClient(client, new Uri(server.Url()));
        var providers = await controller.GetProxyProvidersAsync(default);
        var group = CreateNode("Office A", "PROVIDER/HTTP", "source.example", null);
        var nodes = ProxyNode.ExpandProviderMembers([group], providers);
        Assert.Equal(["Alpha", "Beta"], nodes.Select(n => n.Name));
        Assert.Equal("HYSTERIA2", nodes[1].Protocol);
        Assert.All(nodes, node => Assert.Equal("Office A", node.ProviderName));
        var service = new ProxyLatencyService(new FakeProxyLatencyStorage(), new FakeProxyLatencyProbe(), controller);
        var progress = new ProxyLatencyProgress();
        var measured = await service.TestNodesAsync(nodes, progress, default);
        Assert.All(measured, node => Assert.Equal(56, node.LatencyMilliseconds));
        Assert.Equal((2, 2), (progress.Completed, progress.Total));
        Assert.Equal(3, server.Requests.Count);
        Assert.All(server.Requests.Skip(1), request =>
        {
            Assert.StartsWith("/providers/proxies/Office%20A/", request.PathAndQuery, StringComparison.Ordinal);
            Assert.Contains("/healthcheck?", request.PathAndQuery, StringComparison.Ordinal);
            Assert.DoesNotContain("source.example", request.PathAndQuery, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task DashboardMeasuresLiveProviderMembersAndCountsTimeoutsWithoutProbingTheSubscriptionHost()
    {
        await using LoopbackHttpServer server = new((c, _) => c.Request.Url!.AbsolutePath switch
        {
            "/providers/proxies" => Reply.TextAsync(c, 200, """
                {"providers":{"Source":{"name":"Source","vehicleType":"Inline","proxies":[
                    {"name":"Alpha","type":"Shadowsocks"},{"name":"Beta","type":"Hysteria2"}]}}}
                """, "application/json"),
            "/providers/proxies/Source/Alpha/healthcheck" => Reply.TextAsync(c, 200, "{\"delay\":18}", "application/json"),
            _ => Reply.TextAsync(c, 504, ""),
        });
        using HttpClient client = new(new HttpClientHandler { UseProxy = false });
        var progress = new ProxyLatencyProgress();
        var probe = new FakeProxyLatencyProbe();
        var controller = new MihomoControllerClient(client, new Uri(server.Url()));
        var service = new ProxyLatencyService(new FakeProxyLatencyStorage(), probe, controller);
        var measured = await service.TestNodesAsync([CreateNode("Source", "PROVIDER/HTTP", "private.example", null)], progress, default);
        Assert.Equal(["Alpha", "Beta"], measured.Select(node => node.Name));
        Assert.Equal(18, measured[0].LatencyMilliseconds);
        Assert.Null(measured[1].LatencyMilliseconds);
        Assert.Equal((2, 2), (progress.Completed, progress.Total));
        Assert.Empty(probe.Requests);
        Assert.Equal(3, server.Requests.Count);
        Assert.DoesNotContain(server.Requests, x => x.PathAndQuery.Contains("private.example", StringComparison.Ordinal));
        Assert.All(measured, node => Assert.True(service.ApplyLastMeasurement(node).WasLatencyTested));
    }

    [Fact]
    public async Task InactiveCore_ProbesSharedGatewayOnceButPreservesEveryRow()
    {
        var storage = new FakeProxyLatencyStorage();
        var probe = new FakeProxyLatencyProbe { LatencyMilliseconds = 5 };
        string profile = "first";
        var service = new ProxyLatencyService(storage, probe, getProfileId: () => profile);
        ProxyNode[] nodes = [.. Enumerable.Range(0, 166).Select(i => CreateNode($"Route {i}", "SOCKS5", "10.1.2.3", 8888))];
        var progress = new ProxyLatencyProgress();
        var measured = await service.TestNodesAsync(nodes, progress, default);
        Assert.Equal((166, 166), (progress.Completed, progress.Total));
        Assert.Single(probe.Requests);
        Assert.Equal(nodes.Select(n => n.Name), measured.Select(n => n.Name));
        Assert.Equal(166, storage.Entries.Count);
        Assert.True(service.ApplyLastMeasurement(nodes[0]).WasLatencyTested);
        profile = "second";
        Assert.False(service.ApplyLastMeasurement(nodes[0]).WasLatencyTested);
    }

    [Fact]
    public async Task ActiveCore_ProbesDistinctNodesWithoutMutatingPinsOrUsingTcp()
    {
        await using LoopbackHttpServer server = new((c, _) => Reply.TextAsync(c, 200, "{\"delay\":32}", "application/json"));
        using HttpClient client = new(new HttpClientHandler { UseProxy = false });
        var probe = new FakeProxyLatencyProbe();
        var service = new ProxyLatencyService(new FakeProxyLatencyStorage(), probe,
            new MihomoControllerClient(client, new Uri(server.Url())));
        var measured = await service.TestNodesAsync(
            [CreateNode("A", "HYSTERIA2", "10.1.2.3", 443), CreateNode("B", "HYSTERIA2", "10.1.2.3", 443)], default);
        Assert.Empty(probe.Requests);
        Assert.Equal(2, server.Requests.Count);
        Assert.All(server.Requests, req =>
        {
            Assert.Equal("GET", req.Method);
            Assert.StartsWith("/proxies/", req.PathAndQuery, StringComparison.Ordinal);
            Assert.Contains("/delay?", req.PathAndQuery, StringComparison.Ordinal);
        });
        Assert.All(measured, row =>
        {
            Assert.True(row.IsRouteLatency);
            Assert.Equal(32, row.LatencyMilliseconds);
        });
    }

    /// <summary>Verifies DIRECT nodes are treated as zero-latency and do not require a TCP probe.</summary>
    [Fact]
    public async Task TestNodesAsync_WhenDirectNode_RecordsZeroLatencyWithoutProbe()
    {
        FakeProxyLatencyStorage storage = new();
        FakeProxyLatencyProbe probe = new();
        ProxyLatencyService service = new(storage, probe);
        ProxyNode node = CreateNode("Direct", "DIRECT", string.Empty, null);

        ProxyNode result = Assert.Single(await service.TestNodesAsync([node], CancellationToken.None));

        Assert.Equal(0, result.LatencyMilliseconds);
        Assert.Empty(probe.Requests);
        ProxyLatencyStorageEntry entry = Assert.Single(storage.Entries);
        Assert.Equal("Direct", entry.Name);
        Assert.Equal("CN", entry.RegionCode);
        Assert.Equal(0, entry.LatencyMilliseconds);
    }

    /// <summary>Verifies endpoint nodes are measured through the injected probe and recorded in storage.</summary>
    [Fact]
    public async Task TestNodesAsync_WhenEndpointNode_UsesProbeAndStoresLatency()
    {
        FakeProxyLatencyStorage storage = new();
        FakeProxyLatencyProbe probe = new()
        {
            LatencyMilliseconds = 42,
        };
        ProxyLatencyService service = new(storage, probe);
        ProxyNode node = CreateNode("HK", "SS", "hk.example.invalid", 443);

        ProxyNode result = Assert.Single(await service.TestNodesAsync([node], CancellationToken.None));

        Assert.Equal(42, result.LatencyMilliseconds);
        ProxyLatencyProbeRequest request = Assert.Single(probe.Requests);
        Assert.Equal("hk.example.invalid", request.Host);
        Assert.Equal(443, request.Port);
        Assert.Equal(TimeSpan.FromSeconds(3), request.Timeout);
        ProxyLatencyStorageEntry entry = Assert.Single(storage.Entries);
        Assert.Equal("HK", entry.Name);
        Assert.Equal("CN", entry.RegionCode);
        Assert.Equal(42, entry.LatencyMilliseconds);
    }

    /// <summary>Verifies nodes without an endpoint are recorded as unmeasurable without probing.</summary>
    [Fact]
    public async Task TestNodesAsync_WhenEndpointMissing_RecordsNullLatencyWithoutProbe()
    {
        FakeProxyLatencyStorage storage = new();
        FakeProxyLatencyProbe probe = new();
        ProxyLatencyService service = new(storage, probe);
        ProxyNode node = CreateNode("Provider", "PROVIDER/HTTP", string.Empty, null);

        ProxyNode result = Assert.Single(await service.TestNodesAsync([node], CancellationToken.None));

        Assert.Null(result.LatencyMilliseconds);
        Assert.Empty(probe.Requests);
        Assert.Null(Assert.Single(storage.Entries).LatencyMilliseconds);
    }

    [Fact]
    public async Task UnexpandedProvider_NeverProbesItsUrlPortOrTakesAnotherNodesTcpResult()
    {
        FakeProxyLatencyProbe probe = new() { LatencyMilliseconds = 28 };
        ProxyLatencyService service = new(new FakeProxyLatencyStorage(), probe);
        var placeholder = CreateNode("Office", "PROVIDER/HTTP", "host.invalid", 443);
        var node = CreateNode("Exit", "SS", "host.invalid", 443);
        var rows = await service.TestNodesAsync([placeholder, node], default);
        Assert.Null(rows[0].LatencyMilliseconds);
        Assert.Equal(28, rows[1].LatencyMilliseconds);
        Assert.Single(probe.Requests);
        await service.TestNodesAsync([placeholder], default);
        Assert.Single(probe.Requests);
    }

    [Fact]
    public async Task CompletedBatch_SurvivesCatalogRefreshWithoutReusingAnotherEndpoint()
    {
        ProxyLatencyService service = new(new FakeProxyLatencyStorage(), new FakeProxyLatencyProbe { LatencyMilliseconds = 42 });
        ProxyNode node = CreateNode("Shared name", "HTTP", "one.example.invalid", 443);
        await service.TestNodesAsync([node], CancellationToken.None);

        ProxyNodeCatalogService catalog = new(new CatalogNodes(node), code => new(code, code, code), service.ApplyLastMeasurement);
        ProxyNode refreshed = Assert.Single(catalog.GetNodes());
        Assert.Equal(42, refreshed.LatencyMilliseconds);
        Assert.True(refreshed.WasLatencyTested);
        foreach (ProxyNode changed in new[]
        {
            node with { ServerHost = "two.example.invalid" },
            node with { ServerPort = 8443 },
            node with { Protocol = "SOCKS5" },
            node with { Name = "Other" },
        })
        {
            Assert.False(service.ApplyLastMeasurement(changed).WasLatencyTested);
            Assert.Null(service.ApplyLastMeasurement(changed).LatencyMilliseconds);
        }
    }

    [Fact]
    public async Task CompletedFailure_IsRetainedAndDistinguishedFromUntested()
    {
        ProxyLatencyService service = new(new FakeProxyLatencyStorage(), new FakeProxyLatencyProbe());
        ProxyNode node = CreateNode("Failed", "HTTP", "one.example.invalid", 443);
        await service.TestNodesAsync([node], CancellationToken.None);
        Assert.True(service.ApplyLastMeasurement(node).WasLatencyTested);
        Assert.Null(service.ApplyLastMeasurement(node).LatencyMilliseconds);
    }

    [Fact]
    public async Task CancellationDuringProbe_DoesNotPersistOrPublishAFailedMeasurement()
    {
        using CancellationTokenSource cancellation = new();
        FakeProxyLatencyStorage storage = new();
        FakeProxyLatencyProbe probe = new() { LatencyMilliseconds = 42 };
        ProxyLatencyService service = new(storage, probe);
        ProxyNode node = CreateNode("Existing", "HTTP", "one.example.invalid", 443);
        await service.TestNodesAsync([node], CancellationToken.None);
        probe.OnProbe = cancellation.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.TestNodesAsync([node], cancellation.Token));
        Assert.Single(storage.Entries);
        Assert.Equal(42, service.ApplyLastMeasurement(node).LatencyMilliseconds);
    }

    private sealed class CatalogNodes(ProxyNode node) : IProxyNodeCatalogProfileNodes
    {
        public IReadOnlyList<ProxyNode> ParseActiveProfileNodes() => [node];
    }

    private static ProxyNode CreateNode(string name, string protocol, string host, int? port)
    {
        return new ProxyNode(name, protocol, new RegionMetadata("CN", "China", "cn.png"), null, host, port);
    }

    private sealed class FakeProxyLatencyStorage : IProxyLatencyStorage
    {
        public List<ProxyLatencyStorageEntry> Entries { get; } = [];
        public string? Profile { get; private set; }

        public void StoreNodeHealth(string profileId, IReadOnlyList<ProxyNode> nodes, CancellationToken cancellationToken)
        {
            Profile = profileId;
            Entries.AddRange(nodes.Select(node => new ProxyLatencyStorageEntry(node.Name, node.Region.RegionCode, node.LatencyMilliseconds)));
        }
    }

    private sealed class FakeProxyLatencyProbe : IProxyLatencyProbe
    {
        public Action? OnProbe { get; set; }
        public int? LatencyMilliseconds { get; init; }

        public List<ProxyLatencyProbeRequest> Requests { get; } = [];

        public Task<int?> ProbeAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Requests.Add(new ProxyLatencyProbeRequest(host, port, timeout));
            OnProbe?.Invoke();
            return Task.FromResult(LatencyMilliseconds);
        }
    }

    private readonly record struct ProxyLatencyStorageEntry(string Name, string RegionCode, int? LatencyMilliseconds);

    private readonly record struct ProxyLatencyProbeRequest(string Host, int Port, TimeSpan Timeout);
}
