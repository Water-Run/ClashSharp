using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Strings;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Tests.Unit.Services;

public sealed class MihomoProfileImportCompatibilityTests
{
    [Theory]
    [InlineData("../outside.yaml")]
    [InlineData("cache/../outside.yaml")]
    [InlineData("C:/outside.yaml")]
    public void ServicePolicy_PreflightsUnsafeProviderPaths(string path)
    {
        string source = $"rules: ['MATCH,DIRECT']\nproxy-providers: {{nodes: {{type: http, url: 'https://example.invalid/nodes', path: '{path}'}}}}\n";
        StableRuntimeDiagnosticException failure = Assert.Throws<StableRuntimeDiagnosticException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(source, 7890, ClashSharpMode.RuleTakeover, true, new string('a', 64)));
        Assert.Equal(RuntimeFailureDiagnostics.TunPolicyUnsupported, failure.DiagnosticCode);
    }

    private static string Candidate(string source, bool transparentProxy) =>
        MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(source, 7890, ClashSharpMode.RuleTakeover, transparentProxy, new string('a', 64));

    /// <summary>The service rejects a document by key name wherever the key sits, so the keys are enumerated from it.</summary>
    public static TheoryData<string, string> ServiceForbiddenKeys()
    {
        TheoryData<string, string> data = [];
        foreach (string set in new[]
                 {
                     "ForbiddenServiceRootKeys", "ForbiddenExternalUiKeys", "ForbiddenControllerKeys", "ForbiddenLocalCredentialKeys",
                 })
        {
            System.Reflection.FieldInfo field = typeof(MihomoServiceConfigurationTrustValidator)
                .GetField(set, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            foreach (string key in ((IEnumerable<string>)field.GetValue(null)!).Order(StringComparer.Ordinal))
            {
                data.Add(set, key);
            }
        }

        return data;
    }

    /// <summary>
    /// The contract between the application and the privileged service: for every key the service forbids, the
    /// candidate the application hands it either is refused up front with the stable diagnostic or does not contain
    /// the key at all. It is never an unexpected failure and never a candidate the service would reject later.
    /// </summary>
    [Theory]
    [MemberData(nameof(ServiceForbiddenKeys))]
    public void TransparentProxyCandidate_NeverCarriesAKeyTheServiceForbids(string set, string key)
    {
        string source = "rules: ['MATCH,DIRECT']\n" + key + ": value\n";

        string? candidate = null;
        StableRuntimeDiagnosticException? refusal = null;
        try { candidate = Candidate(source, transparentProxy: true); }
        catch (StableRuntimeDiagnosticException failure) { refusal = failure; }

        if (refusal is not null)
        {
            Assert.True(
                refusal.DiagnosticCode == RuntimeFailureDiagnostics.TunPolicyUnsupported,
                $"{set}.{key} was refused with '{refusal.DiagnosticCode}' instead of the stable policy diagnostic.");
        }
        else
        {
            bool carried = Flatten(LoadRoot(candidate!)).Any(pair => pair.Key is YamlScalarNode scalar
                && string.Equals(scalar.Value, key, StringComparison.Ordinal));
            Assert.True(!carried, $"{set}.{key} reached the service candidate.");
        }
    }

    /// <summary>
    /// A profile preference whose privileged effect the service must not have is switched off, never a reason to
    /// refuse the profile: such fields are routine in subscriptions and would otherwise disable the default
    /// transparent proxy. The ordinary-mode candidate keeps the profile as written.
    /// </summary>
    [Theory]
    [InlineData("geox-url: {geoip: 'https://example.invalid/geoip.dat'}", "geox-url")]
    [InlineData("geo-auto-update: true", "geo-auto-update")]
    [InlineData("geo-auto-update: 'yes'", "geo-auto-update")]
    [InlineData("geo-auto-update: 1", "geo-auto-update")]
    [InlineData("ntp: {enable: true, write-to-system: true}", "write-to-system")]
    [InlineData("tcp-concurrent: true\nntp: {write-to-system: TRUE}\ngeo-auto-update: TRUE", "write-to-system")]
    public void TransparentProxyCandidate_SwitchesOffPrivilegedPreferencesInsteadOfRefusingTheProfile(string preference, string key)
    {
        string source = "rules: ['MATCH,DIRECT']\n" + preference + "\n";

        string ordinary = Candidate(source, transparentProxy: false);
        string tun = Candidate(source, transparentProxy: true);

        Assert.Contains(key, ordinary, StringComparison.Ordinal);
        YamlMappingNode root = (YamlMappingNode)LoadRoot(tun);
        foreach (KeyValuePair<YamlNode, YamlNode> pair in Flatten(root))
        {
            if (pair.Key is YamlScalarNode { Value: "geox-url" })
            {
                Assert.Fail("The download address must not reach the service.");
            }

            if (pair.Key is YamlScalarNode { Value: "geo-auto-update" or "write-to-system" })
            {
                Assert.Equal("false", ((YamlScalarNode)pair.Value).Value, ignoreCase: true);
            }
        }
    }

    /// <summary>The same switches are found wherever they sit, as the service finds them.</summary>
    [Fact]
    public void TransparentProxyCandidate_FindsPrivilegedPreferencesInNestedStructures()
    {
        const string source = "rules: ['MATCH,DIRECT']\nproxy-providers:\n  a: {type: file, path: a.yaml, override: {geo-auto-update: true}}\n";

        string tun = Candidate(source, transparentProxy: true);

        Assert.DoesNotContain("geo-auto-update: true", tun, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Profiles share proxy, group and provider settings through YAML merge keys, and the service refuses merge
    /// keys anywhere. A Windows Sandbox run could not switch to such a profile while the service ran the core, so
    /// the candidate now states the merged values itself, resolved as go-yaml resolves them.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Candidate_ResolvesMergeKeysTheWayTheCoreDoes(bool transparentProxy)
    {
        const string Source = """
            base: &base {type: ss, port: 8388, cipher: aes-128-gcm, password: shared, udp: true}
            fast: &fast {port: 9000, udp: false}
            chained: &chained {<<: *base, cipher: chacha20-ietf-poly1305}
            g: &g {type: url-test, url: 'https://www.gstatic.com/generate_204', interval: 300}
            proxies:
              - {name: a, server: a.example.net, <<: *base}
              - name: b
                port: 7000
                <<: *base
                server: b.example.net
              - {name: c, server: c.example.net, <<: [*fast, *base]}
              - {name: d, server: d.example.net, <<: *chained}
            proxy-groups:
              - {name: auto, <<: *g, proxies: [a, b, c, d]}
            rules: ['MATCH,auto']
            """;

        string candidate = Candidate(Source, transparentProxy);

        YamlMappingNode root = (YamlMappingNode)LoadRoot(candidate);
        Assert.DoesNotContain(Flatten(root), pair => pair.Key is YamlScalarNode { Value: "<<" });
        YamlSequenceNode proxies = (YamlSequenceNode)root.Children[new YamlScalarNode("proxies")];
        Assert.Equal(("ss", "8388", "aes-128-gcm"), (Field(proxies[0], "type"), Field(proxies[0], "port"), Field(proxies[0], "cipher")));
        Assert.Equal("7000", Field(proxies[1], "port"));
        Assert.Equal(("9000", "false", "shared"), (Field(proxies[2], "port"), Field(proxies[2], "udp"), Field(proxies[2], "password")));
        Assert.Equal(("chacha20-ietf-poly1305", "8388"), (Field(proxies[3], "cipher"), Field(proxies[3], "port")));
        YamlSequenceNode groups = (YamlSequenceNode)root.Children[new YamlScalarNode("proxy-groups")];
        Assert.Equal(("url-test", "300"), (Field(groups[0], "type"), Field(groups[0], "interval")));
        if (transparentProxy)
        {
            MihomoServiceConfigurationTrustValidator.ValidatePolicyText(candidate);
        }
    }

    /// <summary>go-yaml refuses a merge of anything but a mapping or a list of mappings, and so does the candidate.</summary>
    [Theory]
    [InlineData("proxies:\n  - {name: a, <<: plain}\nrules: ['MATCH,DIRECT']\n")]
    [InlineData("x: &x [1, 2]\nproxies:\n  - {name: a, <<: *x}\nrules: ['MATCH,DIRECT']\n")]
    public void Candidate_RefusesAMergeOfSomethingOtherThanMappings(string source)
    {
        Assert.Throws<ArgumentException>(() => Candidate(source, transparentProxy: true));
    }

    private static string Field(YamlNode mapping, string key) =>
        ((YamlScalarNode)((YamlMappingNode)mapping).Children[new YamlScalarNode(key)]).Value!;

    private static YamlNode LoadRoot(string text)
    {
        YamlStream stream = [];
        stream.Load(new StringReader(text));
        return stream.Documents[0].RootNode;
    }

    private static IEnumerable<KeyValuePair<YamlNode, YamlNode>> Flatten(YamlNode node)
    {
        Stack<YamlNode> pending = new([node]);
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case YamlMappingNode mapping:
                    foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping.Children)
                    {
                        yield return pair;
                        pending.Push(pair.Value);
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

    [Fact]
    public void DnsListener_RemainsUsableForSystemProxyAndGetsAnActionableTunPreflight()
    {
        const string source = "proxies: []\nrules: ['MATCH,DIRECT']\ndns: {enable: true, listen: '127.0.0.1:1053'}\n";
        string ordinary = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            source, 7890, ClashSharpMode.RuleTakeover, false, new string('a', 64));
        Assert.Contains("127.0.0.1:1053", ordinary, StringComparison.Ordinal);
        StableRuntimeDiagnosticException error = Assert.Throws<StableRuntimeDiagnosticException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                source, 7890, ClashSharpMode.RuleTakeover, true, new string('a', 64)));
        Assert.Equal(RuntimeFailureDiagnostics.TunDnsListenerUnsupported, error.DiagnosticCode);
        Assert.Equal("RuntimeFailure.TunDnsListener", RuntimeFailureDiagnostics.Describe(error.DiagnosticCode).MessageResourceKey);
    }
    [Theory]
    [InlineData("proxies: []\n")]
    [InlineData("rules: ['MATCH,DIRECT']\n")]
    [InlineData("'proxies': []\n'proxy-groups': []\n'rules': ['MATCH,DIRECT']\n")]
    [InlineData("{proxies: [], proxy-groups: [], rules: ['MATCH,DIRECT']}\n")]
    [InlineData("    proxies: []\n    proxy-groups: []\n    rules: ['MATCH,DIRECT']\n")]
    public void NativeCompatibleProfilesAreNotRejectedByTextualSectionChecks(string input)
    {
        string normalized = MihomoRuntimeConfigurationBuilder.NormalizeConfigurationText(input);
        MihomoProfileShapeValidator.Validate(normalized);
    }

    [Fact]
    public void NormalizationPreservesRootIndentationAndLiteralTrailingLineBreaks()
    {
        const string Input = "    rules: ['MATCH,DIRECT']\r\n    metadata: |+\r\n      line\r\n\r\n";
        string normalized = MihomoRuntimeConfigurationBuilder.NormalizeConfigurationText(Input);
        YamlStream yaml = new();
        yaml.Load(new StringReader(normalized));
        YamlMappingNode root = Assert.IsType<YamlMappingNode>(Assert.Single(yaml.Documents).RootNode);
        Assert.Equal("line\n\n", Assert.IsType<YamlScalarNode>(root.Children[new YamlScalarNode("metadata")]).Value);
    }

    [Fact]
    public async Task MissingBundledCoreDoesNotSilentlySkipValidation()
    {
        string root = Path.Combine(Path.GetTempPath(), "clashsharp-missing-core-" + Guid.NewGuid().ToString("N"));
        CoreConfigurationValidator validator = new(Path.Combine(root, "missing.exe"), Path.Combine(root, "assets"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(root, Path.Combine(root, "config.yaml"), CancellationToken.None));
    }
}
