extern alias ClashSharpUi;

using ReparseSafeFile = ClashSharp.Infrastructure.Data.ReparseSafeFile;
using SetAside = ClashSharpUi::ClashSharp.Hosting.Startup.DataGenerationSetAside;

namespace ClashSharp.Tests.Unit.Startup;

/// <summary>Verifies the set-aside acts only on an explicit request, once, and never deletes or half-moves data.</summary>
public sealed class DataGenerationSetAsideTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 2, 30, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "clashsharp-set-aside-" + Guid.NewGuid().ToString("N"));

    public DataGenerationSetAsideTests() => Directory.CreateDirectory(_root);

    private string DataTree => Path.Combine(_root, "Data", "v1");

    private string Request => Path.Combine(_root, SetAside.RequestFileName);

    [Fact]
    public async Task WithoutARequest_NothingMoves()
    {
        Directory.CreateDirectory(DataTree);

        Assert.Null(await SetAside.ApplyAsync(_root, Now, CancellationToken.None));
        Assert.True(Directory.Exists(DataTree));
    }

    [Fact]
    public async Task ARequestWithoutADataTree_IsConsumedAndMovesNothing()
    {
        SetAside.Request(_root);

        Assert.Null(await SetAside.ApplyAsync(_root, Now, CancellationToken.None));
        Assert.False(File.Exists(Request));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"schema\":1}\n")]
    [InlineData("{\"schema\":2,\"directory\":\"stale\"}\n")]
    [InlineData("not-json")]
    public async Task UnboundOrMalformedRequest_NeverMovesData(string text)
    {
        Directory.CreateDirectory(DataTree);
        await File.WriteAllTextAsync(Request, text);
        Assert.Null(await SetAside.ApplyAsync(_root, Now, default));
        Assert.True(Directory.Exists(DataTree));
    }

    [Fact]
    public async Task InvalidOrOversizedBytes_NeverAuthorizeAMove()
    {
        Directory.CreateDirectory(DataTree);
        foreach (byte[] data in new[] { new byte[4096], new byte[] { 0xff, 0xfc } })
        {
            await File.WriteAllBytesAsync(Request, data);
            Assert.Null(await SetAside.ApplyAsync(_root, Now, default));
            Assert.True(Directory.Exists(DataTree));
        }
    }

    [Fact]
    public async Task ReplacedDirectory_CannotInheritApprovalOnEitherSideOfRestart()
    {
        Directory.CreateDirectory(DataTree);
        string? initial = SetAside.Observe(_root);
        SetAside.Request(_root, initial);
        Directory.Move(DataTree, DataTree + "-previous");
        Directory.CreateDirectory(DataTree);
        await File.WriteAllTextAsync(Path.Combine(DataTree, "replacement"), "new");
        Assert.Throws<IOException>(() => SetAside.Request(_root, initial));
        Assert.Null(await SetAside.ApplyAsync(_root, Now, default));
        Assert.True(Directory.Exists(DataTree + "-previous"));
        Assert.False(File.Exists(Request));
        Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(DataTree, "replacement")));
    }

    [Fact]
    public async Task PreCancelledStartup_PreservesTheRequestAndUserData()
    {
        Directory.CreateDirectory(DataTree);
        SetAside.Request(_root);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SetAside.ApplyAsync(_root, Now, new CancellationToken(true)));
        Assert.True(File.Exists(Request));
        Assert.True(Directory.Exists(DataTree));
        Assert.NotNull(await SetAside.ApplyAsync(_root, Now, default));
    }

    [Fact]
    public void HandleRename_RefusesAnUnrelatedDirectoryOrAnExistingDestination()
    {
        Directory.CreateDirectory(DataTree);
        string target = DataTree + "-kept";
        string observed = Assert.IsType<string>(SetAside.Observe(_root));
        Assert.False(ReparseSafeFile.TryRenameConfirmedDirectory(DataTree, target, "different"));
        Assert.Throws<ArgumentException>(() => ReparseSafeFile.TryRenameConfirmedDirectory(DataTree, Path.Combine(_root, "other"), observed));
        Directory.CreateDirectory(target);
        Assert.ThrowsAny<IOException>(() => ReparseSafeFile.TryRenameConfirmedDirectory(DataTree, target, observed));
        Assert.True(Directory.Exists(DataTree));
        Assert.True(Directory.Exists(target));
    }

    [Fact]
    public async Task AnExistingTargetName_GetsAUniqueSuffixInsteadOfMergingTrees()
    {
        Directory.CreateDirectory(DataTree);
        await File.WriteAllTextAsync(Path.Combine(DataTree, "current.txt"), "current");
        string earlier = Path.Combine(_root, "Data", "v1-set-aside-20261213T023000Z");
        Directory.CreateDirectory(earlier);
        SetAside.Request(_root);

        string? kept = await SetAside.ApplyAsync(_root, Now, CancellationToken.None);

        Assert.NotNull(kept);
        Assert.StartsWith(earlier + "-", kept, StringComparison.Ordinal);
        Assert.Equal("current", await File.ReadAllTextAsync(Path.Combine(kept!, "current.txt")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(earlier));
        Assert.False(Directory.Exists(DataTree));
    }

    /// <summary>A tree another process holds stays exactly where it was, and the request is not retried forever.</summary>
    [Fact]
    public async Task AHeldDataTree_StaysInPlaceAndTheRequestIsConsumed()
    {
        Directory.CreateDirectory(DataTree);
        await File.WriteAllTextAsync(Path.Combine(DataTree, "current.txt"), "current");
        SetAside.Request(_root);
        using (Microsoft.Win32.SafeHandles.SafeFileHandle holder = ReparseSafeFile.OpenDirectoryPinned(DataTree))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => SetAside.ApplyAsync(_root, Now, CancellationToken.None));
        }

        Assert.Equal("current", await File.ReadAllTextAsync(Path.Combine(DataTree, "current.txt")));
        Assert.False(File.Exists(Request));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
