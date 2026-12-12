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
