using System.Net.Http;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.Model;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

/// <summary>Unit tests for the active connections view model.</summary>
public sealed partial class ConnectionsViewModelTests
{
    [Fact]
    public async Task CountersOnly_PreservesFilteredRowsAndLocalizedCloseTargetsUntilMetadataChanges()
    {
        FakeConnectionClient client = new();
        bool hide = true;
        ConnectionsViewModel model = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink(),
            text => hide ? "masked" : text);
        await model.RefreshConnectionsAsync(default);
        model.SearchText = "masked";
        var list = model.Connections;
        var first = list[0];
        Assert.DoesNotContain("host", first.CloseActionDisplay, StringComparison.Ordinal);
        Assert.Contains("masked", first.CloseActionDisplay, StringComparison.Ordinal);
        List<string?> events = [];
        first.PropertyChanged += (_, e) => events.Add(e.PropertyName);
        ActiveConnection[] updated = [client.Connections[0] with { UploadBytes = 2048 }, client.Connections[1]];
        client.RefreshResults.Enqueue(Task.FromResult<IReadOnlyList<ActiveConnection>>(updated));
        await model.RefreshConnectionsAsync(default);
        Assert.Same(list, model.Connections);
        Assert.Same(first, model.Connections[0]);
        Assert.Equal(2048, first.Connection.UploadBytes);
        Assert.Contains(nameof(ActiveConnectionDisplayRow.UploadDisplay), events);
        Assert.DoesNotContain(nameof(ActiveConnectionDisplayRow.DownloadDisplay), events);
        hide = false;
        await model.RefreshConnectionsAsync(default);
        Assert.Empty(model.Connections);
        model.SearchText = "";
        Assert.NotSame(first, model.Connections[0]);
        Assert.Contains("host", model.Connections[0].CloseActionDisplay, StringComparison.Ordinal);
        var before = model.Connections[0];
        client.RefreshResults.Enqueue(Task.FromResult<IReadOnlyList<ActiveConnection>>(
            [client.Connections[0] with { StartedAt = DateTimeOffset.UnixEpoch.AddSeconds(3) }, client.Connections[1]]));
        await model.RefreshConnectionsAsync(default);
        Assert.NotSame(before, model.Connections[0]);
    }

    [Theory]
    [InlineData("filter", false)]
    [InlineData("filter", true)]
    [InlineData("omitted", false)]
    [InlineData("omitted", true)]
    [InlineData("all", false)]
    [InlineData("reset", true)]
    public async Task CloseAllFromPage_ConfirmsHiddenConnectionsAndNeverCarriesAnApprovalAcrossReset(string scope, bool consent)
    {
        FakeConnectionClient client = new();
        if (scope == "omitted") { client.ExceptionToThrow = new IncompleteConnectionSnapshotException(2049); }
        ConnectionsViewModel model = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        await model.RefreshConnectionsAsync(default);
        client.ExceptionToThrow = null;
        if (scope is "filter" or "reset") { model.SearchText = "not shown"; }
        int prompts = 0;
        await model.RequestCloseAllAsync(async token =>
        {
            prompts++;
            if (scope == "reset")
            {
                model.ResetDataObservation();
                await model.RefreshConnectionsAsync(token);
            }
            return consent;
        }, default);
        Assert.Equal(scope == "all" ? 0 : 1, prompts);
        Assert.Equal(scope == "all" || (scope != "reset" && consent), client.CloseAllCalled);
    }

    [Fact]
    public async Task LateOmittedSnapshotAfterCancellation_PreservesObservedConnections()
    {
        FakeConnectionClient client = new();
        ConnectionsViewModel model = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        await model.RefreshConnectionsAsync(default);
        var retained = model.Connections;
        using CancellationTokenSource lifetime = new();
        TaskCompletionSource<IReadOnlyList<ActiveConnection>> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.RefreshResults.Enqueue(result.Task);
        Task refresh = model.RefreshConnectionsAsync(lifetime.Token);
        lifetime.Cancel();
        result.SetException(new IncompleteConnectionSnapshotException(5000));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
        Assert.Same(retained, model.Connections);
        Assert.False(model.IsRefreshing);
    }

    [Fact]
    public async Task OmittedDetails_KeepCloseAllAvailableAndRecoverAfterClosing()
    {
        FakeConnectionClient client = new() { ExceptionToThrow = new IncompleteConnectionSnapshotException(2049), Connections = [] };
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        await page.RefreshConnectionsAsync(CancellationToken.None);
        Assert.True(page.CanCloseConnections);
        Assert.Empty(page.Connections);
        client.ExceptionToThrow = null;
        await page.CloseAllConnectionsAsync(CancellationToken.None);
        Assert.True(client.CloseAllCalled);
        Assert.False(page.CanCloseConnections);
    }

    [Fact]
    public async Task VerifiedStoppedCore_ShowsOneNormalEmptyExplanationWithoutWarning()
    {
        FakeConnectionClient client = new() { ExceptionToThrow = new HttpRequestException("Controller stopped.") };
        FakeConnectionLog log = new();
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink(),
            networkState: new RuntimeObserver(_ => Task.FromResult(new NetworkStateSnapshot(ClashSharpMode.Disabled, false, false, false, 10000, "stopped"))));

        await page.RefreshConnectionsAsync(CancellationToken.None);

        Assert.Equal("Core stopped", page.EmptyStateText);
        Assert.Equal("Core stopped", page.ConnectionStatusText);
        Assert.True(page.HasEmptyState);
        Assert.False(page.HasStatusSummary);
        Assert.False(page.CanCloseConnections);
        Assert.Empty(log.Entries);
    }

    [Theory]
    [InlineData(ClashSharpMode.Disabled, true, false, false, true)]
    [InlineData(ClashSharpMode.Disabled, false, true, false, true)]
    [InlineData(ClashSharpMode.Disabled, false, false, true, true)]
    [InlineData(ClashSharpMode.Disabled, false, false, false, false)]
    [InlineData(ClashSharpMode.Standby, false, false, false, true)]
    public async Task UnverifiedStoppedState_PreservesControllerFailure(ClashSharpMode mode, bool core, bool proxy, bool tun, bool known)
    {
        FakeConnectionLog log = new();
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), new FakeConnectionClient { ExceptionToThrow = new HttpRequestException() },
            log, new TestApplicationErrorSink(), networkState: new RuntimeObserver(_ => Task.FromResult(new NetworkStateSnapshot(mode, core, proxy, tun, 10000, "ambiguous", known))));
        await page.RefreshConnectionsAsync(CancellationToken.None);
        Assert.Equal("Unavailable", page.EmptyStateText);
        Assert.Single(log.Entries);
    }

    [Fact]
    public async Task RuntimeProbeFailure_DoesNotMisclassifyTheControllerAsNormallyStopped()
    {
        TestApplicationErrorSink errors = new();
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), new FakeConnectionClient { ExceptionToThrow = new HttpRequestException() },
            new FakeConnectionLog(), errors, networkState: new RuntimeObserver(_ => Task.FromException<NetworkStateSnapshot>(new IOException("Probe failed."))));
        await page.RefreshConnectionsAsync(CancellationToken.None);
        Assert.Equal("Unavailable", page.EmptyStateText);
        Assert.Single(errors.Errors);
    }

    [Fact]
    public async Task LateStoppedProbe_CannotReplaceANewerSuccessfulSnapshot()
    {
        TaskCompletionSource<NetworkStateSnapshot> probe = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new() { ExceptionToThrow = new HttpRequestException() };
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink(),
            networkState: new RuntimeObserver(_ => probe.Task));
        Task older = page.RefreshConnectionsAsync(CancellationToken.None);
        client.ExceptionToThrow = null;
        await page.RefreshConnectionsAsync(CancellationToken.None);
        probe.SetResult(new(ClashSharpMode.Disabled, false, false, false, 10000, "old"));
        await older;
        Assert.Equal(2, page.Connections.Count);
        Assert.Equal("2 active", page.ConnectionStatusText);
        Assert.True(page.HasStatusSummary);
    }

    [Fact]
    public async Task StreamFailureAfterNormalShutdown_IsReclassifiedWhenTheRuntimeStarts()
    {
        FakeConnectionClient client = new();
        client.StreamFailures.Enqueue(new IOException("Stopped stream."));
        client.StreamFailures.Enqueue(new IOException("Running controller failure."));
        NetworkStateSnapshot state = new(ClashSharpMode.Disabled, false, false, false, 10000, "stopped");
        FakeConnectionLog log = new();
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink(),
            networkState: new RuntimeObserver(_ => Task.FromResult(state)));
        TaskCompletionSource failed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionsViewModel.ConnectionStatusText) && page.ConnectionStatusText == "Unavailable") { failed.TrySetResult(); }
        };
        using CancellationTokenSource lifetime = new();
        Task watch = page.WatchConnectionsAsync(lifetime.Token);
        try
        {
            Assert.Equal("Core stopped", page.EmptyStateText);
            Assert.Empty(log.Entries);
            state = new(ClashSharpMode.Standby, true, false, false, 10000, "running");
            await failed.Task.WaitAsync(TestTimeouts.Completion);
            Assert.Equal("Unavailable", page.EmptyStateText);
            Assert.Single(log.Entries);
        }
        finally { lifetime.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch); }
    }

    private sealed class RuntimeObserver(Func<CancellationToken, Task<NetworkStateSnapshot>> observe) : INetworkStateObserver
    {
        public Task<NetworkStateSnapshot> ObserveAsync(CancellationToken cancellationToken) => observe(cancellationToken);
    }
    [Theory]
    [InlineData("unknown")]
    [InlineData("")]
    [InlineData(" ")]
    public async Task MissingProcess_IsLocalizedAndSearchableWithoutChangingTheRawConnection(string processName)
    {
        ActiveConnection connection = new("raw-id", processName, "example.com", "MATCH", "", "DIRECT", 10, 20, DateTimeOffset.UnixEpoch);
        FakeConnectionClient client = new() { Connections = [connection] };
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());

        await page.RefreshConnectionsAsync(CancellationToken.None);

        ActiveConnectionDisplayRow row = Assert.Single(page.Connections);
        Assert.Equal("Unknown process", row.ProcessNameDisplay);
        Assert.Equal(connection, row.Connection);
        page.SearchText = "Unknown process";
        Assert.Single(page.Connections);
        await page.CloseConnectionAsync(row.Connection, CancellationToken.None);
        Assert.Equal("raw-id", client.ClosedConnectionId);
        Assert.Equal(processName, connection.ProcessName);
    }

    [Fact]
    public void NamedProcess_StillPassesThroughTheDisplayFilter()
    {
        ActiveConnection connection = new("id", "unknown.exe", "example.com", "MATCH", "", "DIRECT", 0, 0, DateTimeOffset.UnixEpoch);
        ActiveConnectionDisplayRow row = new(connection, text => "safe:" + text, getString: _ => "Unknown process");
        Assert.Equal("safe:unknown.exe", row.ProcessNameDisplay);
        Assert.Equal(connection, row.Connection);
    }

    [Fact]
    public async Task PageDataChange_ConnectionResetDropsThePreviousControllerRows()
    {
        FakeConnectionClient client = new()
        {
            Connections = [new("1", "Browser", "example.test", "rule", "", "Route", 1, 2, DateTimeOffset.UnixEpoch)],
        };
        ConnectionsViewModel page = new(new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        await page.RefreshConnectionsAsync(CancellationToken.None);
        var old = Assert.Single(page.Connections);
        page.ResetDataObservation();
        Assert.Empty(page.Connections);
        await page.RefreshConnectionsAsync(CancellationToken.None);
        Assert.NotSame(old, Assert.Single(page.Connections));
    }

    [Theory]
    [InlineData("browser")]
    [InlineData("EXAMPLE")]
    [InlineData("payload-a")]
    [InlineData("route a")]
    public async Task SearchText_FiltersDisplayedFieldsWithoutRequestingAnotherSnapshot(string query)
    {
        FakeConnectionClient client = new()
        {
            Connections =
            [
                new("1", "Browser", "example.test", "rule", "payload-a", "Route A", 1, 2, DateTimeOffset.UnixEpoch),
                new("2", "curl", "other.test", "direct", "", "DIRECT", 3, 4, DateTimeOffset.UnixEpoch),
            ],
        };
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);

        viewModel.SearchText = query;

        Assert.Equal("1", Assert.Single(viewModel.Connections).Connection.Id);
        Assert.Equal("1 of 2", viewModel.FilterCountText);
        Assert.Equal(1, client.RefreshCount);
        viewModel.SearchText = string.Empty;
        Assert.Equal(2, viewModel.Connections.Count);
        Assert.Equal(1, client.RefreshCount);
    }

    [Fact]
    public async Task SearchText_UsesSanitizedTextAndDoesNotChangeCloseAllScope()
    {
        FakeConnectionClient client = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink(),
            text => text.Replace("host", "visible-destination", StringComparison.Ordinal));
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        viewModel.SearchText = "host";
        Assert.Empty(viewModel.Connections);
        Assert.True(viewModel.CanCloseConnections);
        Assert.Equal("No matches", viewModel.EmptyStateText);

        await viewModel.CloseAllConnectionsAsync(CancellationToken.None);
        Assert.True(client.CloseAllCalled);
        Assert.False(viewModel.IsClosing);
        viewModel.SearchText = "VISIBLE-DESTINATION";
        Assert.Equal(2, viewModel.Connections.Count);
    }

    [Fact]
    public async Task EmptyState_DistinguishesInitialEmptyAndUnavailableSnapshots()
    {
        FakeConnectionClient client = new() { Connections = [] };
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        Assert.Equal("Not refreshed", viewModel.EmptyStateText);
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Assert.Equal("No active connections", viewModel.EmptyStateText);
        Assert.True(viewModel.HasEmptyState);
        Assert.False(viewModel.CanCloseConnections);

        client.ExceptionToThrow = new HttpRequestException("Controller unavailable.");
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Assert.Equal("Unavailable", viewModel.EmptyStateText);
        Assert.False(viewModel.IsRefreshing);
        Assert.True(viewModel.HasEmptyState);
    }

    [Fact]
    public async Task CloseAllConnectionsAsync_DisablesCloseActionsUntilTheOperationCompletes()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new() { CloseAllResult = release.Task };
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Task close = viewModel.CloseAllConnectionsAsync(CancellationToken.None);
        Assert.True(viewModel.IsClosing);
        Assert.False(viewModel.CanCloseConnections);

        release.SetResult();
        await close;
        Assert.False(viewModel.IsClosing);
        Assert.True(viewModel.CanCloseConnections);
    }

    [Fact]
    public async Task RefreshConnectionsAsync_OutOfOrderSuccessKeepsTheNewestSnapshot()
    {
        TaskCompletionSource<IReadOnlyList<ActiveConnection>> stale = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new();
        client.RefreshResults.Enqueue(stale.Task);
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        Task first = viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Assert.True(viewModel.IsRefreshing);
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Assert.True(viewModel.IsRefreshing);

        stale.SetResult([]);
        await first;

        Assert.False(viewModel.IsRefreshing);
        Assert.Equal(client.Connections.Count, viewModel.Connections.Count);
        Assert.Equal("2 active", viewModel.ConnectionStatusText);
    }

    [Fact]
    public async Task RefreshConnectionsAsync_OutOfOrderFailureDoesNotClearOrLogOverNewSuccess()
    {
        TaskCompletionSource<IReadOnlyList<ActiveConnection>> stale = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new();
        FakeConnectionLog log = new();
        client.RefreshResults.Enqueue(stale.Task);
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        Task first = viewModel.RefreshConnectionsAsync(CancellationToken.None);
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);

        stale.SetException(new HttpRequestException("Old request failed."));
        await first;

        Assert.Equal(client.Connections.Count, viewModel.Connections.Count);
        Assert.Equal("2 active", viewModel.ConnectionStatusText);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public async Task RefreshConnectionsAsync_LateResponseCannotReplaceALiveStreamObservation()
    {
        TaskCompletionSource<IReadOnlyList<ActiveConnection>> stale = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new()
        {
            StreamConnections = [new("live", "stream", "host", "rule", "", "proxy", 1, 2, DateTimeOffset.UnixEpoch)],
        };
        client.RefreshResults.Enqueue(stale.Task);
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, new FakeConnectionLog(), new TestApplicationErrorSink());
        using CancellationTokenSource lifetime = new();
        Task first = viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Task stream = viewModel.WatchConnectionsAsync(lifetime.Token);
        try
        {
            stale.SetResult(client.Connections);
            await first;
            Assert.Equal("live", Assert.Single(viewModel.Connections).Connection.Id);
        }
        finally
        {
            lifetime.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream);
        }
    }

    /// <summary>Verifies construction loads labels and initial status text.</summary>
    [Fact]
    public void Constructor_LoadsLabelsAndInitialStatus()
    {
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            new FakeConnectionClient(),
            new FakeConnectionLog(),
            new TestApplicationErrorSink());

        Assert.Equal("Connections", viewModel.PageTitleText);
        Assert.Equal("Description", viewModel.DescriptionText);
        Assert.Equal("Refresh", viewModel.RefreshConnectionsText);
        Assert.Equal("Close all", viewModel.CloseAllConnectionsText);
        Assert.Equal("Close", viewModel.CloseConnectionText);
        Assert.Equal("Not refreshed", viewModel.ConnectionStatusText);
    }

    /// <summary>Verifies refresh success loads rows and updates status.</summary>
    [Fact]
    public async Task RefreshConnectionsAsync_WhenSuccessful_LoadsRows()
    {
        using TestCultureScope culture = TestCultureScope.UsEnglish();
        FakeConnectionClient client = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            new FakeConnectionLog(),
            new TestApplicationErrorSink(),
            text => $"display:{text}");

        await viewModel.RefreshConnectionsAsync(CancellationToken.None);

        Assert.Equal(client.Connections.Count, viewModel.Connections.Count);
        Assert.Equal(client.Connections[0], viewModel.Connections[0].Connection);
        Assert.Equal("display:proc", viewModel.Connections[0].ProcessNameDisplay);
        Assert.Equal("display:host", viewModel.Connections[0].HostDisplay);
        Assert.Equal("display:rule,payload", viewModel.Connections[0].RuleDisplay);
        Assert.Equal("display:proxy", viewModel.Connections[0].ProxyNameDisplay);
        Assert.Equal("10.0 B", viewModel.Connections[0].UploadDisplay);
        Assert.Equal("20.0 B", viewModel.Connections[0].DownloadDisplay);
        Assert.Equal("2 active", viewModel.ConnectionStatusText);
    }

    /// <summary>Verifies refresh failures clear rows and log a warning.</summary>
    [Fact]
    public async Task RefreshConnectionsAsync_WhenFailure_ClearsRowsAndLogs()
    {
        FakeConnectionClient client = new() { ExceptionToThrow = new HttpRequestException("offline") };
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            log,
            new TestApplicationErrorSink());

        await viewModel.RefreshConnectionsAsync(CancellationToken.None);

        Assert.Empty(viewModel.Connections);
        Assert.Equal("Unavailable", viewModel.ConnectionStatusText);
        Assert.Contains(log.Entries, entry => entry.Level == "Warning" && entry.Detail == nameof(HttpRequestException));
    }

    /// <summary>Verifies a canceled stale response cannot overwrite page state after navigation or a newer action.</summary>
    [Fact]
    public async Task RefreshConnectionsAsync_WhenCancellationWins_DoesNotPublishStaleRows()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            new FakeConnectionClient(),
            new FakeConnectionLog(),
            new TestApplicationErrorSink());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => viewModel.RefreshConnectionsAsync(cancellation.Token));

        Assert.Empty(viewModel.Connections);
        Assert.Equal("Not refreshed", viewModel.ConnectionStatusText);
    }

    /// <summary>Verifies live snapshots replace the visible REST snapshot until page cancellation.</summary>
    [Fact]
    public async Task WatchConnectionsAsync_PublishesStreamSnapshotUntilCancelled()
    {
        FakeConnectionClient client = new()
        {
            StreamConnections =
            [
                new("live", "stream", "host", "rule", "", "proxy", 1, 2, DateTimeOffset.UnixEpoch),
            ],
        };
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            new FakeConnectionLog(),
            new TestApplicationErrorSink());
        TaskCompletionSource applied = new(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionsViewModel.Connections)
                && viewModel.Connections.Count == 1
                && viewModel.Connections[0].Connection.Id == "live")
            {
                applied.TrySetResult();
            }
        };
        using CancellationTokenSource cancellation = new();

        Task watch = viewModel.WatchConnectionsAsync(cancellation.Token);
        await applied.Task.WaitAsync(TestTimeouts.Completion);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
        Assert.Equal("1 active", viewModel.ConnectionStatusText);
    }

    /// <summary>Verifies closing one connection calls mihomo and refreshes the visible list.</summary>
    [Fact]
    public async Task CloseConnectionAsync_WhenSuccessful_ClosesConnectionAndRefreshes()
    {
        FakeConnectionClient client = new();
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            log,
            new TestApplicationErrorSink());

        await viewModel.CloseConnectionAsync(client.Connections[0], CancellationToken.None);

        Assert.Equal("1", client.ClosedConnectionId);
        Assert.Equal(1, client.RefreshCount);
        Assert.Equal("Closed", viewModel.ConnectionStatusText);
        Assert.Contains(log.Entries, entry => entry.Level == "Info" && entry.Message == "Closed" && entry.Detail == "1");
    }

    /// <summary>Verifies a failed post-close refresh remains visible instead of being overwritten by success text.</summary>
    [Fact]
    public async Task CloseConnectionAsync_WhenRefreshFails_PreservesUnavailableStatus()
    {
        FakeConnectionClient client = new() { ExceptionToThrow = new HttpRequestException("offline") };
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            log,
            new TestApplicationErrorSink());

        await viewModel.CloseConnectionAsync(client.Connections[0], CancellationToken.None);

        Assert.Equal("1", client.ClosedConnectionId);
        Assert.Equal("Unavailable", viewModel.ConnectionStatusText);
        Assert.DoesNotContain(log.Entries, entry => entry.Message == "Closed");
        Assert.Contains(log.Entries, entry => entry.Level == "Warning" && entry.Detail == nameof(HttpRequestException));
    }

    /// <summary>Verifies closing all connections calls mihomo and refreshes the visible list.</summary>
    [Fact]
    public async Task CloseAllConnectionsAsync_WhenSuccessful_ClosesAllConnectionsAndRefreshes()
    {
        FakeConnectionClient client = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            new FakeConnectionLog(),
            new TestApplicationErrorSink());

        await viewModel.CloseAllConnectionsAsync(CancellationToken.None);

        Assert.True(client.CloseAllCalled);
        Assert.Equal(1, client.RefreshCount);
        Assert.Equal("Closed all", viewModel.ConnectionStatusText);
    }

    /// <summary>Verifies a failed refresh after close-all is not masked by a close-all success status.</summary>
    [Fact]
    public async Task CloseAllConnectionsAsync_WhenRefreshFails_PreservesUnavailableStatus()
    {
        FakeConnectionClient client = new() { ExceptionToThrow = new HttpRequestException("offline") };
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(),
            client,
            new FakeConnectionLog(),
            new TestApplicationErrorSink());

        await viewModel.CloseAllConnectionsAsync(CancellationToken.None);

        Assert.True(client.CloseAllCalled);
        Assert.Equal("Unavailable", viewModel.ConnectionStatusText);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RefreshConnectionsAsync_TransportFailureClearsStaleRowsAndCanRecover(int failureKind)
    {
        FakeConnectionClient client = new();
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        viewModel.SearchText = "HOST";
        client.ExceptionToThrow = CreateTransportFailure(failureKind);

        await viewModel.RefreshConnectionsAsync(CancellationToken.None);

        Assert.Empty(viewModel.Connections);
        Assert.Equal("Unavailable", viewModel.EmptyStateText);
        Assert.False(viewModel.CanCloseConnections);
        Assert.False(viewModel.IsRefreshing);
        Assert.Single(log.Entries);
        client.ExceptionToThrow = null;
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Assert.Equal("HOST", viewModel.SearchText);
        Assert.Equal("2 of 2", viewModel.FilterCountText);
        Assert.True(viewModel.CanCloseConnections);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task WatchConnectionsAsync_RetriesTransportFailuresAndPreservesFilter(int failureKind)
    {
        FakeConnectionClient client = new();
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        viewModel.SearchText = "HOST";
        client.StreamFailures.Enqueue(CreateTransportFailure(failureKind));
        client.StreamFailures.Enqueue(CreateTransportFailure(failureKind));
        TaskCompletionSource recovered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionsViewModel.ConnectionStatusText)
                && viewModel.ConnectionStatusText == "2 active")
            {
                recovered.TrySetResult();
            }
        };
        using CancellationTokenSource lifetime = new();
        Task watch = viewModel.WatchConnectionsAsync(lifetime.Token);
        try
        {
            Assert.Equal("Unavailable", viewModel.ConnectionStatusText);
            Assert.Empty(viewModel.Connections);
            Assert.False(viewModel.CanCloseConnections);
            await recovered.Task.WaitAsync(TestTimeouts.Completion);
            Assert.Equal(3, client.StreamCallCount);
            Assert.True(viewModel.CanCloseConnections);
            Assert.Equal("HOST", viewModel.SearchText);
            Assert.Equal("2 of 2", viewModel.FilterCountText);
            Assert.Equal("Warning", Assert.Single(log.Entries).Level);
        }
        finally
        {
            lifetime.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 4)]
    [InlineData(true, 4)]
    public async Task CloseConnectionsAsync_RequestFailureClearsStaleRowsAndRefreshRecovers(bool closeAll, int failureKind)
    {
        Task failure = Task.FromException(CreateTransportFailure(failureKind));
        FakeConnectionClient client = new() { CloseResult = failure, CloseAllResult = failure };
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        viewModel.SearchText = "HOST";

        await (closeAll
            ? viewModel.CloseAllConnectionsAsync(CancellationToken.None)
            : viewModel.CloseConnectionAsync(client.Connections[0], CancellationToken.None));

        Assert.Equal("Unavailable", viewModel.ConnectionStatusText);
        Assert.Empty(viewModel.Connections);
        Assert.False(viewModel.CanCloseConnections);
        Assert.False(viewModel.IsClosing);
        Assert.Equal("Warning", Assert.Single(log.Entries).Level);
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Assert.Equal("HOST", viewModel.SearchText);
        Assert.Equal("2 of 2", viewModel.FilterCountText);
        Assert.True(viewModel.CanCloseConnections);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseConnectionsAsync_LateFailureCannotReplaceANewerSnapshot(bool closeAll)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new() { CloseResult = completion.Task, CloseAllResult = completion.Task };
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        Task close = closeAll
            ? viewModel.CloseAllConnectionsAsync(CancellationToken.None)
            : viewModel.CloseConnectionAsync(client.Connections[0], CancellationToken.None);
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);

        completion.SetException(new HttpRequestException("Old close request failed."));
        await close;

        Assert.Equal("2 active", viewModel.ConnectionStatusText);
        Assert.Equal(2, viewModel.Connections.Count);
        Assert.True(viewModel.CanCloseConnections);
        Assert.False(viewModel.IsClosing);
        Assert.Equal(nameof(HttpRequestException), Assert.Single(log.Entries).Detail);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseConnectionsAsync_PageCancellationDoesNotPublishAnOutage(bool closeAll)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeConnectionClient client = new() { CloseResult = completion.Task, CloseAllResult = completion.Task };
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        using CancellationTokenSource lifetime = new();
        Task close = closeAll
            ? viewModel.CloseAllConnectionsAsync(lifetime.Token)
            : viewModel.CloseConnectionAsync(client.Connections[0], lifetime.Token);

        lifetime.Cancel();
        completion.SetCanceled(lifetime.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => close);

        Assert.Equal("2 active", viewModel.ConnectionStatusText);
        Assert.Equal(2, viewModel.Connections.Count);
        Assert.False(viewModel.IsClosing);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public async Task WatchConnectionsAsync_RepeatedOutageInvalidatesAManualRefreshWithoutDuplicateWarnings()
    {
        FakeConnectionClient client = new();
        client.StreamFailures.Enqueue(new IOException("First stream failure."));
        client.StreamFailures.Enqueue(new IOException("Stream still unavailable."));
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        using CancellationTokenSource lifetime = new();
        Task watch = viewModel.WatchConnectionsAsync(lifetime.Token);
        try
        {
            Assert.Equal("Unavailable", viewModel.ConnectionStatusText);
            await viewModel.RefreshConnectionsAsync(CancellationToken.None);
            Assert.True(viewModel.CanCloseConnections);
            TaskCompletionSource unavailableAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
            viewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ConnectionsViewModel.ConnectionStatusText)
                    && viewModel.ConnectionStatusText == "Unavailable")
                {
                    unavailableAgain.TrySetResult();
                }
            };

            await unavailableAgain.Task.WaitAsync(TestTimeouts.Completion);

            Assert.Empty(viewModel.Connections);
            Assert.False(viewModel.CanCloseConnections);
            Assert.Equal(nameof(IOException), Assert.Single(log.Entries).Detail);
        }
        finally
        {
            lifetime.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
        }
    }

    [Theory]
    [InlineData("refresh")]
    [InlineData("stream")]
    [InlineData("close")]
    [InlineData("close-all")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "Fault injection verifies that nested process-fatal exceptions are not converted into recoverable UI failures.")]
    public async Task ControllerOperations_DoNotTreatWrappedFatalErrorsAsAnOutage(string operation)
    {
        TimeoutException failure = new("Transport failed.", new OutOfMemoryException());
        FakeConnectionClient client = new()
        {
            CloseResult = operation == "close" ? Task.FromException(failure) : Task.CompletedTask,
            CloseAllResult = operation == "close-all" ? Task.FromException(failure) : Task.CompletedTask,
        };
        FakeConnectionLog log = new();
        ConnectionsViewModel viewModel = new(
            new FakeConnectionsLocalization(), client, log, new TestApplicationErrorSink());
        await viewModel.RefreshConnectionsAsync(CancellationToken.None);
        client.ExceptionToThrow = failure;
        client.StreamFailures.Enqueue(failure);

        Task result = operation switch
        {
            "refresh" => viewModel.RefreshConnectionsAsync(CancellationToken.None),
            "stream" => viewModel.WatchConnectionsAsync(CancellationToken.None),
            "close" => viewModel.CloseConnectionAsync(client.Connections[0], CancellationToken.None),
            "close-all" => viewModel.CloseAllConnectionsAsync(CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        Assert.Same(failure, await Assert.ThrowsAsync<TimeoutException>(() => result));
        Assert.Equal("2 active", viewModel.ConnectionStatusText);
        Assert.False(viewModel.IsClosing);
        Assert.False(viewModel.IsRefreshing);
        Assert.Empty(log.Entries);
    }

    private static Exception CreateTransportFailure(int kind) => kind switch
    {
        0 => new TimeoutException("Service IPC deadline exceeded.", new OperationCanceledException()),
        1 => new IOException("Service pipe disconnected."),
        2 => new WebSocketException("Controller disconnected."),
        3 => new OperationCanceledException("Transport timed out without page cancellation."),
        4 => new HttpRequestException("Controller unavailable."),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Fake localization provider for connection tests.</summary>
    private sealed class FakeConnectionsLocalization : IConnectionsLocalization
    {
        /// <summary>Gets a localized string for a key.</summary>
        /// <param name="key">Localization key. Must not be null.</param>
        /// <returns>Localized test string.</returns>
        public string GetString(string key)
        {
            return key switch
            {
                "Nav.Connections" => "Connections",
                "Page.Connections.Description" => "Description",
                "Command.Refresh" => "Refresh",
                "Command.CloseAll" => "Close all",
                "Command.Close" => "Close",
                "Connections.Status.NotRefreshed" => "Not refreshed",
                "Connections.Status.Active.Format" => "{0} active",
                "Connections.Status.Unavailable" => "Unavailable",
                "Connections.Status.CoreStopped" => "Core stopped",
                "Connections.Status.Closed" => "Closed",
                "Connections.Status.ClosedAll" => "Closed all",
                "Connections.Empty" => "No active connections",
                "Connections.NoMatches" => "No matches",
                "Connections.FilterCount.Format" => "{0} of {1}",
                "Connections.Process.Unknown" => "Unknown process",
                _ => key,
            };
        }
    }

    /// <summary>Fake active connection client for connection tests.</summary>
    private sealed class FakeConnectionClient : IActiveConnectionClient
    {
        /// <summary>Gets fake active connections.</summary>
        /// <value>Configured active connections.</value>
        public IReadOnlyList<ActiveConnection> Connections { get; init; } =
        [
            new("1", "proc", "host", "rule", "payload", "proxy", 10, 20, DateTimeOffset.UnixEpoch),
            new("2", "proc", "host", "rule", "payload", "proxy", 30, 40, DateTimeOffset.UnixEpoch),
        ];

        /// <summary>Gets or sets exception thrown on refresh.</summary>
        /// <value>Exception thrown when non-null.</value>
        public Exception? ExceptionToThrow { get; set; }

        public IReadOnlyList<ActiveConnection>? StreamConnections { get; set; }

        public Queue<Exception> StreamFailures { get; } = new();

        public int StreamCallCount { get; private set; }

        /// <summary>Gets the number of refresh calls.</summary>
        /// <value>Refresh call count.</value>
        public int RefreshCount { get; private set; }

        public Queue<Task<IReadOnlyList<ActiveConnection>>> RefreshResults { get; } = new();

        /// <summary>Gets the last closed connection id.</summary>
        /// <value>Closed connection id, or null when none was closed.</value>
        public string? ClosedConnectionId { get; private set; }

        /// <summary>Gets whether close-all was called.</summary>
        /// <value>True when close-all was called.</value>
        public bool CloseAllCalled { get; private set; }

        public Task CloseAllResult { get; init; } = Task.CompletedTask;

        public Task CloseResult { get; init; } = Task.CompletedTask;

        /// <summary>Gets fake active connections.</summary>
        /// <param name="cancellationToken">Cancellation token observed by the fake.</param>
        /// <returns>Configured active connections.</returns>
        public Task<IReadOnlyList<ActiveConnection>> GetActiveConnectionsAsync(CancellationToken cancellationToken)
        {
            RefreshCount++;
            if (RefreshResults.TryDequeue(out Task<IReadOnlyList<ActiveConnection>>? result))
            {
                return result;
            }

            return ExceptionToThrow is null
                ? Task.FromResult(Connections)
                : Task.FromException<IReadOnlyList<ActiveConnection>>(ExceptionToThrow);
        }

        public async IAsyncEnumerable<IReadOnlyList<ActiveConnection>> StreamActiveConnectionsAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            StreamCallCount++;
            if (StreamFailures.TryDequeue(out Exception? failure))
            {
                throw failure;
            }

            yield return StreamConnections ?? Connections;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        /// <summary>Closes one fake connection.</summary>
        /// <param name="connectionId">Connection id. Must not be null.</param>
        /// <param name="cancellationToken">Cancellation token observed by the fake.</param>
        /// <returns>Completed task.</returns>
        public Task CloseConnectionAsync(string connectionId, CancellationToken cancellationToken)
        {
            ClosedConnectionId = connectionId;
            return CloseResult;
        }

        /// <summary>Closes all fake connections.</summary>
        /// <param name="cancellationToken">Cancellation token observed by the fake.</param>
        /// <returns>Completed task.</returns>
        public Task CloseAllConnectionsAsync(CancellationToken cancellationToken)
        {
            CloseAllCalled = true;
            return CloseAllResult;
        }
    }

    /// <summary>Fake connection log for connection tests.</summary>
    private sealed class FakeConnectionLog : IConnectionLog
    {
        /// <summary>Gets captured log entries.</summary>
        /// <value>Mutable captured log entries.</value>
        public List<LogEntry> Entries { get; } = [];

        /// <summary>Captures one log entry.</summary>
        /// <param name="level">Log level. Must not be null.</param>
        /// <param name="category">Log category. Must not be null.</param>
        /// <param name="message">Log message. Must not be null.</param>
        /// <param name="detail">Optional detail text.</param>
        public void Append(string level, string category, string message, string? detail)
        {
            Entries.Add(new LogEntry(level, category, message, detail));
        }
    }

    /// <summary>Captured log entry.</summary>
    /// <param name="Level">Log level.</param>
    /// <param name="Category">Log category.</param>
    /// <param name="Message">Log message.</param>
    /// <param name="Detail">Optional detail text.</param>
    private sealed record LogEntry(string Level, string Category, string Message, string? Detail);
}
