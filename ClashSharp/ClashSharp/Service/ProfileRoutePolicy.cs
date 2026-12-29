using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ClashSharp.Data;
using ClashSharp.MihomoService;
using ClashSharp.Model;
using ClashSharp.Model.Rules;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Service;

/// <summary>Route intent from a single profile, independent of the previous owner's group cache.</summary>
internal sealed class ProfileRoutePolicy
{
    private static readonly TimeSpan FilterRegexTimeout = TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<string, string> _defaults = new(StringComparer.Ordinal);
    private readonly List<string> _groups = [];
    private readonly HashSet<string> _local = new(StringComparer.Ordinal)
        { "DIRECT", "REJECT", "REJECT-DROP", "PASS", "PASS-RULE", "COMPATIBLE", "GLOBAL" };
    private readonly List<string> _nodes = [];
    private string? _match;
    private bool _hasProvider;
    private bool _hasRules;
    private bool _hasProxyRule;
    private bool _hasProxyDefault;

    private readonly record struct ProxyNodeDescriptor(string Name, string Type);
    private readonly record struct RuleTarget(bool IsSubRule, string Target);

    internal static ProfileRoutePolicy Parse(string text) => Parse(text, inspectRoutes: false);

    private static ProfileRoutePolicy Parse(string text, bool inspectRoutes)
    {
        YamlMappingNode root = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(text, nameof(text));
        MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(root, nameof(text));
        ProfileRoutePolicy policy = new();
        List<ProxyNodeDescriptor> standaloneNodes = [];
        policy.AddNodes(Items(root, "proxies"), inspectRoutes ? standaloneNodes : null);
        Dictionary<string, YamlMappingNode> groups = new(StringComparer.Ordinal);
        foreach (YamlMappingNode group in Items(root, "proxy-groups").OfType<YamlMappingNode>())
        {
            if (Scalar(group, "name") is not { Length: > 0 } name) { continue; }
            policy._groups.Add(name);
            if (inspectRoutes) { groups[name] = group; }
            if (string.Equals(Scalar(group, "type"), "select", StringComparison.OrdinalIgnoreCase)
                && Scalar(group, "default-selected") is { Length: > 0 } selected)
            {
                policy._defaults[name] = selected;
            }
        }
        HashSet<string> dynamicProviders = new(StringComparer.Ordinal);
        Dictionary<string, List<ProxyNodeDescriptor>> inlineProviderNodes = new(StringComparer.Ordinal);
        if (root.Children.TryGetValue("proxy-providers", out YamlNode? providers) && providers is YamlMappingNode map)
        {
            Dictionary<YamlNode, List<ProxyNodeDescriptor>> payloads = new(ReferenceEqualityComparer.Instance);
            foreach ((YamlNode key, YamlNode definition) in map.Children)
            {
                if (definition is not YamlMappingNode provider) { continue; }
                bool dynamicSource = Scalar(provider, "type")?.ToLowerInvariant() is "file" or "http";
                policy._hasProvider |= dynamicSource;
                List<ProxyNodeDescriptor>? providerNodes = null;
                if (provider.Children.TryGetValue("payload", out var payload) && payload is YamlSequenceNode sequence)
                {
                    if (!payloads.TryGetValue(sequence, out providerNodes))
                    {
                        providerNodes = [];
                        policy.AddNodes(sequence.Children, inspectRoutes ? providerNodes : null);
                        payloads[sequence] = providerNodes;
                    }
                }
                if (inspectRoutes && key is YamlScalarNode { Value: { } providerName })
                {
                    if (dynamicSource) { dynamicProviders.Add(providerName); }
                    else if (providerNodes is { Count: > 0 }) { inlineProviderNodes[providerName] = providerNodes; }
                }
            }
        }
        Dictionary<string, List<RuleTarget>> subRules = new(StringComparer.Ordinal);
        if (inspectRoutes && root.Children.TryGetValue("sub-rules", out YamlNode? subRulesNode)
            && subRulesNode is YamlMappingNode subRulesMap)
        {
            foreach ((YamlNode key, YamlNode value) in subRulesMap.Children)
            {
                if (key is not YamlScalarNode { Value: { Length: > 0 } subName } || value is not YamlSequenceNode seq)
                {
                    continue;
                }
                List<RuleTarget> targets = [];
                foreach (YamlScalarNode subRule in seq.Children.OfType<YamlScalarNode>())
                {
                    if (subRule.Value is not { Length: > 0 } subValue
                        || !MihomoRuleSyntax.TryParse(subValue, out ParsedMihomoRule parsedSub))
                    {
                        continue;
                    }
                    bool isSub = parsedSub.Type.Equals("SUB-RULE", StringComparison.OrdinalIgnoreCase);
                    targets.Add(new RuleTarget(isSub, parsedSub.Action));
                    if (parsedSub.Type.Equals("MATCH", StringComparison.OrdinalIgnoreCase)) { break; }
                }
                subRules[subName] = targets;
            }
        }
        List<RuleTarget> actions = [];
        RuleTarget? matchTarget = null;
        foreach (YamlScalarNode rule in Items(root, "rules").OfType<YamlScalarNode>())
        {
            if (rule.Value is not { Length: > 0 } value) { continue; }
            policy._hasRules = true;
            if (!MihomoRuleSyntax.TryParse(value, out ParsedMihomoRule parsed)) { continue; }
            bool isSubRule = parsed.Type.Equals("SUB-RULE", StringComparison.OrdinalIgnoreCase);
            RuleTarget target = new(isSubRule, parsed.Action);
            if (inspectRoutes) { actions.Add(target); }
            if (parsed.Type.Equals("MATCH", StringComparison.OrdinalIgnoreCase))
            {
                policy._match = parsed.Action;
                matchTarget = target;
                break;
            }
        }
        if (inspectRoutes)
        {
            policy._hasProxyDefault = matchTarget is { } fallback
                && policy.CanReachProxy([fallback], groups, subRules, dynamicProviders, inlineProviderNodes, standaloneNodes);
            policy._hasProxyRule = policy._hasProxyDefault
                || policy.CanReachProxy(actions, groups, subRules, dynamicProviders, inlineProviderNodes, standaloneNodes);
        }
        return policy;
    }

