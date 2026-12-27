using System.Globalization;
using ClashSharp.Model;
using ClashSharp.Service;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for SQLite log storage behavior.</summary>
public sealed partial class LogStorageServiceTests
{
    [Fact]
    public async Task CounterIntervalAcrossConfigurationChange_HasUnknownProfileRatherThanTheNewTarget()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "failed-target");
        Guid epoch = Guid.NewGuid();
        storage.AppendTrafficSnapshot(new(epoch, 10, 20, [], ProfileId: "a", ConfigurationIdentity: "generation-a"));
        storage.AppendTrafficSnapshot(new(epoch, 30, 60, [], ProfileId: "b", ConfigurationIdentity: "generation-b"));
        storage.AppendTrafficSnapshot(new(epoch, 40, 80, [], ProfileId: "b", ConfigurationIdentity: "generation-b"));
        Assert.Equal(20, Assert.Single(storage.GetProfileTrafficRows(10), row => row.Label == "unknown").UploadBytes);
        Assert.Equal(10, Assert.Single(storage.GetProfileTrafficRows(10), row => row.Label == "b").UploadBytes);
    }

    [Fact]
    public async Task TrafficIdentity_UsesSampleIdentityAndPersistsDetailGaps()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "failed-target");
        storage.AppendTrafficSnapshot(new(Guid.NewGuid(), 100, 200, [], ConnectionsComplete: false,
            TotalConnectionCount: 2049, ProfileId: "installed-a"));
        TrafficStatisticRow row = Assert.Single(storage.GetProfileTrafficRows(10));
        Assert.Equal("installed-a", row.Label);
        Assert.Equal(100, row.UploadBytes);
        Assert.Equal(1, storage.GetTrafficStatisticsSummary().IncompleteSampleCount);
        storage.ClearAll();
        Assert.Equal(0, storage.GetTrafficStatisticsSummary().IncompleteSampleCount);
    }

    [Fact]
    public async Task IncompleteConnections_UpdateTotalsWithoutRetiringConnectionBaselines()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        Guid epoch = Guid.NewGuid();
        ActiveConnection first = TrafficConnection(100, 200);
        storage.AppendTrafficSnapshot(new(epoch, 100, 200, [first]));
        storage.AppendTrafficSnapshot(new(epoch, 150, 260, [], ConnectionsComplete: false, TotalConnectionCount: 2049));
        storage.AppendTrafficSnapshot(new(epoch, 180, 300, [first with { UploadBytes = 180, DownloadBytes = 300 }]));

        Assert.Equal(180, storage.GetTrafficStatisticsSummary().TotalUploadBytes);
        Assert.Equal(300, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
        Assert.Equal(1, storage.GetRuleHitCounts()[first.RawRuleDisplay]);
        Assert.Equal(180, Assert.Single(storage.GetNodeTrafficRows(10)).UploadBytes);
        Assert.Equal(300, Assert.Single(storage.GetNodeTrafficRows(10)).DownloadBytes);
    }

    [Fact]
    public async Task IncompleteNewEpoch_DiscardsThePreviousCoresConnectionBaselines()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        ActiveConnection row = TrafficConnection(100, 200);
        storage.AppendTrafficSnapshot(new(Guid.NewGuid(), 100, 200, [row]));
        Guid replacement = Guid.NewGuid();
        storage.AppendTrafficSnapshot(new(replacement, 30, 60, [], ConnectionsComplete: false, TotalConnectionCount: 2049));
        storage.AppendTrafficSnapshot(new(replacement, 40, 80, [row with { UploadBytes = 40, DownloadBytes = 80 }]));
        Assert.Equal(140, storage.GetTrafficStatisticsSummary().TotalUploadBytes);
        Assert.Equal(280, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
        Assert.Equal(140, Assert.Single(storage.GetNodeTrafficRows(10)).UploadBytes);
    }

    [Fact]
    public async Task TrafficSnapshot_ClosedAndShortConnectionsRemainInTotalsAndDailyAndProfileRows()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        Guid epoch = Guid.NewGuid();
        ActiveConnection row = TrafficConnection(100, 1000);
        storage.AppendTrafficSnapshot(new(epoch, 100, 1000, [row]));
        storage.AppendTrafficSnapshot(new(epoch, 150, 245760, []));
        storage.AppendTrafficSnapshot(new(epoch, 150, 245760, []));

        TrafficStatisticsSummary totals = storage.GetTrafficStatisticsSummary();
        Assert.Equal(150, totals.TotalUploadBytes);
        Assert.Equal(245760, totals.TotalDownloadBytes);
        Assert.Equal(2, totals.SnapshotCount);
        Assert.Equal(1, totals.ConnectionCount);
        Assert.Equal(245760, Assert.Single(storage.GetDailyTrafficRows(10)).DownloadBytes);
        Assert.Equal(245760, Assert.Single(storage.GetProfileTrafficRows(10)).DownloadBytes);
        Assert.Equal(245910, storage.GetTrafficBytesSince(DateTimeOffset.UnixEpoch));
        Assert.Equal(1, storage.GetRuleHitCounts()[row.RawRuleDisplay]);
    }

    [Fact]
    public async Task TrafficSnapshot_ReopenedRepositoryDoesNotDuplicateTotalsConnectionDeltasOrRuleHits()
    {
        using TempDatabase database = new();
        Guid epoch = Guid.NewGuid();
        ActiveConnection row = TrafficConnection(100, 200);
        await using (LogStorageService first = new(database.Path, () => "profile-a"))
        {
            first.AppendTrafficSnapshot(new(epoch, 100, 200, [row]));
        }

        await using LogStorageService reopened = new(database.Path, () => "profile-a");
        Assert.Equal(0, reopened.AppendTrafficSnapshot(new(epoch, 100, 200, [row])));
        Assert.Equal(1, reopened.AppendTrafficSnapshot(new(epoch, 140, 260,
            [row with { UploadBytes = 140, DownloadBytes = 260 }])));
        Assert.Equal(140, reopened.GetTrafficStatisticsSummary().TotalUploadBytes);
        Assert.Equal(260, reopened.GetTrafficStatisticsSummary().TotalDownloadBytes);
        Assert.Equal(1, reopened.GetRuleHitCounts()[row.RawRuleDisplay]);
        Assert.Equal(1, Assert.Single(reopened.GetProfileTrafficRows(10)).SampleCount);
    }

    /// <summary>Simulates log storage that rejects every write, as a full disk does, and then recovers.</summary>
    /// <remarks>
    /// Callers log from catch blocks, event handlers and startup proxy recovery. Before, each of them threw the
    /// storage failure, so a full disk turned a handled failure into a new, unhandled one.
    /// </remarks>
    [Fact]
    public async Task AppendLog_StorageFailure_DoesNotReachTheCallerAndIsReportedOnceStorageRecovers()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        storage.AppendLog("Info", "Test", "before", null);
        using SqliteConnection injection = new($"Data Source={database.Path}");
        injection.Open();
        using SqliteCommand fault = injection.CreateCommand();
        fault.CommandText = "CREATE TRIGGER RejectLogs BEFORE INSERT ON Logs BEGIN SELECT RAISE(FAIL, 'database or disk is full'); END;";
        fault.ExecuteNonQuery();

        storage.AppendLog("Warning", "ProxyRecovery", "lost one", null);
        storage.AppendLog("Warning", "ProxyRecovery", "lost two", null);

        // The startup diagnostic sink writes a text file only when the store reports the failure.
        Assert.Throws<SqliteException>(() => storage.AppendLogOrThrow("Error", "ApplicationLifecycle", "reported", null));

        fault.CommandText = "DROP TRIGGER RejectLogs;";
        fault.ExecuteNonQuery();
        storage.AppendLog("Info", "Test", "after", null);

        string[] messages = [.. storage.GetRecentLogs(10).Select(log => log.Message)];
        Assert.Contains("before", messages);
        Assert.Contains("after", messages);
        Assert.DoesNotContain("lost one", messages);
        Assert.Single(messages, message => message.StartsWith("2 log entries could not be written", StringComparison.Ordinal));
    }

    /// <summary>Simulates ten runtime applies, each a new configuration identity with its own rule hits.</summary>
    /// <remarks>Only the active identity is ever read; rows of older identities used to stay forever.</remarks>
    [Fact]
    public async Task ObservedRuleHits_KeepOnlyTheMostRecentConfigurationIdentities()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        Guid epoch = Guid.NewGuid();
        for (int generation = 1; generation <= 10; generation++)
        {
            ActiveConnection row = TrafficConnection(10, 10) with { Id = "connection-" + generation.ToString(CultureInfo.InvariantCulture) };
            storage.AppendTrafficSnapshot(new(epoch, generation * 10, generation * 10, [row],
                ConfigurationIdentity: "generation-" + generation.ToString(CultureInfo.InvariantCulture)));
        }

        Assert.Equal(1, Assert.Single(storage.GetRuleHitCounts("generation-10")).Value);
        Assert.Empty(storage.GetRuleHitCounts("generation-1"));
        using SqliteConnection connection = new($"Data Source={database.Path}");
        connection.Open();
        using SqliteCommand count = connection.CreateCommand();
        count.CommandText = "SELECT COUNT(DISTINCT ConfigurationIdentity) FROM ObservedRuleHits;";
        Assert.InRange(Convert.ToInt32(count.ExecuteScalar(), CultureInfo.InvariantCulture), 1, LogStorageService.RetainedRuleHitIdentities + 1);
    }

    [Fact]
    public async Task TrafficSnapshot_FailedCommitRollsBackRowsAndBaselinesSoRetryCountsOnce()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        storage.GetTrafficStatisticsSummary();
        using SqliteConnection injection = new($"Data Source={database.Path}");
        injection.Open();
        using SqliteCommand fault = injection.CreateCommand();
        fault.CommandText = "CREATE TRIGGER RejectTraffic BEFORE INSERT ON TrafficSnapshots BEGIN SELECT RAISE(FAIL, 'injected'); END;";
        fault.ExecuteNonQuery();
        ActiveConnection row = TrafficConnection(20, 50);
        MihomoTrafficSnapshot sample = new(Guid.NewGuid(), 100, 200, [row]);

        Assert.Throws<SqliteException>(() => storage.AppendTrafficSnapshot(sample));
        Assert.Equal(0, storage.GetTrafficStatisticsSummary().ConnectionCount);
        Assert.Empty(storage.GetRuleHitCounts());
        fault.CommandText = "DROP TRIGGER RejectTraffic;";
        fault.ExecuteNonQuery();
        storage.AppendTrafficSnapshot(sample);
        storage.AppendTrafficSnapshot(sample);
        Assert.Equal(100, storage.GetTrafficStatisticsSummary().TotalUploadBytes);
        Assert.Equal(200, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
        Assert.Equal(1, storage.GetRuleHitCounts()[row.RawRuleDisplay]);
    }

    [Fact]
    public async Task TrafficSnapshot_NewCoreAndResetCountersHaveIndependentBaselines()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        Guid nextEpoch = Guid.NewGuid();
        storage.AppendTrafficSnapshot(new(Guid.NewGuid(), 100, 200, []));
        storage.AppendTrafficSnapshot(new(nextEpoch, 400, 800, []));
        storage.AppendTrafficSnapshot(new(nextEpoch, 10, 20, []));
        Assert.Equal(510, storage.GetTrafficStatisticsSummary().TotalUploadBytes);
        Assert.Equal(1020, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
    }

    [Fact]
    public async Task TrafficSnapshot_ClearHistoryDoesNotBringOldTrafficBackOnNextSample()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        Guid epoch = Guid.NewGuid();
        ActiveConnection row = TrafficConnection(100, 200);
        storage.AppendTrafficSnapshot(new(epoch, 100, 200, [row]));
        storage.ClearAll();
        storage.AppendTrafficSnapshot(new(epoch, 100, 200, [row]));
        Assert.Equal(0, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
        Assert.Equal(0, storage.GetTrafficStatisticsSummary().ConnectionCount);
        Assert.Empty(storage.GetRuleHitCounts());

        storage.AppendTrafficSnapshot(new(epoch, 140, 260,
            [row with { UploadBytes = 140, DownloadBytes = 260 }]));
        Assert.Equal(40, storage.GetTrafficStatisticsSummary().TotalUploadBytes);
        Assert.Equal(60, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
    }

    [Fact]
    public async Task TrafficSnapshot_ConcurrentDuplicateReadersCommitOnlyOnce()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile-a");
        MihomoTrafficSnapshot snapshot = new(Guid.NewGuid(), 50, 100, []);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => storage.AppendTrafficSnapshot(snapshot))));
        Assert.Equal(100, storage.GetTrafficStatisticsSummary().TotalDownloadBytes);
        Assert.Equal(1, storage.GetTrafficStatisticsSummary().SnapshotCount);
    }

    private static ActiveConnection TrafficConnection(long upload, long download) =>
        new("traffic-test-connection", "test", "example.invalid", "MATCH", string.Empty, "DIRECT", upload, download, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task DisposeAsync_DrainsAcceptedSnapshotAndRejectsLateStorageWork()
    {
        using TempDatabase tempDatabase = new();
        using ManualResetEventSlim release = new();
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        Task<int> write = Task.Run(() => service.AppendConnectionSnapshot(WaitForRelease()));
        await entered.Task.WaitAsync(TestTimeouts.Completion);
        Task retirement = service.DisposeAsync().AsTask();
        try
        {
            Assert.False(retirement.IsCompleted);
            Assert.Throws<ObjectDisposedException>(() => service.AppendLog("Info", "late", "late", null));
            Assert.Throws<ObjectDisposedException>(() => service.GetStorageSummary());
            Assert.Throws<ObjectDisposedException>(service.ResetAfterDataDeletion);
        }
        finally
        {
            release.Set();
        }

        Assert.Equal(1, await write);
        await retirement.WaitAsync(TestTimeouts.Completion);
        await service.DisposeAsync();
        await using LogStorageService reopened = new(tempDatabase.Path, () => "profile-a");
        Assert.Equal(1, reopened.GetTrafficStatisticsSummary().ConnectionCount);

        IEnumerable<ActiveConnection> WaitForRelease()
        {
            entered.SetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10))) { throw new TimeoutException("The test did not release the accepted snapshot."); }
            yield return new ActiveConnection("1", "app", "example.test", "MATCH", string.Empty, "DIRECT", 10, 20, DateTimeOffset.UtcNow);
        }
    }

    [Fact]
    public async Task DisposeAsync_ReleasesOnlyOwnedDatabaseHandlesAndPreservesCapturedLogs()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        service.AppendLog("Info", "Before", "saved", null);
        IReadOnlyList<LogRecord> captured = service.GetRecentLogs(1);
        await service.DisposeAsync();

        using (FileStream exclusive = new(tempDatabase.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(exclusive.Length > 0);
        }

        Assert.Equal("saved", Assert.Single(captured).Message);
        string destination = Path.Combine(Path.GetDirectoryName(tempDatabase.Path)!, "new-directory", "export.sqlite3");
        Assert.Throws<ObjectDisposedException>(() => service.ExportDatabase(destination));
        Assert.False(Directory.Exists(Path.GetDirectoryName(destination)));
    }

    [Fact]
    public async Task DirectoryFactory_IsPureAndRetiredInstanceCannotChangeEitherGeneration()
    {
        using TempDatabase tempDatabase = new();
        string root = Path.GetDirectoryName(tempDatabase.Path)!;
        string first = Path.Combine(root, "first");
        string second = Path.Combine(root, "second");
        LogStorageService old = LogStorageServiceFactory.CreateForDirectory(first, () => "a");
        Assert.False(Directory.Exists(first));
        old.AppendLog("Info", "Old", "old", null);
        await old.DisposeAsync();
        await using LogStorageService replacement = LogStorageServiceFactory.CreateForDirectory(second, () => "b");
        replacement.AppendLog("Info", "New", "new", null);
        Assert.Throws<ObjectDisposedException>(old.ClearAll);
        await using LogStorageService reopened = LogStorageServiceFactory.CreateForDirectory(first, () => "a");
        Assert.Equal("old", Assert.Single(reopened.GetRecentLogs(1)).Message);
        Assert.Equal("new", Assert.Single(replacement.GetRecentLogs(1)).Message);
    }

    [Fact]
    public void AppendLog_RedactsAndBoundsEveryFieldBeforePersistence()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        service.AppendLog(
            "Info",
            "https://user:private-source@example.test",
            "request failed: password=private-password",
            "Authorization: Bearer private-token\n" + new string('x', 100_000));

        LogRecord record = Assert.Single(service.GetRecentLogs(1));
        Assert.DoesNotContain("private-source", record.Source, StringComparison.Ordinal);
        Assert.DoesNotContain("private-password", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private-token", record.Detail, StringComparison.Ordinal);
        Assert.InRange(record.Detail.Length, 1, ClashSharp.Diagnostics.RuntimeLogText.MaximumCharacters);
    }

    [Fact]
    public void Constructor_DoesNotCreateDatabaseDirectory()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "clashsharp-log-constructor-" + Guid.NewGuid().ToString("N"));
        string databasePath = Path.Combine(root, "nested", "logs.sqlite3");

        _ = new LogStorageService(databasePath, () => "profile-a");

        Assert.False(Directory.Exists(root));
    }

    /// <summary>Verifies connection snapshots aggregate profile traffic using the injected active profile id.</summary>
    [Fact]
    public void AppendConnectionSnapshot_UsesInjectedActiveProfileId()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        ActiveConnection connection = new(
            "1",
            "curl",
            "example.com",
            "DOMAIN-SUFFIX",
            "example.com",
            "Proxy A",
            100,
            200,
            DateTimeOffset.UtcNow);

        int inserted = service.AppendConnectionSnapshot([connection]);

        TrafficStatisticRow row = Assert.Single(service.GetProfileTrafficRows(1));
        Assert.Equal(1, inserted);
        Assert.Equal("profile-a", row.Label);
        Assert.Equal(100, row.UploadBytes);
        Assert.Equal(200, row.DownloadBytes);
        Assert.Equal(1, row.SampleCount);
    }

    /// <summary>Verifies injected profile resolution runs before the SQLite serialization lock is acquired.</summary>
    [Fact]
    public void AppendConnectionSnapshot_ResolvesExternalDependenciesOutsideStorageLock()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService? service = null;
        service = new LogStorageService(
            tempDatabase.Path,
            () =>
            {
                Task<LogStorageSummary> concurrentRead = Task.Run(
                    () => service!.GetStorageSummary());
                Assert.True(
                    concurrentRead.Wait(TimeSpan.FromSeconds(5)),
                    "The active-profile callback ran while the storage lock was held.");
                _ = concurrentRead.GetAwaiter().GetResult();
                return "profile-a";
            });

        int inserted = service.AppendConnectionSnapshot([]);

        Assert.Equal(0, inserted);
    }

    /// <summary>Verifies recent-window traffic can be queried from persisted traffic snapshots.</summary>
    [Fact]
    public void GetTrafficBytesSince_ReturnsRecentTrafficSnapshotBytes()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        ActiveConnection connection = new(
            "1",
            "curl",
            "example.com",
            "DOMAIN-SUFFIX",
            "example.com",
            "Proxy A",
            100,
            200,
            DateTimeOffset.UtcNow);

        service.AppendConnectionSnapshot([connection]);

        long windowBytes = service.GetTrafficBytesSince(DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.Equal(300, windowBytes);
    }

    [Fact]
    public async Task TrayReadsTheObservedProfileAndGenerationEvenIfTheDesiredProfileIsDifferent()
    {
        using TempDatabase database = new();
        RuntimeConfigurationIntegrityObservation applied = new(true,
            new(ClashSharpMode.FullTakeover, false, 7890, "installed"), 1, new string('c', 64));
        ProxyNode measured = new("Shared", "SS", new("HK", "HK", "HK"), 42)
        { ConfigurationIdentity = applied.StatisticsIdentity };
        await using (LogStorageService writer = new(database.Path, () => "desired"))
        {
            writer.UpsertNodeHealth("Shared", "US", 190);
            ((ILogStorage)writer).StoreNodeHealth("installed", [measured], default);
        }

        await using LogStorageService storage = new(database.Path, () => "desired");
        var runtime = new TrayStatusRuntimeAdapter(_ => Task.FromResult(new TrayProxyData(
            [new("GLOBAL", "Selector", "Shared", ["Shared"])])), () => applied);
        var tray = new TrayStatusService(runtime, new TrayStatusHealthStorageAdapter(storage), static name => name);
        Assert.Equal(190, storage.GetNodeLatencyMilliseconds("Shared"));
        Assert.Equal(42, (await tray.GetSnapshotAsync(default)).LatencyMilliseconds);

        applied = applied with { AppliedGeneration = 2, AppliedContentHash = new string('d', 64) };
        Assert.Null((await tray.GetSnapshotAsync(default)).LatencyMilliseconds);
        ((ILogStorage)storage).StoreNodeHealth("installed",
            [measured with { ConfigurationIdentity = applied.StatisticsIdentity, LatencyMilliseconds = 11 }], default);
        Assert.Equal(11, (await tray.GetSnapshotAsync(default)).LatencyMilliseconds);
        applied = applied with { DataGenerationId = Guid.NewGuid() };
        Assert.Null((await tray.GetSnapshotAsync(default)).LatencyMilliseconds);
    }

    [Theory]
    [InlineData("same", 27)]
    [InlineData("newer", null)]
    [InlineData("different-provider", null)]
    [InlineData("removed", null)]
    [InlineData("unknown", null)]
    [InlineData("ambiguous", null)]
    [InlineData("no-timestamp", null)]
    [InlineData("inline", 27)]
    [InlineData("transition", null)]
    [InlineData("failed", null)]
    public async Task TrayRevalidatesProviderRevisionAfterStorageReopens(string change, int? expected)
    {
        using TempDatabase database = new();
        RuntimeConfigurationIntegrityObservation applied = new(true,
            new(ClashSharpMode.FullTakeover, false, 7890, "installed"), 1, new string('c', 64));
        DateTimeOffset? measuredAt = change is "no-timestamp" or "inline" ? null : DateTimeOffset.UnixEpoch;
        ProxyNode measured = new("Exit", "SS", new("HK", "HK", "HK"), 27)
        {
            ProviderName = "Office",
            ProviderUpdatedAt = measuredAt,
            ConfigurationIdentity = applied.StatisticsIdentity,
        };
        await using (LogStorageService writer = new(database.Path, () => "desired"))
        {
            ((ILogStorage)writer).StoreNodeHealth("installed", [measured], default);
        }

        await using LogStorageService storage = new(database.Path, () => "desired");
        int providerReads = 0;
        Task<IReadOnlyList<MihomoProviderResource>> ReadProviders(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            providerReads++;
            if (change == "failed") { throw new HttpRequestException(); }
            if (change == "transition") { applied = applied with { AppliedGeneration = 2 }; }
            var member = new MihomoProviderResource(
                change == "different-provider" ? "Other" : "Office", MihomoProviderKind.Proxy,
                change == "inline" ? "Inline" : "HTTP", string.Empty, 1, change switch
                {
                    "newer" => measuredAt?.AddTicks(1),
                    "unknown" => null,
                    _ => measuredAt,
                })
            {
                Members = [new(change == "removed" ? "Other" : "Exit", "SS")],
            };
            return Task.FromResult<IReadOnlyList<MihomoProviderResource>>(change == "ambiguous"
                ? [member, member with { Name = "Other" }] : [member]);
        }

        var runtime = new TrayStatusRuntimeAdapter(_ => Task.FromResult(
            new TrayProxyData([new("GLOBAL", "Selector", "Exit", ["Exit"])], ReadProviders)), () => applied);
        var tray = new TrayStatusService(runtime, new TrayStatusHealthStorageAdapter(storage), static name => name);
        var status = await tray.GetSnapshotAsync(default);

        Assert.Equal("Exit", status.CurrentNodeName);
        Assert.Equal(expected, status.LatencyMilliseconds);
        Assert.Equal(1, providerReads);
    }

    [Fact]
    public async Task StaticNameCannotBeOverwrittenByQualifiedHistoryAndSkipsProviderReads()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "installed");
        RuntimeConfigurationIntegrityObservation applied = new(true,
            new(ClashSharpMode.FullTakeover, false, 7890, "installed"), 1, new string('c', 64));
        ProxyNode node = new("A / Exit", "SS", new("JP", "JP", "JP"), 44)
        { ConfigurationIdentity = applied.StatisticsIdentity };
        ((ILogStorage)storage).StoreNodeHealth("installed", [
            node,
            node with { Name = "Exit", ProviderName = "A", LatencyMilliseconds = 100 },
            node with { Name = "Exit", ProviderName = "B", LatencyMilliseconds = 200 },
        ], default);
        var runtime = new TrayStatusRuntimeAdapter(_ => Task.FromResult(
            new TrayProxyData([new("GLOBAL", "Selector", node.Name, [node.Name])],
                _ => throw new InvalidOperationException("Static nodes need no provider request."))), () => applied);
        var tray = new TrayStatusService(runtime, new TrayStatusHealthStorageAdapter(storage), static name => name);

        Assert.Equal(44, (await tray.GetSnapshotAsync(default)).LatencyMilliseconds);
        Assert.Null(storage.GetNodeLatencyMilliseconds("Exit"));
        Assert.Equal(200, storage.GetNodeLatencyMilliseconds("B / Exit"));
        Assert.Null(new TrayStatusHealthStorageAdapter(storage).ReadNodeLatency("B / Exit", "installed", applied.StatisticsIdentity));
    }

    [Fact]
    public async Task MixedGenerationMeasurementsCannotReplaceCompletedHealthRows()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, () => "profile");
        storage.UpsertNodeHealth("Exit", "HK", 42);
        ProxyNode node = new("Exit", "SS", new("HK", "HK", "HK"), 1) { ConfigurationIdentity = "generation-1" };
        Assert.Throws<ArgumentException>(() => ((ILogStorage)storage).StoreNodeHealth("profile",
            [node, node with { ConfigurationIdentity = "generation-2" }], default));
        Assert.Equal(42, storage.GetNodeLatencyMilliseconds("Exit"));
        Assert.Null(new TrayStatusHealthStorageAdapter(storage).ReadNodeLatency("Exit", "profile", "generation-1"));
    }

    [Fact]
    public async Task NodeHealth_IsIsolatedWhenTwoProfilesShareANodeName()
    {
        using TempDatabase database = new();
        string active = "first";
        await using LogStorageService storage = new(database.Path, () => active);
        storage.UpsertNodeHealth("Shared", "HK", 48);
        active = "second";
        Assert.Null(storage.GetNodeLatencyMilliseconds("Shared"));
        storage.UpsertNodeHealth("Shared", "JP", 168);
        Assert.Equal(168, storage.GetNodeLatencyMilliseconds("Shared"));
        active = "first";
        Assert.Equal(48, storage.GetNodeLatencyMilliseconds("Shared"));
    }

    /// <summary>Verifies node health latency can be read by node name for tray status display.</summary>
    [Fact]
    public void GetNodeLatencyMilliseconds_ReturnsStoredLatency()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        service.UpsertNodeHealth("Proxy A", "US", 86);

        int? latency = service.GetNodeLatencyMilliseconds("Proxy A");

        Assert.Equal(86, latency);
    }

    /// <summary>Verifies application logs can be searched and filtered by visible log fields.</summary>
    [Fact]
    public void GetLogs_FiltersBySourceLevelAndSearchText()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        service.AppendLog("Info", "Notification", "Notification sent", "Title: Trigger\nMessage: Threshold reached");
        service.AppendLog("Warning", "Trigger", "Trigger fired", "Task: Daily guard");
        service.AppendLog("Info", "Settings", "Setting changed: MixedPort", "Previous: 10000\nNew: 12000");

        IReadOnlyList<LogRecord> notificationLogs = service.GetLogs(20, "Notification", "Info", "Threshold");
        IReadOnlyList<LogRecord> settingLogs = service.GetLogs(20, null, null, "MixedPort");
        IReadOnlyList<string> sources = service.GetLogSources();

        LogRecord notification = Assert.Single(notificationLogs);
        Assert.Equal("Notification", notification.Source);
        Assert.Equal("Info", notification.Level);
        Assert.Contains("Threshold reached", notification.Detail, StringComparison.Ordinal);
        LogRecord setting = Assert.Single(settingLogs);
        Assert.Equal("Settings", setting.Source);
        Assert.Contains("Notification", sources);
        Assert.Contains("Settings", sources);
        Assert.Contains("Trigger", sources);
    }

    /// <summary>Verifies log cleanup can be previewed and applied by level and source without mutating other categories.</summary>
    [Fact]
    public void CleanupLogs_WhenLevelAndSourceProvided_DeletesMatchingLogsOnly()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        service.AppendLog("Info", "Settings", "Setting changed", "detail");
        service.AppendLog("Warning", "Settings", "Setting failed", "detail");
        service.AppendLog("Warning", "Trigger", "Trigger fired", "detail");

        LogCleanupPreview preview = service.PreviewLogCleanup("Warning", "Settings");
        long deleted = service.CleanupLogs("Warning", "Settings");

        Assert.Equal(1, preview.EntryCount);
        Assert.True(preview.EstimatedSizeBytes > 0);
        Assert.Equal(1, deleted);
        Assert.Empty(service.GetLogs(20, "Settings", "Warning"));
        Assert.Single(service.GetLogs(20, "Settings", "Info"));
        Assert.Single(service.GetLogs(20, "Trigger", "Warning"));
    }

    /// <summary>Verifies database export produces a readable snapshot that includes recently appended WAL-mode logs.</summary>
    [Fact]
    public void ExportDatabase_CopiesReadableSnapshotWithRecentLogs()
    {
        using TempDatabase tempDatabase = new();
        LogStorageService service = new(tempDatabase.Path, () => "profile-a");
        service.AppendLog("Info", "Export", "Recent log", "detail");
        string exportPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(tempDatabase.Path)!, "export.sqlite3");

        service.ExportDatabase(exportPath);

        using SqliteConnection connection = new($"Data Source={exportPath};Mode=ReadOnly");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Logs WHERE Source = 'Export' AND Message = 'Recent log';";
        Assert.Equal(1L, Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture));
    }

    private sealed class TempDatabase : IDisposable
    {
        public TempDatabase()
        {
            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "clashsharp-log-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, "logs.sqlite3");
        }

        public string Path { get; }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            string? directory = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
