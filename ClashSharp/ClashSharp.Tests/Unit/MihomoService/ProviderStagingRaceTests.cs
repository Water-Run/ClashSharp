using ClashSharp.MihomoService;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Tests.Unit.MihomoService;

/// <summary>Simulates the user's own processes racing the LocalSystem service while it copies a local provider.</summary>
/// <remarks>
/// The provider tree belongs to the user. The service checks the path by name and then copies as SYSTEM, so a
/// swap between the two would let the user choose what SYSTEM reads. The copy must follow what was opened.
/// </remarks>
public sealed class ProviderStagingRaceTests
{
    private const string Payload = "payload: [example.com]\n";
    private const string Configuration = "rule-providers:\n  local:\n    type: file\n    behavior: domain\n    path: rules/local.yaml\n";

    [Fact]
    public async Task DirectorySwappedForALinkAfterItsChecks_IsRefusedAndNothingIsCopied()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string source = Path.Combine(temporaryDirectory.Path, "source");
        string rules = Path.Combine(source, "rules");
        Directory.CreateDirectory(rules);
        await File.WriteAllTextAsync(Path.Combine(rules, "local.yaml"), Payload);
        string outside = Path.Combine(temporaryDirectory.Path, "outside");
        Directory.CreateDirectory(outside);
        // Same length, so only the handle check, not the length check, can refuse it.
        await File.WriteAllTextAsync(Path.Combine(outside, "local.yaml"), new string('s', Payload.Length));
        string runtime = Path.Combine(temporaryDirectory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        MihomoRuntimeAssetStager stager = new(geoDataDirectory: null, sourceAssetRoot: source, protectDirectory: false)
        {
            ProviderPathChecked = checkedPath =>
            {
                Directory.Delete(rules, recursive: true);
                _ = Directory.CreateSymbolicLink(rules, outside);
            },
        };

        MihomoRuntimeAssetException failure = await Assert.ThrowsAsync<MihomoRuntimeAssetException>(() =>
            stager.PrepareAsync(Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None));

        Assert.Equal("provider.path_invalid", failure.ErrorCode);
        Assert.Empty(Directory.GetFiles(runtime, "*", SearchOption.AllDirectories));
    }

    /// <summary>A linked ancestor is refused, as the service already refuses it for the configuration file itself.</summary>
    [Fact]
    public async Task ConfigurationRootUnderALinkedAncestor_IsRefused()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string realParent = Path.Combine(temporaryDirectory.Path, "moved-app-data");
        string rules = Path.Combine(realParent, "source", "rules");
        Directory.CreateDirectory(rules);
        await File.WriteAllTextAsync(Path.Combine(rules, "local.yaml"), Payload);
        string linkedParent = Path.Combine(temporaryDirectory.Path, "app-data");
        _ = Directory.CreateSymbolicLink(linkedParent, realParent);
        string source = Path.Combine(linkedParent, "source");
        string runtime = Path.Combine(temporaryDirectory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        MihomoRuntimeAssetStager stager = new(geoDataDirectory: null, sourceAssetRoot: source, protectDirectory: false);

        MihomoRuntimeAssetException failure = await Assert.ThrowsAsync<MihomoRuntimeAssetException>(() =>
            stager.PrepareAsync(Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None));

        Assert.Equal("provider.path_invalid", failure.ErrorCode);
        Assert.Empty(Directory.GetFiles(runtime, "*", SearchOption.AllDirectories));
    }

    /// <summary>Swaps an ancestor of the configuration root for a link to a look-alike tree while providers are staged.</summary>
    /// <remarks>Whether Windows lets the swap happen or not, SYSTEM must never copy the look-alike's content.</remarks>
    [Fact]
    public async Task AncestorSwappedDuringStaging_NeverCopiesOutsideContent()
    {
        using MihomoServiceTemporaryDirectory temporaryDirectory = new();
        string parent = Path.Combine(temporaryDirectory.Path, "generation");
        string source = Path.Combine(parent, "mihomo");
        Directory.CreateDirectory(Path.Combine(source, "rules"));
        await File.WriteAllTextAsync(Path.Combine(source, "rules", "local.yaml"), Payload);
        string lookAlike = Path.Combine(temporaryDirectory.Path, "look-alike");
        Directory.CreateDirectory(Path.Combine(lookAlike, "mihomo", "rules"));
        string outsideContent = new('s', Payload.Length);
        await File.WriteAllTextAsync(Path.Combine(lookAlike, "mihomo", "rules", "local.yaml"), outsideContent);
        string runtime = Path.Combine(temporaryDirectory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        bool moved = false;
        MihomoRuntimeAssetStager stager = new(geoDataDirectory: null, sourceAssetRoot: source, protectDirectory: false)
        {
            ProviderPathChecked = checkedPath =>
            {
                try
                {
                    Directory.Move(parent, parent + "-moved");
                    moved = true;
                    _ = Directory.CreateSymbolicLink(parent, lookAlike);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The pinned root may keep its ancestors from being renamed; that also defeats the swap.
                }
            },
        };

        Exception? failure = await Record.ExceptionAsync(() =>
            stager.PrepareAsync(Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None));

        foreach (string copy in Directory.GetFiles(runtime, "*.yaml", SearchOption.AllDirectories))
        {
            Assert.NotEqual(outsideContent, await File.ReadAllTextAsync(copy));
        }

        // Once the original tree moved away, staging must fail; while it stayed, staging must succeed.
        if (moved)
        {
            Assert.NotNull(failure);
        }
        else
        {
            Assert.Null(failure);
        }
    }

    private static YamlMappingNode Load(string text)
    {
        YamlStream stream = new();
        stream.Load(new StringReader(text));
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }
}