    // An unrelated rule or unused proxy does not preserve a catch-all route. Inspect potential
    // exits, not the user's live choice. A provider may have real members only after startup.
    private bool CanReachProxy(
        IEnumerable<RuleTarget> initialTargets,
        Dictionary<string, YamlMappingNode> groups,
        Dictionary<string, List<RuleTarget>> subRules,
        HashSet<string> dynamicProviders,
        Dictionary<string, List<ProxyNodeDescriptor>> inlineProviderNodes,
        List<ProxyNodeDescriptor> standaloneNodes)
    {
        HashSet<string> visitedGroups = new(StringComparer.Ordinal);
        HashSet<string> visitedSubRules = new(StringComparer.Ordinal);
        HashSet<YamlNode> members = new(ReferenceEqualityComparer.Instance);
        Stack<RuleTarget> pending = new(initialTargets);
        while (pending.TryPop(out RuleTarget item))
        {
            if (item.IsSubRule)
            {
                if (!visitedSubRules.Add(item.Target)) { continue; }
                if (subRules.TryGetValue(item.Target, out List<RuleTarget>? subTargets))
                {
                    foreach (RuleTarget subTarget in subTargets) { pending.Push(subTarget); }
                }
                continue;
            }

            string action = item.Target;
            if (!visitedGroups.Add(action) || _local.Contains(action)) { continue; }
            if (!groups.TryGetValue(action, out var group)) { return true; }
            if (GroupHasDynamicOrFilteredProxy(group, dynamicProviders, inlineProviderNodes, standaloneNodes))
            {
                return true;
            }
            if (group.Children.TryGetValue("proxies", out var proxies) && proxies is YamlSequenceNode list && members.Add(list))
            {
                foreach (YamlScalarNode member in list.Children.OfType<YamlScalarNode>())
                {
                    if (member.Value is { Length: > 0 } name) { pending.Push(new RuleTarget(false, name)); }
                }
            }
        }
        return false;
    }

