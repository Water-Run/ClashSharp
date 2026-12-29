using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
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
    internal const int MaximumDownloadBytes = 4 * 1024 * 1024;

    internal static bool IsHttpSource(YamlMappingNode profile, string providerName) =>
        profile.Children.TryGetValue("proxy-providers", out YamlNode? node) && node is YamlMappingNode providers
        && providers.Children.TryGetValue(providerName, out var source) && source is YamlMappingNode definition
        && definition.Children.TryGetValue("type", out var type) && type is YamlScalarNode { Value: "http" };

    /// <remarks>Only the in-memory runtime candidate is edited. A later activation reads the original URLs again.</remarks>
    internal static async Task PrepareAsync(YamlMappingNode profile, SubscriptionHttpTransport transport, CancellationToken cancellationToken,
        Dictionary<string, TunProviderTiming>? timings = null, int retainedBytes = 0,
        Action<string, DateTimeOffset>? defer = null, DateTimeOffset? scheduledAt = null,
        YamlMappingNode? fallbackInstalled = null, TunProviderSchedule? scheduledSource = null,
        Action<string, DateTimeOffset, TimeSpan?>? deferFailure = null)
    {
        if (!profile.Children.TryGetValue("proxy-providers", out YamlNode? node) || node is not YamlMappingNode providers) { return; }

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        int remaining = MaximumDownloadBytes - retainedBytes;
        if (remaining < 0) { throw new InvalidDataException("Provider snapshot exceeds the total byte budget."); }
        int refreshedCount = 0;
        Exception? lastScheduledFailure = null;
        try
        {
            if (providers.Children.Count > ServiceProtocol.MihomoServiceIpcProtocol.MaximumControllerProviders)
            {
                throw new MihomoServiceConfigurationTrustException("Too many proxy providers.");
            }
            foreach (var (keyNode, value) in providers.Children)
            {
                deadline.Token.ThrowIfCancellationRequested();
                if (value is not YamlMappingNode provider || keyNode is not YamlScalarNode { Value: { } name }) { continue; }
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

                TimeSpan? serverRetryDelay = null;
                DateTimeOffset attemptedAt = GetAttemptTimestamp(scheduledAt);
                try
                {
                    using HttpResponseMessage response = await transport.SendProviderAsync(uri, ReadHeaders(provider), deadline.Token).ConfigureAwait(false);
                    attemptedAt = GetAttemptTimestamp(scheduledAt);
                    if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                    {
                        var retry = response.Headers.RetryAfter;
                        if ((retry?.Delta ?? retry?.Date - attemptedAt) is { } wait && wait > TimeSpan.Zero)
                        {
                            serverRetryDelay = wait > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : wait;
                        }
                    }
                    SubscriptionHttpTransport.RequireCompleteDocument(response);
                    await response.Content.LoadIntoBufferAsync(limit, deadline.Token).ConfigureAwait(false);
                    byte[] bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
                    if (bytes.Length > limit) { throw new InvalidDataException("Proxy provider data is too large."); }
                    remaining -= bytes.Length;
                    string document = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
                    YamlSequenceNode payload = ParseAndValidateProxyPayload(document, limit);
                    deadline.Token.ThrowIfCancellationRequested();
                    timings?.Add(name, TunProviderTiming.From(provider, bytes.Length, attemptedAt));
                    UseInlinePayload(provider, payload);
                    refreshedCount++;
                }
                catch (Exception failure) when (!cancellationToken.IsCancellationRequested
                    && IsRecoverableProviderFailure(failure))
                {
                    if (deferFailure is not null)
                    {
                        deferFailure(name, attemptedAt, serverRetryDelay);
                    }
                    else if (defer is not null && serverRetryDelay is { } retryWait)
                    {
                        defer(name, attemptedAt + retryWait);
                    }

                    // During a scheduled multi-provider pass, preserve the failed provider's last
                    // verified inline snapshot so other due providers can still refresh cleanly.
                    if (scheduledSource is not null && fallbackInstalled is not null
                        && scheduledSource.Entries.TryGetValue(name, out TunProviderTiming priorTiming)
                        && TunProviderSchedule.TryGetInstalledPayload(fallbackInstalled, name, out YamlSequenceNode? priorPayload)
                        && remaining >= priorTiming.SourceBytes)
                    {
                        lastScheduledFailure = failure;
                        remaining -= priorTiming.SourceBytes;
                        timings?.Add(name, TunProviderSchedule.ComputeDeferredTiming(priorTiming, attemptedAt, serverRetryDelay));
                        UseInlinePayload(provider, priorPayload!);
                        continue;
                    }

                    throw;
                }
            }

            if (scheduledSource is not null && refreshedCount == 0 && lastScheduledFailure is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(lastScheduledFailure).Throw();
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

    private static DateTimeOffset GetAttemptTimestamp(DateTimeOffset? scheduledAt)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return scheduledAt is { } tick && tick > now ? tick : now;
    }

    private static bool IsRecoverableProviderFailure(Exception failure) =>
        failure is MihomoServiceConfigurationTrustException
            or HttpRequestException
            or IOException
            or InvalidDataException
            or FormatException
            or DecoderFallbackException
            or OperationCanceledException;

    private static YamlSequenceNode ParseAndValidateProxyPayload(string document, int byteLimit)
    {
        if (!document.Contains("<<", StringComparison.Ordinal))
        {
            return MihomoServiceConfigurationTrustValidator.ReadProxyPayload(document);
        }

        // Expand bounded YAML merge keys on the app side so remote providers using anchors work
        // while the LocalSystem trust validator keeps its strict no-merge-key defense-in-depth.
        YamlMappingNode expandedRoot;
        try
        {
            expandedRoot = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(document, nameof(document));
            MihomoRuntimeConfigurationBuilder.ExpandMergeKeys(expandedRoot, nameof(document));
        }
        catch (ArgumentException failure)
        {
            throw new MihomoServiceConfigurationTrustException("The proxy provider YAML could not be expanded safely.", failure);
        }

        string expandedDocument = MihomoServiceConfigurationTrustValidator.SerializeBounded(
            expandedRoot,
            Math.Max(byteLimit, MaximumDownloadBytes));
        return MihomoServiceConfigurationTrustValidator.ReadProxyPayload(expandedDocument);
    }

    internal static void UseInlinePayload(YamlMappingNode provider, YamlSequenceNode payload)
    {
        foreach (string key in new[] { "url", "path", "header", "interval", "size-limit" }) { provider.Children.Remove(key); }
        provider.Children["type"] = new YamlScalarNode("inline");
        provider.Children["payload"] = payload;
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
