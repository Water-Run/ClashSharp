extern alias ClashSharpUi;
using ClashSharp.Model;
using ClashSharp.Service;
using PublicationGate = ClashSharpUi::ClashSharp.Hosting.Data.GenerationPublicationGate;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for automatic profile subscription scheduling.</summary>
public sealed class ProfileSubscriptionSchedulerTests
{
    [Fact]
    public async Task ReplacementPublication_SubscriptionPassCannotReadOrImportBeforePublication()
    {
        PublicationGate gate = new();
        FakeSchedulerCatalog catalog = new([Link("held")]);
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System, (_, _, _, _) => { }, waitForExecution: gate.WaitAsync);
        Task pass = scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None);
        Assert.False(pass.IsCompleted);
        Assert.Equal(0, catalog.Reads);
        Assert.Empty(catalog.ImportedLinkIds);

        gate.Publish();
        await pass.WaitAsync(TestTimeouts.Completion);
        Assert.Equal(1, catalog.Reads);
        Assert.Equal(["held"], catalog.ImportedLinkIds);
    }

    [Fact]
    public async Task ReplacementPublication_QuiescenceCancelsAWaitingSubscriptionPassAndResumeRemainsHeld()
    {
        PublicationGate gate = new();
        FakeSchedulerCatalog catalog = new([Link("resumed")]);
        TaskCompletionSource firstWait = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource secondWait = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource imported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int waits = 0;
        catalog.Imported = () => imported.TrySetResult();
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System, (_, _, _, _) => { }, waitForExecution: token =>
        {
            if (Interlocked.Increment(ref waits) == 1) { firstWait.TrySetResult(); }
            else { secondWait.TrySetResult(); }
            return gate.WaitAsync(token);
        });
        try
        {
            await scheduler.StartAsync(CancellationToken.None);
            await firstWait.Task.WaitAsync(TestTimeouts.Completion);
            var paused = await scheduler.QuiesceAsync(CancellationToken.None).WaitAsync(TestTimeouts.Completion);
            Assert.True(paused.WasRunning);
            Assert.Equal(0, catalog.Reads);

            await scheduler.ResumeAsync(paused, CancellationToken.None);
            await secondWait.Task.WaitAsync(TestTimeouts.Completion);
            Assert.Empty(catalog.ImportedLinkIds);
            gate.Publish();
            await imported.Task.WaitAsync(TestTimeouts.Completion);
            Assert.Equal(["resumed"], catalog.ImportedLinkIds);
        }
        finally { await scheduler.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task UpdateDueSubscriptionsAsync_ContinuesAfterOneLinkFails()
    {
        DateTimeOffset now = new(2026, 8, 3, 12, 0, 0, TimeSpan.Zero);
        ProfileSubscriptionLink first = Link("first");
        ProfileSubscriptionLink second = Link("second");
        FakeSchedulerCatalog catalog = new([first, second]) { FailingLinkId = first.Id };
        List<(string Level, string Message, string? Detail)> logs = [];
        ProfileSubscriptionScheduler scheduler = new(
            catalog,
            new FixedTimeProvider(now),
            (level, _, message, detail) => logs.Add((level, message, detail)));

        await scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None);

        Assert.Equal(["first", "second"], catalog.ImportedLinkIds);
        Assert.Contains(logs, log => log.Level == "Warning" && log.Detail == "first:HttpRequestException");
        Assert.Contains(logs, log => log.Level == "Info" && log.Detail == "subscription-second");
        Assert.Equal(now, catalog.ObservedNow);
    }

    /// <summary>A provider timeout can carry a canceled internal token without being admission cancellation.</summary>
    [Fact]
    public async Task UpdateDueSubscriptionsAsync_ProviderTimeoutStillWarnsAndContinues()
    {
        using CancellationTokenSource timeout = new();
        timeout.Cancel();
        FakeSchedulerCatalog catalog = new([Link("first"), Link("second")])
        {
            FailingLinkId = "first",
            Failure = new TaskCanceledException("Provider timeout", new TimeoutException(), timeout.Token),
        };
        List<(string Level, string? Detail)> logs = [];
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System,
            (level, _, _, detail) => logs.Add((level, detail)));

        await scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None);

        Assert.Equal(["first", "second"], catalog.ImportedLinkIds);
        Assert.Contains(logs, log => log.Level == "Warning" && log.Detail == "first:TaskCanceledException");
        Assert.Contains(logs, log => log.Level == "Info" && log.Detail == "subscription-second");
    }

    /// <summary>Supervisor cancellation still propagates and prevents remaining subscription work.</summary>
    [Fact]
    public async Task UpdateDueSubscriptionsAsync_CallerCancellationPropagatesWithoutWarning()
    {
        using CancellationTokenSource caller = new();
        FakeSchedulerCatalog catalog = new([Link("first"), Link("second")])
        {
            FailingLinkId = "first",
            Failure = new OperationCanceledException(caller.Token),
            Imported = caller.Cancel,
        };
        List<string> logs = [];
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System,
            (level, _, _, _) => logs.Add(level));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduler.UpdateDueSubscriptionsAsync(caller.Token));

        Assert.Equal(["first"], catalog.ImportedLinkIds);
        Assert.Empty(logs);
    }

    /// <summary>Cooperative cancellation cannot hide a process-fatal nested failure.</summary>
    [Fact]
    public async Task UpdateDueSubscriptionsAsync_AdmissionSignalDoesNotSuppressFatalCause()
    {
        using CancellationTokenSource revoked = new();
        revoked.Cancel();
#pragma warning disable CA2201 // Deliberately construct a synthetic fatal cause to verify it is never suppressed.
        ProfileCatalogMutationCanceledException failure = new(
            new OperationCanceledException("Fatal nested failure", new OutOfMemoryException(), revoked.Token), revoked.Token);
#pragma warning restore CA2201
        FakeSchedulerCatalog catalog = new([Link("first"), Link("second")])
        {
            FailingLinkId = "first",
            Failure = failure,
        };
        List<string> logs = [];
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System,
            (level, _, _, _) => logs.Add(level));

        Assert.Same(failure, await Assert.ThrowsAsync<ProfileCatalogMutationCanceledException>(
            () => scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None)));
        Assert.Equal(["first"], catalog.ImportedLinkIds);
        Assert.Empty(logs);
    }

    [Fact]
    public async Task FollowUpRunsOnceAfterEveryLinkOfThePassIncludingAFailedOne()
    {
        FakeSchedulerCatalog catalog = new([Link("a"), Link("b")]) { FailingLinkId = "a" };
        List<string> order = [];
        catalog.Imported = () => order.Add("import");
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System, (_, _, _, _) => { },
            afterPass: () => order.Add("after"));

        await scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None);

        Assert.Equal(["import", "import", "after"], order);
    }

    [Fact]
    public async Task AFailingFollowUpIsLoggedAndNeverFailsThePass()
    {
        FakeSchedulerCatalog catalog = new([Link("a")]);
        List<string> logs = [];
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System,
            (level, _, message, detail) => logs.Add($"{level}:{message}:{detail}"),
            afterPass: () => throw new InvalidOperationException("scripted follow-up failure"));

        await scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None);

        Assert.Equal(["a"], catalog.ImportedLinkIds);
        Assert.Contains(logs, line => line.StartsWith("Warning:", StringComparison.Ordinal)
            && line.EndsWith(nameof(InvalidOperationException), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACancelledPassDoesNotRunTheFollowUp()
    {
        FakeSchedulerCatalog catalog = new([Link("a")]);
        using CancellationTokenSource cancellation = new();
        catalog.Imported = cancellation.Cancel;
        int followUps = 0;
        ProfileSubscriptionScheduler scheduler = new(catalog, TimeProvider.System, (_, _, _, _) => { },
            afterPass: () => followUps++);
        catalog.ThrowWhenCancelled = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduler.UpdateDueSubscriptionsAsync(cancellation.Token));

        Assert.Equal(0, followUps);
    }

    private static ProfileSubscriptionLink Link(string id)
    {
        return new ProfileSubscriptionLink(
            id,
            id,
            $"https://example.com/{id}",
            true,
            24,
            DateTimeOffset.UnixEpoch,
            "ready");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderPassFollowsSubscriptionImportsAndDoesNotSuppressReminders(bool fails)
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddDays(1);
        var catalog = new FakeSchedulerCatalog([Link("fixture")]);
        List<string> order = [];
        List<string> logs = [];
        catalog.Imported = () => order.Add("link");
        catalog.ProviderRefresh = (time, token) =>
        {
            token.ThrowIfCancellationRequested();
            Assert.Equal(now, time);
            order.Add("providers");
            return fails ? Task.FromException<bool>(new HttpRequestException("private response")) : Task.FromResult(true);
        };
        var scheduler = new ProfileSubscriptionScheduler(catalog, new FixedTimeProvider(now),
            (level, _, _, detail) => logs.Add($"{level}:{detail}"), afterPass: () => order.Add("reminder"));
        await scheduler.UpdateDueSubscriptionsAsync(default);

        Assert.Equal(["link", "providers", "reminder"], order);
        Assert.Equal(fails ? "Warning:HttpRequestException" : "Info:", logs[^1]);
    }

    private sealed class FakeSchedulerCatalog(IReadOnlyList<ProfileSubscriptionLink> dueLinks) :
        IProfileSubscriptionSchedulerCatalog
    {
        public string? FailingLinkId { get; init; }
        public Exception? Failure { get; init; }
        public int Reads { get; private set; }
        internal Func<DateTimeOffset, CancellationToken, Task<bool>>? ProviderRefresh { get; set; }

        public Task<bool> RefreshDueTunProvidersAsync(DateTimeOffset now, IReadOnlyList<ProfileSubscriptionLink> attempted,
            CancellationToken cancellationToken) =>
            ProviderRefresh?.Invoke(now, cancellationToken) ?? Task.FromResult(false);
        public Action? Imported { get; set; }

        public bool ThrowWhenCancelled { get; set; }

        public List<string> ImportedLinkIds { get; } = [];

        public DateTimeOffset ObservedNow { get; private set; }

        public IReadOnlyList<ProfileSubscriptionLink> GetDueSubscriptionLinks(DateTimeOffset now)
        {
            ++Reads;
            ObservedNow = now;
            return dueLinks;
        }

        public Task RetryPendingProfileCleanupAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<ProfileImportResult?> ImportDueSubscriptionLinkAsync(
            ProfileSubscriptionLink link,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            ImportedLinkIds.Add(link.Id);
            Imported?.Invoke();
            if (ThrowWhenCancelled) { cancellationToken.ThrowIfCancellationRequested(); }
            if (StringComparer.Ordinal.Equals(link.Id, FailingLinkId))
            {
                throw Failure ?? new HttpRequestException("simulated failure");
            }

            return Task.FromResult<ProfileImportResult?>(new ProfileImportResult(
                "subscription-" + link.Id,
                link.Name,
                link.Id + ".yaml",
                1,
                1,
                "valid"));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
