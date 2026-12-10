using ClashSharp.Presentation.Lifecycle;

namespace ClashSharp.Tests.Unit.Presentation;

public sealed class MasterInfoTileReorderSessionTests
{
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, true)]
    public async Task RejectedOrStaleDropRestoresTheCurrentCommittedLayout(
        bool accepted, bool replacePage, bool replaceData, bool cancel)
    {
        using CancellationTokenSource page = new();
        using CancellationTokenSource nextPage = new();
        Guid generation = Guid.NewGuid();
        MasterInfoTileReorderSession drag = new(["a", "b"], generation, page.Token);
        if (cancel) { page.Cancel(); }
        int restores = 0;
        await drag.CompleteAsync(accepted, replacePage ? nextPage.Token : page.Token,
            () => replaceData ? Guid.NewGuid() : generation, ["b", "a"],
            _ => throw new InvalidOperationException("A stale layout was written."), () => restores++);
        Assert.Equal(1, restores);
    }

    [Fact]
    public async Task ReleaseAfterUnloadRestoresWithoutReadingTheDisposedGeneration()
    {
        using CancellationTokenSource page = new();
        MasterInfoTileReorderSession drag = new(["a", "b"], Guid.NewGuid(), page.Token);
        int restores = 0;
        await drag.CompleteAsync(true, null, () => throw new ObjectDisposedException("generation"), ["b", "a"],
            _ => throw new InvalidOperationException("An unloaded page wrote a layout."), () => restores++);
        Assert.Equal(1, restores);
    }

    [Fact]
    public async Task UnchangedOrderSkipsTheWriteEvenWhenTheOriginalCollectionWasReused()
    {
        string[] original = ["a", "b"];
        MasterInfoTileReorderSession drag = new(original, null, CancellationToken.None);
        Array.Reverse(original);
        await drag.CompleteAsync(true, CancellationToken.None, () => null, ["a", "b"],
            _ => throw new InvalidOperationException("An unchanged layout was written."),
            () => throw new InvalidOperationException("An unchanged layout was restored."));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DropCapturesOrderBeforeQueueingAndRestoresFromStorageAfterTheWrite(bool fail)
    {
        string[] visible = ["b", "a"];
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MasterInfoTileReorderSession drag = new(["a", "b"], null, CancellationToken.None);
        int restores = 0;
        Task completion = drag.CompleteAsync(true, CancellationToken.None, () => null, visible, async requested =>
        {
            await ready.Task;
            Assert.Equal(["b", "a"], requested);
            if (fail) { throw new IOException("Test write failed."); }
        }, () => restores++);
        Array.Reverse(visible);
        Assert.Equal(0, restores);
        ready.SetResult();
        if (fail) { await Assert.ThrowsAsync<IOException>(() => completion); }
        else { await completion; }
        Assert.Equal(1, restores);
    }
}
