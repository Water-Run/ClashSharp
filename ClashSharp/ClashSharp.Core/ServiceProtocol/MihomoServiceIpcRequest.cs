namespace ClashSharp.ServiceProtocol;

/// <summary>Binds one broker operation to the exact service-owned mihomo runtime.</summary>
public sealed record MihomoServiceIpcControllerBinding
{
    /// <summary>Gets the owning user-data generation, or null for the legacy data root.</summary>
    public Guid? DataGenerationId { get; init; }

    /// <summary>Gets the expected service-host process session.</summary>
    public Guid ServiceSessionId { get; init; }

    /// <summary>Gets the expected active runtime generation.</summary>
    public long Generation { get; init; }

    /// <summary>Gets the expected lowercase SHA-256 runtime configuration hash.</summary>
    public string ConfigurationHash { get; init; } = string.Empty;

    /// <summary>Returns a stable validation error code, or null for an exact runtime binding.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return ServiceSessionId == Guid.Empty
            || DataGenerationId == Guid.Empty
            || Generation < 1
            || !MihomoServiceIpcProtocol.IsCanonicalSha256(ConfigurationHash)
                ? "service.ipc.controller_binding_invalid"
                : null;
    }
}

/// <summary>Identifies one bounded proxy selection without exposing an arbitrary request body.</summary>
public sealed record MihomoServiceIpcProxySelection
{
    /// <summary>Gets the exact proxy-group name.</summary>
    public string GroupName { get; init; } = string.Empty;

    /// <summary>Gets the exact candidate proxy name, empty only when clearing an automatic group's pin.</summary>
    public string ProxyName { get; init; } = string.Empty;

    /// <summary>Gets whether to restore automatic selection on a verified URLTest or Fallback group.</summary>
    public bool ClearFixed { get; init; }

    /// <summary>Returns a stable validation error code, or null for a bounded selection.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(GroupName)
            || GroupName is "." or ".."
            || (ClearFixed ? ProxyName != string.Empty : !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(ProxyName))
                ? "service.ipc.proxy_selection_invalid"
                : null;
    }
}

/// <summary>Identifies one provider update without exposing a URL or controller path.</summary>
public sealed record MihomoServiceIpcProviderUpdate
{
    /// <summary>Gets the controller provider namespace.</summary>
    public MihomoServiceIpcProviderKind Kind { get; init; }

    /// <summary>Gets the exact provider name from the active configuration.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Returns a stable validation error code, or null for a bounded update.</summary>
    public string? Validate()
    {
        return !Enum.IsDefined(Kind)
            || !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(Name)
                ? "service.ipc.provider_update_invalid"
                : null;
    }
}

/// <summary>Defines one bounded cursor-based poll of service-owned mihomo runtime logs.</summary>
public sealed record MihomoServiceIpcRuntimeLogQuery
{
    /// <summary>Gets the last sequence already observed by the caller, or zero for the beginning.</summary>
    public long AfterSequence { get; init; }

    /// <summary>Gets the maximum number of later entries requested.</summary>
    public int MaximumEntries { get; init; }

    /// <summary>Returns a stable validation error code, or null for a bounded log query.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        return AfterSequence < 0
            || MaximumEntries is < 1 or > MihomoServiceIpcProtocol.MaximumRuntimeLogEntries
                ? "service.ipc.runtime_log_query_invalid"
                : null;
    }
}

/// <summary>Contains one framed authenticated request sent to the mihomo service.</summary>
public sealed record MihomoServiceIpcRequest
{
    /// <summary>Gets the exact user-data generation for start/reload, or null for legacy recovery.</summary>
    public Guid? DataGenerationId { get; init; }

    /// <summary>Gets the caller protocol version.</summary>
    public int ProtocolVersion { get; init; }

    /// <summary>Gets the nonempty correlation identity.</summary>
    public Guid RequestId { get; init; }

    /// <summary>Gets the deployment-scoped 256-bit authentication token.</summary>
    public string AuthenticationToken { get; init; } = string.Empty;

    /// <summary>Gets the requested operation.</summary>
    public MihomoServiceIpcCommand Command { get; init; }

    /// <summary>Gets the exact runtime generation for start/reload.</summary>
    public long? Generation { get; init; }

    /// <summary>Gets the exact lowercase SHA-256 configuration hash for start/reload.</summary>
    public string? ConfigurationHash { get; init; }

    /// <summary>Gets the requested bounded service log count.</summary>
    public int? MaximumLogEntries { get; init; }

    /// <summary>Gets the expected service session, generation, and hash for a controller broker command.</summary>
    public MihomoServiceIpcControllerBinding? ExpectedRuntime { get; init; }

    /// <summary>Gets the exact active connection id for a close-one command.</summary>
    public string? ConnectionId { get; init; }

    /// <summary>Gets the bounded proxy selection for a select command.</summary>
    public MihomoServiceIpcProxySelection? ProxySelection { get; init; }

