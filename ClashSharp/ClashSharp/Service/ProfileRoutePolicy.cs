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

    internal static ProfileRoutePolicy Parse(string text)
    {
        YamlMappingNode root = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(text, nameof(text));
        MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(root, nameof(text));
        ProfileRoutePolicy policy = new();
        policy.AddNodes(Items(root, "proxies"));
        foreach (YamlMappingNode group in Items(root, "proxy-groups").OfType<YamlMappingNode>())
        {
            if (Scalar(group, "name") is not { Length: > 0 } name) { continue; }
            policy._groups.Add(name);
            if (Scalar(group, "type") == "select" && Scalar(group, "default-selected") is { Length: > 0 } selected)
            {
                policy._defaults[name] = selected;
            }
        }
        if (root.Children.TryGetValue("proxy-providers", out YamlNode? providers) && providers is YamlMappingNode map)
        {
            foreach (YamlMappingNode provider in map.Children.Values.OfType<YamlMappingNode>())
            {
                policy._hasProvider |= Scalar(provider, "type") is "file" or "http";
                policy.AddNodes(Items(provider, "payload"));
            }
        }
        foreach (YamlScalarNode rule in Items(root, "rules").OfType<YamlScalarNode>())
        {
            if (rule.Value is not { Length: > 0 } value) { continue; }
            policy._hasRules = true;
            if (!MihomoRuleSyntax.TryParse(value, out ParsedMihomoRule parsed)) { continue; }
            policy._hasProxyRule |= !policy._local.Contains(parsed.Action);
            if (parsed.Type.Equals("MATCH", StringComparison.OrdinalIgnoreCase))
            {
                policy._match = parsed.Action;
                break;
            }
        }
        return policy;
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
        try { prior = Parse(previous); }
        catch (ArgumentException) { return; } // A damaged source must be replaceable.
        if (!prior.HasExits) { return; }
        ProfileRoutePolicy next = Parse(candidate);
        if (!next.HasExits || (prior._hasRules && !next._hasRules) || (prior._hasProxyRule && !next._hasProxyRule))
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
