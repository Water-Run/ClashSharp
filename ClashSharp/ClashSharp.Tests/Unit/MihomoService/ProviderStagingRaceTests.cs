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
            ProviderPathChecked = _ =>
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

    [Fact]
    public async Task ConfigurationRootUnderALinkedAncestor_IsStillCopied()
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

        IReadOnlySet<string> staged = await stager.PrepareAsync(
            Load(Configuration), Path.Combine(source, "config.yaml"), runtime, CancellationToken.None);

        string copy = Assert.Single(staged);
        Assert.Equal(Payload, await File.ReadAllTextAsync(Path.Combine(runtime, copy)));
    }

    private static YamlMappingNode Load(string text)
    {
        YamlStream stream = new();
        stream.Load(new StringReader(text));
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }
}
