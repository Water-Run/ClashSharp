using System.Globalization;
using System.Reflection;
using System.Text;
using ClashSharp.MihomoService;
using ClashSharp.ServiceProtocol;
using ClashSharp.Tests.Unit.MihomoService;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Tests.Unit.ServiceAndUi;

/// <summary>
/// Hostile-document contract for every YAML loader of the LocalSystem service: whatever bytes a profile
/// carries, the outcome is acceptance or a MihomoServiceConfigurationTrustException, never a process
/// crash or an exception type the service pipeline does not classify, and accepted documents always
/// satisfy the policy that an independent oracle restates.
/// </summary>
public sealed class ValidatorHostileInputTests
{
    private const string Baseline = "mixed-port: 7890\n"
        + "proxies:\n  - name: a\n    type: ss\n    server: x\n    port: 1\n"
        + "rules:\n  - MATCH,DIRECT\n"
        + "proxy-providers:\n  p:\n    type: http\n    url: https://e.invalid/x\n    path: a/b.yaml\n";

    /// <summary>Gets the nesting shapes.</summary>
    public static TheoryData<string> NestingShapes => ["flow-sequence", "flow-mapping", "block-mapping", "block-sequence", "mixed"];

    /// <summary>Gets depths below, at and far beyond the limit, up to what overflows an unguarded loader.</summary>
    public static TheoryData<string, int> NestingCases
    {
        get
        {
            TheoryData<string, int> data = [];
            foreach (string shape in new[] { "flow-sequence", "flow-mapping", "block-mapping", "block-sequence", "mixed" })
            {
                foreach (int depth in new[] { 5, 20, 40, 70, 200, 5000, 100_000 })
                {
                    if (depth > 5000 && shape.StartsWith("block", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    data.Add(shape, depth);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(NestingCases))]
    public void DeepNesting_IsRefusedBeforeTheRecursiveLoaderCanOverflowTheStack(string shape, int depth)
    {
        string document = MihomoServiceTestSupport.BuildManagedServiceConfiguration(
            BaselineWithout("proxies:") + "deep: " + Nest(shape, depth));

        Exception? failure = Record.Exception(() => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(document));

        if (depth <= 40)
        {
            Assert.Null(failure);
        }
        else if (depth > MihomoServiceConfigurationTrustValidator.MaximumYamlNesting + 8)
        {
            Assert.IsType<MihomoServiceConfigurationTrustException>(failure);
        }
        else
        {
            Assert.True(failure is null or MihomoServiceConfigurationTrustException);
        }
    }

    [Fact]
    public void NestingLimit_IsExactAtTheDocumentedBoundary()
    {
        int limit = MihomoServiceConfigurationTrustValidator.MaximumYamlNesting;
        // The root mapping already counts as one level; the managed tun mapping stays a sibling.
        string AtDepth(int totalDepth) => MihomoServiceTestSupport.BuildManagedServiceConfiguration(
            "mixed-port: 7890\nx: " + new string('[', totalDepth - 1) + new string(']', totalDepth - 1) + "\n");

        Assert.Equal(
            MihomoServiceConfigurationTrustValidator.YamlEventScanResult.Accepted,
            MihomoServiceConfigurationTrustValidator.ScanYamlEvents(AtDepth(limit)));
        Assert.Equal(
            MihomoServiceConfigurationTrustValidator.YamlEventScanResult.TooDeep,
            MihomoServiceConfigurationTrustValidator.ScanYamlEvents(AtDepth(limit + 1)));
    }

    /// <summary>Verifies the event scan follows YAML alias binding: only a collection that is still open makes an alias recursive.</summary>
    [Theory]
    [InlineData("a: &k [1]\nb: *k\n", "Accepted")]
    [InlineData("a: &k [&k x, *k]\n", "Accepted")]
    [InlineData("a: &k [1]\nb: [&k [2], *k]\n", "Accepted")]
    [InlineData("a: &k [*k]\n", "RecursiveAlias")]
    [InlineData("? &k [*k]\n: v\n", "RecursiveAlias")]
    [InlineData("a: &k {b: [{c: *k}]}\n", "RecursiveAlias")]
    [InlineData("a: &k [1]\nb: &k [*k]\n", "RecursiveAlias")]
    [InlineData("a: !!str x\nb: ! y\nc: !!int 1\nd: !!bool true\ne: !!float 1.5\nf: !!null ~\ng: !!seq []\nh: !!map {}\n", "Accepted")]
    [InlineData("a: !!binary eA==\n", "UnsupportedTag")]
    [InlineData("!!binary eA==: v\n", "UnsupportedTag")]
    [InlineData("a: !!timestamp 2026-12-12\n", "UnsupportedTag")]
    [InlineData("a: !!set {x: ~}\n", "UnsupportedTag")]
    [InlineData("a: !local x\n", "UnsupportedTag")]
    [InlineData("%TAG !e! tag:yaml.org,2002:\n---\na: !e!binary eA==\n", "UnsupportedTag")]
    [InlineData("? [a]\n: v\n", "CollectionKey")]
    [InlineData("x: {? [a, b] : v}\n", "CollectionKey")]
    [InlineData("x:\n  ? {a: b}\n  : v\n", "CollectionKey")]
    [InlineData("a: &k [1]\nx: {*k : v}\n", "CollectionKey")]
    [InlineData("x: {? [a] : v}\ny: [unclosed\n", "CollectionKey")]
    [InlineData("a: &k foo\nx: {*k : v}\n", "Accepted")]
    [InlineData("a: [[1, 2], {b: [c]}]\nd: {e: [f]}\n", "Accepted")]
    [InlineData("- {a: [b]}\n- [c, {d: e}]\n", "Accepted")]
    [InlineData("? *x\n: v\na: &x foo\n", "UndefinedAlias")]
    [InlineData("*y : 0\np: &y [*z]\nq: &z [*y]\n", "UndefinedAlias")]
    [InlineData("x: *later\nlater: &later 1\n", "UndefinedAlias")]
    [InlineData("a: &k 1\n---\nb: *k\n", "UndefinedAlias")]
    [InlineData("a: &k 1\n---\nb: &k 2\nc: *k\n", "Accepted")]
    public void EventScan_ClassifiesAliasesAndTagsLikeMihomo(string text, string expected)
    {
        Assert.Equal(
            Enum.Parse<MihomoServiceConfigurationTrustValidator.YamlEventScanResult>(expected),
            MihomoServiceConfigurationTrustValidator.ScanYamlEvents(text));
    }

    /// <summary>Verifies a self-containing mapping key is refused as untrusted instead of overflowing the LocalSystem stack.</summary>
    [Theory]
    [InlineData("? &k [*k]\n: v\n")]
    [InlineData("? &k {a: [*k]}\n: v\n")]
    [InlineData("proxies:\n  - ? &k [*k]\n    : v\n")]
    public void RecursiveAliasKey_IsRejectedAsUntrusted(string fragment)
    {
        string text = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline + fragment);

        MihomoServiceConfigurationTrustException failure = Assert.Throws<MihomoServiceConfigurationTrustException>(
            () => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(text));
        Assert.Contains("encloses it", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Simulates aliases to anchors defined later, which YamlDotNet resolves after reading the document.</summary>
    /// <remarks>
    /// Resolving such an alias used as a mapping key overflowed the stack in YamlDotNet 18.1, which no handler
    /// can catch: an imported profile crashed the app and a staged one crashed the LocalSystem service. If the
    /// scan ever lets one through, this test host crashes instead of failing.
    /// </remarks>
    [Theory]
    [InlineData("x: {? *later : v}\nlater: &later [1]\n")]
    [InlineData("? *y\n: 0\np: &y [*z]\nq: &z [*y]\n")]
    [InlineData("x: *later\nlater: &later [1]\n")]
    public void AliasToALaterAnchor_IsRefusedBeforeAnyLoaderResolvesIt(string fragment)
    {
        string text = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline + fragment);

        MihomoServiceConfigurationTrustException service = Assert.Throws<MihomoServiceConfigurationTrustException>(
            () => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(text));
        ArgumentException app = Assert.Throws<ArgumentException>(
            () => ClashSharp.Service.MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(text, "text"));

        Assert.Contains("not defined before it", service.Message, StringComparison.Ordinal);
        Assert.Contains("not defined before it", app.Message, StringComparison.Ordinal);
    }

    /// <summary>Verifies reused anchor names survive the emit-without-assignment round trip with every definition intact.</summary>
    [Fact]
    public void AssignUniqueAnchorNames_KeepsEachDefinitionAndItsAliases()
    {
        const string Text = "a: &n {name: A}\nb: &n {name: B}\nc: *n\nd: &n-2 {name: C}\ne: *n-2\n";
        YamlStream loaded = new();
        loaded.Load(new StringReader(Text));
        YamlMappingNode root = (YamlMappingNode)loaded.Documents[0].RootNode;

        MihomoServiceConfigurationTrustValidator.AssignUniqueAnchorNames(root);
        using StringWriter writer = new();
        new YamlStream(new YamlDocument(root)).Save(writer, assignAnchors: false);
        YamlStream reloaded = new();
        reloaded.Load(new StringReader(writer.ToString()));
        YamlMappingNode result = (YamlMappingNode)reloaded.Documents[0].RootNode;

        string NameOf(string key) => ((YamlScalarNode)((YamlMappingNode)result.Children[new YamlScalarNode(key)])
            .Children[new YamlScalarNode("name")]).Value!;
        string[] keys = ["a", "b", "c", "d", "e"];
        Assert.Equal(["A", "B", "B", "C", "C"], keys.Select(NameOf));
        Assert.Same(result.Children[new YamlScalarNode("b")], result.Children[new YamlScalarNode("c")]);
        Assert.Same(result.Children[new YamlScalarNode("d")], result.Children[new YamlScalarNode("e")]);
    }

    [Fact]
    public async Task StartingADeeplyNestedProfile_IsRefusedAsUntrustedAndTheServiceStaysUsable()
    {
        await using SupervisorHarness harness = new();
        string text = MihomoServiceTestSupport.BuildManagedServiceConfiguration(
            "mixed-port: 7890\nx: " + new string('[', 100_000) + new string(']', 100_000) + "\n");
        await File.WriteAllTextAsync(harness.Options.ConfigPath, text);

        MihomoChildOperationResult result = await harness.Supervisor.StartAsync(
            1,
            MihomoServiceTestSupport.ComputeHash(text),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("service.child.configuration_untrusted", result.ErrorCode);
        Assert.Equal(0, harness.Launcher.Attempts);
        Assert.Empty(harness.StagedGenerationFiles());
        Assert.Equal(MihomoServiceChildState.Stopped, result.Snapshot.ChildState);
        Assert.True((await harness.Supervisor.StartAsync(2, harness.WriteNewConfiguration(), CancellationToken.None)).Succeeded);
    }

    [Fact]
    public void AppSideProfileLoader_RefusesDeepNestingAndScannerFailuresAsInvalidInput()
    {
        // The App parses an imported profile with its own loader before the service ever sees it.
        string deep = "mixed-port: 7890\nx: " + new string('[', 100_000) + new string(']', 100_000) + "\n";
        Assert.Throws<ArgumentException>(() =>
            ClashSharp.Service.MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(deep, "text"));

        // A scanner state failure (unclosed flow sequence followed by block content) is invalid YAML.
        string broken = "mixed-port: 7890\ntun:\n  enable: [true\n  stack: system\n  auto-route: true\n  dns-hijack:\n    - any:53\n";
        Assert.Throws<ArgumentException>(() =>
            ClashSharp.Service.MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(broken, "text"));
    }

    [Fact]
    public async Task EveryLoaderRefusesDeepNesting_WithoutCrashing()
    {
        string deep = "x: " + new string('[', 100_000) + new string(']', 100_000) + "\n";
        string document = MihomoServiceTestSupport.BuildManagedServiceConfiguration("mixed-port: 7890\n" + deep);
        using MihomoServiceTemporaryDirectory directory = new();
        string runtime = Path.Combine(directory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        string path = Path.Combine(directory.Path, "g.yaml");
        await File.WriteAllTextAsync(path, document);

        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            MihomoServiceConfigurationTrustValidator.ValidateAsync(path, runtime, CancellationToken.None));
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            new MihomoEffectiveConfigurationMaterializer(protectDirectory: false).MaterializeAsync(
                new MihomoStagedGeneration(1, MihomoServiceTestSupport.ComputeHash(document), path),
                runtime,
                CancellationToken.None));
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            MihomoRuntimeConfigurationPlan.ReadAsync(path, CancellationToken.None));
    }

    [Fact]
    public void MutatedDocuments_AreAcceptedOnlyWhenAnIndependentOraclePolicyHolds_AndNeverFailWithAnUnclassifiedException()
    {
        Random random = new(20261109);
        string baseline = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline);
        string special = "[]{}:-?&*!|>'\"%@#,\t\r\0\n \\~`<=é中\ud800\u0085\u2028";
        int accepted = 0;

        for (int round = 0; round < 4000; round++)
        {
            StringBuilder text = new(baseline);
            int mutations = random.Next(1, 4);
            for (int mutation = 0; mutation < mutations; mutation++)
            {
                int position = random.Next(text.Length);
                switch (random.Next(4))
                {
                    case 0:
                        text.Remove(position, 1);
                        break;
                    case 1:
                        text.Insert(position, special[random.Next(special.Length)]);
                        break;
                    case 2:
                        text[position] = special[random.Next(special.Length)];
                        break;
                    default:
                        // Duplicate a random line, the commonest way to create hostile duplicates.
                        string[] lines = text.ToString().Split('\n');
                        text.Append('\n').Append(lines[random.Next(lines.Length)]);
                        break;
                }
            }

            string mutated = text.ToString();
            Exception? failure = Record.Exception(() => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(mutated));

            Assert.True(
                failure is null or MihomoServiceConfigurationTrustException,
                $"Round {round}: {failure?.GetType().Name} escaped the validator contract.\n{failure}\n{mutated}");
            if (failure is null)
            {
                accepted++;
                AssertPolicyHolds(mutated, round);
            }
        }

        Assert.True(accepted > 50, "The mutation corpus no longer exercises acceptance.");
    }

    [Fact]
    public void RandomByteSoup_NeverEscapesAsAnUnclassifiedException()
    {
        Random random = new(20261109);
        char[] alphabet = "ab:-[]{}#&*!?|>'\"\n \t0123456789é".ToCharArray();
        for (int round = 0; round < 3000; round++)
        {
            int length = random.Next(0, 400);
            string soup = new(Enumerable.Range(0, length).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());

            Exception? failure = Record.Exception(() => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(soup));

            Assert.True(
                failure is null or MihomoServiceConfigurationTrustException,
                $"Round {round}: {failure?.GetType().Name}\n{soup}");
        }
    }

    /// <summary>Gets the encodings a file can legitimately arrive in.</summary>
    public static TheoryData<string> Encodings => ["utf8", "utf8-bom", "utf16le-bom", "utf16be-bom", "utf32le-bom"];

    [Theory]
    [MemberData(nameof(Encodings))]
    public async Task PolicyDecision_DoesNotDependOnTheFileEncoding(string encoding)
    {
        using MihomoServiceTemporaryDirectory directory = new();
        string runtime = Path.Combine(directory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        string good = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline);
        string bad = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline + "external-ui: /x\n");

        await WriteAsync(Path.Combine(directory.Path, "good.yaml"), good, encoding);
        await WriteAsync(Path.Combine(directory.Path, "bad.yaml"), bad, encoding);

        await MihomoServiceConfigurationTrustValidator.ValidateAsync(
            Path.Combine(directory.Path, "good.yaml"), runtime, CancellationToken.None);
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            MihomoServiceConfigurationTrustValidator.ValidateAsync(
                Path.Combine(directory.Path, "bad.yaml"), runtime, CancellationToken.None));
    }

