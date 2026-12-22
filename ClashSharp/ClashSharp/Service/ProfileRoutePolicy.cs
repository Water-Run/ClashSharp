using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        foreach (YamlMappingNode node in Items(root, "proxies").OfType<YamlMappingNode>())
        {
            if (Scalar(node, "name") is not { Length: > 0 } name) { continue; }
            if (Scalar(node, "type") is "direct" or "reject" or "dns" or "rematch")
            {
                policy._local.Add(name);
            }
            else
            {
                policy._nodes.Add(name);
            }
        }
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
            policy._hasProvider = map.Children.Values.OfType<YamlMappingNode>().Any(provider =>
                Scalar(provider, "type") is "file" or "http" || Items(provider, "payload").Any());
        }
        foreach (YamlScalarNode rule in Items(root, "rules").OfType<YamlScalarNode>())
        {
            if (rule.Value is not { Length: > 0 } value) { continue; }
            policy._hasRules = true;
            if (!MihomoRuleSyntax.TryParse(value, out ParsedMihomoRule parsed)) { continue; }
            policy._hasProxyRule |= !policy._local.Contains(parsed.Action);
            if (parsed.Type == "MATCH")
            {
                policy._match = parsed.Action;
                break;
            }
        }
        return policy;
    }

    private static IEnumerable<YamlNode> Items(YamlMappingNode root, string key) =>
        root.Children.TryGetValue(key, out YamlNode? node) && node is YamlSequenceNode sequence ? sequence.Children : [];

    private static string? Scalar(YamlMappingNode root, string key) =>
        root.Children.TryGetValue(key, out YamlNode? node) && node is YamlScalarNode scalar ? scalar.Value : null;

    private bool HasExits => _nodes.Count > 0 || _hasProvider;

    /// <summary>A valid provider path alone does not prove the referenced file was imported.</summary>
    internal static void EnsureProviderFiles(YamlMappingNode root, string? directory)
    {
        if (!root.Children.ContainsKey("proxy-providers") && !root.Children.ContainsKey("rule-providers")) { return; }
        MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(root, nameof(root));
        foreach (string section in new[] { "proxy-providers", "rule-providers" })
        {
            if (!root.Children.TryGetValue(section, out YamlNode? node) || node is not YamlMappingNode providers) { continue; }
            foreach (YamlMappingNode provider in providers.Children.Values.OfType<YamlMappingNode>())
            {
                if (Scalar(provider, "type") != "file") { continue; }
                string path = Scalar(provider, "path") ?? string.Empty;
                while (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith(".\\", StringComparison.Ordinal))
                {
                    path = path[2..];
                }
                if (directory is null || string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':')
                    || path.Split('/', '\\').Contains("..") || !File.Exists(Path.Combine(directory, path)))
                {
                    throw new ProfileDependencyException();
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
        foreach (string name in _groups.Concat(_nodes).Prepend(_match ?? string.Empty))
        {
            if (candidates.Contains(name) && LeadsToProxy(name, groups, saved)) { return name; }
        }
        throw new SubscriptionRouteLossException();
    }

    private bool LeadsToProxy(string name, IReadOnlyDictionary<string, MihomoProxyGroup> groups,
        IReadOnlyDictionary<string, string> saved)
    {
        HashSet<string> visited = new(StringComparer.Ordinal);
        while (groups.TryGetValue(name, out MihomoProxyGroup group))
        {
            if (!visited.Add(name) || group.Candidates.Count == 0) { return false; }
            if (saved.TryGetValue(name, out string? choice) && group.Candidates.Contains(choice, StringComparer.Ordinal))
            {
                name = choice;
            }
            else if (group.Type == "Selector")
            {
                name = _defaults.TryGetValue(name, out string? declared) && group.Candidates.Contains(declared, StringComparer.Ordinal)
                    ? declared : group.Candidates[0];
            }
            else { name = group.CurrentSelection; }
        }
        return !string.IsNullOrWhiteSpace(name) && !_local.Contains(name);
    }
}
