namespace ClashSharp.ServiceProtocol;

/// <summary>Captures the service session and its currently owned runtime generation.</summary>
public sealed record MihomoServiceIpcSnapshot
{
    /// <summary>Gets the user-data generation belonging to the active runtime, or null for legacy ownership.</summary>
    public Guid? ActiveDataGenerationId { get; init; }

    /// <summary>Gets the nonempty identity regenerated for every service-host process.</summary>
    public Guid SessionId { get; init; }

    /// <summary>Gets the service build version participating in the handshake.</summary>
    public string ServiceVersion { get; init; } = string.Empty;

    /// <summary>Gets the owned child lifecycle state.</summary>
    public MihomoServiceChildState ChildState { get; init; }

    /// <summary>Gets the owned child process ID while ownership exists.</summary>
    public int? ChildProcessId { get; init; }

    /// <summary>Gets the runtime generation currently owned by the child.</summary>
    public long? ActiveGeneration { get; init; }

    /// <summary>Gets the exact configuration content hash currently owned by the child.</summary>
    public string? ActiveConfigurationHash { get; init; }

    /// <summary>Gets a stable fault code when the child state is faulted.</summary>
    public string? FaultCode { get; init; }

    /// <summary>Returns a stable validation error code, or null for a coherent snapshot.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (SessionId == Guid.Empty
            || string.IsNullOrWhiteSpace(ServiceVersion)
            || ServiceVersion.Length > 128
            || ServiceVersion.Any(char.IsControl))
        {
            return "service.ipc.session_invalid";
        }

        if (!Enum.IsDefined(ChildState))
        {
            return "service.ipc.child_state_invalid";
        }

        bool canOwnChild = ChildState is MihomoServiceChildState.Starting
            or MihomoServiceChildState.Running
            or MihomoServiceChildState.Stopping
            or MihomoServiceChildState.Faulted;
        if (ChildProcessId is <= 0
            || ChildProcessId is not null && !canOwnChild)
        {
            return "service.ipc.child_process_invalid";
        }

        bool hasGeneration = ActiveGeneration is not null || ActiveConfigurationHash is not null || ActiveDataGenerationId is not null;
        if (hasGeneration
            && (ActiveGeneration is null or < 1
                || ActiveDataGenerationId == Guid.Empty
                || !MihomoServiceIpcProtocol.IsCanonicalSha256(ActiveConfigurationHash)))
        {
            return "service.ipc.active_generation_invalid";
        }

        if (ChildState is MihomoServiceChildState.Running or MihomoServiceChildState.Stopping
            && (ChildProcessId is null || !hasGeneration))
        {
            return "service.ipc.active_generation_invalid";
        }

        if (ChildState == MihomoServiceChildState.Faulted
            && ChildProcessId is not null
            && !hasGeneration)
        {
            return "service.ipc.active_generation_invalid";
        }

        if (ChildState == MihomoServiceChildState.Starting && !hasGeneration)
        {
            return "service.ipc.active_generation_invalid";
        }

        if (ChildState == MihomoServiceChildState.Stopped
            && (ChildProcessId is not null || hasGeneration))
        {
            return "service.ipc.stopped_generation_invalid";
        }

        if (ChildState == MihomoServiceChildState.Faulted
            != !string.IsNullOrWhiteSpace(FaultCode))
        {
            return "service.ipc.fault_invalid";
        }

        if (FaultCode is { Length: > 256 }
            || FaultCode?.Any(char.IsControl) == true)
        {
            return "service.ipc.fault_invalid";
        }

        return null;
    }
}

/// <summary>Projects only the effective mihomo fields needed for readiness verification.</summary>
public sealed record MihomoServiceIpcEffectiveConfiguration
{
    /// <summary>Gets whether the controller reports a usable effective configuration.</summary>
    public bool ControllerReady { get; init; }

    /// <summary>Gets the effective routing mode.</summary>
    public MihomoServiceIpcRoutingMode Mode { get; init; }

    /// <summary>Gets whether the mihomo TUN engine is enabled.</summary>
    public bool TunEnabled { get; init; }

    /// <summary>Gets the effective mixed proxy port, or zero when the Service disables that listener.</summary>
    public int MixedPort { get; init; }

    /// <summary>Returns a stable validation error code, or null for a bounded readiness projection.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return !Enum.IsDefined(Mode) || MixedPort is < 0 or > ushort.MaxValue
            ? "service.ipc.effective_configuration_invalid"
            : null;
    }
}

