using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.MihomoService;
using ClashSharp.Model;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Service;

/// <summary>Resolves remote proxy lists as the app user, before a TUN transaction changes any runtime state.</summary>
internal static class TunProxyProviderSnapshot
{
    private const int MaximumDownloadBytes = 4 * 1024 * 1024;

    /// <remarks>Only the in-memory runtime candidate is edited. A later activation reads the original URLs again.</remarks>
    internal static async Task PrepareAsync(YamlMappingNode profile, SubscriptionHttpTransport transport, CancellationToken cancellationToken)
    {
        if (!profile.Children.TryGetValue("proxy-providers", out YamlNode? node) || node is not YamlMappingNode providers) { return; }

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        int remaining = MaximumDownloadBytes;
        try
        {
            if (providers.Children.Count > ServiceProtocol.MihomoServiceIpcProtocol.MaximumControllerProviders)
            {
                throw new MihomoServiceConfigurationTrustException("Too many proxy providers.");
            }
            foreach (YamlMappingNode provider in providers.Children.Values.OfType<YamlMappingNode>())
            {
                deadline.Token.ThrowIfCancellationRequested();
                if (!provider.Children.TryGetValue("type", out YamlNode? type) || type is not YamlScalarNode { Value: "http" }) { continue; }
                if (!provider.Children.TryGetValue("url", out YamlNode? url) || url is not YamlScalarNode { Value: { } address }
                    || address.Length > 4096 || !Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
                    || provider.Children.ContainsKey("age-secret-key") || provider.Children.ContainsKey("proxy"))
                {
                    throw new InvalidDataException("The proxy provider requires an unsupported download policy.");
                }

                int limit = remaining;
                if (provider.Children.TryGetValue("size-limit", out YamlNode? size))
                {
                    if (size is not YamlScalarNode scalar || !long.TryParse(scalar.Value, NumberStyles.None,
                            CultureInfo.InvariantCulture, out long declared))
                    {
                        throw new InvalidDataException("Invalid proxy provider size limit.");
                    }
                    if (declared > 0) { limit = (int)Math.Min(limit, declared); }
                }
                if (limit == 0) { throw new InvalidDataException("Proxy provider data is too large."); }

                using HttpResponseMessage response = await transport.SendProviderAsync(uri, ReadHeaders(provider), deadline.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentEncoding.Any(value => !value.Equals("identity", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException("Unsupported proxy provider encoding.");
                }
                await response.Content.LoadIntoBufferAsync(limit, deadline.Token).ConfigureAwait(false);
                byte[] bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
                if (bytes.Length > limit) { throw new InvalidDataException("Proxy provider data is too large."); }
                remaining -= bytes.Length;
                string document = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
                YamlSequenceNode payload = MihomoServiceConfigurationTrustValidator.ReadProxyPayload(document);
                deadline.Token.ThrowIfCancellationRequested();
                foreach (string key in new[] { "url", "path", "header", "interval", "size-limit" }) { provider.Children.Remove(key); }
                provider.Children["type"] = new YamlScalarNode("inline");
                provider.Children["payload"] = payload;
            }
        }
        catch (MihomoServiceConfigurationTrustException)
        {
            throw new StableRuntimeDiagnosticException(RuntimeFailureDiagnostics.TunPolicyUnsupported,
                "A proxy provider does not meet the service configuration policy.");
        }
        catch (Exception failure) when (!cancellationToken.IsCancellationRequested
            && failure is HttpRequestException or IOException or InvalidDataException or FormatException or DecoderFallbackException or OperationCanceledException)
        {
            throw new StableRuntimeDiagnosticException(RuntimeFailureDiagnostics.ProviderUpdateFailed,
                "The proxy provider snapshot could not be prepared.");
        }
    }

    private static Dictionary<string, string[]> ReadHeaders(YamlMappingNode provider)
    {
        Dictionary<string, string[]> headers = new(StringComparer.OrdinalIgnoreCase);
        if (!provider.Children.TryGetValue("header", out YamlNode? node)) { return headers; }
        if (node is not YamlMappingNode mapping) { throw new InvalidDataException("Invalid provider headers."); }
        foreach ((YamlNode key, YamlNode value) in mapping.Children)
        {
            if (key is not YamlScalarNode { Value: { } name } || name.ToLowerInvariant() is not ("user-agent" or "authorization" or "accept")
                || value is not YamlSequenceNode values || values.Children.Count is < 1 or > 8
                || values.Children.Any(item => item is not YamlScalarNode { Value: { Length: > 0 and <= 4096 } text } || text.Any(char.IsControl))
                || !headers.TryAdd(name, values.Children.Cast<YamlScalarNode>().Select(item => item.Value!).ToArray()))
            {
                throw new InvalidDataException("Unsupported provider headers.");
            }
        }
        return headers;
    }
}
