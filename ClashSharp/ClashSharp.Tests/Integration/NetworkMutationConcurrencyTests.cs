using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.Model;

namespace ClashSharp.Tests.Integration;

/// <summary>Verifies network transitions are planned, journaled, serialized, verified, and compensated.</summary>
public sealed class NetworkMutationConcurrencyTests
{
    [Fact]
    public async Task NetworkMaintenance_WaitsForSettingsOwnershipBeforeCapturingTheLatestIntent()
    {
        Fixture fixture = new();
        NetworkMaintenanceCoordinator maintenance = new(fixture.Network, fixture.Barrier);
        MutationAdmissionLease settings = fixture.Barrier.AcquireOrdinary();
        int port = 7890;
        bool captured = false;
        Task<MutationResult<NetworkTransitionResult>> operation = maintenance.ApplyAsync(() =>
        {
            captured = true;
            return NetworkIntent.DisableConflictingProxy(ClashSharpMode.Disabled, false, port, "127.0.0.1:8080");
        }, CancellationToken.None);
        Assert.False(captured);
        Assert.False(operation.IsCompleted);
        Assert.Equal(0, fixture.Adapter.PlanCount);
        port = 18390;
        settings.Dispose();

        var result = await operation.WaitAsync(TestTimeouts.Completion);

        Assert.True(captured);
        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.Equal(port, result.Value!.MixedPort);
        Assert.Equal(MutationAdmissionState.Open, fixture.Barrier.State);
    }

    [Fact]
    public async Task NetworkMaintenance_ExcludesNewSettingsCommandsThroughTheWholeNativeTransaction()
    {
        Fixture fixture = new();
        fixture.Adapter.FirstStageEntered = CreateSignal();
        fixture.Adapter.ReleaseFirstStage = CreateSignal();
        NetworkMaintenanceCoordinator maintenance = new(fixture.Network, fixture.Barrier);
        var operation = maintenance.ApplyAsync(() => NetworkIntent.RecoverStartupProxy(ClashSharpMode.Disabled, false, 7890), CancellationToken.None);
        try
        {
            await fixture.Adapter.FirstStageEntered.Task.WaitAsync(TestTimeouts.Completion);
            Assert.Throws<MutationAdmissionRejectedException>(() => fixture.Barrier.AcquireOrdinary());
            Assert.False(operation.IsCompleted);
        }
        finally { fixture.Adapter.ReleaseFirstStage.TrySetResult(null); }
        Assert.Equal(MutationOutcome.Succeeded, (await operation.WaitAsync(TestTimeouts.Completion)).Outcome);
        using var next = fixture.Barrier.AcquireOrdinary();
    }

    [Fact]
    public async Task NetworkMaintenance_CancellationWhileDrainingDoesNotPlanOrApply()
    {
        Fixture fixture = new();
        using var settings = fixture.Barrier.AcquireOrdinary();
        using CancellationTokenSource cancellation = new();
        NetworkMaintenanceCoordinator maintenance = new(fixture.Network, fixture.Barrier);
        var operation = maintenance.ApplyAsync(() => throw new InvalidOperationException("Canceled maintenance must not read intent."), cancellation.Token);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);

