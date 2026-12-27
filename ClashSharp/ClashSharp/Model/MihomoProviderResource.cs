using System;
using System.Collections.Generic;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Model;

/// <summary>Represents one proxy-provider or rule-provider resource exposed by mihomo.</summary>
/// <param name="Name">Provider name; never null.</param>
/// <param name="Kind">Provider namespace.</param>
/// <param name="VehicleType">Provider vehicle type such as HTTP or file; never null.</param>
/// <param name="Behavior">Rule provider behavior such as domain or ipcidr; never null.</param>
/// <param name="ItemCount">Provider item count.</param>
/// <param name="UpdatedAt">Last update time when mihomo reports it.</param>
public readonly record struct MihomoProviderResource(
    string Name,
    MihomoProviderKind Kind,
    string VehicleType,
    string Behavior,
    int ItemCount,
    DateTimeOffset? UpdatedAt)
{
    internal IReadOnlyList<MihomoProviderMember>? Members { get; init; }

    // A TUN service sees only inline data. The UI binds an original HTTP source to
    // the exact profile generation shown, never to a URL supplied by the controller.
    internal string? TunSnapshotIdentity { get; init; }

    internal bool CanUpdate => TunSnapshotIdentity is not null ||
        !(string.Equals(VehicleType, "Inline", StringComparison.OrdinalIgnoreCase)
        || string.Equals(VehicleType, "Compatible", StringComparison.OrdinalIgnoreCase));
}
