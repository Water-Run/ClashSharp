namespace ClashSharp.ServiceProtocol;

/// <summary>Contains one correlated service response and an optional bounded log snapshot.</summary>
public sealed record MihomoServiceIpcResponse
{
    /// <summary>Gets the service protocol version.</summary>
    public int ProtocolVersion { get; init; }

    /// <summary>Gets the request identity copied from the request.</summary>
    public Guid RequestId { get; init; }

    /// <summary>Gets whether the requested operation completed successfully.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Gets a stable nonlocalized failure code.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Gets the post-operation service snapshot when the request was authenticated.</summary>
    public MihomoServiceIpcSnapshot? Snapshot { get; init; }

    /// <summary>Gets the bounded service log snapshot returned by a logs command.</summary>
    public IReadOnlyList<string> Logs { get; init; } = Array.Empty<string>();

    /// <summary>Gets the bounded readiness projection returned by a probe command.</summary>
    public MihomoServiceIpcEffectiveConfiguration? EffectiveConfiguration { get; init; }

    /// <summary>Gets the bounded typed active-connection snapshot.</summary>
    public MihomoServiceIpcConnectionSnapshot? ConnectionSnapshot { get; init; }

    /// <summary>Gets the bounded typed proxy-group and provider snapshot.</summary>
    public MihomoServiceIpcProxyRuntimeSnapshot? ProxyRuntimeSnapshot { get; init; }

    /// <summary>Gets the bounded cursor-based typed mihomo runtime-log snapshot.</summary>
    public MihomoServiceIpcRuntimeLogSnapshot? RuntimeLogSnapshot { get; init; }

    /// <summary>Gets the core's measured round-trip time for the requested node.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ProxyDelayMilliseconds { get; init; }

    /// <summary>Returns a stable validation error code, or null for a coherent response.</summary>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? Validate()
    {
        if (ProtocolVersion <= 0 || RequestId == Guid.Empty)
        {
            return "service.ipc.response_header_invalid";
        }

        if (Succeeded == !string.IsNullOrWhiteSpace(ErrorCode))
        {
            return "service.ipc.response_outcome_invalid";
        }

        if (!Succeeded && !MihomoServiceIpcProtocol.IsBoundedRequiredIdentifier(ErrorCode))
        {
            return "service.ipc.response_outcome_invalid";
        }

        if (Snapshot is not null && Snapshot.Validate() is not null)
        {
            return "service.ipc.response_snapshot_invalid";
        }

        if (Logs is null || Logs.Count > MihomoServiceIpcProtocol.MaximumLogEntries)
        {
            return "service.ipc.response_logs_invalid";
        }

        foreach (string entry in Logs)
        {
            if (entry is null
                || entry.Length > MihomoServiceIpcProtocol.MaximumLogEntryCharacters)
            {
                return "service.ipc.response_log_entry_invalid";
            }
        }

        if (EffectiveConfiguration?.Validate() is not null)
        {
            return "service.ipc.response_effective_configuration_invalid";
        }

        if (ConnectionSnapshot?.Validate() is not null)
        {
            return "service.ipc.response_connection_snapshot_invalid";
        }

        if (ProxyRuntimeSnapshot?.Validate() is not null)
        {
            return "service.ipc.response_proxy_runtime_snapshot_invalid";
        }

        if (RuntimeLogSnapshot?.Validate() is not null)
        {
            return "service.ipc.response_runtime_log_snapshot_invalid";
        }

        if (ProxyDelayMilliseconds is <= 0 or > 65535) { return "service.ipc.response_delay_invalid"; }
        int controllerPayloadCount = (EffectiveConfiguration is null ? 0 : 1)
            + (ProxyDelayMilliseconds.HasValue ? 1 : 0)
            + (ConnectionSnapshot is null ? 0 : 1)
            + (ProxyRuntimeSnapshot is null ? 0 : 1)
            + (RuntimeLogSnapshot is null ? 0 : 1);
        if (controllerPayloadCount > 1
            || controllerPayloadCount > 0 && Logs.Count > 0)
        {
            return "service.ipc.response_payload_conflict";
        }

        if (!Succeeded && (controllerPayloadCount > 0 || Logs.Count > 0))
        {
            return "service.ipc.response_failure_payload_invalid";
        }

        return null;
    }