/// <summary>Projects one active connection into the bounded service IPC contract.</summary>
public sealed record MihomoServiceIpcConnection
{
    /// <summary>Gets the controller connection identifier.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the originating process name when reported.</summary>
    public string ProcessName { get; init; } = string.Empty;

    /// <summary>Gets the destination host or address.</summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>Gets the matched rule name or type.</summary>
    public string RuleName { get; init; } = string.Empty;

    /// <summary>Gets the matched rule payload.</summary>
    public string RulePayload { get; init; } = string.Empty;

    /// <summary>Gets the selected proxy-chain display text.</summary>
    public string ProxyName { get; init; } = string.Empty;

    /// <summary>Gets the uploaded byte count.</summary>
    public long UploadBytes { get; init; }

    /// <summary>Gets the downloaded byte count.</summary>
    public long DownloadBytes { get; init; }

    /// <summary>Gets the reported connection start time.</summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>Returns a stable validation error code, or null for a bounded connection row.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(Id)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(ProcessName)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(Host)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(RuleName)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(RulePayload)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(ProxyName)
            || UploadBytes < 0
            || DownloadBytes < 0
            || StartedAt == default
                ? "service.ipc.connection_invalid"
                : null;
    }
}

/// <summary>Contains one bounded active-connection snapshot.</summary>
public sealed record MihomoServiceIpcConnectionSnapshot
{
    /// <summary>Gets whether the snapshot contains every active connection row.</summary>
    public bool ConnectionsComplete { get; init; } = true;

    /// <summary>Gets the controller's full active connection count, including omitted detail rows.</summary>
    public int? TotalConnectionCount { get; init; }

    /// <summary>Gets the child-process counter epoch, unchanged by configuration-only updates.</summary>
    public Guid? TrafficEpoch { get; init; }

    /// <summary>Gets total uploaded bytes, including connections that have already closed.</summary>
    public long? UploadTotalBytes { get; init; }

    /// <summary>Gets total downloaded bytes, including connections that have already closed.</summary>
    public long? DownloadTotalBytes { get; init; }

    /// <summary>Gets the core-reported memory use; absent when unsupported.</summary>
    public long? MemoryBytes { get; init; }

    /// <summary>Gets the start time of the supervised child, independent of configuration reloads.</summary>
    public DateTimeOffset? CoreStartedAt { get; init; }

    /// <summary>Gets the active connection rows.</summary>
    public IReadOnlyList<MihomoServiceIpcConnection> Connections { get; init; } =
        Array.Empty<MihomoServiceIpcConnection>();

    /// <summary>Returns a stable validation error code, or null for a bounded connection snapshot.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (MemoryBytes is < 0 || CoreStartedAt < DateTimeOffset.UnixEpoch)
        {
            return "service.ipc.connection_snapshot_runtime_invalid";
        }

        if (TotalConnectionCount is < 0 || TotalConnectionCount < Connections?.Count
            || ConnectionsComplete && TotalConnectionCount is int total && total != Connections?.Count
            || !ConnectionsComplete && (TotalConnectionCount is null || Connections?.Count != 0 || TrafficEpoch is null))
        {
            return "service.ipc.connection_snapshot_completeness_invalid";
        }

        if ((TrafficEpoch is not null || UploadTotalBytes is not null || DownloadTotalBytes is not null)
            && (TrafficEpoch is null || TrafficEpoch == Guid.Empty
                || UploadTotalBytes is null or < 0 || DownloadTotalBytes is null or < 0))
        {
            return "service.ipc.connection_snapshot_traffic_invalid";
        }

        if (Connections is null
            || Connections.Count > MihomoServiceIpcProtocol.MaximumControllerConnections
            || Connections.Count > MihomoServiceIpcProtocol.MaximumControllerAggregateItems)
        {
            return "service.ipc.connection_snapshot_count_invalid";
        }

        HashSet<string> connectionIds = new(StringComparer.Ordinal);
        long aggregateCharacters = 0;
        foreach (MihomoServiceIpcConnection connection in Connections)
        {
            if (connection is null || connection.Validate() is not null)
            {
                return "service.ipc.connection_snapshot_entry_invalid";
            }

            if (!connectionIds.Add(connection.Id))
            {
                return "service.ipc.connection_snapshot_duplicate_invalid";
            }

            aggregateCharacters += connection.Id.Length
                + connection.ProcessName.Length
                + connection.Host.Length
                + connection.RuleName.Length
                + connection.RulePayload.Length
                + connection.ProxyName.Length;
            if (aggregateCharacters > MihomoServiceIpcProtocol.MaximumControllerAggregateCharacters)
            {
                return "service.ipc.controller_aggregate_invalid";
            }
        }

