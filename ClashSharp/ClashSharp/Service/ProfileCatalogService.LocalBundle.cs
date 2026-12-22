using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Imports only explicitly picked files. Store one self-contained snapshot for both owners and history.</summary>
    internal async Task<ProfileImportResult> ImportLocalBundleAsync(
        IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count is < 2 or > 64) { throw new ProfileDependencyException(); }
        string[] selected = [.. files];
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(), async (_, token) =>
            {
                (string file, string content) = await ReadLocalBundleAsync(selected, token).ConfigureAwait(false);
                return await ImportLocalProfileCoordinatedAsync(file, token, content).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
    }

    Task<ProfileImportResult> IProfileCatalog.ImportLocalBundleAsync(IReadOnlyList<string> files, CancellationToken token)
        => ImportLocalBundleAsync(files, token);

    private static async Task<(string File, string Content)> ReadLocalBundleAsync(
        string[] files, CancellationToken cancellationToken)
    {
        Dictionary<string, YamlMappingNode> documents = new(StringComparer.OrdinalIgnoreCase);
        string? main = null;
        int remaining = MaxProfileConfigurationBytes;
        foreach (string file in files)
        {
            string path = Path.GetFullPath(file);
            string content = await ReadBoundedUtf8FileAsync(path, cancellationToken).ConfigureAwait(false);
            remaining -= Encoding.UTF8.GetByteCount(content);
            if (remaining < 0) { throw new ProfileDependencyException(); }
            YamlMappingNode root = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(content, nameof(files));
            MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(root, nameof(files));
            if (!documents.TryAdd(path, root)) { throw new ProfileDependencyException(); }
            if (LocalProviders(root).Any())
            {
                if (main is not null) { throw new ProfileDependencyException(); }
                main = path;
            }
        }
        if (main is null) { throw new ProfileDependencyException(); }
        string directory = Path.GetDirectoryName(main)!;
        YamlMappingNode profile = documents[main];
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase) { main };
        foreach ((YamlMappingNode provider, string key) in LocalProviders(profile).ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!provider.Children.TryGetValue("path", out YamlNode? value)
                || value is not YamlScalarNode { Value: { Length: > 0 } relative }
                || Path.IsPathRooted(relative) || relative.Contains(':') || relative.Split('/', '\\').Contains("..")
                || provider.Children.ContainsKey("url") || provider.Children.ContainsKey("payload")
                || (provider.Children.TryGetValue("format", out YamlNode? format) && format is not YamlScalarNode { Value: "yaml" }))
            {
                throw new ProfileDependencyException();
            }
            // Look up a document the user already selected. Never open the path supplied by the YAML.
            string source = Path.GetFullPath(relative, directory);
            if (string.Equals(main, source, StringComparison.OrdinalIgnoreCase)
                || !documents.TryGetValue(source, out YamlMappingNode? asset)
                || !asset.Children.TryGetValue(key, out YamlNode? payload)
                || payload is not YamlSequenceNode sequence || sequence.Children.Count == 0)
            {
                throw new ProfileDependencyException();
            }
            used.Add(source);
            provider.Children["type"] = new YamlScalarNode("inline");
            provider.Children.Remove("path");
            provider.Children["payload"] = sequence;
        }
        if (used.Count != documents.Count) { throw new ProfileDependencyException(); }

        using StringWriter writer = new(System.Globalization.CultureInfo.InvariantCulture);
        ClashSharp.MihomoService.MihomoServiceConfigurationTrustValidator.AssignUniqueAnchorNames(profile);
        new YamlStream(new YamlDocument(profile)).Save(writer, assignAnchors: false);
        string result = MihomoRuntimeConfigurationBuilder.NormalizeConfigurationText(writer.ToString());
        if (Encoding.UTF8.GetByteCount(result) > MaxProfileConfigurationBytes) { throw new ProfileDependencyException(); }
        return (main, result);
    }

    private static IEnumerable<(YamlMappingNode Provider, string Key)> LocalProviders(YamlMappingNode root)
    {
        foreach (string section in new[] { "proxy-providers", "rule-providers" })
        {
            if (!root.Children.TryGetValue(section, out YamlNode? node) || node is not YamlMappingNode providers) { continue; }
            foreach (YamlMappingNode fields in providers.Children.Values.OfType<YamlMappingNode>())
            {
                if (fields.Children.TryGetValue("type", out YamlNode? type) && type is YamlScalarNode { Value: "file" })
                {
                    yield return (fields, section == "proxy-providers" ? "proxies" : "payload");
                }
            }
        }
    }
}