        Assert.Equal(0, fixture.Adapter.PlanCount);
        Assert.Null(fixture.Store.Current);
        Assert.Equal(MutationAdmissionState.Open, fixture.Barrier.State);
    }

    [Theory]
    [InlineData(NetworkIntentKind.ModeTransition)]
    [InlineData(NetworkIntentKind.Shutdown)]
    public async Task NetworkMaintenance_RejectsModeAndShutdownIntentsBeforeNativePlanning(NetworkIntentKind kind)
    {
        Fixture fixture = new();
        NetworkMaintenanceCoordinator maintenance = new(fixture.Network, fixture.Barrier);

        var result = await maintenance.ApplyAsync(() => new NetworkIntent(kind, ClashSharpMode.Disabled, false, 7890), CancellationToken.None);

        Assert.Equal(MutationOutcome.Failed, result.Outcome);
        Assert.Equal(0, fixture.Adapter.PlanCount);
        Assert.Null(fixture.Store.Current);
        Assert.Equal(MutationAdmissionState.Open, fixture.Barrier.State);
    }

    [Fact]
    public async Task NetworkMaintenance_CommittedCleanupFailureRetainsRecoveryOwnership()
    {
        Fixture fixture = new();
        fixture.Adapter.CleanupException = new IOException("cleanup unavailable");
        NetworkMaintenanceCoordinator maintenance = new(fixture.Network, fixture.Barrier);

        var result = await maintenance.ApplyAsync(() => NetworkIntent.DisableConflictingProxy(ClashSharpMode.Disabled, false, 7890, "127.0.0.1:8080"), CancellationToken.None);

        Assert.Equal(MutationOutcome.CommittedRecoveryRequired, result.Outcome);
        Assert.Equal(MutationAdmissionState.RecoveryOnly, fixture.Barrier.State);
        Assert.NotNull(fixture.Store.Current);
        Assert.True(fixture.Store.Current.Journal.HasCommitMarker);
        Assert.Throws<MutationAdmissionRejectedException>(() => fixture.Barrier.AcquireOrdinary());
    }

    [Fact]
    public async Task NetworkMaintenance_MigrationCanReleaseNetworkWithoutClosingTheProcessAdmission()
    {
        Fixture fixture = new();
        await using (var migration = await fixture.Barrier.CloseAndDrainAsync(MutationAdmissionClosure.Destructive, CancellationToken.None))
        {
            var result = await fixture.Network.ApplyShutdownAsync(NetworkIntent.Shutdown(ClashSharpMode.Disabled, false, 7890), migration, CancellationToken.None);
            Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
            Assert.Equal(ClashSharpMode.Disabled, result.Value!.Mode);
            Assert.Equal(MutationAdmissionState.Closing, fixture.Barrier.State);
        }
        Assert.Equal(MutationAdmissionState.Open, fixture.Barrier.State);
        using var command = fixture.Barrier.AcquireOrdinary();
    }

    /// <summary>Verifies a successful transition commits only its verified desired state.</summary>
    [Fact]
    public async Task ApplyAsync_Success_CapturesBaselineAndReturnsVerifiedTarget()
    {
        Fixture fixture = new();
        NetworkIntent intent = NetworkIntent.ChangeMode(
            ClashSharpMode.RuleTakeover,
            transparentProxyEnabled: false,
            mixedPort: 7890);

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyAsync(intent, CancellationToken.None);

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Equal(ClashSharpMode.RuleTakeover, result.Value.Mode);
        Assert.Equal("network:RuleTakeover:False:7890", result.Value.StateHash);
        Assert.Equal("network:RuleTakeover:False:7890", fixture.Adapter.Current.StateHash);
        Assert.Equal("desired:RuleTakeover:False:7890", fixture.Committer.CurrentHash);
        Assert.Equal(result.Value, fixture.Network.GetLatestVerifiedState());
        Assert.Null(fixture.Store.Current);
        Assert.Equal(
            [
                "plan:RuleTakeover:network:Disabled:False:7890",
                "validate",
                "stage:RuleTakeover",
                "apply:RuleTakeover",
                "probe:network:RuleTakeover:False:7890",
                "commit:desired:RuleTakeover:False:7890",
                "verify-commit:desired:RuleTakeover:False:7890",
                "activate:RuleTakeover",
                "probe:network:RuleTakeover:False:7890",
                "verify-commit:desired:RuleTakeover:False:7890",
                "cleanup:RuleTakeover",
            ],
            fixture.Trace);
    }

    /// <summary>Verifies tray consumers observe both the uncertain window and the later verified publication.</summary>
    [Fact]
    public async Task ApplyAsync_VerifiedStateChanged_NotifiesClearThenVerifiedPublication()
    {
        Fixture fixture = new();
        List<NetworkTransitionResult?> observedStates = [];
        fixture.Network.VerifiedStateChanged += (_, _) =>
            observedStates.Add(fixture.Network.GetLatestVerifiedState());

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyAsync(
            NetworkIntent.ChangeMode(ClashSharpMode.RuleTakeover, false, 7890),
            CancellationToken.None);

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.Collection(
            observedStates,
            Assert.Null,
            state => Assert.Equal(result.Value, state));
    }

    /// <summary>Verifies observation-only subscribers cannot rewrite a committed mutation outcome.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyAsync_VerifiedStateSubscriberThrows_IsolatedPerSubscriber(
        bool processFatalClassification)
    {
        Fixture fixture = new();
        List<NetworkTransitionResult?> observedStates = [];
        Exception observerFailure = processFatalClassification
            ? (Exception)Activator.CreateInstance(
                typeof(OutOfMemoryException),
                "fatal observer failure")!
            : new InvalidOperationException("observer failure");
        Assert.Equal(
            processFatalClassification,
            ExceptionGraphClassifier.IsProcessFatal(observerFailure));
        fixture.Network.VerifiedStateChanged += (_, _) =>
            throw observerFailure;
        fixture.Network.VerifiedStateChanged += (_, _) =>
            observedStates.Add(fixture.Network.GetLatestVerifiedState());

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyAsync(
            NetworkIntent.ChangeMode(ClashSharpMode.RuleTakeover, false, 7890),
            CancellationToken.None);

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Equal(result.Value, fixture.Network.GetLatestVerifiedState());
        Assert.Null(fixture.Store.Current);
        Assert.Collection(
            observedStates,
            Assert.Null,
            state => Assert.Equal(result.Value, state));
    }

    /// <summary>Verifies an apply failure restores both external network state and durable desired state.</summary>
    [Fact]
    public async Task ApplyAsync_ApplyFails_CompensatesAndKeepsBaselineAuthoritative()
    {
        Fixture fixture = new();
        fixture.Adapter.ApplyException = new InvalidOperationException("network apply failed");

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyAsync(
            NetworkIntent.ChangeMode(ClashSharpMode.FullTakeover, false, 7891),
            CancellationToken.None);

        Assert.Equal(MutationOutcome.Compensated, result.Outcome);
        Assert.Null(result.Value);
        Assert.Null(fixture.Network.GetLatestVerifiedState());
        Assert.Equal("network:Disabled:False:7890", fixture.Adapter.Current.StateHash);
        Assert.Equal("baseline:Disabled:False:7890", fixture.Committer.CurrentHash);
        Assert.Contains("compensate:Disabled", fixture.Trace);
        Assert.Contains("restore-commit:baseline:Disabled:False:7890", fixture.Trace);
        Assert.Contains("verify-baseline:baseline:Disabled:False:7890", fixture.Trace);
        Assert.Null(fixture.Store.Current);
    }

    /// <summary>Verifies a second transition cannot even plan against state until the first transition releases the fair gate.</summary>
    [Fact]
    public async Task ApplyAsync_ConcurrentTransitions_PlanAndApplyInSubmissionOrder()
    {
        Fixture fixture = new();
        fixture.Adapter.FirstStageEntered = CreateSignal();
        fixture.Adapter.ReleaseFirstStage = CreateSignal();

        Task<MutationResult<NetworkTransitionResult>> firstTask = fixture.Network.ApplyAsync(
            NetworkIntent.ChangeMode(ClashSharpMode.RuleTakeover, false, 7890),
            CancellationToken.None);
        await fixture.Adapter.FirstStageEntered.Task;
        Task<MutationResult<NetworkTransitionResult>> secondTask = fixture.Network.ApplyAsync(
            NetworkIntent.ChangeMode(ClashSharpMode.FullTakeover, true, 7892),
            CancellationToken.None);

        Assert.Equal(1, fixture.Adapter.PlanCount);
        Assert.Equal(1, fixture.Gate.QueuedCount);
        fixture.Adapter.ReleaseFirstStage.SetResult(null);
        MutationResult<NetworkTransitionResult>[] results = await Task.WhenAll(firstTask, secondTask);

        Assert.All(results, result => Assert.Equal(MutationOutcome.Succeeded, result.Outcome));
        Assert.Equal(2, fixture.Adapter.PlanCount);
        Assert.Equal(
            [ClashSharpMode.RuleTakeover, ClashSharpMode.FullTakeover],
            fixture.Adapter.PlannedModes);
        Assert.Contains("plan:FullTakeover:network:RuleTakeover:False:7890", fixture.Trace);
        Assert.Equal("network:FullTakeover:True:7892", fixture.Adapter.Current.StateHash);
        NetworkTransitionResult latest = Assert.IsType<NetworkTransitionResult>(
            fixture.Network.GetLatestVerifiedState());
        Assert.Equal(ClashSharpMode.FullTakeover, latest.Mode);
        Assert.True(latest.TransparentProxyEnabled);
    }

    /// <summary>Verifies a stale or foreign mutation context cannot invoke network planning.</summary>
    [Fact]
    public async Task PlanAsync_ForeignExpiredContext_IsRejectedBeforeAdapterAccess()
    {
        Fixture fixture = new();
        FairAsyncMutationGate foreignGate = new();
        MutationContext? foreignContext = null;
        await foreignGate.ExecuteAsync(
            Guid.NewGuid(),
            (context, _) =>
            {
                foreignContext = context;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        int planCount = fixture.Adapter.PlanCount;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Network.PlanAsync(
                foreignContext!,
                NetworkIntent.ChangeMode(ClashSharpMode.Standby, false, 7890),
                CancellationToken.None));

        Assert.Equal(planCount, fixture.Adapter.PlanCount);
    }

    /// <summary>Verifies shutdown reuses a drained lease instead of attempting nested ordinary admission.</summary>
    [Fact]
    public async Task ApplyShutdownAsync_DrainedAdmission_ExecutesOneJournaledNetworkMutation()
    {
        Fixture fixture = new();
        MutationAdmissionLease lease = await fixture.Barrier.CloseAndDrainAsync(
            MutationAdmissionClosure.Destructive,
            CancellationToken.None);

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyShutdownAsync(
            NetworkIntent.Shutdown(ClashSharpMode.Disabled, false, 7890),
            lease,
            CancellationToken.None);
        lease.CommitShutdown();
        await lease.DisposeAsync();

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.Equal(MutationAdmissionState.ClosedForShutdown, fixture.Barrier.State);
        Assert.Null(fixture.Store.Current);
        Assert.Equal(1, fixture.Adapter.PlanCount);
    }

    /// <summary>Verifies an ordinary caller can reuse its admission lease without nested admission.</summary>
    [Fact]
    public async Task ApplyAdmittedAsync_OrdinaryAdmission_ExecutesOneJournaledNetworkMutation()
    {
        Fixture fixture = new();
        await using MutationAdmissionLease lease = await fixture.Barrier.AcquireOrdinaryAsync(
            CancellationToken.None);

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyAdmittedAsync(
            NetworkIntent.ChangeMode(ClashSharpMode.RuleTakeover, false, 7890),
            lease,
            CancellationToken.None);

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.Equal(MutationAdmissionState.Open, fixture.Barrier.State);
        Assert.Null(fixture.Store.Current);
        Assert.Equal(1, fixture.Adapter.PlanCount);
    }

    /// <summary>Verifies committed shutdown can become terminal while preserving its forward-recovery journal.</summary>
    [Fact]
    public async Task ApplyShutdownAsync_CommittedCleanupFails_TerminalShutdownPreservesJournal()
    {
        Fixture fixture = new();
        fixture.Adapter.CleanupException = new InvalidOperationException("cleanup failed");
        MutationAdmissionLease lease = await fixture.Barrier.CloseAndDrainAsync(
            MutationAdmissionClosure.Destructive,
            CancellationToken.None);

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyShutdownAsync(
            NetworkIntent.Shutdown(ClashSharpMode.Standby, false, 7890),
            lease,
            CancellationToken.None);
        lease.CommitShutdown();
        await lease.DisposeAsync();

        Assert.Equal(MutationOutcome.CommittedRecoveryRequired, result.Outcome);
        Assert.Equal(MutationAdmissionState.ClosedForShutdown, fixture.Barrier.State);
        Assert.NotNull(fixture.Store.Current);
        Assert.True(fixture.Store.Current.Journal.HasCommitMarker);
    }

    [Theory]
    [InlineData(ClashSharpMode.RuleTakeover)]
    [InlineData(ClashSharpMode.FullTakeover)]
    public async Task ApplyShutdownAsync_EquivalentActiveTun_PreservesNativeOwnerAndStillCommits(ClashSharpMode mode)
    {
        Fixture fixture = new();
        _ = await fixture.Network.ApplyAsync(NetworkIntent.ChangeMode(mode, true, 7890), CancellationToken.None);
        fixture.Adapter.EquivalentAggregateHashes = true;
        fixture.Trace.Clear();
        await using MutationAdmissionLease lease = await fixture.Barrier.CloseAndDrainAsync(
            MutationAdmissionClosure.Destructive, CancellationToken.None);

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyShutdownAsync(
            NetworkIntent.Shutdown(mode, true, 7890), lease, CancellationToken.None);

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.True(result.Value.TransparentProxyEnabled);
        Assert.DoesNotContain(fixture.Trace, item => item.StartsWith("apply:", StringComparison.Ordinal));
        Assert.Equal(2, fixture.Trace.Count(item => item == "validate"));
        Assert.Contains(fixture.Trace, item => item.StartsWith("commit:", StringComparison.Ordinal));
        Assert.Contains($"cleanup:{mode}", fixture.Trace);
        Assert.Null(fixture.Store.Current);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("system-proxy")]
    [InlineData("different-port")]
    [InlineData("different-mode")]
    [InlineData("different-aggregate")]
    [InlineData("ordinary-transition")]
    public async Task NetworkTransition_ChangedOrNonShutdownTarget_StillAppliesNativeState(string scenario)
    {
        Fixture fixture = new();
        _ = await fixture.Network.ApplyAsync(NetworkIntent.ChangeMode(ClashSharpMode.RuleTakeover, true, 7890), CancellationToken.None);
        fixture.Adapter.EquivalentAggregateHashes = scenario != "different-aggregate";
        fixture.Trace.Clear();
        ClashSharpMode mode = scenario == "disable" ? ClashSharpMode.Disabled
            : scenario == "different-mode" ? ClashSharpMode.FullTakeover : ClashSharpMode.RuleTakeover;
        bool tun = scenario != "system-proxy";
        int port = scenario == "different-port" ? 7891 : 7890;
        MutationResult<NetworkTransitionResult> result;
        if (scenario == "ordinary-transition")
        {
            result = await fixture.Network.ApplyAsync(NetworkIntent.ChangeMode(mode, tun, port), CancellationToken.None);
        }
        else
        {
            await using MutationAdmissionLease lease = await fixture.Barrier.CloseAndDrainAsync(
                MutationAdmissionClosure.Destructive, CancellationToken.None);
            result = await fixture.Network.ApplyShutdownAsync(NetworkIntent.Shutdown(mode, tun, port), lease, CancellationToken.None);
        }

        Assert.Equal(MutationOutcome.Succeeded, result.Outcome);
        Assert.Contains($"apply:{mode}", fixture.Trace);
        Assert.Null(fixture.Store.Current);
    }

    [Fact]
    public async Task ApplyShutdownAsync_PreservedTunFailsFreshValidation_DoesNotMutateNativeState()
    {
        Fixture fixture = new();
        _ = await fixture.Network.ApplyAsync(NetworkIntent.ChangeMode(ClashSharpMode.RuleTakeover, true, 7890), CancellationToken.None);
        fixture.Adapter.EquivalentAggregateHashes = true;
        fixture.Adapter.ValidationFailureAfter = fixture.Adapter.ValidationCount + 1;
        fixture.Trace.Clear();
        await using MutationAdmissionLease lease = await fixture.Barrier.CloseAndDrainAsync(
            MutationAdmissionClosure.Destructive, CancellationToken.None);

        MutationResult<NetworkTransitionResult> result = await fixture.Network.ApplyShutdownAsync(
            NetworkIntent.Shutdown(ClashSharpMode.RuleTakeover, true, 7890), lease, CancellationToken.None);

        Assert.NotEqual(MutationOutcome.Succeeded, result.Outcome);
        Assert.DoesNotContain(fixture.Trace, item => item.StartsWith("apply:", StringComparison.Ordinal));
        Assert.DoesNotContain(fixture.Trace, item => item.StartsWith("commit:", StringComparison.Ordinal));
        Assert.True(fixture.Adapter.Current.TransparentProxyEnabled);
        Assert.Null(fixture.Store.Current);
    }

    private sealed class Fixture
    {
        public Fixture()
        {
            Adapter = new FakeNetworkStateAdapter(Trace);
            Committer = new FakeNetworkStateCommitter(Trace);
            Store = new MemoryMutationJournalStore();
            NetworkMutationRecoveryPlanResolver resolver = new(Adapter, Committer);
            Mutations = new ApplicationMutationCoordinator(
                Barrier,
                Gate,
                Store,
                resolver,
                new MutationDeadlines(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)));
            Network = new NetworkStateCoordinator(Mutations, Adapter, Committer);
        }

        public List<string> Trace { get; } = [];

        public MutationAdmissionBarrier Barrier { get; } = new();

        public FairAsyncMutationGate Gate { get; } = new();

        public MemoryMutationJournalStore Store { get; }

        public FakeNetworkStateAdapter Adapter { get; }

        public FakeNetworkStateCommitter Committer { get; }

        public ApplicationMutationCoordinator Mutations { get; }

        public NetworkStateCoordinator Network { get; }
    }

    private sealed class FakeNetworkStateAdapter(List<string> trace) : INetworkStateAdapter
    {
        private NetworkPlan? _lastPlan;
        private int _stageCount;

        public NetworkStateSnapshot Current { get; private set; } = CreateState(ClashSharpMode.Disabled, false, 7890);

        public Exception? ApplyException { get; set; }

        public Exception? CleanupException { get; set; }

        public TaskCompletionSource<object?>? FirstStageEntered { get; set; }

        public TaskCompletionSource<object?>? ReleaseFirstStage { get; set; }

        public int PlanCount { get; private set; }

        public bool EquivalentAggregateHashes { get; set; }

        public int ValidationCount { get; private set; }

        public int? ValidationFailureAfter { get; set; }

        public List<ClashSharpMode> PlannedModes { get; } = [];

        public Task<NetworkPlan> PlanAsync(NetworkIntent intent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PlanCount++;
            PlannedModes.Add(intent.Mode);
            trace.Add($"plan:{intent.Mode}:{Current.StateHash}");
            NetworkStateSnapshot desired = CreateState(intent.Mode, intent.TransparentProxyEnabled, intent.MixedPort);
            string baselineHash = $"baseline:{Current.Mode}:{Current.TransparentProxyEnabled}:{Current.MixedPort}";
            string desiredHash = EquivalentAggregateHashes && Current == desired
                ? baselineHash : $"desired:{intent.Mode}:{intent.TransparentProxyEnabled}:{intent.MixedPort}";
            _lastPlan = new NetworkPlan(
                intent,
                Current,
                desired,
                baselineHash,
                desiredHash,
                $"restore:{Current.StateHash}");
            return Task.FromResult(_lastPlan);
        }

        public Task<NetworkPlan> RestorePlanAsync(MutationJournal journal, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_lastPlan ?? throw new InvalidOperationException("No network plan is available."));
        }

        public Task ValidateAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add("validate");
            ValidationCount++;
            if (ValidationFailureAfter is { } limit && ValidationCount > limit)
            {
                throw new InvalidOperationException("The native baseline changed before retention.");
            }
            return Task.CompletedTask;
        }

        public async Task StageAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"stage:{plan.Intent.Mode}");
            if (Interlocked.Increment(ref _stageCount) == 1 && FirstStageEntered is not null && ReleaseFirstStage is not null)
            {
                FirstStageEntered.SetResult(null);
                await ReleaseFirstStage.Task.WaitAsync(cancellationToken);
            }
        }

        public Task ApplyAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"apply:{plan.Intent.Mode}");
            if (ApplyException is not null)
            {
                Current = plan.Desired with { StateHash = "network:partial" };
                return Task.FromException(ApplyException);
            }

            Current = plan.Desired;
            return Task.CompletedTask;
        }

        public Task<NetworkStateSnapshot> ProbeAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"probe:{Current.StateHash}");
            return Task.FromResult(Current);
        }

        public Task CompensateAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"compensate:{plan.Baseline.Mode}");
            Current = plan.Baseline;
            return Task.CompletedTask;
        }

        public Task ActivateAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"activate:{plan.Intent.Mode}");
            return Task.CompletedTask;
        }

        public Task CleanupAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"cleanup:{plan.Intent.Mode}");
            return CleanupException is null
                ? Task.CompletedTask
                : Task.FromException(CleanupException);
        }

        private static NetworkStateSnapshot CreateState(ClashSharpMode mode, bool transparentProxyEnabled, int mixedPort)
        {
            bool coreRunning = mode != ClashSharpMode.Disabled;
            bool systemProxyEnabled = mode is ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover
                && !transparentProxyEnabled;
            return new NetworkStateSnapshot(
                mode,
                coreRunning,
                systemProxyEnabled,
                transparentProxyEnabled,
                mixedPort,
                $"network:{mode}:{transparentProxyEnabled}:{mixedPort}");
        }
    }

    private sealed class FakeNetworkStateCommitter(List<string> trace) : INetworkStateCommitter
    {
        public string CurrentHash { get; private set; } = "baseline:Disabled:False:7890";

        public Task PromoteDesiredAsync(
            NetworkPlan plan,
            MutationAdmissionLease admissionLease,
            CancellationToken cancellationToken)
        {
            Assert.NotNull(admissionLease);
            cancellationToken.ThrowIfCancellationRequested();
            CurrentHash = plan.DesiredHash;
            trace.Add($"commit:{CurrentHash}");
            return Task.CompletedTask;
        }

        public Task RestoreBaselineAsync(
            NetworkPlan plan,
            MutationAdmissionLease admissionLease,
            CancellationToken cancellationToken)
        {
            Assert.NotNull(admissionLease);
            cancellationToken.ThrowIfCancellationRequested();
            CurrentHash = plan.BaselineHash;
            trace.Add($"restore-commit:{CurrentHash}");
            return Task.CompletedTask;
        }

        public Task VerifyDesiredAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"verify-commit:{CurrentHash}");
            return CurrentHash == plan.DesiredHash
                ? Task.CompletedTask
                : Task.FromException(new InvalidOperationException("desired durable state not observed"));
        }

        public Task VerifyBaselineAsync(NetworkPlan plan, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trace.Add($"verify-baseline:{CurrentHash}");
            return CurrentHash == plan.BaselineHash
                ? Task.CompletedTask
                : Task.FromException(new InvalidOperationException("baseline durable state not observed"));
        }
    }

    private sealed class MemoryMutationJournalStore : IMutationJournalStore
    {
        public MutationJournalSnapshot? Current { get; private set; }

        public Task<MutationJournalSnapshot?> LoadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Current);
        }

        public Task<MutationJournalSnapshot> SaveAsync(
            MutationJournal journal,
            string? expectedCurrentHash,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(Current?.ContentHash, expectedCurrentHash, StringComparison.Ordinal))
            {
                throw new MutationJournalStoreException(MutationJournalStoreError.ConcurrencyConflict, "hash mismatch");
            }

            Current = new MutationJournalSnapshot(journal, $"hash-{journal.Generation}");
            return Task.FromResult(Current);
        }

        public Task DeleteAsync(Guid operationId, string expectedCurrentHash, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal(operationId, Current!.Journal.OperationId);
            Assert.Equal(expectedCurrentHash, Current.ContentHash);
            Current = null;
            return Task.CompletedTask;
        }
    }

    private static TaskCompletionSource<object?> CreateSignal()
    {
        return new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
