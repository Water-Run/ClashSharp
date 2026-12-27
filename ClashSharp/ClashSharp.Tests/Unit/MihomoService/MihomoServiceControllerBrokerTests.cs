using System.Collections.Concurrent;
using System.Net;
using System.Text;
using ClashSharp.MihomoService;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Tests.Unit.MihomoService;

public sealed class MihomoServiceControllerBrokerTests
{
    [Fact]
    public async Task LargeMultilingualLogBatchesStayWithinOneFrameAndCanResume()
    {
        using MihomoServiceTemporaryDirectory directory = new();
        MihomoServiceLogBuffer logs = new(MihomoServiceTestSupport.CreateOptions(directory.Path));
        MihomoRuntimeLogBuffer runtime = new(logs);
        string message = string.Concat(Enumerable.Repeat("节点🌐", 1000));
        for (int index = 0; index < 256; index++)
        {
            logs.Append("service", message);
            runtime.Append("stdout", message);
        }
        var snapshot = runtime.ReadAfter(0, 256);
        Assert.NotEmpty(snapshot.Entries);
        Assert.NotEmpty(runtime.ReadAfter(snapshot.Entries[^1].Sequence, 256).Entries);
        using MemoryStream output = new();
        MihomoServiceIpcResponse response = new()
        {
            RequestId = Guid.NewGuid(),
            ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
            Succeeded = true,
            RuntimeLogSnapshot = snapshot,
        };
        await MihomoServiceIpcFrameCodec.WriteResponseAsync(output, response, default);
        Assert.InRange(output.Length, 1, MihomoServiceIpcProtocol.MaximumFrameBytes + sizeof(int));
        output.SetLength(0);
        await MihomoServiceIpcFrameCodec.WriteResponseAsync(output, response with { RuntimeLogSnapshot = null, Logs = logs.ReadLatest(256) }, default);
        Assert.InRange(output.Length, 1, MihomoServiceIpcProtocol.MaximumFrameBytes + sizeof(int));
    }

