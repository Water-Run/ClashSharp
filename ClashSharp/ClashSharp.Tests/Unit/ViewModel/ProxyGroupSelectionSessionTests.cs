using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class ProxiesViewModelTests
{
    [Theory]
    [InlineData("URLTest")]
    [InlineData("Fallback")]
    public async Task OnlyExplicitActionsPinTheCurrentWinnerAndClearThePin(string type)
    {
        FakeProxyRuntimeController runtime = new()
        {
            AppliesSelection = true,
            ProxyGroups = [new("Auto", type, "Node A", ["Node A", "Node B"]) { FixedSelection = string.Empty }],
        };
        var (page, session, _, errors) = await CreateGroupSelectionSessionAsync(runtime);
        var row = Assert.Single(page.ProxyGroups);
        Assert.True(row.CanPin);
        await session.SelectAsync(row, row.CurrentSelection);
        Assert.Null(runtime.LastSelection);
        await session.TogglePinAsync(row);
        Assert.Equal(("Auto", "Node A"), runtime.LastSelection);
        var pinned = Assert.Single(page.ProxyGroups);
        Assert.True(pinned.IsPinned);
        Assert.Equal("Node A", pinned.Model.FixedSelection);
        await session.TogglePinAsync(row);
        Assert.Same(pinned, Assert.Single(page.ProxyGroups));
        await session.TogglePinAsync(pinned);
        Assert.True(Assert.Single(page.ProxyGroups).CanPin);
        Assert.Equal("ProxyNodes.Status.Automatic", page.RuntimeStatusText);
        Assert.Empty(errors.Errors);
    }

    [Fact]
    public async Task PendingPinIsRevokedIfTheRowWasReplacedBeforeDispatch()
    {
        FakeProxyRuntimeController runtime = new()
        {
            ProxyGroups = [new("Auto", "URLTest", "Node A", ["Node A", "Node B"]) { FixedSelection = string.Empty }],
        };
        var (page, session, queue, errors) = await CreateGroupSelectionSessionAsync(runtime);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task busy = queue.RunAsync(token => release.Task.WaitAsync(token));
        var row = Assert.Single(page.ProxyGroups);
        Task pin = session.TogglePinAsync(row);
        try
        {
            await session.TogglePinAsync(row);
            await page.RefreshRuntimeAsync(default);
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(busy, pin).WaitAsync(TestTimeouts.Completion);
        Assert.Null(runtime.LastSelection);
        Assert.Empty(errors.Errors);
    }

    [Theory]
    [InlineData("Node A")]
    [InlineData("DIRECT")]
    public async Task RapidSelection_PreservesTheLastChoiceWhileTheFirstWriteIsOutstanding(string finalChoice)
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> sent = [];
        FakeProxyRuntimeController runtime = new() { AppliesSelection = true };
        runtime.SelectGate = token =>
        {
            sent.Add(runtime.LastSelection!.Value.ProxyName);
            started.TrySetResult();
            return release.Task.WaitAsync(token);
        };
        var (page, session, _, errors) = await CreateGroupSelectionSessionAsync(runtime);
        var row = Assert.Single(page.ProxyGroups);
        await session.SelectAsync(row, "Node A");
        Assert.Empty(sent);
        Task first = session.SelectAsync(row, "Node B");
        Task last;
        try
        {
            await started.Task.WaitAsync(TestTimeouts.Completion);
            last = session.SelectAsync(row, finalChoice);
            Task duplicate = session.SelectAsync(row, finalChoice);
            Assert.True(duplicate.IsCompletedSuccessfully);
            Assert.False(last.IsCompleted);
            Assert.Equal(["Node B"], sent);
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(first, last).WaitAsync(TestTimeouts.Completion);

        var refreshed = Assert.Single(page.ProxyGroups);
        Assert.NotSame(row, refreshed);
        Assert.Equal(finalChoice, refreshed.CurrentSelection);
        await session.SelectAsync(row, "Node B");
        await session.SelectAsync(refreshed, "absent");
        await session.SelectAsync(refreshed, finalChoice);
        Assert.Equal(["Node B", finalChoice], sent);
        Assert.Empty(errors.Errors);
    }

    [Fact]
    public async Task CancelingTheQueue_RevokesPendingChoicesAndAllowsTheSameChoiceOnReturn()
    {
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeProxyRuntimeController runtime = new()
        {
            AppliesSelection = true,
            SelectGate = token => { started.TrySetResult(); return Task.Delay(Timeout.InfiniteTimeSpan, token); },
        };
        var (page, session, queue, errors) = await CreateGroupSelectionSessionAsync(runtime);
        var row = Assert.Single(page.ProxyGroups);
        Task first = session.SelectAsync(row, "Node B");
        await started.Task.WaitAsync(TestTimeouts.Completion);
        Task queued = session.SelectAsync(row, "DIRECT");
        queue.Cancel();
        await Task.WhenAll(first, queued, queue.DrainAsync()).WaitAsync(TestTimeouts.Completion);
        Assert.Equal("Node B", runtime.LastSelection!.Value.ProxyName);
        Assert.Same(row, Assert.Single(page.ProxyGroups));

        runtime.SelectGate = null;
        await session.SelectAsync(row, "DIRECT");
        Assert.Equal("DIRECT", Assert.Single(page.ProxyGroups).CurrentSelection);
        Assert.Empty(errors.Errors);
    }

    [Fact]
    public async Task PendingChoice_DoesNotTurnAnotherGroupsInitialBindingIntoARequest()
    {
        FakeProxyRuntimeController runtime = new()
        {
            AppliesSelection = true,
            ProxyGroups = [new("One", "Selector", "Node A", ["Node A", "Node B"]),
                new("Two", "Selector", "Node A", ["Node A", "Node B"])],
        };
        var (page, session, queue, errors) = await CreateGroupSelectionSessionAsync(runtime);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task busy = queue.RunAsync(token => release.Task.WaitAsync(token));
        Task selection;
        try
        {
            selection = session.SelectAsync(page.ProxyGroups[0], "Node B");
            Assert.True(session.SelectAsync(page.ProxyGroups[1], "Node A").IsCompletedSuccessfully);
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(busy, selection).WaitAsync(TestTimeouts.Completion);
        Assert.Equal(("One", "Node B"), runtime.LastSelection);
        Assert.Equal(["Node B", "Node A"], page.ProxyGroups.Select(row => row.CurrentSelection));
        Assert.Empty(errors.Errors);
    }

    private static async Task<(ProxiesViewModel Page, ProxyGroupSelectionSession Session, PageOperationSession Queue,
        TestApplicationErrorSink Errors)> CreateGroupSelectionSessionAsync(FakeProxyRuntimeController runtime)
    {
        TestApplicationErrorSink errors = new();
        ProxiesViewModel page = new(new FakeProxiesLocalization(), new FakeProxyCatalog(), new FakeProxyLatency(),
            runtime, new FakeProxiesLog(), errors, new ModelDisplayMapper(static text => text));
        await page.RefreshRuntimeAsync(CancellationToken.None);
        PageOperationSession queue = new(errors, "proxies-page-selection");
        return (page, new(page, queue), queue, errors);
    }
}