    /// <summary>Gets the cursor and count for a typed runtime-log poll.</summary>
    public MihomoServiceIpcRuntimeLogQuery? RuntimeLogQuery { get; init; }

    /// <summary>Gets the typed provider update requested from the active runtime.</summary>
    public MihomoServiceIpcProviderUpdate? ProviderUpdate { get; init; }

    /// <summary>Gets the proxy name for an individual, non-mutating delay test.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DelayProxyName { get; init; }

    /// <summary>Gets the provider scope of a node that is not a top-level proxy.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DelayProvider { get; init; }

    /// <summary>Returns a stable validation error code, or null for a structurally valid request.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (ProtocolVersion <= 0)
        {
            return "service.ipc.protocol_version_invalid";
        }

        if (RequestId == Guid.Empty)
        {
            return "service.ipc.request_id_invalid";
        }

        if (!MihomoServiceIpcProtocol.IsCanonicalSha256(AuthenticationToken))
        {
            return "service.ipc.authentication_token_invalid";
        }

        if (!Enum.IsDefined(Command))
        {
            return "service.ipc.command_invalid";
        }

        bool requiresGeneration = Command is MihomoServiceIpcCommand.Start
            or MihomoServiceIpcCommand.Reload;
        if (requiresGeneration
            && (Generation is null or < 1
                || DataGenerationId == Guid.Empty
                || !MihomoServiceIpcProtocol.IsCanonicalSha256(ConfigurationHash)))
        {
            return "service.ipc.generation_invalid";
        }

        if (!requiresGeneration && (Generation is not null || ConfigurationHash is not null || DataGenerationId is not null))
        {
            return "service.ipc.generation_unexpected";
        }

        bool isControllerBrokerCommand = Command is
            MihomoServiceIpcCommand.ProbeEffectiveConfiguration
            or MihomoServiceIpcCommand.GetConnections
            or MihomoServiceIpcCommand.CloseConnection
            or MihomoServiceIpcCommand.CloseAllConnections
            or MihomoServiceIpcCommand.GetProxyRuntimeSnapshot
            or MihomoServiceIpcCommand.ProbeProxyDelay
            or MihomoServiceIpcCommand.SelectProxy
            or MihomoServiceIpcCommand.GetRuntimeLogs
            or MihomoServiceIpcCommand.UpdateProvider;
        if (isControllerBrokerCommand
            && (ExpectedRuntime is null || ExpectedRuntime.Validate() is not null))
        {
            return "service.ipc.expected_runtime_invalid";
        }

        if (!isControllerBrokerCommand && ExpectedRuntime is not null)
        {
            return "service.ipc.expected_runtime_unexpected";
        }

        if (Command == MihomoServiceIpcCommand.ProbeProxyDelay)
        {
            if (!MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(DelayProxyName) || DelayProxyName is "." or ".."
                || DelayProvider is not null && (!MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(DelayProvider) || DelayProvider is "." or ".."))
            {
                return "service.ipc.delay_proxy_invalid";
            }
        }
        else if (DelayProxyName is not null || DelayProvider is not null) { return "service.ipc.delay_proxy_unexpected"; }

        if (Command == MihomoServiceIpcCommand.CloseConnection)
        {
            if (!MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(ConnectionId))
            {
                return "service.ipc.connection_id_invalid";
            }
        }
        else if (ConnectionId is not null)
        {
            return "service.ipc.connection_id_unexpected";
        }

        if (Command == MihomoServiceIpcCommand.SelectProxy)
        {
            if (ProxySelection is null || ProxySelection.Validate() is not null)
            {
                return "service.ipc.proxy_selection_invalid";
            }
        }
        else if (ProxySelection is not null)
        {
            return "service.ipc.proxy_selection_unexpected";
        }

        if (Command == MihomoServiceIpcCommand.GetRuntimeLogs)
        {
            if (RuntimeLogQuery is null || RuntimeLogQuery.Validate() is not null)
            {
                return "service.ipc.runtime_log_query_invalid";
            }
        }
        else if (RuntimeLogQuery is not null)
        {
            return "service.ipc.runtime_log_query_unexpected";
        }

        if (Command == MihomoServiceIpcCommand.UpdateProvider)
        {
            if (ProviderUpdate is null || ProviderUpdate.Validate() is not null)
            {
                return "service.ipc.provider_update_invalid";
            }
        }
        else if (ProviderUpdate is not null)
        {
            return "service.ipc.provider_update_unexpected";
        }

        if (Command == MihomoServiceIpcCommand.Logs)
        {
            if (MaximumLogEntries is null or < 1
                or > MihomoServiceIpcProtocol.MaximumLogEntries)
            {
                return "service.ipc.log_limit_invalid";
            }
        }
        else if (MaximumLogEntries is not null)
        {
            return "service.ipc.log_limit_unexpected";
        }

        return null;
    }
}