    [Fact]
    public async Task ProviderDelay_IsBoundToASingleProviderAndRejectsDotSegments()
    {
        await using MihomoChildSupervisorTestContext context = new([new FakeMihomoChildProcess("delay", 509)]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(75, hash, default)).Succeeded);
        const string path = "/providers/proxies/Work%20VPN/Alpha/healthcheck?timeout=3000&expected=204&url=https%3A%2F%2Fwww.gstatic.com%2Fgenerate_204";
        RecordingTransportFactory transport = new(
            [new Step(HttpMethod.Get, path, new MihomoControllerHttpResponse(HttpStatusCode.OK, "{\"delay\":39}"u8.ToArray()))]);
        MihomoServiceIpcRequest request = BrokerRequest(context.Supervisor.GetSnapshot(), MihomoServiceIpcCommand.ProbeProxyDelay)
            with
        { DelayProxyName = "Alpha", DelayProvider = "Work VPN" };
        Assert.NotNull((request with { DelayProvider = ".." }).Validate());
        Assert.NotNull((request with { Command = MihomoServiceIpcCommand.GetConnections, DelayProxyName = null }).Validate());
        var result = await CreateBroker(context, transport).ExecuteAsync(request, default);
        Assert.True(result.Succeeded);
        Assert.Equal(39, result.Payload?.ProxyDelayMilliseconds);
        Assert.Equal([(HttpMethod.Get, path)], transport.RequestShapes);
    }

    [Theory]
    [InlineData("{\"delay\":28}", true)]
    [InlineData("{\"delay\":0}", false)]
    [InlineData("{\"delay\":-1}", false)]
    [InlineData("{\"delay\":99,\"delay\":20}", false)]
    public async Task ProbeDelay_OnlyPermitsTheFixedHealthTargetAndBoundedProjection(string payload, bool valid)
    {
        await using MihomoChildSupervisorTestContext context = new([new FakeMihomoChildProcess("delay", 510)]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(76, hash, default)).Succeeded);
        const string path = "/proxies/A%20B/delay?timeout=3000&expected=204&url=https%3A%2F%2Fwww.gstatic.com%2Fgenerate_204";
        RecordingTransportFactory transport = new(
            [new Step(HttpMethod.Get, path, new MihomoControllerHttpResponse(HttpStatusCode.OK, Encoding.UTF8.GetBytes(payload)))]);
        MihomoServiceIpcRequest request = BrokerRequest(context.Supervisor.GetSnapshot(), MihomoServiceIpcCommand.ProbeProxyDelay)
            with
        { DelayProxyName = "A B" };
        var result = await CreateBroker(context, transport).ExecuteAsync(request, default);
        Assert.Equal(valid, result.Succeeded);
        Assert.Equal(valid ? 28 : (int?)null, result.Payload?.ProxyDelayMilliseconds);
        Assert.Equal([(HttpMethod.Get, path)], transport.RequestShapes);
    }

    [Theory]
    [InlineData(2048, true)]
    [InlineData(2049, false)]
    [InlineData(25000, false)]
    public async Task LargeConnectionSets_RetainTotalsAndDeclareOmittedDetails(int count, bool complete)
    {
        FakeMihomoChildProcess process = new("broker", 501);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\nmode: rule\n");
        Assert.True((await context.Supervisor.StartAsync(70, hash, CancellationToken.None)).Succeeded);
        string[] chain = ["DIRECT"];
        string json = System.Text.Json.JsonSerializer.Serialize(new
        {
            uploadTotal = 1234,
            downloadTotal = 5678,
            connections = Enumerable.Range(0, count).Select(index => new
            {
                id = "id-" + index,
                metadata = new { host = "example.invalid", process = "client.exe" },
                rule = "MATCH",
                rulePayload = "",
                chains = chain,
                upload = 1,
                download = 2,
                start = "2026-08-04T12:00:00+08:00",
            }),
        });
        RecordingTransportFactory transport = new([Step.Json(HttpMethod.Get, "/connections", json)]);
        MihomoServiceControllerBrokerResult result = await CreateBroker(context, transport).ExecuteAsync(
            BrokerRequest(context.Supervisor.GetSnapshot(), MihomoServiceIpcCommand.GetConnections), CancellationToken.None);

        Assert.True(result.Succeeded);
        MihomoServiceIpcConnectionSnapshot snapshot = result.Payload!.ConnectionSnapshot!;
        Assert.Equal(complete, snapshot.ConnectionsComplete);
        Assert.Equal(count, snapshot.TotalConnectionCount);
        Assert.Equal(complete ? count : 0, snapshot.Connections.Count);
        Assert.Equal(1234, snapshot.UploadTotalBytes);
        Assert.Equal(5678, snapshot.DownloadTotalBytes);
        Assert.Null(snapshot.Validate());
    }

    [Fact]
    public void ConnectionSnapshot_RejectsInvalidOptionalRuntimeDiagnostics()
    {
        Assert.Null(new MihomoServiceIpcConnectionSnapshot().Validate());
        Assert.NotNull(new MihomoServiceIpcConnectionSnapshot { MemoryBytes = -1 }.Validate());
        Assert.NotNull(new MihomoServiceIpcConnectionSnapshot { CoreStartedAt = DateTimeOffset.MinValue }.Validate());
    }

    [Fact]
    public async Task GetConnections_UsesFixedRouteAndReturnsBoundedProjection()
    {
        FakeMihomoChildProcess process = new("broker", 501)
        {
            StartedAt = DateTimeOffset.Parse("2026-09-23T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture),
            MemoryBytes = 52428800,
        };
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\nmode: rule\n");
        Assert.True((await context.Supervisor.StartAsync(
            70,
            hash,
            CancellationToken.None)).Succeeded);
        RecordingTransportFactory transport = new(
        [
            Step.Json(HttpMethod.Get, "/connections", """
                {
                  "uploadTotal": 120,
                  "downloadTotal": 340,
                  "connections": [{
                    "id": "connection-1",
                    "metadata": {
                      "host": "example.invalid\tname",
                      "process": "C:\\Users\\person\\client.exe",
                      "sourceIP": "192.0.2.10"
                    },
                    "rule": "MATCH",
                    "rulePayload": "",
                    "chains": ["Proxy A"],
                    "upload": 12,
                    "download": 34,
                    "start": "2026-08-04T12:00:00+08:00"
                  }]
                }
                """),
        ]);
        MihomoServiceControllerBroker broker = CreateBroker(context, transport);
        MihomoServiceIpcRequest request = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.GetConnections);

        MihomoServiceControllerBrokerResult result = await broker.ExecuteAsync(
            request,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        MihomoServiceIpcConnection connection = Assert.Single(
            result.Payload!.ConnectionSnapshot!.Connections);
        Assert.Equal("connection-1", connection.Id);
        Assert.Equal("client.exe", connection.ProcessName);
        Assert.Equal("example.invalid name", connection.Host);
        Assert.Equal("Proxy A", connection.ProxyName);
        Assert.DoesNotContain("Users", connection.ProcessName, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(connection.Host, char.IsControl);
        Assert.Equal([(HttpMethod.Get, "/connections")], transport.RequestShapes);
        Assert.Null(result.Payload.ConnectionSnapshot.Validate());
        Assert.Equal(120, result.Payload.ConnectionSnapshot.UploadTotalBytes);
        Assert.Equal(340, result.Payload.ConnectionSnapshot.DownloadTotalBytes);
        Assert.Equal(process.StartedAt, result.Payload.ConnectionSnapshot.CoreStartedAt);
        Assert.Equal(52428800, result.Payload.ConnectionSnapshot.MemoryBytes);
        Assert.NotEqual(Guid.Empty, result.Payload.ConnectionSnapshot.TrafficEpoch);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    public async Task NoActiveConnections_RetainsTotalsFromCompletedTraffic(string rows)
    {
        FakeMihomoChildProcess process = new("broker", 501);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\nmode: rule\n");
        Assert.True((await context.Supervisor.StartAsync(70, hash, CancellationToken.None)).Succeeded);
        string json = $$"""{"connections":{{rows}},"uploadTotal":12,"downloadTotal":245760}""";
        RecordingTransportFactory transport = new([
            Step.Json(HttpMethod.Get, "/connections", json),
            Step.Json(HttpMethod.Get, "/connections", json),
        ]);
        MihomoServiceControllerBroker broker = CreateBroker(context, transport);
        MihomoServiceIpcRequest request = BrokerRequest(context.Supervisor.GetSnapshot(), MihomoServiceIpcCommand.GetConnections);

        MihomoServiceControllerBrokerResult first = await broker.ExecuteAsync(request, CancellationToken.None);
        MihomoServiceControllerBrokerResult second = await broker.ExecuteAsync(request, CancellationToken.None);

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        MihomoServiceIpcConnectionSnapshot sample = first.Payload!.ConnectionSnapshot!;
        Assert.Empty(sample.Connections);
        Assert.Equal(245760, sample.DownloadTotalBytes);
        Assert.Equal(sample.TrafficEpoch, second.Payload!.ConnectionSnapshot!.TrafficEpoch);
    }

    [Fact]
    public async Task ProxySnapshotAndSelection_UseOnlyTypedFixedRoutes()
    {
        FakeMihomoChildProcess process = new("broker", 502);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(
            71,
            hash,
            CancellationToken.None)).Succeeded);
        const string proxies = """
            {"proxies":{"Choose Group":{"name":"Choose Group","type":"Selector","now":"Node/One","all":["Node/One","DIRECT"]}}}
            """;
        RecordingTransportFactory snapshotTransport = new(
        [
            Step.Json(HttpMethod.Get, "/proxies", proxies),
            Step.Json(HttpMethod.Get, "/providers/proxies", "{\"providers\":{\"remote\":{\"vehicleType\":\"HTTP\",\"proxies\":[{}]}}}"),
            Step.Json(HttpMethod.Get, "/providers/rules", "{\"providers\":{\"rules\":{\"vehicleType\":\"Inline\",\"behavior\":\"Domain\",\"ruleCount\":3}}}"),
        ]);
        MihomoServiceControllerBroker snapshotBroker = CreateBroker(context, snapshotTransport);

        MihomoServiceControllerBrokerResult snapshot = await snapshotBroker.ExecuteAsync(
            BrokerRequest(
                context.Supervisor.GetSnapshot(),
                MihomoServiceIpcCommand.GetProxyRuntimeSnapshot),
            CancellationToken.None);

        Assert.True(snapshot.Succeeded);
        Assert.Single(snapshot.Payload!.ProxyRuntimeSnapshot!.Groups);
        Assert.Equal(2, snapshot.Payload.ProxyRuntimeSnapshot.Providers.Count);
        Assert.Null(snapshot.Payload.ProxyRuntimeSnapshot.Validate());

        RecordingTransportFactory selectionTransport = new(
        [
            Step.Json(HttpMethod.Get, "/proxies", proxies),
            new Step(
                HttpMethod.Put,
                "/proxies/Choose%20Group",
                new MihomoControllerHttpResponse(HttpStatusCode.NoContent, ReadOnlyMemory<byte>.Empty)),
        ]);
        MihomoServiceControllerBroker selectionBroker = CreateBroker(context, selectionTransport);
        MihomoServiceIpcRequest selection = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.SelectProxy) with
        {
            ProxySelection = new MihomoServiceIpcProxySelection
            {
                GroupName = "Choose Group",
                ProxyName = "Node/One",
            },
        };

        MihomoServiceControllerBrokerResult selected = await selectionBroker.ExecuteAsync(
            selection,
            CancellationToken.None);

        Assert.True(selected.Succeeded);
        RecordedControllerRequest put = Assert.Single(
            selectionTransport.Requests,
            item => item.Method == HttpMethod.Put);
        Assert.Equal("/proxies/Choose%20Group", put.Path);
        Assert.Equal("{\"name\":\"Node/One\"}", Encoding.UTF8.GetString(put.Body.Span));
    }

    [Theory]
    [InlineData("URLTest", true, true)]
    [InlineData("Fallback", true, true)]
    [InlineData("Selector", true, false)]
    [InlineData("URLTest", false, false)]
    [InlineData("LoadBalance", true, false)]
    public async Task OnlyAnObservedAutomaticGroupCanBeUnpinned(string type, bool exposesPin, bool allowed)
    {
        FakeMihomoChildProcess process = new("broker", 502);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(71, hash, default)).Succeeded);
        string pin = exposesPin ? "\"fixed\":\"B\"," : string.Empty;
        string proxies = "{\"proxies\":{\"Auto Group\":{\"type\":\"" + type + "\"," + pin + "\"now\":\"A\",\"all\":[\"A\",\"B\"]}}}";
        List<Step> steps = [Step.Json(HttpMethod.Get, "/proxies", proxies)];
        if (allowed)
        {
            steps.Add(new(HttpMethod.Delete, "/proxies/Auto%20Group",
                new MihomoControllerHttpResponse(HttpStatusCode.NoContent, ReadOnlyMemory<byte>.Empty)));
        }
        RecordingTransportFactory transport = new([.. steps]);
        var request = BrokerRequest(context.Supervisor.GetSnapshot(), MihomoServiceIpcCommand.SelectProxy) with
        {
            ProxySelection = new() { GroupName = "Auto Group", ClearFixed = true },
        };
        Assert.Null(request.Validate());
        Assert.NotNull((request.ProxySelection with { ProxyName = "B" }).Validate());
        var result = await CreateBroker(context, transport).ExecuteAsync(request, default);
        Assert.Equal(allowed, result.Succeeded);
        Assert.Equal(allowed ? 2 : 1, transport.Requests.Count);
        Assert.All(transport.Requests, item => Assert.True(item.Body.IsEmpty));
    }

    [Fact]
    public async Task StaleBindingAndInvalidSelection_PerformNoUnsafeWrite()
    {
        FakeMihomoChildProcess process = new("broker", 503);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(
            72,
            hash,
            CancellationToken.None)).Succeeded);
        RecordingTransportFactory staleTransport = new([]);
        MihomoServiceControllerBroker staleBroker = CreateBroker(context, staleTransport);
        MihomoServiceIpcRequest stale = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.CloseAllConnections) with
        {
            ExpectedRuntime = new MihomoServiceIpcControllerBinding
            {
                ServiceSessionId = context.Supervisor.GetSnapshot().SessionId,
                Generation = 999,
                ConfigurationHash = hash,
            },
        };

        MihomoServiceControllerBrokerResult staleResult = await staleBroker.ExecuteAsync(
            stale,
            CancellationToken.None);

        Assert.False(staleResult.Succeeded);
        Assert.Equal("service.controller.stale_generation", staleResult.ErrorCode);
        Assert.Empty(staleTransport.Requests);

        RecordingTransportFactory selectionTransport = new(
        [
            Step.Json(
                HttpMethod.Get,
                "/proxies",
                "{\"proxies\":{\"group\":{\"type\":\"Selector\",\"now\":\"safe\",\"all\":[\"safe\"]}}}"),
        ]);
        MihomoServiceControllerBroker selectionBroker = CreateBroker(context, selectionTransport);
        MihomoServiceIpcRequest invalidSelection = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.SelectProxy) with
        {
            ProxySelection = new MihomoServiceIpcProxySelection
            {
                GroupName = "group",
                ProxyName = "not-a-member",
            },
        };

        MihomoServiceControllerBrokerResult invalid = await selectionBroker.ExecuteAsync(
            invalidSelection,
            CancellationToken.None);

        Assert.False(invalid.Succeeded);
        Assert.Equal("service.controller.proxy_selection_invalid", invalid.ErrorCode);
        Assert.DoesNotContain(selectionTransport.Requests, item => item.Method == HttpMethod.Put);
    }

    [Theory]
    [InlineData(MihomoServiceIpcProviderKind.Proxy, "/providers/proxies/subscription")]
    [InlineData(MihomoServiceIpcProviderKind.Rule, "/providers/rules/regional%20rules")]
    public async Task UpdateProvider_UsesOnlyTypedProviderNamespace(
        MihomoServiceIpcProviderKind kind,
        string expectedPath)
    {
        FakeMihomoChildProcess process = new("broker", 507);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(
            75,
            hash,
            CancellationToken.None)).Succeeded);
        RecordingTransportFactory transport = new(
        [
            new Step(
                HttpMethod.Put,
                expectedPath,
                new MihomoControllerHttpResponse(HttpStatusCode.NoContent, ReadOnlyMemory<byte>.Empty)),
        ]);
        MihomoServiceControllerBroker broker = CreateBroker(context, transport);
        string name = kind == MihomoServiceIpcProviderKind.Proxy
            ? "subscription"
            : "regional rules";
        MihomoServiceIpcRequest request = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.UpdateProvider) with
        {
            ProviderUpdate = new MihomoServiceIpcProviderUpdate
            {
                Kind = kind,
                Name = name,
            },
        };

        MihomoServiceControllerBrokerResult result = await broker.ExecuteAsync(
            request,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal([(HttpMethod.Put, expectedPath)], transport.RequestShapes);
    }

    [Theory]
    [InlineData(MihomoServiceIpcCommand.UpdateProvider, MihomoServiceIpcProviderKind.Proxy, HttpStatusCode.ServiceUnavailable)]
    [InlineData(MihomoServiceIpcCommand.UpdateProvider, MihomoServiceIpcProviderKind.Rule, HttpStatusCode.BadRequest)]
    [InlineData(MihomoServiceIpcCommand.UpdateProvider, MihomoServiceIpcProviderKind.Rule, HttpStatusCode.InternalServerError)]
    [InlineData(MihomoServiceIpcCommand.GetConnections, MihomoServiceIpcProviderKind.Proxy, HttpStatusCode.ServiceUnavailable)]
    public async Task UpstreamRejection_DistinguishesProviderUpdateFromControllerRead(
        MihomoServiceIpcCommand command,
        MihomoServiceIpcProviderKind kind,
        HttpStatusCode status)
    {
        FakeMihomoChildProcess process = new("broker", 507);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(75, hash, CancellationToken.None)).Succeeded);
        bool update = command == MihomoServiceIpcCommand.UpdateProvider;
        string path = update
            ? kind == MihomoServiceIpcProviderKind.Proxy ? "/providers/proxies/subscription" : "/providers/rules/subscription"
            : "/connections";
        RecordingTransportFactory transport = new(
        [
            new Step(update ? HttpMethod.Put : HttpMethod.Get, path,
                new MihomoControllerHttpResponse(status, Encoding.UTF8.GetBytes("private upstream response"))),
        ]);
        MihomoServiceIpcRequest request = BrokerRequest(context.Supervisor.GetSnapshot(), command) with
        {
            ProviderUpdate = update ? new MihomoServiceIpcProviderUpdate { Kind = kind, Name = "subscription" } : null,
        };

        MihomoServiceControllerBrokerResult result = await CreateBroker(context, transport)
            .ExecuteAsync(request, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(update ? "service.controller.provider_update_failed" : "service.controller.upstream_status", result.ErrorCode);
        Assert.Null(result.Payload);
        Assert.Equal(MihomoServiceChildState.Running, result.Snapshot.ChildState);
        Assert.Equal(75, result.Snapshot.ActiveGeneration);
        Assert.Equal(hash, result.Snapshot.ActiveConfigurationHash);
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task CommandProcessor_ProjectsReadyStateAndOnlyChildRuntimeLogs()
    {
        FakeMihomoChildProcess process = new("broker", 504);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\nmode: global\n");
        Assert.True((await context.Supervisor.StartAsync(
            73,
            hash,
            CancellationToken.None)).Succeeded);
        MihomoControllerAuthority authority = Assert.Single(context.ReadinessProbe.Calls).Authority;
        context.Logs.Append("service", "service-only-log");
        context.RuntimeLogs.Append(
            "stdout",
            $"info runtime\tline secret={authority.Secret} pipe={authority.PipeName}");
        RecordingTransportFactory transport = new([]);
        MihomoServiceControllerBroker broker = CreateBroker(context, transport);
        MihomoServiceCommandProcessor processor = new(
            context.Options,
            context.Supervisor,
            context.Logs,
            broker);
        MihomoServiceIpcRequest probeRequest = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.ProbeEffectiveConfiguration);

        MihomoServiceIpcResponse probe = await processor.ProcessAsync(
            probeRequest,
            CancellationToken.None);
        MihomoServiceIpcRequest logsRequest = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.GetRuntimeLogs) with
        {
            RuntimeLogQuery = new MihomoServiceIpcRuntimeLogQuery
            {
                AfterSequence = 0,
                MaximumEntries = 10,
            },
        };
        MihomoServiceIpcResponse logs = await processor.ProcessAsync(
            logsRequest,
            CancellationToken.None);

        Assert.True(probe.Succeeded);
        Assert.True(probe.EffectiveConfiguration!.ControllerReady);
        Assert.Equal(MihomoServiceIpcRoutingMode.Global, probe.EffectiveConfiguration.Mode);
        Assert.Null(probe.ValidateFor(probeRequest));
        MihomoServiceIpcRuntimeLogEntry runtime = Assert.Single(logs.RuntimeLogSnapshot!.Entries);
        Assert.DoesNotContain("service-only-log", runtime.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(authority.Secret, runtime.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(authority.PipeName, runtime.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(runtime.Message, char.IsControl);
        Assert.Contains("[redacted]", runtime.Message, StringComparison.Ordinal);
        Assert.Null(logs.ValidateFor(logsRequest));
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task BrokerResponse_KeepsGateBoundSnapshotDuringConcurrentStop()
    {
        FakeMihomoChildProcess process = new("broker", 505);
        await using MihomoChildSupervisorTestContext context = new([process]);
        string hash = context.WriteConfiguration("mixed-port: 7890\n");
        Assert.True((await context.Supervisor.StartAsync(
            74,
            hash,
            CancellationToken.None)).Succeeded);
        BlockingDeleteTransportFactory transport = new();
        MihomoServiceCommandProcessor processor = new(
            context.Options,
            context.Supervisor,
            context.Logs,
            CreateBroker(context, transport));
        MihomoServiceIpcRequest request = BrokerRequest(
            context.Supervisor.GetSnapshot(),
            MihomoServiceIpcCommand.CloseAllConnections);

        Task<MihomoServiceIpcResponse> brokerCall = processor.ProcessAsync(
            request,
            CancellationToken.None);
        await transport.Entered.Task.WaitAsync(TestTimeouts.Completion);
        Task<MihomoChildOperationResult> stop = context.Supervisor.StopAsync(
            CancellationToken.None);
        Assert.False(stop.IsCompleted);
        transport.Release.SetResult(null);

        MihomoServiceIpcResponse response = await brokerCall.WaitAsync(TestTimeouts.Completion);
        MihomoChildOperationResult stopped = await stop.WaitAsync(TestTimeouts.Completion);
        Assert.True(response.Succeeded);
        Assert.Equal(MihomoServiceChildState.Running, response.Snapshot!.ChildState);
        Assert.Equal(74, response.Snapshot.ActiveGeneration);
        Assert.Null(response.ValidateFor(request));
        Assert.Equal(MihomoServiceChildState.Stopped, stopped.Snapshot.ChildState);
    }

    private static MihomoServiceControllerBroker CreateBroker(
        MihomoChildSupervisorTestContext context,
        IMihomoControllerTransportFactory transport) =>
        new(context.Supervisor, transport, context.RuntimeLogs, context.Logs);

    private static MihomoServiceIpcRequest BrokerRequest(
        MihomoServiceIpcSnapshot snapshot,
        MihomoServiceIpcCommand command) =>
        new()
        {
            ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
            RequestId = Guid.NewGuid(),
            AuthenticationToken = MihomoServiceTestSupport.Token,
            Command = command,
            ExpectedRuntime = new MihomoServiceIpcControllerBinding
            {
                ServiceSessionId = snapshot.SessionId,
                Generation = snapshot.ActiveGeneration!.Value,
                ConfigurationHash = snapshot.ActiveConfigurationHash!,
            },
        };

    private sealed record Step(
        HttpMethod Method,
        string Path,
        MihomoControllerHttpResponse Response)
    {
        internal static Step Json(HttpMethod method, string path, string json) =>
            new(
                method,
                path,
                new MihomoControllerHttpResponse(
                    HttpStatusCode.OK,
                    Encoding.UTF8.GetBytes(json)));
    }

    private sealed record RecordedControllerRequest(
        HttpMethod Method,
        string Path,
        ReadOnlyMemory<byte> Body);

    private sealed class RecordingTransportFactory : IMihomoControllerTransportFactory
    {
        private readonly ConcurrentQueue<Step> _steps;
        private readonly ConcurrentQueue<RecordedControllerRequest> _requests = new();

        internal RecordingTransportFactory(IEnumerable<Step> steps)
        {
            _steps = new ConcurrentQueue<Step>(steps);
        }

        internal IReadOnlyList<RecordedControllerRequest> Requests => _requests.ToArray();

        internal IReadOnlyList<(HttpMethod Method, string Path)> RequestShapes =>
            _requests.Select(item => (item.Method, item.Path)).ToArray();

        public IMihomoControllerTransport Create(
            MihomoControllerAuthority authority,
            int expectedProcessId) => new RecordingTransport(this);

        private sealed class RecordingTransport : IMihomoControllerTransport
        {
            private readonly RecordingTransportFactory _owner;

            internal RecordingTransport(RecordingTransportFactory owner)
            {
                _owner = owner;
            }

            public Task<MihomoControllerHttpResponse> SendAsync(
                HttpMethod method,
                string relativePath,
                ReadOnlyMemory<byte>? jsonContent,
                int maximumResponseBytes,
                CancellationToken cancellationToken)
            {
                if (!_owner._steps.TryDequeue(out Step? step))
                {
                    throw new InvalidOperationException("No fake controller step remains.");
                }

                Assert.Equal(step.Method, method);
                Assert.Equal(step.Path, relativePath);
                ReadOnlyMemory<byte> body = jsonContent ?? ReadOnlyMemory<byte>.Empty;
                _owner._requests.Enqueue(new RecordedControllerRequest(method, relativePath, body));
                return Task.FromResult(step.Response);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class BlockingDeleteTransportFactory : IMihomoControllerTransportFactory
    {
        internal TaskCompletionSource<object?> Entered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource<object?> Release { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IMihomoControllerTransport Create(
            MihomoControllerAuthority authority,
            int expectedProcessId) => new BlockingTransport(this);

        private sealed class BlockingTransport : IMihomoControllerTransport
        {
            private readonly BlockingDeleteTransportFactory _owner;

            internal BlockingTransport(BlockingDeleteTransportFactory owner)
            {
                _owner = owner;
            }

            public async Task<MihomoControllerHttpResponse> SendAsync(
                HttpMethod method,
                string relativePath,
                ReadOnlyMemory<byte>? jsonContent,
                int maximumResponseBytes,
                CancellationToken cancellationToken)
            {
                Assert.Equal(HttpMethod.Delete, method);
                Assert.Equal("/connections", relativePath);
                _owner.Entered.TrySetResult(null);
                await _owner.Release.Task.WaitAsync(cancellationToken);
                return new MihomoControllerHttpResponse(
                    HttpStatusCode.NoContent,
                    ReadOnlyMemory<byte>.Empty);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
