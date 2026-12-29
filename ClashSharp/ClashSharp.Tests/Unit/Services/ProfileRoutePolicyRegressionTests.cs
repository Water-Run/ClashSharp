using ClashSharp.Model;
using ClashSharp.Model.Rules;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Regression tests for route-loss analysis across sub-rules, group filters, and case-insensitive syntax.</summary>
public sealed class ProfileRoutePolicyRegressionTests
{
    private const string BaselineProfile = """
        proxies:
          - {name: US-1, type: ss, server: 192.0.2.1, port: 443, cipher: aes-128-gcm, password: x}
        proxy-groups:
          - {name: Main, type: select, proxies: [US-1, DIRECT]}
        rules:
          - MATCH,Main
        """;

    [Fact]
    public void CheckReplacement_SubRuleRoutingOnlyToDirect_ThrowsRouteLoss()
    {
        const string DirectSubRuleProfile = """
            proxies:
              - {name: US-1, type: ss, server: 192.0.2.1, port: 443, cipher: aes-128-gcm, password: x}
            sub-rules:
              corp:
                - DOMAIN-SUFFIX,example.com,DIRECT
                - MATCH,REJECT
            rules:
              - SUB-RULE,(DOMAIN-SUFFIX,example.com),corp
              - MATCH,DIRECT
            """;

        Assert.Throws<SubscriptionRouteLossException>(() =>
            ProfileRoutePolicy.CheckReplacement(BaselineProfile, DirectSubRuleProfile));
    }

    [Fact]
    public void CheckReplacement_SubRuleRoutingToProxyGroup_AcceptsReplacement()
    {
        const string ProxySubRuleProfile = """
            proxies:
              - {name: US-1, type: ss, server: 192.0.2.1, port: 443, cipher: aes-128-gcm, password: x}
            proxy-groups:
              - {name: Main, type: select, proxies: [US-1]}
            sub-rules:
              corp:
                - MATCH,Main
            rules:
              - SUB-RULE,(DOMAIN-SUFFIX,example.com),corp
              - MATCH,Main
            """;

        ProfileRoutePolicy.CheckReplacement(BaselineProfile, ProxySubRuleProfile);
    }

    [Theory]
    [InlineData("filter: '^JP-'")]
    [InlineData("exclude-filter: '^US-'")]
    [InlineData("exclude-type: 'ss|trojan'")]
    public void CheckReplacement_GroupFiltersExcludingEveryStaticNode_ThrowsRouteLoss(string filterLine)
    {
        string filteredOut = $$"""
            proxies:
              - {name: US-1, type: ss, server: 192.0.2.1, port: 443, cipher: aes-128-gcm, password: x}
            proxy-groups:
              - name: Main
                type: Select
                include-all-proxies: true
                {{filterLine}}
            rules:
              - MATCH,Main
            """;

        Assert.Throws<SubscriptionRouteLossException>(() =>
            ProfileRoutePolicy.CheckReplacement(BaselineProfile, filteredOut));
    }

    [Fact]
    public void CheckReplacement_SharedProviderAnchorWithDifferentFilters_EvaluatesEachGroupIndependently()
    {
        const string SharedUseAnchor = """
            proxy-providers:
              Static:
                type: inline
                payload:
                  - {name: US-1, type: ss, server: 192.0.2.1, port: 443, cipher: aes-128-gcm, password: x}
            proxy-groups:
              - name: EmptyFilter
                type: select
                use: &shared [Static]
                filter: '^JP-'
              - name: MatchingFilter
                type: select
                use: *shared
                filter: '^US-'
              - name: Main
                type: select
                proxies: [EmptyFilter, MatchingFilter]
            rules:
              - MATCH,Main
            """;

        ProfileRoutePolicy.CheckReplacement(BaselineProfile, SharedUseAnchor);
    }

    [Theory]
    [InlineData("IP-CIDR,10.0.0.0/8,DIRECT,NO-RESOLVE", "IP-CIDR", "10.0.0.0/8", "DIRECT")]
    [InlineData("IP-CIDR,10.0.0.0/8,Main,SRC,No-Resolve", "IP-CIDR", "10.0.0.0/8", "Main")]
    public void RuleSyntax_StripsCaseInsensitiveRuleOptions(
        string raw,
        string expectedType,
        string expectedPayload,
        string expectedAction)
    {
        Assert.True(MihomoRuleSyntax.TryParse(raw, out ParsedMihomoRule parsed));
        Assert.Equal(expectedType, parsed.Type);
        Assert.Equal(expectedPayload, parsed.Payload);
        Assert.Equal(expectedAction, parsed.Action);
    }
}
