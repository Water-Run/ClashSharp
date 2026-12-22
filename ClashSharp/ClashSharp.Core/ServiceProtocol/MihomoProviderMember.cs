using System.Text.Json;

namespace ClashSharp.ServiceProtocol;

/// <summary>Bounded public metadata for a proxy within one provider, excluding addresses and credentials.</summary>
/// <param name="Name">Controller member name.</param>
/// <param name="Type">Protocol observed by the core.</param>
public sealed record MihomoProviderMember(string Name, string Type)
{
    /// <summary>Returns a complete list or no expansion if the provider cannot be represented safely.</summary>
    public static IReadOnlyList<MihomoProviderMember>? Read(JsonElement provider)
    {
        if (provider.ValueKind != JsonValueKind.Object
            || !provider.TryGetProperty("proxies", out JsonElement rows) || rows.ValueKind != JsonValueKind.Array
            || rows.GetArrayLength() is 0 or > MihomoServiceIpcProtocol.MaximumControllerCandidatesPerGroup)
        {
            return null;
        }

        List<MihomoProviderMember> result = [];
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("name", out JsonElement name)
                || !row.TryGetProperty("type", out JsonElement type)
                || name.ValueKind != JsonValueKind.String || type.ValueKind != JsonValueKind.String
                || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(name.GetString())
                || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(type.GetString())
                || !names.Add(name.GetString()!))
            {
                return null;
            }
            result.Add(new(name.GetString()!, type.GetString()!));
        }
        return result.AsReadOnly();
    }
}