    private bool GroupHasDynamicOrFilteredProxy(
        YamlMappingNode group,
        HashSet<string> dynamicProviders,
        Dictionary<string, List<ProxyNodeDescriptor>> inlineProviderNodes,
        List<ProxyNodeDescriptor> standaloneNodes)
    {
        bool includeAll = Enabled(group, "include-all");
        bool includeAllProxies = includeAll || Enabled(group, "include-all-proxies");
        bool includeAllProviders = includeAll || Enabled(group, "include-all-providers");
        List<string> explicitProviders = [];
        if (group.Children.TryGetValue("use", out var use) && use is YamlSequenceNode names)
        {
            foreach (YamlScalarNode item in names.Children.OfType<YamlScalarNode>())
            {
                if (item.Value is { Length: > 0 } providerName) { explicitProviders.Add(providerName); }
            }
        }

        // Unresolved dynamic providers (file/http) cannot have their members filtered statically.
        if ((includeAllProviders && dynamicProviders.Count > 0)
            || explicitProviders.Any(dynamicProviders.Contains))
        {
            return true;
        }

        List<ProxyNodeDescriptor> candidates = [];
        if (includeAllProxies) { candidates.AddRange(standaloneNodes); }
        if (includeAllProviders)
        {
            foreach (List<ProxyNodeDescriptor> providerList in inlineProviderNodes.Values)
            {
                candidates.AddRange(providerList);
            }
        }
        else
        {
            foreach (string providerName in explicitProviders)
            {
                if (inlineProviderNodes.TryGetValue(providerName, out List<ProxyNodeDescriptor>? providerList))
                {
                    candidates.AddRange(providerList);
                }
            }
        }

        if (candidates.Count == 0) { return false; }

        Regex? includeFilter = TryCompileFilter(Scalar(group, "filter"), out bool includeInvalid);
        Regex? excludeFilter = TryCompileFilter(Scalar(group, "exclude-filter"), out bool excludeInvalid);
        HashSet<string>? excludedTypes = ParseExcludedTypes(Scalar(group, "exclude-type"));
        if (includeInvalid || excludeInvalid) { return true; }

        foreach (ProxyNodeDescriptor candidate in candidates)
        {
            if (_local.Contains(candidate.Name)) { continue; }
            if (excludedTypes is not null && candidate.Type.Length > 0 && excludedTypes.Contains(candidate.Type))
            {
                continue;
            }
            if (includeFilter is not null && !SafeIsMatch(includeFilter, candidate.Name, fallbackOnTimeout: true))
            {
                continue;
            }
            if (excludeFilter is not null && SafeIsMatch(excludeFilter, candidate.Name, fallbackOnTimeout: false))
            {
                continue;
            }
            return true;
        }
        return false;

        static bool Enabled(YamlMappingNode mapping, string key) =>
            Scalar(mapping, key)?.ToLowerInvariant() is "true" or "yes" or "on" or "1";
    }

