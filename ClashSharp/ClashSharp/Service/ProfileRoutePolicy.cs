using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClashSharp.Data;
using ClashSharp.MihomoService;
using ClashSharp.Model;
using ClashSharp.Model.Rules;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Service;

/// <summary>Route intent from a single profile, independent of the previous owner's group cache.</summary>
internal sealed class ProfileRoutePolicy
{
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

    internal static ProfileRoutePolicy Parse(string text) => Parse(text, inspectRoutes: false);

    private static ProfileRoutePolicy Parse(string text, bool inspectRoutes)
    {
        YamlMappingNode root = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(text, nameof(text));
        MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(root, nameof(text));
        ProfileRoutePolicy policy = new();
        policy.AddNodes(Items(root, "proxies"));
        bool standaloneExits = policy._nodes.Count > 0;
        Dictionary<string, YamlMappingNode> groups = new(StringComparer.Ordinal);
        foreach (YamlMappingNode group in Items(root, "proxy-groups").OfType<YamlMappingNode>())
        {
            if (Scalar(group, "name") is not { Length: > 0 } name) { continue; }
            policy._groups.Add(name);
            if (inspectRoutes) { groups[name] = group; }
            if (Scalar(group, "type") == "select" && Scalar(group, "default-selected") is { Length: > 0 } selected)
            {
                policy._defaults[name] = selected;
            }
        }
        HashSet<string> possibleProviders = new(StringComparer.Ordinal);
        if (root.Children.TryGetValue("proxy-providers", out YamlNode? providers) && providers is YamlMappingNode map)
        {
            Dictionary<YamlNode, bool> payloads = new(ReferenceEqualityComparer.Instance);
            foreach ((YamlNode key, YamlNode definition) in map.Children)
            {
                if (definition is not YamlMappingNode provider) { continue; }
                bool dynamicSource = Scalar(provider, "type") is "file" or "http";
                policy._hasProvider |= dynamicSource;
                bool hasNodes = false;
                if (provider.Children.TryGetValue("payload", out var payload) && payload is YamlSequenceNode sequence
                    && !payloads.TryGetValue(sequence, out hasNodes))
                {
                    int count = policy._nodes.Count;
                    policy.AddNodes(sequence.Children);
                    payloads[sequence] = hasNodes = policy._nodes.Count > count;
                }
                if (inspectRoutes && (dynamicSource || hasNodes) && key is YamlScalarNode { Value: { } providerName })
                {
                    possibleProviders.Add(providerName);
                }
            }
        }
        HashSet<string> actions = new(StringComparer.Ordinal);
        foreach (YamlScalarNode rule in Items(root, "rules").OfType<YamlScalarNode>())
        {
            if (rule.Value is not { Length: > 0 } value) { continue; }
            policy._hasRules = true;
            if (!MihomoRuleSyntax.TryParse(value, out ParsedMihomoRule parsed)) { continue; }
            if (inspectRoutes) { actions.Add(parsed.Action); }
            if (parsed.Type.Equals("MATCH", StringComparison.OrdinalIgnoreCase))
            {
                policy._match = parsed.Action;
                break;
            }
        }
        if (inspectRoutes)
        {
            policy._hasProxyDefault = policy._match is { } fallback
                && policy.CanReachProxy([fallback], groups, possibleProviders, standaloneExits);
            policy._hasProxyRule = policy._hasProxyDefault
                || policy.CanReachProxy(actions, groups, possibleProviders, standaloneExits);
        }
        return policy;
    }

    // An unrelated rule or unused proxy does not preserve a catch-all route. Inspect potential
    // exits, not the user's live choice. A provider may have real members only after startup.
    private bool CanReachProxy(IEnumerable<string> actions, Dictionary<string, YamlMappingNode> groups,
        HashSet<string> providers, bool standaloneExits)
    {
        HashSet<string> visited = new(StringComparer.Ordinal);
        HashSet<YamlNode> members = new(ReferenceEqualityComparer.Instance);
        HashSet<YamlNode> sources = new(ReferenceEqualityComparer.Instance);
        Stack<string> pending = new(actions);
        while (pending.TryPop(out string? action))
        {
            if (!visited.Add(action) || _local.Contains(action)) { continue; }
            if (!groups.TryGetValue(action, out var group)) { return true; }
            if ((Enabled(group, "include-all") && HasExits)
                || (Enabled(group, "include-all-proxies") && standaloneExits)
                || (Enabled(group, "include-all-providers") && providers.Count > 0))
            {
                return true;
            }
            // Aliased lists can be shared by thousands of groups. Visit each at most once per search.
            if (group.Children.TryGetValue("use", out var use) && use is YamlSequenceNode names && sources.Add(names)
                && names.Children.OfType<YamlScalarNode>().Any(item => item.Value is { } name && providers.Contains(name)))
            {
                return true;
            }
            if (group.Children.TryGetValue("proxies", out var proxies) && proxies is YamlSequenceNode list && members.Add(list))
            {
                foreach (YamlScalarNode member in list.Children.OfType<YamlScalarNode>())
                {
                    if (member.Value is { Length: > 0 } name) { pending.Push(name); }
                }
            }
        }
        return false;

        static bool Enabled(YamlMappingNode group, string key) =>
            Scalar(group, key)?.ToLowerInvariant() is "true" or "yes" or "on" or "1";
    }

    private void AddNodes(IEnumerable<YamlNode> nodes)
    {
        foreach (YamlMappingNode node in nodes.OfType<YamlMappingNode>())
        {
            if (Scalar(node, "name") is not { Length: > 0 } name) { continue; }
            if (Scalar(node, "type")?.ToLowerInvariant() is "direct" or "reject" or "dns" or "rematch")
            {
                _local.Add(name);
            }
            else
            {
                _nodes.Add(name);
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