        return null;
    }
}

/// <summary>Projects one selectable proxy group into the bounded service IPC contract.</summary>
public sealed record MihomoServiceIpcProxyGroup
{
    /// <summary>Gets the proxy-group name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the mihomo proxy-group type.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>Gets the currently selected proxy name.</summary>
    public string CurrentSelection { get; init; } = string.Empty;

    /// <summary>Gets the explicit pin, an empty string while automatic, or null if the core reported no pin state.</summary>
    public string? FixedSelection { get; init; }

    /// <summary>Gets the selectable candidate names.</summary>
    public IReadOnlyList<string> Candidates { get; init; } = Array.Empty<string>();

    /// <summary>Returns a stable validation error code, or null for a bounded proxy group.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (!MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(Name)
            || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(Type)
            || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(CurrentSelection)
            || (FixedSelection is not null && (Type is not ("URLTest" or "Fallback")
                || (FixedSelection.Length > 0 && !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(FixedSelection))))
            || Candidates is null
            || Candidates.Count is < 1
                or > MihomoServiceIpcProtocol.MaximumControllerCandidatesPerGroup)
        {
            return "service.ipc.proxy_group_invalid";
        }

        HashSet<string> candidates = new(StringComparer.Ordinal);
        foreach (string candidate in Candidates)
        {
            if (!MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(candidate)
                || !candidates.Add(candidate))
            {
                return "service.ipc.proxy_group_candidate_invalid";
            }
        }

        return candidates.Contains(CurrentSelection)
            ? null
            : "service.ipc.proxy_group_selection_invalid";
    }
}

/// <summary>Projects one proxy-provider or rule-provider summary.</summary>
public sealed record MihomoServiceIpcProvider
{
    /// <summary>Gets the provider name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the provider namespace.</summary>
    public MihomoServiceIpcProviderKind Kind { get; init; }

    /// <summary>Gets the provider vehicle type.</summary>
    public string VehicleType { get; init; } = string.Empty;

    /// <summary>Gets the rule-provider behavior when reported.</summary>
    public string Behavior { get; init; } = string.Empty;

    /// <summary>Gets the reported item count.</summary>
    public int ItemCount { get; init; }

    /// <summary>Gets the last update time when reported.</summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Gets the bounded member list of a proxy provider, or null when only a summary is available.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<MihomoProviderMember>? Members { get; init; }

    /// <summary>Returns a stable validation error code, or null for a bounded provider summary.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(Name)
            || !Enum.IsDefined(Kind)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(VehicleType)
            || !MihomoServiceIpcProtocol.IsBoundedControllerText(Behavior)
            || Members is not null && (Kind != MihomoServiceIpcProviderKind.Proxy || Members.Count != ItemCount
                || Members.Count > MihomoServiceIpcProtocol.MaximumControllerCandidatesPerGroup
                || Members.Any(member => member is null || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(member.Name)
                    || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(member.Type))
                || Members.Select(member => member.Name).Distinct(StringComparer.Ordinal).Count() != Members.Count)
            || ItemCount < 0
                ? "service.ipc.provider_invalid"
                : null;
    }
}

/// <summary>Contains bounded proxy-group and provider summaries from one controller observation.</summary>
public sealed record MihomoServiceIpcProxyRuntimeSnapshot
{
    /// <summary>Gets the selectable proxy groups.</summary>
    public IReadOnlyList<MihomoServiceIpcProxyGroup> Groups { get; init; } =
        Array.Empty<MihomoServiceIpcProxyGroup>();

    /// <summary>Gets the proxy-provider and rule-provider summaries.</summary>
    public IReadOnlyList<MihomoServiceIpcProvider> Providers { get; init; } =
        Array.Empty<MihomoServiceIpcProvider>();