    [Fact]
    public async Task InvalidUtf8OrMissingFile_IsAnUntrustedConfiguration()
    {
        using MihomoServiceTemporaryDirectory directory = new();
        string runtime = Path.Combine(directory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        string path = Path.Combine(directory.Path, "g.yaml");
        string good = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline);
        byte[] valid = new UTF8Encoding(false).GetBytes(good);
        byte[][] corrupt =
        [
            [.. valid, 0xFF, 0xFE, 0xFD],
            [.. valid[..40], 0xC0, 0xAF, .. valid[40..]],
            [.. valid[..40], 0xED, 0xA0, 0x80, .. valid[40..]],
            [0xFF, 0xFF, 0xFF],
        ];

        foreach (byte[] bytes in corrupt)
        {
            await File.WriteAllBytesAsync(path, bytes);
            await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
                MihomoServiceConfigurationTrustValidator.ValidateAsync(path, runtime, CancellationToken.None));
        }

        File.Delete(path);
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            MihomoServiceConfigurationTrustValidator.ValidateAsync(path, runtime, CancellationToken.None));
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            MihomoServiceConfigurationTrustValidator.ValidateAsync(path, Path.Combine(directory.Path, "missing-runtime"), CancellationToken.None));
    }

    [Fact]
    public async Task FileSizeLimit_IsEightMebibytes_ExactlyAtTheBoundary()
    {
        const int limit = 8 * 1024 * 1024;
        using MihomoServiceTemporaryDirectory directory = new();
        string runtime = Path.Combine(directory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        string good = MihomoServiceTestSupport.BuildManagedServiceConfiguration(Baseline);

        string atLimit = Path.Combine(directory.Path, "at.yaml");
        string overLimit = Path.Combine(directory.Path, "over.yaml");
        await File.WriteAllTextAsync(atLimit, Pad(good, limit));
        await File.WriteAllTextAsync(overLimit, Pad(good, limit + 1));
        Assert.Equal(limit, new FileInfo(atLimit).Length);

        await MihomoServiceConfigurationTrustValidator.ValidateAsync(atLimit, runtime, CancellationToken.None);
        await Assert.ThrowsAsync<MihomoServiceConfigurationTrustException>(() =>
            MihomoServiceConfigurationTrustValidator.ValidateAsync(overLimit, runtime, CancellationToken.None));
    }

    [Fact]
    public void NodeCountLimit_RejectsWideDocumentsAndAcceptsOrdinaryOnes()
    {
        string Wide(int count) => MihomoServiceTestSupport.BuildManagedServiceConfiguration(
            "mixed-port: 7890\nlist:\n" + string.Concat(Enumerable.Repeat("  - a\n", count)));

        MihomoServiceConfigurationTrustValidator.ValidatePolicyText(Wide(1_000));
        Assert.Throws<MihomoServiceConfigurationTrustException>(() =>
            MihomoServiceConfigurationTrustValidator.ValidatePolicyText(Wide(250_000)));
    }

    [Fact]
    public void AliasGraphs_AreValidatedWithoutExpansion_EvenWhenTheyWouldExpandAstronomically()
    {
        StringBuilder builder = new();
        builder.AppendLine("mixed-port: 7890");
        builder.AppendLine("l0: &l0 [aaaaaaaaaaaaaaaa, bbbbbbbbbbbbbbbb]");
        for (int level = 1; level <= 12; level++)
        {
            builder.Append('l').Append(level).Append(": &l").Append(level).Append(" [");
            builder.Append(string.Join(", ", Enumerable.Repeat("*l" + (level - 1), 10)));
            builder.AppendLine("]");
        }

        // 10^12 expanded scalars from a 1 KB document: must be neither slow nor memory hungry.
        string document = MihomoServiceTestSupport.BuildManagedServiceConfiguration(builder.ToString());
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

        MihomoServiceConfigurationTrustValidator.ValidatePolicyText(document);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Alias graph validation took {watch.Elapsed}.");
    }

    [Fact]
    public async Task AliasGraphs_AreMaterializedWithoutExpansion()
    {
        StringBuilder builder = new();
        builder.AppendLine("mixed-port: 7890");
        builder.AppendLine("l0: &l0 [aaaaaaaaaaaaaaaa, bbbbbbbbbbbbbbbb]");
        for (int level = 1; level <= 12; level++)
        {
            builder.Append('l').Append(level).Append(": &l").Append(level).Append(" [");
            builder.Append(string.Join(", ", Enumerable.Repeat("*l" + (level - 1), 10)));
            builder.AppendLine("]");
        }

        string source = MihomoServiceTestSupport.BuildManagedServiceConfiguration(builder.ToString());
        using MihomoServiceTemporaryDirectory directory = new();
        string runtime = Path.Combine(directory.Path, "runtime");
        Directory.CreateDirectory(runtime);
        string path = Path.Combine(directory.Path, "g.yaml");
        await File.WriteAllTextAsync(path, source);

        MihomoEffectiveGeneration effective = await new MihomoEffectiveConfigurationMaterializer(protectDirectory: false)
            .MaterializeAsync(
                new MihomoStagedGeneration(1, MihomoServiceTestSupport.ComputeHash(source), path),
                runtime,
                CancellationToken.None);

        Assert.True(new FileInfo(effective.ConfigurationPath).Length < 8 * source.Length + 4096);
    }

    /// <summary>Simulates an alias graph used as a mapping key, which every loader would hash structurally.</summary>
    /// <remarks>
    /// Measured with YamlDotNet 18.1: eight levels of ten aliases as a key took 1.7 s to load and each level
    /// multiplies that by about ten, so a few hundred bytes held an import or the service for hours.
    /// </remarks>
    [Fact]
    public void AliasGraphAsAMappingKey_IsRefusedBeforeAnyLoaderHashesIt()
    {
        StringBuilder builder = new();
        builder.AppendLine("mixed-port: 7890");
        builder.AppendLine("l0: &l0 [aaaaaaaaaaaaaaaa, bbbbbbbbbbbbbbbb]");
        for (int level = 1; level <= 12; level++)
        {
            builder.Append('l').Append(level).Append(": &l").Append(level).Append(" [");
            builder.Append(string.Join(", ", Enumerable.Repeat("*l" + (level - 1), 10)));
            builder.AppendLine("]");
        }

        builder.AppendLine("x: {? *l12 : v}");
        string document = MihomoServiceTestSupport.BuildManagedServiceConfiguration(builder.ToString());
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

        MihomoServiceConfigurationTrustException service = Assert.Throws<MihomoServiceConfigurationTrustException>(
            () => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(document));
        ArgumentException app = Assert.Throws<ArgumentException>(
            () => ClashSharp.Service.MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(document, "text"));

        Assert.Contains("collection as a mapping key", service.Message, StringComparison.Ordinal);
        Assert.Contains("collection as a mapping key", app.Message, StringComparison.Ordinal);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Refusing the alias key took {watch.Elapsed}.");
    }

    /// <summary>Property: every alias graph, wherever its aliases sit, is accepted or refused by both loaders in bounded time.</summary>
    /// <remarks>
    /// Random graphs of two to nine levels and fan-out two to eight place aliases in every key and value position
    /// the YAML grammar allows. A document that is neither refused by the event scan nor cheap to load would hold
    /// an import, or the LocalSystem service, for as long as structural hashing takes.
    /// </remarks>
    [Fact]
    public async Task RandomAliasGraphsInEveryPosition_AreDecidedInBoundedTime()
    {
        Random random = new(20261212);
        string[] placements =
        [
            "x: *{0}\n",
            "? *{0}\n: v\n",
            "x: {{? *{0} : v}}\n",
            "x: [{{*{0} : v}}]\n",
            "x: [*{0} : v]\n",
            "x:\n  - ? [*{0}]\n    : v\n",
            "x: {{k: [*{0}, *{0}]}}\n",
            "&{0}k key: v\ny: {{*{0}k : w}}\n",
            // Forward references: YamlDotNet resolves them after the document and overflows the stack on a key.
            "z: {{? *{0}f : v}}\n{0}f: &{0}f [*{0}]\n",
            "z: *{0}g\n{0}g: &{0}g [*{0}]\n",
        ];
        for (int round = 0; round < 160; round++)
        {
            int levels = random.Next(2, 10);
            int fanOut = random.Next(2, 9);
            StringBuilder builder = new();
            builder.AppendLine("mixed-port: 7890");
            builder.AppendLine("l0: &l0 [aaaaaaaa, bbbbbbbb]");
            for (int level = 1; level <= levels; level++)
            {
                builder.Append('l').Append(level).Append(": &l").Append(level).Append(" [");
                builder.Append(string.Join(", ", Enumerable.Repeat("*l" + (level - 1), fanOut)));
                builder.AppendLine("]");
            }

            string anchor = "l" + random.Next(0, levels + 1);
            builder.Append(string.Format(CultureInfo.InvariantCulture, placements[random.Next(placements.Length)], anchor));
            string document = MihomoServiceTestSupport.BuildManagedServiceConfiguration(builder.ToString());

            Task<Exception?> service = Task.Run<Exception?>(() => Record.Exception(() => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(document)));
            Task<Exception?> app = Task.Run<Exception?>(() => Record.Exception(() => ClashSharp.Service.MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(document, "text")));

            Task both = Task.WhenAll(service, app);
            Assert.True(
                await Task.WhenAny(both, Task.Delay(TimeSpan.FromSeconds(5))) == both,
                $"Round {round}: a loader did not finish within five seconds:\n{document}");
            Exception? serviceFailure = await service;
            Exception? appFailure = await app;
            Assert.True(serviceFailure is null or MihomoServiceConfigurationTrustException, $"Round {round}: {serviceFailure}\n{document}");
            Assert.True(appFailure is null or ArgumentException, $"Round {round}: {appFailure}\n{document}");
        }
    }

    [Fact]
    public void SelfReferentialAliases_AreValidatedWithoutLooping()
    {
        string document = MihomoServiceTestSupport.BuildManagedServiceConfiguration("mixed-port: 7890\nx: &a [*a]\ny: &b {k: *b}\n");

        Exception? failure = Record.Exception(() => MihomoServiceConfigurationTrustValidator.ValidatePolicyText(document));

        Assert.True(failure is null or MihomoServiceConfigurationTrustException);
    }

    private static string BaselineWithout(string prefix)
    {
        // Keeps the document small and valid while removing a section that the nesting probe replaces.
        List<string> lines = [];
        bool skipping = false;
        foreach (string line in Baseline.Split('\n'))
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                skipping = true;
                continue;
            }

            if (skipping && line.StartsWith(' '))
            {
                continue;
            }

            skipping = false;
            lines.Add(line);
        }

        return string.Join('\n', lines);
    }

    private static string Nest(string shape, int depth)
    {
        switch (shape)
        {
            case "flow-sequence":
                return new string('[', depth) + new string(']', depth) + "\n";
            case "flow-mapping":
                return string.Concat(Enumerable.Repeat("{a: ", depth)) + "1" + new string('}', depth) + "\n";
            case "block-mapping":
                {
                    StringBuilder builder = new("\n");
                    for (int level = 0; level < depth; level++)
                    {
                        builder.Append(' ', level + 2).Append('k').Append(level).Append(":\n");
                    }

                    builder.Append(' ', depth + 2).Append("leaf: 1\n");
                    return builder.ToString();
                }

            case "block-sequence":
                {
                    StringBuilder builder = new("\n  ");
                    for (int level = 0; level < depth; level++)
                    {
                        builder.Append("- ");
                    }

                    builder.Append("leaf\n");
                    return builder.ToString();
                }

            default:
                return string.Concat(Enumerable.Repeat("[{a: ", depth / 2)) + "1" + string.Concat(Enumerable.Repeat("}]", depth / 2)) + "\n";
        }
    }

    private static string Pad(string content, int totalBytes)
    {
        StringBuilder builder = new(content);
        int missing = totalBytes - Encoding.UTF8.GetByteCount(content);
        Assert.True(missing >= 2);
        // One comment of exactly the missing size ("#" plus filler and the final newline).
        builder.Append('#').Append('x', missing - 2).Append('\n');
        return builder.ToString();
    }

    private static async Task WriteAsync(string path, string text, string encoding)
    {
        byte[] bytes = encoding switch
        {
            "utf8" => new UTF8Encoding(false).GetBytes(text),
            "utf8-bom" => [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes(text)],
            "utf16le-bom" => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)],
            "utf16be-bom" => [.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes(text)],
            _ => [.. new UTF32Encoding(false, true).GetPreamble(), .. new UTF32Encoding(false, true).GetBytes(text)],
        };
        await File.WriteAllBytesAsync(path, bytes);
    }

    /// <summary>Restates the service policy independently of the validator under test.</summary>
    private static void AssertPolicyHolds(string text, int round)
    {
        string[] rootForbidden = [.. ReadSet("ForbiddenExternalUiKeys"), .. ReadSet("ForbiddenServiceRootKeys"), .. ReadSet("ForbiddenControllerKeys")];
        string[] anyDepthForbidden = [.. ReadSet("ForbiddenLocalCredentialKeys"), "state-dir", "file-descriptor"];
        YamlStream stream = new();
        using StringReader reader = new(text);
        stream.Load(reader);
        YamlMappingNode root = Assert.IsType<YamlMappingNode>(Assert.Single(stream.Documents).RootNode);
        Dictionary<string, YamlNode> items = root.Children.ToDictionary(
            pair => Assert.IsType<YamlScalarNode>(pair.Key).Value!,
            pair => pair.Value,
            StringComparer.Ordinal);
        string label = $"round {round}\n{text}";

        Assert.True(rootForbidden.All(key => !items.ContainsKey(key)), $"forbidden root key accepted, {label}");
        Assert.Equal("127.0.0.1:9090", Assert.IsType<YamlScalarNode>(items["external-controller"]).Value);
        Assert.True(MihomoServiceIpcProtocol.IsCanonicalSha256(Assert.IsType<YamlScalarNode>(items["secret"]).Value), label);
        Assert.Equal("false", Assert.IsType<YamlScalarNode>(items["allow-lan"]).Value);
        Assert.Equal("127.0.0.1", Assert.IsType<YamlScalarNode>(items["bind-address"]).Value);
        string? mode = Assert.IsType<YamlScalarNode>(items["mode"]).Value;
        Assert.True(mode is "rule" or "global", label);
        Assert.True(int.TryParse(Assert.IsType<YamlScalarNode>(items["mixed-port"]).Value, out int port) && port is >= 1 and <= 65535, label);
        YamlMappingNode tun = Assert.IsType<YamlMappingNode>(items["tun"]);
        Assert.Equal(6, tun.Children.Count);

        HashSet<YamlNode> visited = new(ReferenceEqualityComparer.Instance);
        Stack<YamlNode> pending = new([root]);
        while (pending.TryPop(out YamlNode? node))
        {
            if (!visited.Add(node))
            {
                continue;
            }

            switch (node)
            {
                case YamlMappingNode mapping:
                    foreach ((YamlNode key, YamlNode value) in mapping.Children)
                    {
                        if (key is YamlScalarNode { Value: string name })
                        {
                            Assert.DoesNotContain(name, anyDepthForbidden);
                            Assert.NotEqual("<<", name);
                        }

                        pending.Push(key);
                        pending.Push(value);
                    }

                    break;
                case YamlSequenceNode sequence:
                    foreach (YamlNode child in sequence.Children)
                    {
                        pending.Push(child);
                    }

                    break;
            }
        }
    }

    private static string[] ReadSet(string fieldName)
    {
        FieldInfo field = typeof(MihomoServiceConfigurationTrustValidator)
            .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static)!;
        return [.. (HashSet<string>)field.GetValue(null)!];
    }
}
