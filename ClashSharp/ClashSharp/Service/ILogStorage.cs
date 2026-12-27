using System;
using System.Collections.Generic;
using System.Threading;
using ClashSharp.Model;

namespace ClashSharp.Service;

internal readonly record struct NodeLatencyObservation(int Milliseconds, string? ProviderName, long? ProviderUpdatedAtTicks);

/// <summary>Provides complete operations on logs, traffic, and rule statistics, without exposing repository ownership.</summary>
/// <remarks>Results are detached values. Consumers must not retain file handles or dispose the underlying generation.</remarks>
internal interface ILogStorage
{
    LogStorageSummary GetStorageSummary();

    TrafficStatisticsSummary GetTrafficStatisticsSummary();

    long GetTrafficBytesSince(DateTimeOffset cutoff);

    IReadOnlyList<TrafficStatisticRow> GetProfileTrafficRows(int limit);

    IReadOnlyList<TrafficStatisticRow> GetDailyTrafficRows(int limit);

    IReadOnlyList<TrafficStatisticRow> GetNodeTrafficRows(int limit);

    void UpsertNodeHealth(string nodeName, string regionCode, int? latencyMilliseconds);

    void StoreNodeHealth(string profileId, IReadOnlyList<ProxyNode> nodes, CancellationToken cancellationToken);

    int? GetNodeLatencyMilliseconds(string nodeName) => ReadNodeLatency(nodeName, null, null)?.Milliseconds;

    NodeLatencyObservation? ReadNodeLatency(string nodeName, string? appliedProfileId, string? configurationIdentity);

    void EnsureRuleHitRows(IEnumerable<RulePreview> rules);

    void IncrementRuleHit(string ruleName, long increment = 1);

    int AppendConnectionSnapshot(IEnumerable<ActiveConnection> connections);

    int AppendTrafficSnapshot(MihomoTrafficSnapshot snapshot);

    IReadOnlyDictionary<string, long> GetRuleHitCounts();

    IReadOnlyDictionary<string, long> GetRuleHitCounts(string configurationIdentity) => new Dictionary<string, long>();

    /// <summary>Appends an entry; a storage failure drops it, and the next write that succeeds reports the loss.</summary>
    void AppendLog(string level, string source, string message, string? detail);

    /// <summary>Appends an entry and reports a storage failure to the caller, for callers with their own fallback.</summary>
    /// <remarks>A store that drops entries on storage failure, and every store that wraps one, must override this.</remarks>
    void AppendLogOrThrow(string level, string source, string message, string? detail) =>
        AppendLog(level, source, message, detail);

    IReadOnlyList<LogRecord> GetRecentLogs(int limit);

    IReadOnlyList<LogRecord> GetRecentLogs(string source, int limit);

    IReadOnlyList<LogRecord> GetLogs(int limit, string? source = null, string? level = null, string? searchText = null);

    LogCleanupPreview PreviewLogCleanup(string? level = null, string? source = null);

    long CleanupLogs(string? level = null, string? source = null);

    IReadOnlyList<string> GetLogSources();

    void ExportDatabase(string destinationPath);

    void CleanupBefore(DateTimeOffset cutoff);

    void CleanupToSize(long targetSizeBytes);

    void CleanupToLogCount(long maxLogCount);

    void ClearAll();

    long PreviewCleanupBefore(DateTimeOffset cutoff);

    long PreviewCleanupToLogCount(long maxLogCount);

    long PreviewClearAll();
}
