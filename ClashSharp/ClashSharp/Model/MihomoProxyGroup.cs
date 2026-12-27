using System.Collections.Generic;

namespace ClashSharp.Model;

/// <summary>Represents one selectable runtime proxy group exposed by mihomo.</summary>
/// <param name="Name">Proxy group name; never null.</param>
/// <param name="Type">Mihomo proxy group type; never null.</param>
/// <param name="CurrentSelection">Currently selected proxy name; never null.</param>
/// <param name="Candidates">Selectable proxy names; never null.</param>
public readonly record struct MihomoProxyGroup(
    string Name,
    string Type,
    string CurrentSelection,
    IReadOnlyList<string> Candidates)
{
    /// <summary>Gets the pinned member, an empty string for automatic selection, or null when the core did not report it.</summary>
    public string? FixedSelection { get; init; }

    /// <summary>Gets whether the core exposed a pin that can be set and cleared on this group.</summary>
    public bool SupportsPinning => Type is "URLTest" or "Fallback" && FixedSelection is not null;
}