    /// <summary>Validates correlation, runtime binding, and exact payload shape for one request.</summary>
    /// <param name="request">The request that this response must satisfy.</param>
    /// <returns>A nonlocalized error code or null.</returns>
    public string? ValidateFor(MihomoServiceIpcRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? validationError = Validate();
        if (validationError is not null)
        {
            return validationError;
        }

        if (request.Validate() is not null)
        {
            return "service.ipc.response_request_invalid";
        }

        // A mismatched-version service rejects the request with its own protocol version and
        // service.ipc.protocol_incompatible. Preserve that correlated diagnostic instead of
        // collapsing it into a generic framing error.
        bool protocolMismatchFailure = !Succeeded
            && StringComparer.Ordinal.Equals(ErrorCode, "service.ipc.protocol_incompatible");
        if (RequestId != request.RequestId
            || (!protocolMismatchFailure && ProtocolVersion != request.ProtocolVersion))
        {
            return "service.ipc.response_correlation_invalid";
        }

        bool isControllerBrokerCommand = request.Command is
            MihomoServiceIpcCommand.ProbeEffectiveConfiguration
            or MihomoServiceIpcCommand.GetConnections
            or MihomoServiceIpcCommand.CloseConnection
            or MihomoServiceIpcCommand.CloseAllConnections
            or MihomoServiceIpcCommand.GetProxyRuntimeSnapshot
            or MihomoServiceIpcCommand.ProbeProxyDelay
            or MihomoServiceIpcCommand.SelectProxy
            or MihomoServiceIpcCommand.GetRuntimeLogs
            or MihomoServiceIpcCommand.UpdateProvider;
        if (isControllerBrokerCommand && Succeeded)
        {
            MihomoServiceIpcControllerBinding expectedRuntime = request.ExpectedRuntime!;
            if (Snapshot is not
                {
                    ChildState: MihomoServiceChildState.Running,
                    ActiveGeneration: not null,
                    ActiveConfigurationHash: not null,
                }
                || Snapshot.SessionId != expectedRuntime.ServiceSessionId
                || Snapshot.ActiveGeneration != expectedRuntime.Generation
                || Snapshot.ActiveDataGenerationId != expectedRuntime.DataGenerationId
                || !string.Equals(
                    Snapshot.ActiveConfigurationHash,
                    expectedRuntime.ConfigurationHash,
                    StringComparison.Ordinal))
            {
                return "service.ipc.response_runtime_binding_invalid";
            }
        }

        if (!Succeeded)
        {
            return null;
        }

        bool hasExpectedPayload = request.Command switch
        {
            MihomoServiceIpcCommand.ProbeEffectiveConfiguration =>
                EffectiveConfiguration is not null
                && ConnectionSnapshot is null
                && ProxyRuntimeSnapshot is null
                && RuntimeLogSnapshot is null
                && Logs.Count == 0,
            MihomoServiceIpcCommand.GetConnections =>
                EffectiveConfiguration is null
                && ConnectionSnapshot is not null
                && ProxyRuntimeSnapshot is null
                && RuntimeLogSnapshot is null
                && Logs.Count == 0,
            MihomoServiceIpcCommand.GetProxyRuntimeSnapshot =>
                EffectiveConfiguration is null
                && ConnectionSnapshot is null
                && ProxyRuntimeSnapshot is not null
                && RuntimeLogSnapshot is null
                && Logs.Count == 0,
            MihomoServiceIpcCommand.GetRuntimeLogs =>
                EffectiveConfiguration is null
                && ConnectionSnapshot is null
                && ProxyRuntimeSnapshot is null
                && RuntimeLogSnapshot is not null
                && Logs.Count == 0,
            MihomoServiceIpcCommand.Logs =>
                EffectiveConfiguration is null
                && ConnectionSnapshot is null
                && ProxyRuntimeSnapshot is null
                && RuntimeLogSnapshot is null,
            _ => EffectiveConfiguration is null
                && ConnectionSnapshot is null
                && ProxyRuntimeSnapshot is null
                && RuntimeLogSnapshot is null
                && Logs.Count == 0,
        };
        if (!hasExpectedPayload || (request.Command == MihomoServiceIpcCommand.ProbeProxyDelay) != ProxyDelayMilliseconds.HasValue)
        {
            return "service.ipc.response_command_payload_invalid";
        }

        if (request.Command == MihomoServiceIpcCommand.GetRuntimeLogs)
        {
            MihomoServiceIpcRuntimeLogQuery query = request.RuntimeLogQuery!;
            if (RuntimeLogSnapshot!.Entries.Count > query.MaximumEntries
                || RuntimeLogSnapshot.Entries.Any(entry => entry.Sequence <= query.AfterSequence))
            {
                return "service.ipc.response_runtime_log_cursor_invalid";
            }
        }

        return null;
    }
}