    /// <summary>Returns a stable validation error code, or null for a bounded runtime snapshot.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (Groups is null
            || Providers is null
            || Groups.Count > MihomoServiceIpcProtocol.MaximumControllerProxyGroups
            || Providers.Count > MihomoServiceIpcProtocol.MaximumControllerProviders)
        {
            return "service.ipc.proxy_runtime_count_invalid";
        }

        long aggregateItems = Groups.Count + Providers.Count;
        long aggregateCharacters = 0;
        HashSet<string> groupNames = new(StringComparer.Ordinal);
        foreach (MihomoServiceIpcProxyGroup group in Groups)
        {
            if (group is null
                || group.Validate() is not null
                || !groupNames.Add(group.Name))
            {
                return "service.ipc.proxy_runtime_group_invalid";
            }

            aggregateItems += group.Candidates.Count;
            aggregateCharacters += group.Name.Length
                + group.Type.Length
                + group.CurrentSelection.Length
                + (group.FixedSelection?.Length ?? 0);
            foreach (string candidate in group.Candidates)
            {
                aggregateCharacters += candidate.Length;
            }

            if (aggregateItems > MihomoServiceIpcProtocol.MaximumControllerAggregateItems
                || aggregateCharacters > MihomoServiceIpcProtocol.MaximumControllerAggregateCharacters)
            {
                return "service.ipc.controller_aggregate_invalid";
            }
        }

        HashSet<(MihomoServiceIpcProviderKind Kind, string Name)> providerNames = [];
        foreach (MihomoServiceIpcProvider provider in Providers)
        {
            if (provider is null
                || provider.Validate() is not null
                || !providerNames.Add((provider.Kind, provider.Name)))
            {
                return "service.ipc.proxy_runtime_provider_invalid";
            }

            aggregateCharacters += provider.Name.Length
                + provider.VehicleType.Length
                + provider.Behavior.Length;
            if (provider.Members is not null)
            {
                aggregateItems += provider.Members.Count;
                foreach (var member in provider.Members) { aggregateCharacters += member.Name.Length + member.Type.Length; }
            }
            if (aggregateItems > MihomoServiceIpcProtocol.MaximumControllerAggregateItems
                || aggregateCharacters > MihomoServiceIpcProtocol.MaximumControllerAggregateCharacters)
            {
                return "service.ipc.controller_aggregate_invalid";
            }
        }

        return null;
    }
}

/// <summary>Contains one sequenced, normalized mihomo runtime log entry.</summary>
public sealed record MihomoServiceIpcRuntimeLogEntry
{
    /// <summary>Gets the monotonically increasing service-owned sequence.</summary>
    public long Sequence { get; init; }

    /// <summary>Gets the normalized log level.</summary>
    public MihomoServiceIpcRuntimeLogLevel Level { get; init; }

    /// <summary>Gets the bounded log message after service-side redaction.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Returns a stable validation error code, or null for a bounded runtime log entry.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return Sequence < 1
            || !Enum.IsDefined(Level)
            || string.IsNullOrWhiteSpace(Message)
            || Message.Length > MihomoServiceIpcProtocol.MaximumRuntimeLogMessageCharacters
            || Message.Any(char.IsControl)
                ? "service.ipc.runtime_log_entry_invalid"
                : null;
    }
}

/// <summary>Contains one bounded cursor-based snapshot of typed mihomo runtime logs.</summary>
public sealed record MihomoServiceIpcRuntimeLogSnapshot
{
    /// <summary>Gets the highest sequence observed by the service ring, or zero when empty.</summary>
    public long LatestSequence { get; init; }

    /// <summary>Gets the entries selected after the requested cursor.</summary>
    public IReadOnlyList<MihomoServiceIpcRuntimeLogEntry> Entries { get; init; } =
        Array.Empty<MihomoServiceIpcRuntimeLogEntry>();

    /// <summary>Returns a stable validation error code, or null for a bounded runtime-log snapshot.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (LatestSequence < 0
            || Entries is null
            || Entries.Count > MihomoServiceIpcProtocol.MaximumRuntimeLogEntries)
        {
            return "service.ipc.runtime_log_snapshot_invalid";
        }

        long previousSequence = 0;
        long aggregateCharacters = 0;
        foreach (MihomoServiceIpcRuntimeLogEntry entry in Entries)
        {
            if (entry is null
                || entry.Validate() is not null
                || entry.Sequence <= previousSequence
                || entry.Sequence > LatestSequence)
            {
                return "service.ipc.runtime_log_snapshot_entry_invalid";
            }

            previousSequence = entry.Sequence;
            aggregateCharacters += entry.Message.Length;
            if (aggregateCharacters > MihomoServiceIpcProtocol.MaximumControllerAggregateCharacters)
            {
                return "service.ipc.controller_aggregate_invalid";
            }
        }

        return Entries.Count == 0 || LatestSequence > 0
            ? null
            : "service.ipc.runtime_log_snapshot_invalid";
    }
}
