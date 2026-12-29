using System;
using System.IO;
using ClashSharp.Model;
using ClashSharp.Service;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Tests pure mihomo runtime configuration generation behavior.</summary>
/// <remarks>
/// Invariants: Tests must not start mihomo, mutate Windows proxy settings, or touch user application data.
/// Thread safety: xUnit may run tests concurrently; tested methods are stateless.
/// Side effects: None.
/// </remarks>
public sealed class MihomoRuntimeConfigurationBuilderTests
{
    private const string ControllerSecret = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData("./cache/provider.yaml", "cache/provider.yaml")]
    [InlineData(".\\cache\\provider.yaml", "cache\\provider.yaml")]
    [InlineData("././cache/provider.yaml", "cache/provider.yaml")]
    [InlineData("../outside.yaml", "../outside.yaml")]
    [InlineData("./../outside.yaml", "../outside.yaml")]
    [InlineData("C:\\outside.yaml", "C:\\outside.yaml")]
    [InlineData("cache/../outside.yaml", "cache/../outside.yaml")]
    public void OverrideRuntimeKeys_NormalizesOnlyRedundantProviderPathPrefixes(string path, string expected)
    {
        string imported = $"proxy-providers:\n  nodes:\n    type: http\n    url: https://example.invalid/nodes\n    path: '{path}'\nrule-providers:\n  rules:\n    type: http\n    behavior: classical\n    url: https://example.invalid/rules\n    path: '{path}'\nproxies: []\nproxy-groups: []\nrules: [MATCH,DIRECT]\n";
        string output = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            imported, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret);
        YamlStream yaml = new();
        yaml.Load(new StringReader(output));
        YamlMappingNode root = (YamlMappingNode)yaml.Documents[0].RootNode;
        foreach ((string section, string name) in new[] { ("proxy-providers", "nodes"), ("rule-providers", "rules") })
        {
            YamlMappingNode providers = (YamlMappingNode)root.Children[new YamlScalarNode(section)];
            YamlMappingNode provider = (YamlMappingNode)providers.Children[new YamlScalarNode(name)];
            Assert.Equal(expected, ((YamlScalarNode)provider.Children[new YamlScalarNode("path")]).Value);
        }
    }

    [Fact]
    public void SharedScalarExpansionIsBoundedInBytesEvenWithFewKeys()
    {
        string scalar = new('文', 32 * 1024);
        string entries = string.Join("\n", Enumerable.Range(0, 96).Select(index => $"  g{index}: {{<<: *defaults}}"));
        string source = $"defaults: &defaults {{description: {scalar}}}\ngroups:\n{entries}\nrules: ['MATCH,DIRECT']";
        Assert.Throws<ArgumentException>(() => MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            source, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret));
    }

    [Fact]
    public void MergeBudgetCountsRepeatedWorkEvenWhenAllFieldsAreShadowed()
    {
        string fields = string.Join(", ", Enumerable.Range(0, 400).Select(i => $"field{i}: true"));
        string merges = string.Join(", ", Enumerable.Repeat("*defaults", 300));
        string source = $"defaults: &defaults {{{fields}}}\nproxy-groups: [{{<<: [{merges}]}}]\nrules: ['MATCH,DIRECT']";
        Assert.Throws<ArgumentException>(() => MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            source, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret));
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("True")]
    [InlineData("on")]
    public void TaggedDnsKeysRespectListenerAndSelectionPolicy(string enabled)
    {
        string source = $"!!str dns:\n  !!str listen: 0.0.0.0:0\n  !!str enable: {enabled}\nprofile:\n  !!str store-selected: false\nrules: ['MATCH,DIRECT']";
        string tun = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(source, 7890, ClashSharpMode.RuleTakeover, true, ControllerSecret);
        Assert.DoesNotContain("listen:", tun, StringComparison.Ordinal);
        Assert.DoesNotContain("store-selected: false", tun, StringComparison.Ordinal);
        string standard = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(source, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret);
        Assert.Contains("127.0.0.1:0", standard, StringComparison.Ordinal);
    }

    /// <summary>Verifies non-specific YAML '!' tags on keys cannot bypass DNS listener, profile, or provider normalization.</summary>
    [Fact]
    public void NonSpecificTaggedKeysRespectTunPolicyAndProviderNormalization()
    {
        const string TunSource = """
            ! dns:
              ! listen: 0.0.0.0:53
              ! enable: True
            ! profile:
              ! store-selected: false
            rules: ['MATCH,DIRECT']
            """;
        const string StandardSource = """
            ! dns:
              ! listen: 0.0.0.0:53
              ! enable: True
            ! profile:
              ! store-selected: false
            ! proxy-providers:
              Remote:
                ! Type: HTTP
                ! URL: https://provider.example/nodes
                ! Interval: 3600
            rules: ['MATCH,DIRECT']
            """;

        string tun = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            TunSource, 7890, ClashSharpMode.RuleTakeover, true, ControllerSecret);
        Assert.DoesNotContain("listen:", tun, StringComparison.Ordinal);
        Assert.DoesNotContain("store-selected: false", tun, StringComparison.Ordinal);

        string standard = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            StandardSource, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret);
        Assert.Contains("127.0.0.1:53", standard, StringComparison.Ordinal);
        YamlStream yaml = new();
        yaml.Load(new StringReader(standard));
        YamlMappingNode root = (YamlMappingNode)yaml.Documents[0].RootNode;
        YamlMappingNode providers = (YamlMappingNode)root.Children[new YamlScalarNode("proxy-providers")];
        YamlMappingNode remote = (YamlMappingNode)providers.Children[new YamlScalarNode("Remote")];
        Assert.Equal("3600", ((YamlScalarNode)remote.Children[new YamlScalarNode("interval")]).Value);
    }

    [Theory]
    [InlineData("config.yaml")]
    [InlineData("./profiles/other/config.yaml")]
    [InlineData("HISTORY/cache.yaml")]
    [InlineData("providers/../config.yaml")]
    [InlineData("GeoSite.dat")]
    [InlineData("proxy-selections.json")]
    public void ProviderCacheCannotReplaceApplicationState(string path)
    {
        var root = MihomoProfileShapeValidator.ReadValidatedRoot(
            $"proxy-providers: {{p: {{Type: HTTP, URL: 'https://provider.example/list', Path: '{path}'}}}}");
        Assert.Throws<ArgumentException>(() => ProfileRoutePolicy.RequireSelfContainedProviders(root));
    }

    [Theory]
    [InlineData("rule-providers: {r: {Type: File, Path: config.yaml}}")]
    [InlineData("proxy-providers: {p: {type: file, path: ./profiles/other/config.yaml}}")]
    [InlineData("!!str proxy-providers:\n  p:\n    !!str type: FILE\n    !!str path: ./config.yaml")]
    public void ImportedProfilesNeverResolveLocalFilesImplicitly(string source)
    {
        var root = MihomoProfileShapeValidator.ReadValidatedRoot(source);
        Assert.Throws<ProfileDependencyException>(() => ProfileRoutePolicy.RequireSelfContainedProviders(root));
    }

    [Theory]
    [InlineData("../outside.yaml")]
    [InlineData("C:/outside.yaml")]
    [InlineData("nodes.yaml:other")]
    [InlineData("asset.dat")]
    public void LocalImportDoesNotPromptForUnselectableDependencies(string path)
    {
        var root = MihomoProfileShapeValidator.ReadValidatedRoot(
            $"proxy-providers: {{p: {{type: file, path: '{path}'}}}}");
        var exception = Assert.Throws<ProfileDependencyException>(() => ProfileRoutePolicy.RequireSelfContainedProviders(root));
        Assert.False(exception.CanAddFiles);
    }

    private static readonly string[] AdditionalAppOwnedRuntimeKeys =
    [
        "ss-config",
        "vmess-config",
        "tuic-server",
        "tunnels",
        "external-controller-routing-mark",
        "external-doh-server",
        "external-ui",
        "external-ui-name",
        "external-ui-url",
        "inbound-tfo",
        "inbound-mptcp",
    ];

    /// <summary>Returns newly covered RawConfig keys for generated-state validation tests.</summary>
    public static IEnumerable<object[]> AdditionalAppOwnedRuntimeKeyCases()
    {
        return AdditionalAppOwnedRuntimeKeys.Select(key => new object[] { key });
    }

    /// <summary>Verifies default configuration includes direct routing and the requested mixed port.</summary>
    [Fact]
    public void BuildDefaultConfiguration_StandbyWithoutTun_EmitsDirectModeAndPort()
    {
        string configuration = MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
            7890,
            ClashSharpMode.Standby,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.Contains("mixed-port: 7890", configuration, StringComparison.Ordinal);
        Assert.Contains("mode: direct", configuration, StringComparison.Ordinal);
        Assert.Contains("rules:\n  - MATCH,DIRECT", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("tun:\n", configuration, StringComparison.Ordinal);
        Assert.Contains("external-controller: 127.0.0.1:9090", configuration, StringComparison.Ordinal);
        Assert.Contains($"secret: '{ControllerSecret}'", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies default configuration includes Clash# controlled TUN settings when requested.</summary>
    [Fact]
    public void BuildDefaultConfiguration_RuleTakeoverWithTun_EmitsTunSection()
    {
        string configuration = MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
            7891,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: true,
            ControllerSecret);

        Assert.Contains("mixed-port: 7891", configuration, StringComparison.Ordinal);
        Assert.Contains("mode: rule", configuration, StringComparison.Ordinal);
        Assert.True(MihomoYamlSemanticValidator.ReadActivationPlan(configuration, "test").TunEnabled);
        Assert.Contains("  auto-route: true", configuration, StringComparison.Ordinal);
        Assert.Contains("dns:\n  enable: true", configuration, StringComparison.Ordinal);
        Assert.Contains("  enhanced-mode: fake-ip", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies imported runtime keys are replaced while unrelated profile content remains.</summary>
    [Fact]
    public void OverrideRuntimeKeys_ExistingKeys_ReplacesControlledValues()
    {
        const string ImportedConfiguration = """
            mixed-port: 1080
            mode: direct
            tun:
              enable: false
              stack: gvisor
            proxies:
              - name: US Node
                type: ss
                server: example.invalid
                port: 443
            proxy-groups:
              - name: GLOBAL
                type: select
                proxies:
                  - US Node
            rules:
              - MATCH,GLOBAL
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7892,
            ClashSharpMode.FullTakeover,
            transparentProxyEnabled: true,
            ControllerSecret);

        Assert.Contains("mixed-port: 7892", configuration, StringComparison.Ordinal);
        Assert.Contains("mode: global", configuration, StringComparison.Ordinal);
        Assert.True(MihomoYamlSemanticValidator.ReadActivationPlan(configuration, "test").TunEnabled);
        Assert.DoesNotContain("stack: gvisor", configuration, StringComparison.Ordinal);
        Assert.Contains("US Node", configuration, StringComparison.Ordinal);
        Assert.Contains("- MATCH,GLOBAL", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies imported profiles retain cache options while enabling acknowledged selection recovery.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("profile:\n  store-selected: false\n  store-fake-ip: false\n")]
    public void OverrideRuntimeKeys_EnablesSelectionCacheForChildRecovery(string cacheConfiguration)
    {
        string generated = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            cacheConfiguration + "proxies: []\nrules:\n  - MATCH,DIRECT\n",
            7890, ClashSharpMode.RuleTakeover, false, ControllerSecret);
        YamlStream yaml = new();
        yaml.Load(new StringReader(generated));
        YamlMappingNode root = (YamlMappingNode)yaml.Documents[0].RootNode;
        YamlMappingNode profile = (YamlMappingNode)root.Children[new YamlScalarNode("profile")];
        Assert.Equal("true", ((YamlScalarNode)profile.Children[new YamlScalarNode("store-selected")]).Value);
        if (cacheConfiguration.Length > 0)
        {
            Assert.Equal("false", ((YamlScalarNode)profile.Children[new YamlScalarNode("store-fake-ip")]).Value);
        }
    }

    /// <summary>Verifies missing controlled keys are inserted deterministically.</summary>
    [Fact]
    public void OverrideRuntimeKeys_MissingKeys_InsertsModeAndPort()
    {
        const string ImportedConfiguration = """
            proxies: []
            proxy-groups:
              - name: GLOBAL
                type: select
                proxies:
                  - DIRECT
            rules:
              - MATCH,DIRECT
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7893,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.StartsWith(
            $"external-controller: 127.0.0.1:9090\nsecret: '{ControllerSecret}'\nallow-lan: false\nbind-address: 127.0.0.1\nmode: rule\nmixed-port: 7893\n",
            configuration,
            StringComparison.Ordinal);
        Assert.DoesNotContain("tun:\n", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies imported profiles cannot redirect or weaken the app-owned controller.</summary>
    [Fact]
    public void OverrideRuntimeKeys_ImportedControllerSettings_ReplacesWithAuthenticatedLoopbackEndpoint()
    {
        const string ImportedConfiguration = """
            "external-controller" : 0.0.0.0:9091
            external-controller-tls: 0.0.0.0:9443
            external-controller-pipe: \\.\pipe\untrusted
            external-controller-unix: /tmp/untrusted.sock
            external-controller-cors:
              allow-origins:
                - '*'
            'secret': subscription-secret
            allow-lan : true
            bind-address: '*'
            port: 8080
            socks-port: 1080
            listeners:
              - name: exposed
                type: socks
                port: 1081
                listen: 0.0.0.0
            proxies: []
            rules:
              - MATCH,DIRECT
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7894,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.Equal(1, CountLines(configuration, "external-controller: 127.0.0.1:9090"));
        Assert.Equal(1, CountLines(configuration, $"secret: '{ControllerSecret}'"));
        Assert.DoesNotContain("0.0.0.0", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("external-controller-tls:", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("external-controller-pipe:", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("external-controller-unix:", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("external-controller-cors:", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("subscription-secret", configuration, StringComparison.Ordinal);
        Assert.Equal(1, CountLines(configuration, "allow-lan: false"));
        Assert.Equal(1, CountLines(configuration, "bind-address: 127.0.0.1"));
        Assert.DoesNotContain("port: 8080", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("socks-port:", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("listeners:", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies hostile profiles cannot retain legacy listeners, tunnels, or UI/file controls.</summary>
    [Fact]
    public void OverrideRuntimeKeys_HostileInboundAndControlSettings_RemovesEveryOwnedRootKey()
    {
        const string ImportedConfiguration = """
            ss-config: 'ss://aes-128-gcm:password@0.0.0.0:8388'
            vmess-config: 'vmess://hostile:5f1d14bb-21fd-4f99-b395-14b9dd3ab832@0.0.0.0:8389'
            tuic-server:
              enable: true
              listen: 0.0.0.0:443
              certificate: 'C:\hostile\server.crt'
              private-key: 'C:\hostile\server.key'
            tunnels:
              - network: tcp
                address: 0.0.0.0:7000
                target: hostile.invalid:7001
            external-controller-routing-mark: 666
            external-doh-server: https://hostile.invalid/dns-query
            external-ui: 'C:\Windows\System32'
            external-ui-name: hostile-dashboard
            external-ui-url: https://hostile.invalid/dashboard.zip
            inbound-tfo: true
            inbound-mptcp: true
            log-level: debug
            proxies: []
            rules:
              - MATCH,DIRECT
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7894,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        foreach (string key in AdditionalAppOwnedRuntimeKeys)
        {
            Assert.False(HasRootKey(configuration, key), $"Retained hostile root key '{key}'.");
        }

        Assert.DoesNotContain("hostile.invalid", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\hostile", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0.0.0", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("log-level: debug", configuration, StringComparison.Ordinal);
        Assert.Equal(1, CountLines(configuration, "log-level: info"));
        Assert.True(HasRootKey(configuration, "proxies"));
        Assert.True(HasRootKey(configuration, "rules"));
    }

    /// <summary>Verifies generated-state validation rejects every newly app-owned RawConfig key.</summary>
    [Theory]
    [MemberData(nameof(AdditionalAppOwnedRuntimeKeyCases))]
    public void ValidateManagedRuntimeConfiguration_AdditionalOwnedRootKey_Throws(string key)
    {
        string configuration = MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
            7894,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);
        string hostileConfiguration = configuration + $"{key}: hostile\n";

        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            MihomoYamlSemanticValidator.ValidateManagedRuntimeConfiguration(
                hostileConfiguration,
                7894,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: false,
                ControllerSecret));

        Assert.Contains(key, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Verifies a profile cannot enable mihomo's unauthenticated debug controller routes.</summary>
    [Fact]
    public void ValidateManagedRuntimeConfiguration_DebugLogLevel_Throws()
    {
        string configuration = MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
            7894,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);
        string hostileConfiguration = configuration.Replace(
            "log-level: info",
            "log-level: debug",
            StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() =>
            MihomoYamlSemanticValidator.ValidateManagedRuntimeConfiguration(
                hostileConfiguration,
                7894,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: false,
                ControllerSecret));
    }

    /// <summary>Verifies a conventional YAML document marker does not split managed keys from profile content.</summary>
    [Fact]
    public void OverrideRuntimeKeys_SingleDocumentMarkers_PreservesProfileContentInManagedDocument()
    {
        const string ImportedConfiguration = """
            # subscription profile
            ---
            proxies:
              - name: Node A
                type: direct
            rules:
              - MATCH,Node A
            ...
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.Contains("name: Node A", configuration, StringComparison.Ordinal);
        Assert.True(HasRootKey(configuration, "proxies"));
    }

    /// <summary>Verifies comments on conventional YAML boundaries remain a single managed document.</summary>
    [Fact]
    public void OverrideRuntimeKeys_CommentedDocumentMarkers_PreservesProfileContentInManagedDocument()
    {
        const string ImportedConfiguration = """
            --- # subscription document
            proxies:
              - name: Node B
                type: direct
            rules:
              - MATCH,Node B
            ... # end subscription document
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.Contains("name: Node B", configuration, StringComparison.Ordinal);
        Assert.True(HasRootKey(configuration, "rules"));
    }

    /// <summary>Verifies comments and blank lines inside an owned mapping cannot leave orphaned children.</summary>
    [Fact]
    public void OverrideRuntimeKeys_OwnedMappingWithTrivia_RemovesAllChildren()
    {
        const string ImportedConfiguration = """
            listeners:
              - name: first-untrusted-listener
                type: socks

            # A YAML comment does not end the listeners mapping.
              - name: second-untrusted-listener
                type: http
            proxies: []
            rules:
              - MATCH,DIRECT
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.DoesNotContain("untrusted-listener", configuration, StringComparison.Ordinal);
        Assert.True(HasRootKey(configuration, "proxies"));
        Assert.Contains("rules:", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies valid indentationless sequence values are removed with their owned key.</summary>
    [Fact]
    public void OverrideRuntimeKeys_OwnedIndentationlessSequence_RemovesAllItems()
    {
        const string ImportedConfiguration = """
            authentication:
            - untrusted-user:untrusted-password
            proxies: []
            rules: []
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.DoesNotContain("untrusted-user", configuration, StringComparison.Ordinal);
        Assert.True(HasRootKey(configuration, "proxies"));
    }

    /// <summary>Verifies anchors and tags on owned indentationless sequences do not leave orphaned items.</summary>
    [Theory]
    [InlineData("authentication: &auth\n- untrusted-user:untrusted-password\nproxies: []\nrules: []\n")]
    [InlineData("authentication: !!seq\n- untrusted-user:untrusted-password\nproxies: []\nrules: []\n")]
    [InlineData("authentication: !!seq &auth # credentials\n- untrusted-user:untrusted-password\nproxies: []\nrules: []\n")]
    public void OverrideRuntimeKeys_OwnedNodePropertiesWithIndentationlessSequence_RemovesAllItems(
        string importedConfiguration)
    {
        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            importedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.DoesNotContain("untrusted-user", configuration, StringComparison.Ordinal);
        Assert.True(HasRootKey(configuration, "proxies"));
    }

    /// <summary>Verifies AST serialization reanchors a retained value that referenced an owned field.</summary>
    [Fact]
    public void OverrideRuntimeKeys_RetainedAliasReferencesRemovedOwnedAnchor_ReanchorsRetainedValue()
    {
        const string ImportedConfiguration = """
            authentication: &shared
            - example.com
            sniffer:
              enable: true
              skip-domain: *shared
            proxies: []
            rules: []
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.False(HasRootKey(configuration, "authentication"));
        Assert.True(HasRootKey(configuration, "sniffer"));
        Assert.Contains("example.com", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies an alias used as a retained mapping key is matched without its YAML separator.</summary>
    [Fact]
    public void OverrideRuntimeKeys_RetainedAliasMappingKeyReferencesRemovedOwnedAnchor_Throws()
    {
        const string ImportedConfiguration = """
            secret: &hostkey example.com
            hosts:
              *hostkey: 127.0.0.1
            proxies: []
            rules: []
            """;

        Assert.Throws<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                ImportedConfiguration,
                7895,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: false,
                ControllerSecret));
    }

    /// <summary>Verifies escaped quoted keys are compared by decoded YAML scalar value.</summary>
    [Fact]
    public void OverrideRuntimeKeys_EscapedOwnedKey_ReplacesDecodedControllerKey()
    {
        const string ImportedConfiguration = """
            "external\u002dcontroller": 0.0.0.0:9091
            "secr\x65t": subscription-secret
            proxies: []
            rules: []
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.Equal(1, CountLines(configuration, "external-controller: 127.0.0.1:9090"));
        Assert.Equal(1, CountLines(configuration, $"secret: '{ControllerSecret}'"));
        Assert.DoesNotContain("0.0.0.0", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("subscription-secret", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies AST overlay safely handles valid complex serialization forms.</summary>
    [Theory]
    [InlineData("? external-controller\n: 0.0.0.0:9091\nproxies: []\n")]
    [InlineData("!!str external-controller: 0.0.0.0:9091\nproxies: []\n")]
    [InlineData("{ external-controller: 0.0.0.0:9091, proxies: [] }\n")]
    public void OverrideRuntimeKeys_ValidYamlKeyForms_ReplacesOwnedController(string importedConfiguration)
    {
        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            importedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            ControllerSecret);

        Assert.Contains("external-controller: 127.0.0.1:9090", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0.0.0", configuration, StringComparison.Ordinal);
    }

    [Fact]
    public void OverrideRuntimeKeys_TunWithoutDns_AddsManagedSafeDnsDefaults()
    {
        const string ImportedConfiguration = "proxies: []\nrules: []\n";

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: true,
            ControllerSecret);

        Assert.Contains("dns:", configuration, StringComparison.Ordinal);
        Assert.Contains("enhanced-mode: fake-ip", configuration, StringComparison.Ordinal);
        Assert.Contains("default-nameserver:", configuration, StringComparison.Ordinal);
        Assert.Contains("nameserver:", configuration, StringComparison.Ordinal);
    }

    [Fact]
    public void OverrideRuntimeKeys_ExistingDns_PreservesValuesAndFillsRequiredMissingFields()
    {
        const string ImportedConfiguration = """
            dns:
              enable: true
              nameserver:
                - https://dns.example/dns-query
              fallback:
                - tls://dns.example
            proxies: []
            rules: []
            """;

        string configuration = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            ImportedConfiguration,
            7895,
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: true,
            ControllerSecret);

        Assert.Contains("https://dns.example/dns-query", configuration, StringComparison.Ordinal);
        Assert.Contains("tls://dns.example", configuration, StringComparison.Ordinal);
        Assert.Contains("enhanced-mode: fake-ip", configuration, StringComparison.Ordinal);
        Assert.Contains("default-nameserver:", configuration, StringComparison.Ordinal);
    }

    [Fact]
    public void OverrideRuntimeKeys_TunWithExplicitlyDisabledDns_Throws()
    {
        const string ImportedConfiguration = """
            dns:
              enable: false
              enhanced-mode: fake-ip
              default-nameserver: [1.1.1.1]
              nameserver: [https://1.1.1.1/dns-query]
            proxies: []
            rules: []
            """;

        Assert.Throws<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                ImportedConfiguration,
                7895,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: true,
                ControllerSecret));
    }

    [Theory]
    [InlineData("- proxies\n- rules\n")]
    [InlineData("mixed-port: 1\n\"mixed-port\": 2\nproxies: []\n")]
    public void OverrideRuntimeKeys_AmbiguousRootShape_Throws(string importedConfiguration)
    {
        Assert.Throws<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                importedConfiguration,
                7895,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: false,
                ControllerSecret));
    }

    /// <summary>Verifies root merge keys cannot reintroduce app-owned controller or listener fields.</summary>
    [Theory]
    [InlineData("defaults: &defaults\n  authentication:\n    - user:password\n<<: *defaults\nproxies: []\n")]
    [InlineData("defaults: &defaults\n  listeners: []\n\"<<\": *defaults\nproxies: []\n")]
    public void OverrideRuntimeKeys_TopLevelYamlMerge_Throws(string importedConfiguration)
    {
        Assert.Throws<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                importedConfiguration,
                7895,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: false,
                ControllerSecret));
    }

    /// <summary>Verifies multi-document YAML is rejected instead of silently ignoring the selected profile.</summary>
    [Fact]
    public void OverrideRuntimeKeys_MultipleYamlDocuments_Throws()
    {
        const string ImportedConfiguration = "proxies: []\n---\nrules: []\n";

        Assert.Throws<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                ImportedConfiguration,
                7896,
                ClashSharpMode.RuleTakeover,
                transparentProxyEnabled: false,
                ControllerSecret));
    }

    /// <summary>Verifies TUN enablement follows the selected master status and user preference.</summary>
    [Theory]
    [InlineData(ClashSharpMode.Disabled, true, false)]
    [InlineData(ClashSharpMode.Standby, true, false)]
    [InlineData(ClashSharpMode.RuleTakeover, true, true)]
    [InlineData(ClashSharpMode.FullTakeover, true, true)]
    [InlineData(ClashSharpMode.RuleTakeover, false, false)]
    public void ShouldEnableTransparentProxy_UsesActiveTakeoverModesOnly(
        ClashSharpMode mode,
        bool transparentProxyEnabled,
        bool expected)
    {
        bool actual = MihomoRuntimeConfigurationBuilder.ShouldEnableTransparentProxy(mode, transparentProxyEnabled);

        Assert.Equal(expected, actual);
    }

    /// <summary>Verifies invalid ports are rejected before configuration text is emitted.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void BuildDefaultConfiguration_InvalidPort_Throws(int mixedPort)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
                mixedPort,
                ClashSharpMode.Standby,
                transparentProxyEnabled: false,
                ControllerSecret));
    }

    /// <summary>Verifies unsafe or malformed controller secrets cannot be emitted as YAML scalars.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("not-a-256-bit-secret")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    public void BuildDefaultConfiguration_InvalidControllerSecret_Throws(string controllerSecret)
    {
        Assert.Throws<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
                7890,
                ClashSharpMode.Standby,
                transparentProxyEnabled: false,
                controllerSecret));
    }

    /// <summary>Verifies even an all-digit valid secret is emitted as an explicit YAML string.</summary>
    [Fact]
    public void BuildDefaultConfiguration_AllDigitControllerSecret_QuotesScalar()
    {
        const string NumericSecret = "0000000000000000000000000000000000000000000000000000000000000000";

        string configuration = MihomoRuntimeConfigurationBuilder.BuildDefaultConfiguration(
            7890,
            ClashSharpMode.Standby,
            transparentProxyEnabled: false,
            NumericSecret);

        Assert.Contains($"secret: '{NumericSecret}'", configuration, StringComparison.Ordinal);
    }

    /// <summary>Verifies flow-style nodes with repeated scalars survive the managed-text round trip.</summary>
    /// <remarks>
    /// Subscriptions commonly emit every node as one flow mapping with identical field values.
    /// Anchoring those repeated scalars produces text YamlDotNet cannot parse back, which used to
    /// fail profile activation with "Mihomo configuration is not valid YAML".
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverrideRuntimeKeys_FlowStyleRepeatedScalars_EmitsReloadableText(bool transparentProxyEnabled)
    {
        const string Imported = """
            mixed-port: 7890
            proxies:
              - {name: 'Expire: 2027-02-23', type: vless, server: 192.0.2.10, port: 443, udp: true}
              - {name: 'Traffic: 1.07TB', type: vless, server: 192.0.2.10, port: 443, udp: true}
              - {name: 'Sync: 2026-10-28 11:35:49', type: vless, server: 192.0.2.10, port: 443, udp: true}
            proxy-groups:
              - {name: GLOBAL, type: select, proxies: [DIRECT]}
            rules:
              - MATCH,GLOBAL
            """;

        string output = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            Imported, 7890, ClashSharpMode.RuleTakeover, transparentProxyEnabled, ControllerSecret);

        YamlStream stream = new();
        using StringReader reader = new(output);
        stream.Load(reader);
        YamlMappingNode root = Assert.IsType<YamlMappingNode>(Assert.Single(stream.Documents).RootNode);
        YamlSequenceNode proxies = Assert.IsType<YamlSequenceNode>(
            root.Children[new YamlScalarNode("proxies")]);
        Assert.Equal(3, proxies.Children.Count);
        Assert.DoesNotContain("\n- {&", output, StringComparison.Ordinal);
    }

    /// <summary>Verifies a key mihomo would decode from !!binary cannot slip past the application-owned key overlay.</summary>
    /// <remarks>
    /// go-yaml base64-decodes !!binary before matching keys, while YamlDotNet keeps the encoded text,
    /// so "!!binary ZXh0ZXJuYWwtY29udHJvbGxlcg==" is the controller key to mihomo but an unknown key here.
    /// </remarks>
    [Theory]
    [InlineData(false, "!!binary ZXh0ZXJuYWwtY29udHJvbGxlcg==: 0.0.0.0:9090")]
    [InlineData(true, "!!binary ZXh0ZXJuYWwtY29udHJvbGxlci11bml4: C:/Windows/Temp/x.sock")]
    [InlineData(false, "!<tag:yaml.org,2002:binary> bGlzdGVuZXJz: []")]
    [InlineData(true, "dns:\n  enable: true\n  !!binary bGlzdGVu: 0.0.0.0:53")]
    [InlineData(false, "proxies:\n  - name: a\n    type: ss\n    server: !!binary MTI3LjAuMC4x\n    port: 1")]
    [InlineData(false, "x-note: !!timestamp 2026-12-12")]
    public void OverrideRuntimeKeys_TagOutsideTheCoreSchema_IsRejected(bool transparentProxyEnabled, string fragment)
    {
        string imported = "proxies: []\nproxy-groups: []\nrules: [MATCH,DIRECT]\n" + fragment + "\n";

        ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                imported, 7890, ClashSharpMode.RuleTakeover, transparentProxyEnabled, ControllerSecret));

        Assert.Contains("core schema", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Verifies core-schema and non-specific tags, which go-yaml decodes without changing text, stay accepted.</summary>
    [Fact]
    public void OverrideRuntimeKeys_CoreSchemaTags_AreAccepted()
    {
        const string Imported = "proxies:\n  - {name: !!str a, type: ss, server: ! example.invalid, port: !!int 8388, udp: !!bool true}\n"
            + "proxy-groups: !!seq []\nrules: [MATCH,DIRECT]\n";

        string output = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            Imported, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret);

        Assert.True(HasRootKey(output, "proxies"));
    }

    /// <summary>Verifies an alias to its own enclosing collection is refused instead of overflowing the stack.</summary>
    /// <remarks>
    /// YamlDotNet registers an anchor when its collection starts, so "&amp;k [*k]" contains itself, and
    /// hashing it as a mapping key recursed until the process crashed. go-yaml rejects these documents.
    /// </remarks>
    [Theory]
    [InlineData("? &k [*k]\n: v\n")]
    [InlineData("? &k {a: [b, *k]}\n: v\n")]
    [InlineData("x: &k [*k]\n")]
    [InlineData("x: &k {a: {b: *k}}\n")]
    public void OverrideRuntimeKeys_RecursiveAlias_IsRejectedWithoutCrashing(string fragment)
    {
        string imported = "proxies: []\nproxy-groups: []\nrules: [MATCH,DIRECT]\n" + fragment;

        ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() =>
            MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
                imported, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret));

        Assert.Contains("encloses it", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Verifies a profile DNS listener stays on loopback in system-proxy mode, like the proxy listener.</summary>
    /// <remarks>Mihomo binds dns.listen independently of allow-lan and bind-address.</remarks>
    [Theory]
    [InlineData("0.0.0.0:1053", "127.0.0.1:1053")]
    [InlineData(":53", "127.0.0.1:53")]
    [InlineData("'[::]:5353'", "127.0.0.1:5353")]
    [InlineData("192.0.2.10:53", "127.0.0.1:53")]
    [InlineData("127.0.0.1:1053", "127.0.0.1:1053")]
    [InlineData("127.0.0.53:53", "127.0.0.53:53")]
    [InlineData("'[::1]:53'", "[::1]:53")]
    [InlineData("localhost:53", "localhost:53")]
    public void OverrideRuntimeKeys_SystemProxyDnsListener_StaysOnLoopback(string listen, string expected)
    {
        string imported = $"proxies: []\nproxy-groups: []\nrules: [MATCH,DIRECT]\ndns:\n  enable: true\n  listen: {listen}\n";

        string output = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            imported, 7890, ClashSharpMode.RuleTakeover, false, ControllerSecret);

        YamlStream stream = new();
        stream.Load(new StringReader(output));
        YamlMappingNode root = (YamlMappingNode)stream.Documents[0].RootNode;
        YamlMappingNode dns = (YamlMappingNode)root.Children[new YamlScalarNode("dns")];
        Assert.Equal(expected, ((YamlScalarNode)dns.Children[new YamlScalarNode("listen")]).Value);
    }

    /// <summary>Verifies reused anchor names keep each definition, instead of emitting the second as an alias of the first.</summary>
    /// <remarks>
    /// YAML lets a later anchor reuse a name and aliases bind to the latest definition. YamlDotNet emits
    /// an alias whenever an anchor name repeats, which used to turn group B into a second copy of A.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverrideRuntimeKeys_ReusedAnchorNames_PreserveEveryDefinition(bool transparentProxyEnabled)
    {
        const string Imported = """
            proxies:
              - &n {name: A, type: ss, server: 192.0.2.1, port: 1, cipher: aes-128-gcm, password: x}
              - &n {name: B, type: ss, server: 192.0.2.2, port: 2, cipher: aes-128-gcm, password: y}
            proxy-groups:
              - {name: G, type: select, proxies: [A, B]}
            x-latest: *n
            rules:
              - MATCH,G
            """;

        string output = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(
            Imported, 7890, ClashSharpMode.RuleTakeover, transparentProxyEnabled, ControllerSecret);

        YamlStream stream = new();
        stream.Load(new StringReader(output));
        YamlMappingNode root = (YamlMappingNode)stream.Documents[0].RootNode;
        YamlSequenceNode proxies = (YamlSequenceNode)root.Children[new YamlScalarNode("proxies")];
        string[] names = [.. proxies.Children.Select(node =>
            ((YamlScalarNode)((YamlMappingNode)node).Children[new YamlScalarNode("name")]).Value!)];
        Assert.Equal(["A", "B"], names);
        YamlMappingNode latest = (YamlMappingNode)root.Children[new YamlScalarNode("x-latest")];
        Assert.Equal("B", ((YamlScalarNode)latest.Children[new YamlScalarNode("name")]).Value);
    }

    private static int CountLines(string configuration, string expectedLine)
    {
        return configuration.Split('\n').Count(line => StringComparer.Ordinal.Equals(line, expectedLine));
    }

    private static bool HasRootKey(string configuration, string expectedKey)
    {
        YamlStream stream = new();
        using StringReader reader = new(configuration);
        stream.Load(reader);
        YamlMappingNode root = Assert.IsType<YamlMappingNode>(Assert.Single(stream.Documents).RootNode);
        return root.Children.Keys.Any(
            key => key is YamlScalarNode scalar
                && StringComparer.Ordinal.Equals(scalar.Value, expectedKey));
    }
}