    private static Regex? TryCompileFilter(string? pattern, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrEmpty(pattern)) { return null; }
        try
        {
            // Mihomo uses Go regexp (RE2) which supports (?i) inline flags and defaults to case-sensitive.
            return new Regex(pattern, RegexOptions.CultureInvariant, FilterRegexTimeout);
        }
        catch (ArgumentException)
        {
            invalid = true;
            return null;
        }
    }

    private static bool SafeIsMatch(Regex regex, string value, bool fallbackOnTimeout)
    {
        try { return regex.IsMatch(value); }
        catch (RegexMatchTimeoutException) { return fallbackOnTimeout; }
    }

    private static HashSet<string>? ParseExcludedTypes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) { return null; }
        HashSet<string> excluded = new(StringComparer.OrdinalIgnoreCase);
        foreach (string part in raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            excluded.Add(part);
        }
        return excluded.Count > 0 ? excluded : null;
    }

    private void AddNodes(IEnumerable<YamlNode> nodes, List<ProxyNodeDescriptor>? collector = null)
    {
        foreach (YamlMappingNode node in nodes.OfType<YamlMappingNode>())
        {
            if (Scalar(node, "name") is not { Length: > 0 } name) { continue; }
            string type = Scalar(node, "type") ?? string.Empty;
            if (type.ToLowerInvariant() is "direct" or "reject" or "dns" or "rematch")
            {
                _local.Add(name);
            }
            else
            {
                _nodes.Add(name);
                collector?.Add(new ProxyNodeDescriptor(name, type));
            }
        }
    }

    private static IEnumerable<YamlNode> Items(YamlMappingNode root, string key) =>
        root.Children.TryGetValue(key, out YamlNode? node) && node is YamlSequenceNode sequence ? sequence.Children : [];

    private static string? Scalar(YamlMappingNode root, string key) =>
        root.Children.TryGetValue(key, out YamlNode? node) && node is YamlScalarNode scalar ? scalar.Value : null;

    private bool HasExits => _nodes.Count > 0 || _hasProvider;

    // Inspect only the path string. The file picker must never be initialized from untrusted YAML.
    internal static string GetLocalProviderPath(YamlMappingNode provider)
    {
        if (Scalar(provider, "path") is not { Length: > 0 } relative || Path.IsPathRooted(relative)
            || relative.Contains(':') || relative.Split('/', '\\').Contains("..")
            || relative.Any(char.IsControl) || provider.Children.ContainsKey("url") || provider.Children.ContainsKey("payload")
            || (provider.Children.TryGetValue("format", out YamlNode? format) && format is not YamlScalarNode { Value: "yaml" }))
        {
            throw new ProfileDependencyException();
        }
        return relative;
    }

    /// <summary>Only explicit multi-file import may resolve a file provider. It stores the selected bytes inline.</summary>
    internal static void RequireSelfContainedProviders(YamlMappingNode root)
    {
        MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(root, nameof(root));
        foreach (string section in new[] { "proxy-providers", "rule-providers" })
        {
            if (!root.Children.TryGetValue(section, out YamlNode? node) || node is not YamlMappingNode providers) { continue; }
            foreach (YamlMappingNode provider in providers.Children.Values.OfType<YamlMappingNode>())
            {
                string? type = Scalar(provider, "type");
                if (type == "file")
                {
                    string relative = GetLocalProviderPath(provider);
                    throw new ProfileDependencyException(LocalProfileFiles.AcceptsExtension(Path.GetExtension(relative)));
                }
                if (type != "http" || !provider.Children.ContainsKey("path")) { continue; }

                // An ordinary app-owned core also writes provider caches. A subscription
                // cannot choose another profile, history entry or live state file as a cache.
                string path = Scalar(provider, "path") ?? string.Empty;
                while (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith(".\\", StringComparison.Ordinal))
                {
                    path = path[2..];
                }
                if (path.Length == 0) { continue; }
                string[] parts;
                try { parts = MihomoServiceConfigurationTrustValidator.ValidateProviderRelativePath(path); }
                catch (MihomoServiceConfigurationTrustException failure)
                {
                    throw new ArgumentException("Invalid provider cache path.", nameof(root), failure);
                }
                if (!MihomoUserFilePolicy.IsPortableRelativePath(path)
                    || parts[0].ToLowerInvariant() is "profiles" or "history" or "proxy-selections.json"
                    || CoreConfigurationGeoDataLease.IsRootCache(parts[0]))
                {
                    throw new ArgumentException("The provider cache conflicts with application state.", nameof(root));
                }
            }
        }
    }

    /// <summary>Guards the subscription path only. An explicitly imported local direct configuration is valid.</summary>
    internal static void CheckReplacement(string? previous, string candidate)
    {
        if (string.IsNullOrWhiteSpace(previous) || string.Equals(previous, candidate, StringComparison.Ordinal)) { return; }
        ProfileRoutePolicy prior;
        try { prior = Parse(previous, inspectRoutes: true); }
        catch (ArgumentException) { return; } // A damaged source must be replaceable.
        if (!prior.HasExits) { return; }
        ProfileRoutePolicy next = Parse(candidate, inspectRoutes: true);
        if (!next.HasExits || (prior._hasRules && !next._hasRules) || (prior._hasProxyRule && !next._hasProxyRule)
            || (prior._hasProxyDefault && !next._hasProxyDefault))
        {
            throw new SubscriptionRouteLossException();
        }
    }

    internal string InitialSelection(MihomoProxyGroup group, RuntimeConfigurationActivationPlan plan,
        IReadOnlyDictionary<string, MihomoProxyGroup> groups, IReadOnlyDictionary<string, string> saved)
    {
        if (_defaults.TryGetValue(group.Name, out string? declared) && group.Candidates.Contains(declared, StringComparer.Ordinal))
        {
            return declared;
        }

        if (group.Name != "GLOBAL" || plan.Mode != ClashSharpMode.FullTakeover || !HasExits
            || _groups.Contains("GLOBAL", StringComparer.Ordinal))
        {
            return group.Candidates[0];
        }

        // Only choose among the live core's actual candidates. A configured GLOBAL or a saved
        // selection (including DIRECT) is authoritative. Never guess which cached group is active.
        HashSet<string> candidates = new(group.Candidates, StringComparer.Ordinal);
        foreach (string name in _groups.Concat(_nodes).Prepend(_match ?? string.Empty).Concat(group.Candidates).Distinct(StringComparer.Ordinal))
        {
            if (candidates.Contains(name) && LeadsToProxy(name, groups, saved)) { return name; }
        }
        throw new SubscriptionRouteLossException();
    }

    private bool LeadsToProxy(string name, IReadOnlyDictionary<string, MihomoProxyGroup> groups,
        IReadOnlyDictionary<string, string> saved)
    {
        HashSet<string> visited = new(StringComparer.Ordinal);
        Stack<string> pending = new();
        pending.Push(name);
        while (pending.TryPop(out string? current))
        {
            if (string.IsNullOrWhiteSpace(current) || _local.Contains(current) || !visited.Add(current)) { continue; }
            if (!groups.TryGetValue(current, out MihomoProxyGroup group)) { return true; }
            if (saved.TryGetValue(current, out string? choice) && group.Candidates.Contains(choice, StringComparer.Ordinal))
            {
                pending.Push(choice);
            }
            else if (group.Type == "Selector")
            {
                if (group.Candidates.Count == 0) { continue; }
                pending.Push(_defaults.TryGetValue(current, out string? declared) && group.Candidates.Contains(declared, StringComparer.Ordinal)
                    ? declared : group.Candidates[0]);
            }
            else if (group.CurrentSelection == "COMPATIBLE" || string.IsNullOrWhiteSpace(group.CurrentSelection))
            {
                // Automatic groups may be waiting for the first health check. A concrete
                // member is still usable, but never choose a group made solely of local routes.
                foreach (string candidate in group.Candidates) { pending.Push(candidate); }
            }
            else { pending.Push(group.CurrentSelection); }
        }
        return false;
    }
}
