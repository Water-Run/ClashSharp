using System.Security.Cryptography;
using System.Text;
using ClashSharp.Diagnostics;

namespace ClashSharp.ServiceProtocol;

/// <summary>Defines the versioned local IPC contract between Clash# and its mihomo Windows service.</summary>
public static class MihomoServiceIpcProtocol
{
    /// <summary>Gets the only protocol version accepted by this build.</summary>
    public const int CurrentVersion = 4;

    /// <summary>Allows a bounded child stop, startup observation and readiness check within one lifecycle command.</summary>
    public static TimeSpan LifecycleTimeout => TimeSpan.FromSeconds(25);

    /// <summary>Gets the maximum encoded request or response size.</summary>
    public const int MaximumFrameBytes = 1024 * 1024;

    /// <summary>Gets the maximum number of service log entries returned by one request.</summary>
    public const int MaximumLogEntries = 256;

    /// <summary>Gets the maximum character count retained for one service log entry.</summary>
    public const int MaximumLogEntryCharacters = 4096;

    /// <summary>Gets the maximum character count accepted for one controller identifier or selector.</summary>
    public const int MaximumControllerIdentifierCharacters = 512;

    /// <summary>Gets the maximum character count accepted for one controller text field.</summary>
    public const int MaximumControllerTextCharacters = 4096;

    /// <summary>Gets the maximum number of active connections returned by one broker request.</summary>
    public const int MaximumControllerConnections = 2048;

    /// <summary>Gets the maximum number of proxy groups returned by one broker request.</summary>
    public const int MaximumControllerProxyGroups = 256;

    /// <summary>Gets the maximum number of candidates returned for one proxy group.</summary>
    public const int MaximumControllerCandidatesPerGroup = 1024;

    /// <summary>Gets the maximum number of providers returned by one broker request.</summary>
    public const int MaximumControllerProviders = 512;

    /// <summary>Gets the maximum aggregate item count in one controller broker payload.</summary>
    public const int MaximumControllerAggregateItems = 4096;

    /// <summary>Gets the maximum aggregate character count in one controller broker payload.</summary>
    public const int MaximumControllerAggregateCharacters = 256 * 1024;

    /// <summary>Gets the maximum number of typed runtime log entries returned by one broker request.</summary>
    public const int MaximumRuntimeLogEntries = 256;

    /// <summary>Gets the maximum character count accepted for one typed runtime log message.</summary>
    public const int MaximumRuntimeLogMessageCharacters = RuntimeLogText.MaximumCharacters;

    /// <summary>
    /// Normalizes untrusted runtime-log text to the same bounded, single-line-safe contract on
    /// both the App-owned WebSocket and Service-owned IPC paths.
    /// </summary>
    public static string NormalizeRuntimeLogMessage(string message)
    {
        return RuntimeLogText.Normalize(message);
    }

    private const string PipePrefix = "ClashSharp.Mihomo.";

    /// <summary>Builds a stable owner/deployment-specific pipe name without exposing the SID or token.</summary>
    /// <param name="userSid">Canonical Windows user SID authorized by the service pipe ACL.</param>
    /// <param name="authenticationToken">Deployment-scoped 256-bit authentication token.</param>
    /// <returns>A stable pipe name scoped to the supplied SID.</returns>
    public static string BuildPipeName(string userSid, string authenticationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userSid);
        if (!IsCanonicalSha256(authenticationToken))
        {
            throw new ArgumentException(
                "The service IPC authentication token must be canonical lowercase SHA-256 text.",
                nameof(authenticationToken));
        }

        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes($"ClashSharp.Mihomo.IPC\0{userSid}\0{authenticationToken}"));
        return PipePrefix + Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }

    /// <summary>Builds one node probe with a fixed endpoint. Callers cannot supply a target URL to the service.</summary>
    public static string ProxyDelayPath(string name, string? provider = null)
    {
        if (!IsBoundedRequiredIdentifier(name) || name is "." or ".."
            || provider is not null && (!IsBoundedRequiredIdentifier(provider) || provider is "." or ".."))
        {
            throw new ArgumentException("Invalid proxy name.", nameof(name));
        }
        string path = provider is null
            ? $"proxies/{Uri.EscapeDataString(name)}/delay"
            : $"providers/proxies/{Uri.EscapeDataString(provider)}/{Uri.EscapeDataString(name)}/healthcheck";
        return path + "?timeout=3000&expected=204&url=https%3A%2F%2Fwww.gstatic.com%2Fgenerate_204";
    }

    /// <summary>Returns whether a token or content hash is canonical lowercase SHA-256 text.</summary>
    /// <param name="value">Candidate text.</param>
    /// <returns>True for exactly 64 lowercase hexadecimal characters.</returns>
    public static bool IsCanonicalSha256(string? value)
    {
        return value is { Length: 64 }
            && value.All(static character =>
                character is >= '0' and <= '9'
                or >= 'a' and <= 'f');
    }

    internal static bool IsBoundedRequiredIdentifier(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && value.Length <= MaximumControllerIdentifierCharacters
            && !value.Any(char.IsControl);
    }

    internal static bool IsBoundedControllerText(string? value)
    {
        return value is not null
            && value.Length <= MaximumControllerTextCharacters
            && !value.Any(char.IsControl);
    }
}

