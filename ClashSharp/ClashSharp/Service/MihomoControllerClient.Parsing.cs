using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

public sealed partial class MihomoControllerClient
{
    /// <summary>Parses provider resources from one provider response root.</summary>
    private static IReadOnlyList<MihomoProviderResource> ParseProviders(JsonElement root, MihomoProviderKind kind)
    {
        if (!root.TryGetProperty("providers", out JsonElement providersElement)
            || providersElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        List<MihomoProviderResource> resources = [];
        foreach (JsonProperty providerProperty in providersElement.EnumerateObject())
        {
            JsonElement providerElement = providerProperty.Value;
            if (providerElement.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            resources.Add(new MihomoProviderResource(
                FirstNonEmpty(GetString(providerElement, "name"), providerProperty.Name),
                kind,
                GetString(providerElement, "vehicleType"),
                GetString(providerElement, "behavior"),
                ParseProviderItemCount(providerElement, kind),
                ParseUpdatedAt(providerElement))
            {
                Members = kind == MihomoProviderKind.Proxy
                    && !string.Equals(GetString(providerElement, "vehicleType"), "Compatible", StringComparison.OrdinalIgnoreCase)
                    ? MihomoProviderMember.Read(providerElement) : null,
            });
        }

        return resources;
    }

    /// <summary>Parses a provider item count.</summary>
    private static int ParseProviderItemCount(JsonElement providerElement, MihomoProviderKind kind)
    {
        if (kind == MihomoProviderKind.Proxy
            && providerElement.TryGetProperty("proxies", out JsonElement proxiesElement)
            && proxiesElement.ValueKind == JsonValueKind.Array)
        {
            return proxiesElement.GetArrayLength();
        }

        if (providerElement.TryGetProperty("ruleCount", out JsonElement ruleCountElement)
            && ruleCountElement.ValueKind == JsonValueKind.Number
            && ruleCountElement.TryGetInt32(out int ruleCount))
        {
            return Math.Max(0, ruleCount);
        }

        if (providerElement.TryGetProperty("rules", out JsonElement rulesElement)
            && rulesElement.ValueKind == JsonValueKind.Array)
        {
            return rulesElement.GetArrayLength();
        }

        return 0;
    }

    /// <summary>Parses one mihomo connection JSON object.</summary>
    private static ActiveConnection ParseConnection(JsonElement connectionElement)
    {
        JsonElement metadata = TryGetObject(connectionElement, "metadata");
        string host = FirstNonEmpty(
            GetString(metadata, "host"),
            GetString(metadata, "destinationIP"),
            GetString(metadata, "remoteDestination"),
            GetString(connectionElement, "host"));
        string processName = FirstNonEmpty(
            GetString(metadata, "process"),
            GetFileName(GetString(metadata, "processPath")),
            GetString(connectionElement, "process"),
            "unknown");
        string proxyName = ParseProxyName(connectionElement);
        string ruleName = FirstNonEmpty(GetString(connectionElement, "rule"), "MATCH");
        string rulePayload = GetString(connectionElement, "rulePayload");

        return new ActiveConnection(
            FirstNonEmpty(GetString(connectionElement, "id"), Guid.NewGuid().ToString("N")),
            processName,
            FirstNonEmpty(host, "unknown"),
            ruleName,
            rulePayload,
            proxyName,
            Math.Max(0, GetInt64(connectionElement, "upload")),
            Math.Max(0, GetInt64(connectionElement, "download")),
            ParseStartedAt(GetString(connectionElement, "start")));
    }

    /// <summary>Parses the selected proxy chain display text.</summary>
    private static string ParseProxyName(JsonElement connectionElement)
    {
        if (!connectionElement.TryGetProperty("chains", out JsonElement chainsElement)
            || chainsElement.ValueKind != JsonValueKind.Array)
        {
            return FirstNonEmpty(GetString(connectionElement, "chain"), "DIRECT");
        }

        List<string> chains = [];
        foreach (JsonElement chainElement in chainsElement.EnumerateArray())
        {
            string chain = chainElement.ValueKind == JsonValueKind.String ? chainElement.GetString() ?? string.Empty : string.Empty;
            if (!string.IsNullOrWhiteSpace(chain))
            {
                chains.Add(chain);
            }
        }

        return chains.Count == 0 ? "DIRECT" : string.Join(" / ", chains);
    }

    /// <summary>Attempts to read a named child object.</summary>
    private static JsonElement TryGetObject(JsonElement element, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out JsonElement child)
            && child.ValueKind == JsonValueKind.Object
                ? child
                : default;
    }

    /// <summary>Reads a string property from a JSON object.</summary>
    private static string GetString(JsonElement element, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out JsonElement property)
            && property.ValueKind == JsonValueKind.String
                ? property.GetString() ?? string.Empty
                : string.Empty;
    }

    /// <summary>Reads an integer property from a JSON object.</summary>
    private static long GetInt64(JsonElement element, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out JsonElement property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt64(out long value)
                ? value
                : 0;
    }

    /// <summary>Parses an ISO timestamp reported by mihomo.</summary>
    private static DateTimeOffset ParseStartedAt(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return DateTimeOffset.TryParse(value, out DateTimeOffset parsed) ? parsed : DateTimeOffset.Now;
    }

    /// <summary>Parses provider update time reported by mihomo.</summary>
    private static DateTimeOffset? ParseUpdatedAt(JsonElement element)
    {
        string value = GetString(element, "updatedAt");
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed) ? parsed : null;
    }

    /// <summary>Returns the first non-empty value.</summary>
    private static string FirstNonEmpty(params string[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (string value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return string.Empty;
    }

    /// <summary>Extracts a file name from a process path.</summary>
    private static string GetFileName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return string.IsNullOrWhiteSpace(path) ? string.Empty : Path.GetFileName(path);
    }

    /// <summary>Ensures the URI can safely resolve relative paths.</summary>
    private static Uri EnsureTrailingSlash(Uri uri)
    {
        string text = uri.AbsoluteUri;
        return text.EndsWith('/') ? uri : new Uri(text + "/", UriKind.Absolute);
    }
}
