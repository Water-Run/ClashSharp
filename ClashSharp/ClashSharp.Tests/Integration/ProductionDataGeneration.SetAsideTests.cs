extern alias ClashSharpUi;

using ClashSharp.ApplicationModel.Data;
using SetAside = ClashSharpUi::ClashSharp.Hosting.Startup.DataGenerationSetAside;

namespace ClashSharp.Tests.Integration;

public sealed partial class ProductionDataGenerationTests
{
    /// <summary>
    /// Simulates a published catalog torn by a disk fault: startup refuses the generation, the user asks from the
    /// failed-startup window to keep the data aside, and the next start creates a fresh generation.
    /// </summary>
    /// <remarks>
    /// A Windows Sandbox run showed the refusal with no way out but uninstalling, which deletes everything. The
    /// kept tree must be byte-for-byte what was there, so nothing the user had is lost.
    /// </remarks>
    [Fact]
    public async Task UnreadableGeneration_SetAsideOnRequest_StartsFreshAndKeepsTheOldTreeUntouched()
    {
        await using DataGenerationTestDirectory directory = new();
        await using Fixture initial = new(directory);
        DataGenerationManifestSnapshot manifest = await initial.StartAsync();
        await initial.Manager.DisposeAsync();
        string dataTree = Path.Combine(directory.RootPath, "Data", "v1");
        string generationRelative = Path.GetRelativePath(dataTree, manifest.Descriptor.RootPath);
        const string Torn = "{\"Profiles\": [{\"Id\": \"torn";
        await File.WriteAllTextAsync(Path.Combine(manifest.Descriptor.RootPath, "ProfileCatalog.json"), Torn);
        await using (Fixture broken = new(directory))
        {
            Assert.NotNull(await Record.ExceptionAsync(broken.StartAsync));
        }

        SetAside.Request(directory.RootPath);
        string? kept = await SetAside.ApplyAsync(
            directory.RootPath,
            new DateTimeOffset(2026, 12, 13, 2, 30, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Equal(Path.Combine(directory.RootPath, "Data", "v1-set-aside-20261213T023000Z"), kept);
        Assert.False(File.Exists(Path.Combine(directory.RootPath, SetAside.RequestFileName)));
        Assert.Equal(Torn, await File.ReadAllTextAsync(Path.Combine(kept!, generationRelative, "ProfileCatalog.json")));

        await using Fixture fresh = new(directory);
        DataGenerationManifestSnapshot restarted = await fresh.StartAsync();

        Assert.NotEqual(manifest.Descriptor.RootPath, restarted.Descriptor.RootPath);
        Assert.StartsWith(dataTree + Path.DirectorySeparatorChar, restarted.Descriptor.RootPath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Torn, await File.ReadAllTextAsync(Path.Combine(kept!, generationRelative, "ProfileCatalog.json")));
    }
}