/// <summary>Identifies one authenticated service operation.</summary>
public enum MihomoServiceIpcCommand
{
    /// <summary>Negotiates protocol version and observes the service session.</summary>
    Hello = 0,

    /// <summary>Returns the current service-child state.</summary>
    Status = 1,

    /// <summary>Starts the service child for an exact runtime generation and hash.</summary>
    Start = 2,

    /// <summary>Restarts the service child on an exact runtime generation and hash.</summary>
    Reload = 3,

    /// <summary>Stops the service child while leaving the service host available.</summary>
    Stop = 4,

    /// <summary>Returns a bounded snapshot of service startup/runtime log entries.</summary>
    Logs = 5,

    /// <summary>Reads the effective routing mode, TUN state, and mixed port from mihomo.</summary>
    ProbeEffectiveConfiguration = 6,

    /// <summary>Returns a bounded typed snapshot of active mihomo connections.</summary>
    GetConnections = 7,

    /// <summary>Closes one active connection identified by a typed bounded identifier.</summary>
    CloseConnection = 8,

    /// <summary>Closes every active mihomo connection.</summary>
    CloseAllConnections = 9,

    /// <summary>Returns bounded typed proxy-group and provider snapshots.</summary>
    GetProxyRuntimeSnapshot = 10,

    /// <summary>Selects one proxy in one proxy group.</summary>
    SelectProxy = 11,

    /// <summary>Polls the service-owned bounded ring of typed mihomo runtime logs.</summary>
    GetRuntimeLogs = 12,

    /// <summary>Requests an update of one named proxy or rule provider.</summary>
    UpdateProvider = 13,

    /// <summary>Measures a single named proxy against the fixed connectivity check.</summary>
    ProbeProxyDelay = 14,
}

/// <summary>Classifies the service-owned mihomo child lifecycle.</summary>
public enum MihomoServiceChildState
{
    /// <summary>No service-owned child exists.</summary>
    Stopped = 0,

    /// <summary>A child is being created and bound to its Job Object.</summary>
    Starting = 1,

    /// <summary>The service owns a running child.</summary>
    Running = 2,

    /// <summary>The service is stopping its child and has not released ownership yet.</summary>
    Stopping = 3,

    /// <summary>The last lifecycle operation failed and ownership cannot be claimed as ready.</summary>
    Faulted = 4,
}

/// <summary>Classifies the effective mihomo routing mode exposed by the controller.</summary>
public enum MihomoServiceIpcRoutingMode
{
    /// <summary>Routes traffic directly.</summary>
    Direct = 0,

    /// <summary>Routes traffic according to the active rule set.</summary>
    Rule = 1,

    /// <summary>Routes eligible traffic through the selected global proxy.</summary>
    Global = 2,
}

/// <summary>Identifies the controller namespace that owns one provider resource.</summary>
public enum MihomoServiceIpcProviderKind
{
    /// <summary>A proxy-provider resource.</summary>
    Proxy = 0,

    /// <summary>A rule-provider resource.</summary>
    Rule = 1,
}

/// <summary>Classifies one normalized mihomo runtime log entry.</summary>
public enum MihomoServiceIpcRuntimeLogLevel
{
    /// <summary>Diagnostic detail.</summary>
    Debug = 0,

    /// <summary>Normal operational information.</summary>
    Information = 1,

    /// <summary>A recoverable warning.</summary>
    Warning = 2,

    /// <summary>An error or fatal runtime event.</summary>
    Error = 3,
}
