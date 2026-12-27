using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Strings;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for profile catalog composition.</summary>
public sealed class ProfileCatalogServiceTests
{
    [Fact]
    public async Task PreparedMutation_FailureReportingRetainsAdmissionUntilItsStatusIsRecorded()
    {
        MutationAdmissionBarrier admission = new();
        IProfileCatalogMutationCoordinator coordinator = new ProfileCatalogMutationCoordinator(admission, new FairAsyncMutationGate());
        Task<MutationAdmissionLease>? drain = null;
        int reports = 0;

        await Assert.ThrowsAsync<IOException>(() => coordinator.ExecutePreparedAsync<bool, bool>(
            Guid.NewGuid(), _ => Task.FromException<bool>(new IOException("Isolated download failure.")),
            (_, _, _) => throw new InvalidOperationException("The mutation must not execute."), CancellationToken.None,
            _ =>
            {
                ++reports;
                drain = admission.CloseAndDrainAsync(MutationAdmissionClosure.Destructive, CancellationToken.None).AsTask();
                Assert.False(drain.IsCompleted);
            }));

        Assert.Equal(1, reports);
        await using MutationAdmissionLease closed = await drain!.WaitAsync(TestTimeouts.Completion);
    }

    [Fact]
    public async Task TimedTunRefreshSkipsDisabledDeletedOrAlreadyAttemptedSubscriptions()
    {
        using TempFile file = new();
        var runtime = new FakeProfileCatalogRuntime();
        await using ProfileCatalogService catalog = CreateService(file.Path, new(), runtime: runtime);
        var link = await catalog.AddSubscriptionLinkAsync("Office", "https://service.example/sub", default);
        DateTimeOffset now = DateTimeOffset.UnixEpoch;
        var schedule = new TunProviderSchedule("subscription-" + link.Id, "generation", "sha",
            new Dictionary<string, TunProviderTiming>(StringComparer.Ordinal) { ["nodes"] = new(20, now) });
        var source = new ProfileSubscriptionSchedulerCatalogAdapter(catalog, getDueProviders: schedule.GetDue);

        Assert.False(await source.RefreshDueTunProvidersAsync(now.AddTicks(-1), [], default));
        Assert.False(await source.RefreshDueTunProvidersAsync(now, [link], default));
        Assert.Empty(runtime.Refreshed);
        Assert.True(await source.RefreshDueTunProvidersAsync(now, [], default));
        Assert.Equal("nodes", Assert.Single(runtime.Refreshed).ProviderName);

        Assert.True(await catalog.TryUpdateSubscriptionLinkAsync(link.Id, link.Name, link.Uri, false, 24, default));
        Assert.False(await source.RefreshDueTunProvidersAsync(now, [], default));
        Assert.True(await catalog.TryDeleteSubscriptionLinkAsync(link.Id, default));
        Assert.False(await source.RefreshDueTunProvidersAsync(now, [], default));
        Assert.Single(runtime.Refreshed);
        Assert.Empty(runtime.AppliedProfileIds);
    }

    [Fact]
    public async Task AgentEdit_UsesTheObservedActiveProfileWhenTheDesiredTargetDiffers()
    {
        using TempFile file = new();
        FakeProfileCatalogSettings settings = new();
        FakeProfileCatalogCoreConfiguration core = new();
        FakeProfileCatalogRuntime runtime = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, settings, core, runtime: runtime);
        const string original = "rules: ['MATCH,DIRECT']\n";
        ProfileImportResult active = await catalog.SaveAgentSourceAsync(
            Guid.NewGuid(), null, "Active", original, null, () => false, CancellationToken.None);
        settings.ActiveProfileId = "failed-target";
        runtime.ObservedActiveProfileId = active.ProfileId;
        Assert.Equal(active.ProfileId, Assert.Single(catalog.GetProfiles(), row => row.IsActive).Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => catalog.SaveAgentSourceAsync(
            Guid.NewGuid(), active.ProfileId, "Edit", "rules: ['MATCH,REJECT']\n",
            ProfileCatalogService.AgentSourceHash(original), () => false, CancellationToken.None));

        Assert.Single(core.Imports);
        Assert.Single(catalog.GetProfileHistory(active.ProfileId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubscriptionDownload_AllowsOtherMutationsAndDiscardsAnEditedOrDeletedSnapshot(bool delete)
    {
        using TempFile file = new();
        MutationAdmissionBarrier admission = new();
        FairAsyncMutationGate gate = new();
        FakeProfileCatalogCoreConfiguration core = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new(), core,
            coordinator: new ProfileCatalogMutationCoordinator(admission, gate));
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink link = await catalog.AddSubscriptionLinkAsync(
            "Slow", $"http://127.0.0.1:{port}/profile", CancellationToken.None);
        TaskCompletionSource headers = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(10));
        Task response = ServeSubscriptionAsync(listener, lifetime.Token, headersSent: headers, releaseBody: release.Task);
        Task<ProfileImportResult> import = catalog.ImportSubscriptionLinkAsync(link, lifetime.Token);
        try
        {
            await headers.Task.WaitAsync(TestTimeouts.Completion);
            bool changed = delete
                ? await catalog.TryDeleteSubscriptionLinkAsync(link.Id, CancellationToken.None).WaitAsync(TestTimeouts.Completion)
                : await catalog.TryUpdateSubscriptionLinkAsync(link.Id, "Edited", link.Uri + "?revision=2",
                    true, 24, CancellationToken.None).WaitAsync(TestTimeouts.Completion);
            Assert.True(changed);
            await catalog.AddSubscriptionLinkAsync("Other", "https://other.invalid/profile", CancellationToken.None).WaitAsync(TestTimeouts.Completion);
            release.SetResult();
            await Assert.ThrowsAsync<InvalidOperationException>(() => import);
            Assert.Empty(core.Imports);
            Assert.Empty(catalog.GetProfileHistory("subscription-" + link.Id));
            if (!delete)
            {
                ProfileSubscriptionLink edited = catalog.GetSubscriptionLinks().Single(item => item.Id == link.Id);
                Assert.Equal("Edited", edited.Name);
                Assert.Equal(ProfileStatusText.Canceled, edited.Status);
            }
        }
        finally
        {
            release.TrySetResult();
            await lifetime.CancelAsync();
            try { await response; } catch (OperationCanceledException) { }
            try { await import; } catch (Exception) { }
        }
    }

    [Fact]
    public async Task SubscriptionUrls_PreserveCaseSensitiveTokensAndReuseCanonicalHosts()
    {
        using TempFile file = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new());
        await catalog.AddSubscriptionLinkAsync("Upper", "https://example.invalid/profile?token=AbC", CancellationToken.None);
        await catalog.AddSubscriptionLinkAsync("Lower", "https://example.invalid/profile?token=abc", CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(() => catalog.AddSubscriptionLinkAsync(
            "Duplicate", "https://EXAMPLE.invalid/profile?token=AbC", CancellationToken.None));
        Assert.Equal(2, catalog.GetSubscriptionLinks().Count);
    }

    [Theory]
    [InlineData("", "Provider", true)]
    [InlineData("My profile", "My profile", false)]
    public async Task SubscriptionProviderNameCommitsWithTheProfileAndManualRenameSurvivesUpdates(
        string requestedName, string expectedName, bool automatic)
    {
        using TempFile file = new();
        await using ProfileCatalogService service = CreateService(file.Path, new FakeProfileCatalogSettings());
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink link = await service.AddSubscriptionLinkAsync(requestedName,
            $"http://127.0.0.1:{port}/opaque?token=synthetic", CancellationToken.None);
        await ExchangeSubscriptionAsync(listener, async token =>
        {
            ProfileImportResult result = await service.ImportSubscriptionLinkAsync(link, token);
            Assert.Equal(expectedName, result.ProfileName);
        }, extraHeaders: "Content-Disposition: attachment; filename*=UTF-8''Provider.yaml\r\n");
        ProfileSubscriptionLink updated = Assert.Single(service.GetSubscriptionLinks());
        Assert.Equal(expectedName, updated.Name);
        Assert.Equal(automatic, updated.UseProviderName);
        ConfigurationProfile profile = Assert.Single(service.GetProfiles(), row => row.Id == "subscription-" + link.Id);
        Assert.Equal(expectedName, profile.Name);
        Assert.True(await service.TryRenameProfileAsync(profile.Id, "Manual", CancellationToken.None));
        ProfileSubscriptionLink renamed = Assert.Single(service.GetSubscriptionLinks());
        Assert.False(renamed.UseProviderName);
        Assert.Equal("Manual", renamed.Name);
        await ExchangeSubscriptionAsync(listener, async token =>
        {
            Assert.Equal("Manual", (await service.ImportSubscriptionLinkAsync(renamed, token)).ProfileName);
        }, extraHeaders: "profile-title: Changed provider\r\n");
        Assert.Equal("Manual", Assert.Single(service.GetSubscriptionLinks()).Name);
    }

    [Fact]
    public async Task SuccessfulSubscriptionCheck_ReturnsCurrentLanguageAndPersistsStableIdentity()
    {
        using TempFile file = new();
        AppLanguage language = AppLanguage.English;
        await using ProfileCatalogService service = CreateService(file.Path, new FakeProfileCatalogSettings(),
            getString: key => LocalizationResources.Translations[language][key]);
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink link = await service.AddSubscriptionLinkAsync(
            "Status check", $"http://127.0.0.1:{port}/profile.yaml", CancellationToken.None);

        foreach (AppLanguage current in LocalizationResources.Translations.Keys)
        {
            language = current;
            string expected = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                LocalizationResources.Translations[current]["ProfileCatalog.Subscription.CheckSucceeded.Format"], 200);
            await ExchangeSubscriptionAsync(listener, async token =>
            {
                Assert.Equal(expected, await service.CheckSubscriptionLinkAsync(link, token));
            });
            Assert.Equal(expected, Assert.Single(service.GetSubscriptionLinks()).Status);
            using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file.Path));
            Assert.Equal(SubscriptionStatusText.CheckSucceeded(200),
                saved.RootElement.GetProperty("Links")[0].GetProperty("Status").GetString());
        }
    }

    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese)]
    [InlineData(AppLanguage.TraditionalChinese)]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.German)]
    [InlineData(AppLanguage.French)]
    [InlineData(AppLanguage.Russian)]
    [InlineData(AppLanguage.Korean)]
    [InlineData(AppLanguage.Persian)]
    public async Task LegacySubscriptionStatuses_FollowCurrentLanguageWithoutRewritingReads(AppLanguage legacyLanguage)
    {
        using TempFile file = new();
        string[] keys = ["ProfileCatalog.Status.Added", ProfileStatusText.Canceled,
            "ProfileCatalog.Subscription.CheckFailed", "ProfileCatalog.Subscription.Downloading",
            "ProfileCatalog.Subscription.Updated", "ProfileCatalog.Subscription.UpdateFailed"];
        List<ProfileSubscriptionLink> legacy = keys.Select((key, index) => new ProfileSubscriptionLink(
            "link-" + index, "User name " + index, "https://example.test/" + index, false, 24,
            DateTimeOffset.UnixEpoch, LocalizationResources.Translations[legacyLanguage][key])).ToList();
        legacy.Add(new("checked", "Checked", "https://example.test/checked", false, 24, DateTimeOffset.UnixEpoch,
            string.Format(System.Globalization.CultureInfo.InvariantCulture,
                LocalizationResources.Translations[legacyLanguage]["ProfileCatalog.Subscription.CheckSucceeded.Format"], 200)));
        legacy.Add(new("custom", "Custom", "https://example.test/custom", false, 24, DateTimeOffset.UnixEpoch, "Custom diagnostic"));
        string original = JsonSerializer.Serialize(new { Links = legacy });
        File.WriteAllText(file.Path, original);
        AppLanguage language = AppLanguage.English;
        await using ProfileCatalogService service = CreateService(file.Path, new FakeProfileCatalogSettings(),
            getString: key => LocalizationResources.Translations[language][key]);

        foreach (AppLanguage current in new[] { AppLanguage.English, AppLanguage.SimplifiedChinese, AppLanguage.Persian })
        {
            language = current;
            IReadOnlyList<ProfileSubscriptionLink> links = service.GetSubscriptionLinks();
            for (int index = 0; index < keys.Length; index++)
            {
                Assert.Equal(LocalizationResources.Translations[current][keys[index]], links[index].Status);
                Assert.Equal(legacy[index].Name, links[index].Name);
                Assert.Equal(legacy[index].Uri, links[index].Uri);
                Assert.Equal(legacy[index].LastUpdatedAt, links[index].LastUpdatedAt);
            }
            Assert.Equal(string.Format(System.Globalization.CultureInfo.CurrentCulture,
                LocalizationResources.Translations[current]["ProfileCatalog.Subscription.CheckSucceeded.Format"], 200), links[6].Status);
            Assert.Equal("Custom diagnostic", links[7].Status);
            Assert.Equal(original, File.ReadAllText(file.Path));
        }

        Assert.True(await service.TryUpdateSubscriptionLinkStatusAsync("link-0", keys[0], CancellationToken.None));
        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file.Path));
        JsonElement stored = saved.RootElement.GetProperty("Links");
        for (int index = 0; index < keys.Length; index++) { Assert.Equal(keys[index], stored[index].GetProperty("Status").GetString()); }
        Assert.Equal(SubscriptionStatusText.CheckSucceeded(200), stored[6].GetProperty("Status").GetString());
        Assert.Equal("Custom diagnostic", stored[7].GetProperty("Status").GetString());
    }

    [Fact]
    public async Task AgentEdit_RequiresExpectedHashAndPreservesVerifiedHistory()
    {
        using TempFile file = new();
        FakeProfileCatalogCoreConfiguration core = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new(), core);
        const string original = "proxies: []\nrules: [MATCH,DIRECT]\n";
        ProfileImportResult created = await catalog.SaveAgentSourceAsync(Guid.NewGuid(), null, "Agent fixture", original, null, () => false, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.SaveAgentSourceAsync(Guid.NewGuid(), created.ProfileId,
            "Updated", "rules: []\n", null, () => false, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.SaveAgentSourceAsync(Guid.NewGuid(), created.ProfileId,
            "Updated", "rules: []\n", new string('0', 64), () => false, CancellationToken.None));
        Assert.Single(core.Imports);
        await catalog.SaveAgentSourceAsync(Guid.NewGuid(), created.ProfileId, "Updated", "rules: []\n",
            ProfileCatalogService.AgentSourceHash(original), () => false, CancellationToken.None);
        Assert.Equal(2, core.Imports.Count);
        ProfileHistoryEntry[] versions = catalog.GetProfileHistory(created.ProfileId).ToArray();
        Assert.Equal(2, versions.Length);
        ProfileHistoryEntry prior = versions.Single(entry => entry.ContentSha256 == ProfileCatalogService.AgentSourceHash(original));
        Assert.Equal(original, await catalog.ReadAgentSourceAsync(created.ProfileId, prior.VersionId, CancellationToken.None));
        Assert.Equal("rules: []\n", await catalog.ReadAgentSourceAsync(created.ProfileId, null, CancellationToken.None));
    }

    [Fact]
    public async Task AgentEdit_RechecksLivePermissionAfterWaitingForSharedMutationGate()
    {
        using TempFile file = new();
        FakeProfileCatalogSettings settings = new();
        FakeProfileCatalogCoreConfiguration core = new();
        MutationAdmissionBarrier admission = new();
        FairAsyncMutationGate gate = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, settings, core, coordinator: new ProfileCatalogMutationCoordinator(admission, gate));
        const string original = "rules: []\n";
        ProfileImportResult created = await catalog.SaveAgentSourceAsync(Guid.NewGuid(), null, "Fixture", original, null, () => false, CancellationToken.None);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task blocker = gate.ExecuteAsync(Guid.NewGuid(), async (_, _) => { entered.SetResult(); await release.Task; }, CancellationToken.None);
        await entered.Task;
        Task<ProfileImportResult> edit = catalog.SaveAgentSourceAsync(Guid.NewGuid(), created.ProfileId, "Edit", "rules: [MATCH,DIRECT]\n",
            ProfileCatalogService.AgentSourceHash(original), () => false, CancellationToken.None);
        settings.ActiveProfileId = created.ProfileId;
        release.SetResult();
        await blocker;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => edit);
        Assert.Single(core.Imports);
        Assert.Single(catalog.GetProfileHistory(created.ProfileId));
    }

    [Fact]
    public async Task AgentRead_RejectsUncataloguedPathAndTamperedHistory()
    {
        using TempFile file = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new());
        ProfileImportResult created = await catalog.SaveAgentSourceAsync(Guid.NewGuid(), null, "Fixture", "rules: []\n", null, () => false, CancellationToken.None);
        ProfileHistoryEntry version = Assert.Single(catalog.GetProfileHistory(created.ProfileId));
        await Assert.ThrowsAsync<ArgumentException>(() => catalog.ReadAgentSourceAsync("../../outside", null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => catalog.ReadAgentSourceAsync(created.ProfileId, "../../outside", CancellationToken.None));
        string retained = Assert.Single(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(file.Path)!, "mihomo", "history"), "*.yaml", SearchOption.AllDirectories));
        await File.WriteAllTextAsync(retained, "tampered: fixture");
        await Assert.ThrowsAsync<InvalidDataException>(() => catalog.ReadAgentSourceAsync(created.ProfileId, version.VersionId, CancellationToken.None));
    }

    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese)]
    [InlineData(AppLanguage.TraditionalChinese)]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.Russian)]
    [InlineData(AppLanguage.French)]
    [InlineData(AppLanguage.German)]
    [InlineData(AppLanguage.Persian)]
    [InlineData(AppLanguage.Korean)]
    public async Task LegacyProfileStatuses_FollowCurrentLanguageAndPersistStableKeys(AppLanguage legacyLanguage)
    {
        using TempFile file = new();
        string[] keys = [ProfileStatusText.Available, ProfileStatusText.Canceled, ProfileStatusText.Validated, ProfileStatusText.Invalid];
        List<ConfigurationProfile> legacy = keys.Select((key, index) => new ConfigurationProfile(
            "profile-" + index, "User name " + index, "source", LocalizationResources.Translations[legacyLanguage][key],
            DateTimeOffset.UnixEpoch, 1, 1, false)).ToList();
        legacy.Add(new("unknown-status", "Custom", "source", "Custom diagnostic", DateTimeOffset.UnixEpoch, 1, 1, false));
        legacy.Add(new(ProfileIdentifiers.BuiltInDirect, "Old built-in name", "Clash#", "Available", DateTimeOffset.UnixEpoch, 0, 1, false));
        string originalJson = JsonSerializer.Serialize(new { Profiles = legacy });
        File.WriteAllText(file.Path, originalJson);
        AppLanguage language = AppLanguage.SimplifiedChinese;
        await using ProfileCatalogService service = CreateService(file.Path, new FakeProfileCatalogSettings(),
            getString: key => LocalizationResources.Translations[language][key]);

        foreach (AppLanguage current in new[] { AppLanguage.SimplifiedChinese, AppLanguage.English })
        {
            language = current;
            IReadOnlyList<ConfigurationProfile> rows = service.GetProfiles();
            for (int index = 0; index < keys.Length; index++)
            {
                Assert.Equal(LocalizationResources.Translations[current][keys[index]], rows[index].Status);
                Assert.Equal(legacy[index].Name, rows[index].Name);
                Assert.Equal(legacy[index].UpdatedAt, rows[index].UpdatedAt);
            }

            Assert.Equal("Custom diagnostic", rows[4].Status);
            Assert.Equal(LocalizationResources.Translations[current]["ProfileCatalog.BuiltInDirect.Name"], rows[5].Name);
            Assert.Equal(originalJson, File.ReadAllText(file.Path));
        }

        Assert.True(await service.TryRenameProfileAsync("profile-0", "Renamed", CancellationToken.None));
        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file.Path));
        JsonElement storedRows = saved.RootElement.GetProperty("Profiles");
        for (int index = 0; index < keys.Length; index++)
        {
            Assert.Equal(keys[index], storedRows[index].GetProperty("Status").GetString());
        }

        Assert.Equal("Custom diagnostic", storedRows[4].GetProperty("Status").GetString());
        await using ProfileCatalogService reopened = CreateService(file.Path, new FakeProfileCatalogSettings(),
            getString: key => LocalizationResources.Translations[AppLanguage.SimplifiedChinese][key]);
        Assert.Equal("可用", reopened.GetProfiles()[0].Status);
        Assert.Equal("Renamed", reopened.GetProfiles()[0].Name);
    }

    /// <summary>Bounds stalled response content, preserves committed data, and releases the update gate.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportSubscriptionLinkAsync_StalledBody_TimeoutAndCallerCancellationPreserveCommittedState(
        bool cancelCaller)
    {
        using TempFile tempFile = new();
        FakeProfileCatalogCoreConfiguration core = new();
        await using ProfileCatalogService service = CreateService(
            tempFile.Path, new FakeProfileCatalogSettings(), core,
            downloadTimeout: TimeSpan.FromSeconds(1));
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink link = await service.AddSubscriptionLinkAsync(
            "Stalled body", $"http://127.0.0.1:{port}/profile.yaml", CancellationToken.None);
        await ExchangeSubscriptionAsync(listener,
            token => service.ImportSubscriptionLinkAsync(link, token), "upload=1; download=2; total=1024");
        ProfileSubscriptionLink baseline = Assert.Single(service.GetSubscriptionLinks());
        using JsonDocument beforeAttempt = JsonDocument.Parse(File.ReadAllText(tempFile.Path));
        string scheduleBefore = beforeAttempt.RootElement.GetProperty("SubscriptionSchedules")[0].GetRawText();
        ConfigurationProfile[] profiles = [.. service.GetProfiles()];
        ProfileHistoryEntry[] history = [.. service.GetProfileHistory("subscription-" + link.Id)];
        using CancellationTokenSource caller = new();
        using CancellationTokenSource serverLifetime = new(TimeSpan.FromSeconds(10));
        TaskCompletionSource headersSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task response = ServeSubscriptionAsync(listener, serverLifetime.Token, headersSent: headersSent);
        Task import = service.ImportSubscriptionLinkAsync(baseline, caller.Token);
        try
        {
            await headersSent.Task.WaitAsync(TestTimeouts.Completion);
            if (cancelCaller) { await caller.CancelAsync(); }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => import.WaitAsync(TestTimeouts.Completion));

            ProfileSubscriptionLink failed = Assert.Single(service.GetSubscriptionLinks());
            Assert.Equal(cancelCaller ? "ProfileCatalog.Status.Canceled" : "ProfileCatalog.Subscription.UpdateFailed", failed.Status);
            Assert.Equal(baseline.LastUpdatedAt, failed.LastUpdatedAt);
            Assert.Equal(baseline.Usage, failed.Usage);
            Assert.Equal(profiles, service.GetProfiles());
            Assert.Equal(history, service.GetProfileHistory("subscription-" + link.Id));
            Assert.Single(core.Imports);
            using JsonDocument afterAttempt = JsonDocument.Parse(File.ReadAllText(tempFile.Path));
            JsonElement scheduleAfter = afterAttempt.RootElement.GetProperty("SubscriptionSchedules")[0];
            if (cancelCaller)
            {
                Assert.Equal(scheduleBefore, scheduleAfter.GetRawText());
            }
            else
            {
                Assert.Equal(1, scheduleAfter.GetProperty("ConsecutiveFailures").GetInt32());
                Assert.NotEqual(scheduleBefore, scheduleAfter.GetRawText());
            }
        }
        finally
        {
            await caller.CancelAsync();
            await serverLifetime.CancelAsync();
            try { await import; }
            catch (OperationCanceledException) when (caller.IsCancellationRequested) { }
            try { await response; }
            catch (OperationCanceledException) when (serverLifetime.IsCancellationRequested) { }
        }

        await ExchangeSubscriptionAsync(listener,
            token => service.ImportSubscriptionLinkAsync(Assert.Single(service.GetSubscriptionLinks()), token));
        Assert.Equal(2, core.Imports.Count);
        Assert.Equal("ProfileCatalog.Subscription.Updated", Assert.Single(service.GetSubscriptionLinks()).Status);
    }

    /// <summary>Canceling an unfinished HEAD check records cancellation without replacing it with failed validation.</summary>
    [Fact]
    public async Task CheckSubscriptionLinkAsync_CallerCancellationPreservesScheduleAndMarksCanceled()
    {
        using TempFile file = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new FakeProfileCatalogSettings());
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink link = await catalog.AddSubscriptionLinkAsync(
            "Cancelable check", $"http://127.0.0.1:{port}/profile.yaml", CancellationToken.None);
        using JsonDocument before = JsonDocument.Parse(File.ReadAllText(file.Path));
        string scheduleBefore = before.RootElement.GetProperty("SubscriptionSchedules")[0].GetRawText();
        using CancellationTokenSource caller = new();
        using CancellationTokenSource server = new(TimeSpan.FromSeconds(10));
        TaskCompletionSource accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task response = Task.Run(async () =>
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(server.Token);
            accepted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, server.Token);
        });
        Task check = catalog.CheckSubscriptionLinkAsync(link, caller.Token);
        try
        {
            await accepted.Task.WaitAsync(TestTimeouts.Completion);
            await caller.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.WaitAsync(TestTimeouts.Completion));
            Assert.Equal("ProfileCatalog.Status.Canceled", Assert.Single(catalog.GetSubscriptionLinks()).Status);
            using JsonDocument after = JsonDocument.Parse(File.ReadAllText(file.Path));
            Assert.Equal(scheduleBefore, after.RootElement.GetProperty("SubscriptionSchedules")[0].GetRawText());
        }
        finally
        {
            await caller.CancelAsync();
            await server.CancelAsync();
            try { await check; } catch (OperationCanceledException) { }
            try { await response; } catch (OperationCanceledException) { }
        }
    }

    /// <summary>Cancellation preserves durable due state whether requested by the caller or admission shutdown.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CanceledSubscriptionImport_DoesNotAdvancePersistedRetryBackoff(bool revokeAdmission)
    {
        using TempFile file = new();
        MutationAdmissionBarrier admission = new();
        FairAsyncMutationGate gate = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new FakeProfileCatalogSettings(),
            coordinator: new ProfileCatalogMutationCoordinator(admission, gate));
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink added = await catalog.AddSubscriptionLinkAsync(
            "Cancelable", $"http://127.0.0.1:{port}/profile.yaml", CancellationToken.None);
        Assert.True(await catalog.TryUpdateSubscriptionLinkAsync(added.Id, added.Name, added.Uri, true, 24, CancellationToken.None));
        ProfileSubscriptionLink link = Assert.Single(catalog.GetSubscriptionLinks());
        using JsonDocument before = JsonDocument.Parse(File.ReadAllText(file.Path));
        string scheduleBefore = before.RootElement.GetProperty("SubscriptionSchedules")[0].GetRawText();
        using CancellationTokenSource caller = new();
        using CancellationTokenSource server = new(TimeSpan.FromSeconds(10));
        TaskCompletionSource headers = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task response = ServeSubscriptionAsync(listener, server.Token, headersSent: headers);
        Task import = catalog.ImportDueSubscriptionLinkAsync(link, DateTimeOffset.Now.AddMinutes(1), caller.Token);
        Task<MutationAdmissionLease>? closing = null;
        try
        {
            await headers.Task.WaitAsync(TestTimeouts.Completion);
            if (revokeAdmission) { closing = admission.CloseAndDrainAsync(MutationAdmissionClosure.Shutdown, CancellationToken.None).AsTask(); }
            else { await caller.CancelAsync(); }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import.WaitAsync(TestTimeouts.Completion));
            Assert.Equal(!revokeAdmission, caller.IsCancellationRequested);
            Assert.Equal("ProfileCatalog.Status.Canceled", Assert.Single(catalog.GetSubscriptionLinks()).Status);
            using JsonDocument after = JsonDocument.Parse(File.ReadAllText(file.Path));
            Assert.Equal(scheduleBefore, after.RootElement.GetProperty("SubscriptionSchedules")[0].GetRawText());
            Assert.Single(catalog.GetDueSubscriptionLinks(DateTimeOffset.Now.AddMinutes(1)));
        }
        finally
        {
            await caller.CancelAsync();
            await server.CancelAsync();
            try { await import; } catch (OperationCanceledException) { }
            try { await response; } catch (OperationCanceledException) { }
            if (closing is not null) { (await closing.WaitAsync(TestTimeouts.Completion)).Dispose(); }
        }
    }

    /// <summary>A real revoked catalog operation stops its scheduler pass without logging provider failure or importing the next link.</summary>
    [Fact]
    public async Task SubscriptionScheduler_AdmissionRevocationStopsPassWithoutFailureWarnings()
    {
        using TempFile file = new();
        MutationAdmissionBarrier admission = new();
        FairAsyncMutationGate gate = new();
        await using ProfileCatalogService catalog = CreateService(file.Path, new FakeProfileCatalogSettings(),
            coordinator: new ProfileCatalogMutationCoordinator(admission, gate));
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        foreach (string name in new[] { "first", "second" })
        {
            ProfileSubscriptionLink link = await catalog.AddSubscriptionLinkAsync(
                name, $"http://127.0.0.1:{port}/{name}.yaml", CancellationToken.None);
            Assert.True(await catalog.TryUpdateSubscriptionLinkAsync(link.Id, link.Name, link.Uri, true, 24, CancellationToken.None));
        }
        List<string> levels = [];
        ProfileSubscriptionScheduler scheduler = new(new ProfileSubscriptionSchedulerCatalogAdapter(catalog),
            TimeProvider.System, (level, _, _, _) => levels.Add(level));
        using CancellationTokenSource server = new(TimeSpan.FromSeconds(10));
        TaskCompletionSource headers = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task response = ServeSubscriptionAsync(listener, server.Token, headersSent: headers);
        Task pass = scheduler.UpdateDueSubscriptionsAsync(CancellationToken.None);
        Task<MutationAdmissionLease>? closing = null;
        try
        {
            await headers.Task.WaitAsync(TestTimeouts.Completion);
            closing = admission.CloseAndDrainAsync(MutationAdmissionClosure.Shutdown, CancellationToken.None).AsTask();
            await pass.WaitAsync(TestTimeouts.Completion);
            Assert.Empty(levels);
            ProfileSubscriptionLink second = Assert.Single(catalog.GetSubscriptionLinks(), link => link.Name == "second");
            Assert.Equal("ProfileCatalog.Status.Added", second.Status);
            using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file.Path));
            Assert.All(saved.RootElement.GetProperty("SubscriptionSchedules").EnumerateArray(),
                schedule => Assert.Equal(0, schedule.GetProperty("ConsecutiveFailures").GetInt32()));
        }
        finally
        {
            await server.CancelAsync();
            try { await response; } catch (OperationCanceledException) { }
            await pass.WaitAsync(TestTimeouts.Completion);
            if (closing is not null) { (await closing.WaitAsync(TestTimeouts.Completion)).Dispose(); }
        }
    }

    [Fact]
    public async Task SubscriptionMetadata_CheckImportFailureAndAddressChangePreserveTheirOwnSemantics()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogCoreConfiguration core = new();
        await using ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings(), core);
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink added = await service.AddSubscriptionLinkAsync(
            "Metadata", $"http://127.0.0.1:{port}/profile.yaml", CancellationToken.None);
        const string header = "upload=1024; download=2048; total=1073741824; expire=1893456000";
        SubscriptionUsage expected = new(1024, 2048, 1073741824, 1893456000);

        await ExchangeSubscriptionAsync(listener,
            token => service.CheckSubscriptionLinkAsync(Assert.Single(service.GetSubscriptionLinks()), token), header);
        ProfileSubscriptionLink checkedLink = Assert.Single(service.GetSubscriptionLinks());
        Assert.Equal(expected, checkedLink.Usage);
        Assert.Equal(added.LastUpdatedAt, checkedLink.LastUpdatedAt);

        await ExchangeSubscriptionAsync(listener,
            token => service.ImportSubscriptionLinkAsync(Assert.Single(service.GetSubscriptionLinks()), token), header);
        ProfileSubscriptionLink imported = Assert.Single(service.GetSubscriptionLinks());
        Assert.Equal(expected, imported.Usage);
        Assert.True(imported.LastUpdatedAt > DateTimeOffset.UnixEpoch);
        await using (ProfileCatalogService reopened = CreateService(tempFile.Path, new FakeProfileCatalogSettings()))
        {
            Assert.Equal(expected, Assert.Single(reopened.GetSubscriptionLinks()).Usage);
        }

        await ExchangeSubscriptionAsync(listener,
            token => Assert.ThrowsAsync<HttpRequestException>(() => service.ImportSubscriptionLinkAsync(
                Assert.Single(service.GetSubscriptionLinks()), token)), "upload=999; download=999", 500);
        Assert.Equal(expected, Assert.Single(service.GetSubscriptionLinks()).Usage);
        Assert.Equal(imported.LastUpdatedAt, Assert.Single(service.GetSubscriptionLinks()).LastUpdatedAt);

        Assert.True(await service.TryUpdateSubscriptionLinkAsync(added.Id, "Renamed", added.Uri, false, 48, CancellationToken.None));
        Assert.Equal(expected, Assert.Single(service.GetSubscriptionLinks()).Usage);
        await ExchangeSubscriptionAsync(listener,
            token => service.ImportSubscriptionLinkAsync(Assert.Single(service.GetSubscriptionLinks()), token));
        Assert.Null(Assert.Single(service.GetSubscriptionLinks()).Usage);

        await ExchangeSubscriptionAsync(listener,
            token => service.CheckSubscriptionLinkAsync(Assert.Single(service.GetSubscriptionLinks()), token), header);
        Assert.True(await service.TryUpdateSubscriptionLinkAsync(added.Id, "Renamed", added.Uri + "?new=1", false, 48, CancellationToken.None));
        Assert.Null(Assert.Single(service.GetSubscriptionLinks()).Usage);
    }

    private static async Task ExchangeSubscriptionAsync(
        TcpListener listener, Func<CancellationToken, Task> operation, string? userInfo = null, int statusCode = 200,
        string extraHeaders = "")
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        Task response = ServeSubscriptionAsync(listener, timeout.Token, userInfo, statusCode, extraHeaders: extraHeaders);
        try
        {
            await operation(timeout.Token);
            await response;
        }
        finally
        {
            await timeout.CancelAsync();
            try { await response; }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        }
    }

    [Fact]
    public async Task ImportSubscriptionLinkAsync_AutomaticUpdatesDisabled_ManualImportStillSucceeds()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings(), core);
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ProfileSubscriptionLink added = await service.AddSubscriptionLinkAsync(
            "Manual only", $"http://127.0.0.1:{port}/profile.yaml", CancellationToken.None);
        Assert.True(await service.TryUpdateSubscriptionLinkAsync(
            added.Id, added.Name, added.Uri, false, 24, CancellationToken.None));
        ProfileSubscriptionLink disabled = Assert.Single(service.GetSubscriptionLinks());
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        Task response = ServeSubscriptionAsync(listener, timeout.Token);
        try
        {
            ProfileImportResult imported = await service.ImportSubscriptionLinkAsync(disabled, timeout.Token);
            await response;

            Assert.Equal("subscription-" + disabled.Id, imported.ProfileId);
            Assert.Equal("rules:\n  - MATCH,DIRECT\n", Assert.Single(core.Imports).ConfigurationText);
            ProfileSubscriptionLink updated = Assert.Single(service.GetSubscriptionLinks());
            Assert.False(updated.IsEnabled);
            Assert.True(updated.LastUpdatedAt > DateTimeOffset.UnixEpoch);
        }
        finally
        {
            await timeout.CancelAsync();
            try { await response; }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        }
    }

    [Fact]
    public async Task ImportDueSubscriptionLinkAsync_AutomaticUpdatesDisabled_DoesNotDownloadOrImport()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings(), core);
        ProfileSubscriptionLink added = await service.AddSubscriptionLinkAsync(
            "Manual only", "http://127.0.0.1:1/profile.yaml", CancellationToken.None);
        Assert.True(await service.TryUpdateSubscriptionLinkAsync(
            added.Id, added.Name, added.Uri, false, 24, CancellationToken.None));

        ProfileImportResult? imported = await service.ImportDueSubscriptionLinkAsync(
            Assert.Single(service.GetSubscriptionLinks()), DateTimeOffset.Now.AddDays(1), CancellationToken.None);

        Assert.Null(imported);
        Assert.Empty(core.Imports);
    }

    private static async Task ServeSubscriptionAsync(
        TcpListener listener, CancellationToken cancellationToken, string? userInfo = null, int statusCode = 200,
        TaskCompletionSource? headersSent = null, string extraHeaders = "", Task? releaseBody = null)
    {
        using TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken);
        await using NetworkStream stream = client.GetStream();
        using StreamReader reader = new(stream, Encoding.ASCII, leaveOpen: true);
        while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 }) { }
        const string body = "rules:\n  - MATCH,DIRECT\n";
        string metadata = userInfo is null ? string.Empty : $"Subscription-Userinfo: {userInfo}\r\n";
        byte[] reply = Encoding.UTF8.GetBytes(
            $"HTTP/1.1 {statusCode} Test\r\n{metadata}{extraHeaders}Content-Type: text/yaml\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{(headersSent is null ? body : string.Empty)}");
        await stream.WriteAsync(reply, cancellationToken);
        if (headersSent is not null)
        {
            headersSent.TrySetResult();
            if (releaseBody is null) { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            else
            {
                await releaseBody.WaitAsync(cancellationToken);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(body), cancellationToken);
            }
        }
    }

    [Fact]
    public async Task DisposeAsync_DrainsActivationBeforeRetiringAndPreservesCapturedProfiles()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogSettings settings = new();
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeProfileCatalogRuntime runtime = new()
        {
            ApplyAsync = () => { entered.TrySetResult(); return release.Task; },
        };
        ProfileCatalogService service = CreateService(tempFile.Path, settings, runtime: runtime);
        IReadOnlyList<ConfigurationProfile> snapshot = service.GetProfiles();
        Task<bool> activation = service.TryApplyActiveProfileAsync(ProfileCatalogIds.BuiltInDirect, CancellationToken.None);
        await entered.Task.WaitAsync(TestTimeouts.Completion);
        Task retirement = service.DisposeAsync().AsTask();
        try
        {
            Assert.False(retirement.IsCompleted);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => service.AddSubscriptionLinkAsync("late", "https://example.test/late", CancellationToken.None));
            Assert.Throws<ObjectDisposedException>(() => service.GetProfiles());
            Assert.Throws<ObjectDisposedException>(service.ResetAfterDataDeletion);
        }
        finally
        {
            release.TrySetResult(true);
        }

        Assert.True(await activation);
        await retirement.WaitAsync(TestTimeouts.Completion);
        await service.DisposeAsync();
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, settings.ActiveProfileId);
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, Assert.Single(snapshot).Id);
    }

    [Fact]
    public async Task DisposeAsync_WaitsForRuntimeCompensationAfterPointerFailure()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogSettings settings = new() { FailNextValue = ProfileCatalogIds.BuiltInDirect };
        TaskCompletionSource compensating = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        FakeProfileCatalogRuntime runtime = new()
        {
            ApplyAsync = () =>
            {
                if (++attempts == 1) { return Task.FromResult(true); }
                compensating.TrySetResult();
                return release.Task;
            },
        };
        ProfileCatalogService service = CreateService(tempFile.Path, settings, runtime: runtime);
        Task<bool> activation = service.TryApplyActiveProfileAsync(ProfileCatalogIds.BuiltInDirect, CancellationToken.None);
        await compensating.Task.WaitAsync(TestTimeouts.Completion);
        Task retirement = service.DisposeAsync().AsTask();
        try
        {
            Assert.False(retirement.IsCompleted);
        }
        finally
        {
            release.TrySetResult(true);
        }

        await Assert.ThrowsAsync<IOException>(() => activation);
        await retirement.WaitAsync(TestTimeouts.Completion);
        Assert.Equal(2, attempts);
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, settings.ActiveProfileId);
    }

    [Fact]
    public async Task DisposeAsync_OwnsQueuedMutationUntilItsDurableCommit()
    {
        using TempFile tempFile = new();
        MutationAdmissionBarrier admission = new();
        FairAsyncMutationGate gate = new();
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> blocker = gate.ExecuteAsync(Guid.NewGuid(), async (_, _) =>
        {
            entered.SetResult();
            await release.Task;
            return true;
        }, CancellationToken.None);
        await entered.Task.WaitAsync(TestTimeouts.Completion);
        ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings(),
            coordinator: new ProfileCatalogMutationCoordinator(admission, gate));
        Task<ProfileSubscriptionLink> mutation = service.AddSubscriptionLinkAsync("accepted", "https://example.test/accepted", CancellationToken.None);
        Task retirement = service.DisposeAsync().AsTask();
        try
        {
            Assert.False(mutation.IsCompleted);
            Assert.False(retirement.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        Assert.True(await blocker);
        ProfileSubscriptionLink link = await mutation;
        await retirement.WaitAsync(TestTimeouts.Completion);
        await using ProfileCatalogService reopened = CreateService(tempFile.Path, new FakeProfileCatalogSettings());
        Assert.Equal(link.Id, Assert.Single(reopened.GetSubscriptionLinks()).Id);
    }

    [Fact]
    public async Task DirectoryFactory_IsPureAndRetiredInstanceCannotWriteIntoReplacement()
    {
        using TempFile tempFile = new();
        string root = Path.GetDirectoryName(tempFile.Path)!;
        string first = Path.Combine(root, "first");
        string second = Path.Combine(root, "second");
        ProfileCatalogService old = CreateForDirectory(first);
        Assert.False(Directory.Exists(first));
        ProfileSubscriptionLink saved = await old.AddSubscriptionLinkAsync("old", "https://example.test/old", CancellationToken.None);
        await old.DisposeAsync();
        await using ProfileCatalogService replacement = CreateForDirectory(second);
        _ = await replacement.AddSubscriptionLinkAsync("new", "https://example.test/new", CancellationToken.None);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => old.TryDeleteSubscriptionLinkAsync(saved.Id, CancellationToken.None));
        await using ProfileCatalogService reopened = CreateForDirectory(first);
        Assert.Equal(saved.Id, Assert.Single(reopened.GetSubscriptionLinks()).Id);
        Assert.Equal("new", Assert.Single(replacement.GetSubscriptionLinks()).Name);

        static ProfileCatalogService CreateForDirectory(string directory) => ProfileCatalogServiceFactory.CreateForDirectory(
            directory, new FakeProfileCatalogSettings(), new FakeProfileCatalogCoreConfiguration(),
            new FakeProfileCatalogRuntime(), new FakeProfileCatalogLog(), key => key,
            UncoordinatedProfileCatalogMutationCoordinator.Instance);
    }

    [Fact]
    public async Task MutationCoordinator_QueuesBehindProcessWideFairGate()
    {
        MutationAdmissionBarrier barrier = new();
        FairAsyncMutationGate gate = new();
        ProfileCatalogMutationCoordinator coordinator = new(barrier, gate);
        TaskCompletionSource gateEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> blocker = gate.ExecuteAsync(
            Guid.NewGuid(),
            async (_, _) =>
            {
                gateEntered.SetResult();
                await releaseGate.Task;
                return true;
            },
            CancellationToken.None);
        await gateEntered.Task;

        Task<bool> queued = coordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, _) => Task.FromResult(true),
            CancellationToken.None);

        Assert.False(queued.IsCompleted);
        releaseGate.SetResult();
        Assert.True(await queued);
        Assert.True(await blocker);
    }

    [Fact]
    public void Constructor_DoesNotCreateCatalogDirectory()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "clashsharp-profile-constructor-" + Guid.NewGuid().ToString("N"));
        string catalogPath = Path.Combine(root, "nested", "ProfileCatalog.json");

        _ = CreateService(catalogPath, new FakeProfileCatalogSettings());

        Assert.False(Directory.Exists(root));
    }

    /// <summary>Verifies a missing catalog creates the localized built-in profile and marks it active from injected settings.</summary>
    [Fact]
    public void GetProfiles_WhenCatalogMissing_ReturnsLocalizedBuiltInProfile()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogSettings settings = new()
        {
            ActiveProfileId = ProfileCatalogIds.BuiltInDirect,
        };
        ProfileCatalogService service = CreateService(tempFile.Path, settings);

        ConfigurationProfile profile = Assert.Single(service.GetProfiles());

        Assert.Equal(ProfileCatalogIds.BuiltInDirect, profile.Id);
        Assert.Equal("localized direct", profile.Name);
        Assert.Equal("localized available", profile.Status);
        Assert.True(profile.IsActive);
    }

    /// <summary>Verifies activating an existing profile writes through the injected settings store.</summary>
    [Fact]
    public async Task TrySetActiveProfile_WhenProfileExists_UpdatesInjectedSettings()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogSettings settings = new();
        ProfileCatalogService service = CreateService(tempFile.Path, settings);

        bool updated = await service.TryApplyActiveProfileAsync(
            ProfileCatalogIds.BuiltInDirect,
            CancellationToken.None);

        Assert.True(updated);
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, settings.ActiveProfileId);
    }

    /// <summary>Verifies subscription link edit, scheduling, disable, and delete operations persist coherently.</summary>
    [Fact]
    public async Task SubscriptionLinkCrud_UpdatesDueSelectionAndDeletesRow()
    {
        using TempFile tempFile = new();
        ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings());
        ProfileSubscriptionLink link = await service.AddSubscriptionLinkAsync(
            "Primary",
            "https://example.com/sub",
            CancellationToken.None);

        bool updated = await service.TryUpdateSubscriptionLinkAsync(
            link.Id,
            "Renamed",
            "https://example.com/renamed",
            isEnabled: true,
            updateIntervalHours: 2,
            cancellationToken: CancellationToken.None);

        Assert.True(updated);
        ProfileSubscriptionLink persisted = Assert.Single(service.GetSubscriptionLinks());
        Assert.Equal("Renamed", persisted.Name);
        Assert.Equal("https://example.com/renamed", persisted.Uri);
        Assert.Equal(2, persisted.UpdateIntervalHours);
        Assert.Single(service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddMinutes(1)));

        Assert.True(await service.TryDeleteSubscriptionLinkAsync(link.Id, CancellationToken.None));
        Assert.Empty(service.GetSubscriptionLinks());
        Assert.False(await service.TryDeleteSubscriptionLinkAsync(link.Id, CancellationToken.None));
    }

    /// <summary>Verifies reachability/status checks do not rewrite the last successful update time.</summary>
    [Fact]
    public async Task TryUpdateSubscriptionLinkStatus_DoesNotChangeLastSuccessfulTimestamp()
    {
        using TempFile tempFile = new();
        ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings());
        ProfileSubscriptionLink link = await service.AddSubscriptionLinkAsync(
            "Primary",
            "https://example.com/sub",
            CancellationToken.None);

        Assert.True(await service.TryUpdateSubscriptionLinkStatusAsync(
            link.Id,
            "checked",
            CancellationToken.None));

        ProfileSubscriptionLink persisted = Assert.Single(service.GetSubscriptionLinks());
        Assert.Equal(link.LastUpdatedAt, persisted.LastUpdatedAt);
        Assert.Equal("checked", persisted.Status);
    }

    /// <summary>Verifies overdue links catch up, failures retry with backoff, and success returns to the user interval.</summary>
    [Fact]
    public async Task SubscriptionSchedule_PersistsBackoffAndResetsAfterSuccess()
    {
        using TempFile tempFile = new();
        ProfileCatalogService service = CreateService(tempFile.Path, new FakeProfileCatalogSettings());
        ProfileSubscriptionLink link = await service.AddSubscriptionLinkAsync(
            "Primary",
            "https://example.com/sub",
            CancellationToken.None);
        Assert.True(await service.TryUpdateSubscriptionLinkAsync(
            link.Id,
            link.Name,
            link.Uri,
            true,
            24,
            CancellationToken.None));
        _ = Assert.Single(service.GetSubscriptionLinks());
        DateTimeOffset overdueAt = DateTimeOffset.Now.AddDays(2);
        Assert.Single(service.GetDueSubscriptionLinks(overdueAt));

        await service.RecordSubscriptionUpdateOutcomeAsync(
            link.Id,
            succeeded: false,
            attemptedAt: overdueAt,
            cancellationToken: CancellationToken.None);
        Assert.Empty(service.GetDueSubscriptionLinks(overdueAt.AddMinutes(4)));
        Assert.Single(service.GetDueSubscriptionLinks(overdueAt.AddMinutes(5)));

        DateTimeOffset secondAttempt = overdueAt.AddMinutes(5);
        await service.RecordSubscriptionUpdateOutcomeAsync(
            link.Id,
            succeeded: false,
            attemptedAt: secondAttempt,
            cancellationToken: CancellationToken.None);
        Assert.Empty(service.GetDueSubscriptionLinks(secondAttempt.AddMinutes(9)));
        Assert.Single(service.GetDueSubscriptionLinks(secondAttempt.AddMinutes(10)));

        DateTimeOffset succeededAt = secondAttempt.AddMinutes(10);
        await service.RecordSubscriptionUpdateOutcomeAsync(
            link.Id,
            succeeded: true,
            attemptedAt: succeededAt,
            cancellationToken: CancellationToken.None);
        Assert.Empty(service.GetDueSubscriptionLinks(succeededAt.AddHours(23)));
        Assert.Single(service.GetDueSubscriptionLinks(succeededAt.AddHours(24)));
    }

    /// <summary>History previews use current parsing without rewriting the immutable rollback entry or source.</summary>
    [Fact]
    public async Task HistoryPreview_RecountsVerifiedSourceWithoutChangingRollbackIdentity()
    {
        using TempFile file = new();
        const string Content = "proxies:\n-\n  name: HK One\n  type: trojan\n  server: example.invalid\n  port: 443\nrules:\n- MATCH,DIRECT\n";
        await File.WriteAllTextAsync(file.Path, Content);
        string catalogPath = file.Path + ".catalog";
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(catalogPath, new FakeProfileCatalogSettings(), core);
        ProfileImportResult imported = await service.ImportLocalProfileAsync(file.Path, CancellationToken.None);
        ProfileHistoryEntry original = Assert.Single(service.GetProfileHistory(imported.ProfileId));
        Assert.Equal(2, original.NodeCount);
        Assert.Equal(3, original.RuleCount);
        byte[] catalog = await File.ReadAllBytesAsync(catalogPath);
        string historyPath = HistoryPath(file.Path, original);
        byte[] history = await File.ReadAllBytesAsync(historyPath);

        ProfileHistoryPreview preview = Assert.Single(await service.GetProfileHistoryPreviewsAsync(imported.ProfileId, CancellationToken.None));

        Assert.True(preview.CanRestore);
        Assert.Equal(1, preview.NodeCount);
        Assert.Equal(1, preview.RuleCount);
        Assert.Equal(original, preview.Entry);
        Assert.Equal(catalog, await File.ReadAllBytesAsync(catalogPath));
        Assert.Equal(history, await File.ReadAllBytesAsync(historyPath));
        Assert.Single(core.Imports);
        await service.RollbackProfileAsync(preview.Entry, CancellationToken.None);
        Assert.Equal(Content, core.Imports[1].ConfigurationText);
    }

    /// <summary>One unavailable retained file does not hide or disable other verified versions.</summary>
    [Theory]
    [InlineData("missing")]
    [InlineData("changed")]
    [InlineData("oversized")]
    [InlineData("invalid-utf8")]
    public async Task HistoryPreview_SeparatesUnavailableVersionsFromValidOnes(string failure)
    {
        using TempFile file = new();
        await File.WriteAllTextAsync(file.Path, "proxies: []\nrules:\n- MATCH,DIRECT\n");
        ProfileCatalogService service = CreateService(file.Path + ".catalog", new FakeProfileCatalogSettings());
        ProfileImportResult imported = await service.ImportLocalProfileAsync(file.Path, CancellationToken.None);
        ProfileHistoryEntry original = Assert.Single(service.GetProfileHistory(imported.ProfileId));
        await service.RollbackProfileAsync(original, CancellationToken.None);
        string path = HistoryPath(file.Path, original);
        switch (failure)
        {
            case "missing": File.Delete(path); break;
            case "changed": await File.WriteAllTextAsync(path, "changed source"); break;
            case "oversized":
                using (FileStream stream = File.OpenWrite(path)) { stream.SetLength(4 * 1024 * 1024 + 1); }
                break;
            case "invalid-utf8": await File.WriteAllBytesAsync(path, [0xFF, 0xFE, 0xFF]); break;
        }
        byte[] catalog = await File.ReadAllBytesAsync(file.Path + ".catalog");

        IReadOnlyList<ProfileHistoryPreview> previews = await service.GetProfileHistoryPreviewsAsync(imported.ProfileId, CancellationToken.None);

        Assert.Equal(2, previews.Count);
        ProfileHistoryPreview unavailable = Assert.Single(previews, item => item.Entry.VersionId == original.VersionId);
        Assert.False(unavailable.CanRestore);
        Assert.Null(unavailable.NodeCount);
        Assert.Null(unavailable.RuleCount);
        Assert.Equal(original, unavailable.Entry);
        ProfileHistoryPreview available = Assert.Single(previews, item => item.CanRestore);
        Assert.Equal(0, available.NodeCount);
        Assert.Equal(1, available.RuleCount);
        Assert.Equal(catalog, await File.ReadAllBytesAsync(file.Path + ".catalog"));
    }

    [Fact]
    public async Task HistoryPreview_PropagatesCancellationAndReturnsAnEmptySnapshotForNoHistory()
    {
        using TempFile file = new();
        ProfileCatalogService service = CreateService(file.Path, new FakeProfileCatalogSettings());
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetProfileHistoryPreviewsAsync("absent", cancellation.Token));
        Assert.Empty(await service.GetProfileHistoryPreviewsAsync("absent", CancellationToken.None));
    }

    private static string HistoryPath(string sourcePath, ProfileHistoryEntry entry)
    {
        string directory = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(entry.ProfileId)));
        return Path.Combine(Path.GetDirectoryName(sourcePath)!, "mihomo", "history", directory, entry.VersionId + ".yaml");
    }

    /// <summary>Verifies successful imports create rollback versions and rollback creates a new linear version.</summary>
    [Fact]
    public async Task ImportAndRollback_CreateImmutableProfileHistory()
    {
        using TempFile tempFile = new();
        await File.WriteAllTextAsync(tempFile.Path, "proxies: []\nrules: []\n");
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(tempFile.Path + ".catalog", new FakeProfileCatalogSettings(), core);

        ProfileImportResult imported = await service.ImportLocalProfileAsync(tempFile.Path, CancellationToken.None);
        ProfileHistoryEntry originalVersion = Assert.Single(service.GetProfileHistory(imported.ProfileId));
        Assert.Equal(
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes("proxies: []\nrules: []\n"))),
            originalVersion.ContentSha256);
        Assert.Equal(ProfileHistoryApplyOutcome.Stored, originalVersion.ApplyOutcome);

        ProfileImportResult rolledBack = await service.RollbackProfileAsync(originalVersion, CancellationToken.None);

        Assert.Equal(imported.ProfileId, rolledBack.ProfileId);
        Assert.Equal(2, service.GetProfileHistory(imported.ProfileId).Count);
        Assert.Equal(
            ProfileHistoryApplyOutcome.RollbackApplied,
            service.GetProfileHistory(imported.ProfileId)[0].ApplyOutcome);
        Assert.Equal(2, core.Imports.Count);
        Assert.Equal("proxies: []\nrules: []\n", core.Imports[1].ConfigurationText);
    }

    /// <summary>Verifies deleting an active user profile falls back safely and removes retained history.</summary>
    [Fact]
    public async Task TryDeleteProfile_WhenProfileIsActive_FallsBackAndRemovesHistory()
    {
        using TempFile tempFile = new();
        await File.WriteAllTextAsync(tempFile.Path, "proxies: []\n");
        FakeProfileCatalogSettings settings = new();
        FakeProfileCatalogRuntime runtime = new();
        ProfileCatalogService service = CreateService(
            tempFile.Path + ".catalog",
            settings,
            new FakeProfileCatalogCoreConfiguration(),
            runtime);
        ProfileImportResult imported = await service.ImportLocalProfileAsync(tempFile.Path, CancellationToken.None);
        Assert.True(await service.TryApplyActiveProfileAsync(imported.ProfileId, CancellationToken.None));
        Assert.True(await service.TryRenameProfileAsync(imported.ProfileId, "Renamed profile", CancellationToken.None));

        bool deleted = await service.TryDeleteProfileAsync(imported.ProfileId, CancellationToken.None);

        Assert.True(deleted);
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, settings.ActiveProfileId);
        Assert.Equal(
            [imported.ProfileId, ProfileCatalogIds.BuiltInDirect],
            runtime.AppliedProfileIds);
        Assert.Single(service.GetProfiles());
        Assert.Empty(service.GetProfileHistory(imported.ProfileId));
        Assert.False(await service.TryDeleteProfileAsync(
            ProfileCatalogIds.BuiltInDirect,
            CancellationToken.None));
    }

    /// <summary>Verifies the legacy active pointer is committed only after runtime readiness succeeds.</summary>
    [Fact]
    public async Task TryApplyActiveProfileAsync_WhenRuntimeFails_PreservesActivePointer()
    {
        using TempFile tempFile = new();
        await File.WriteAllTextAsync(tempFile.Path, "proxies: []\n");
        FakeProfileCatalogSettings settings = new()
        {
            ActiveProfileId = ProfileCatalogIds.BuiltInDirect,
        };
        FakeProfileCatalogRuntime runtime = new() { ApplyResult = false };
        ProfileCatalogService service = CreateService(
            tempFile.Path + ".catalog",
            settings,
            new FakeProfileCatalogCoreConfiguration(),
            runtime);
        ProfileImportResult imported = await service.ImportLocalProfileAsync(tempFile.Path, CancellationToken.None);

        bool activated = await service.TryApplyActiveProfileAsync(imported.ProfileId, CancellationToken.None);

        Assert.False(activated);
        Assert.Equal(ProfileCatalogIds.BuiltInDirect, settings.ActiveProfileId);
        Assert.Equal(imported.ProfileId, Assert.Single(runtime.AppliedProfileIds));
    }

    [Fact]
    public async Task AddSubscriptionLinkAsync_WhenCatalogSaveFails_DoesNotPublishGhostLink()
    {
        using TempFile tempFile = new();
        ProfileCatalogService service = CreateService(
            tempFile.Path,
            new FakeProfileCatalogSettings());
        _ = service.GetProfiles();
        File.Delete(tempFile.Path);
        Directory.CreateDirectory(tempFile.Path);

        Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => service.AddSubscriptionLinkAsync(
            "Ghost",
            "https://example.com/ghost",
            CancellationToken.None));
        Assert.True(failure is IOException or UnauthorizedAccessException);

        Assert.Empty(service.GetSubscriptionLinks());
    }

    [Fact]
    public async Task ImportSubscriptionLinkAsync_WhenUriRevisionIsStale_RejectsBeforeImport()
    {
        using TempFile tempFile = new();
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(
            tempFile.Path,
            new FakeProfileCatalogSettings(),
            core);
        ProfileSubscriptionLink stale = await service.AddSubscriptionLinkAsync(
            "Primary",
            "https://example.com/original",
            CancellationToken.None);
        Assert.True(await service.TryUpdateSubscriptionLinkAsync(
            stale.Id,
            stale.Name,
            "https://example.com/revised",
            isEnabled: true,
            updateIntervalHours: 24,
            cancellationToken: CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ImportSubscriptionLinkAsync(stale, CancellationToken.None));
        ProfileImportResult? scheduled = await service.ImportDueSubscriptionLinkAsync(
            stale,
            DateTimeOffset.Now.AddDays(1),
            CancellationToken.None);

        Assert.Null(scheduled);
        Assert.Empty(core.Imports);
        Assert.True(Assert.Single(service.GetSubscriptionLinks()).Revision > stale.Revision);
    }

    [Fact]
    public async Task ImportLocalProfileAsync_WhenFileExceedsLimit_RejectsBeforeCoreImport()
    {
        using TempFile tempFile = new();
        await File.WriteAllBytesAsync(tempFile.Path, new byte[(4 * 1024 * 1024) + 1]);
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(
            tempFile.Path + ".catalog",
            new FakeProfileCatalogSettings(),
            core);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            service.ImportLocalProfileAsync(tempFile.Path, CancellationToken.None));

        Assert.Empty(core.Imports);
    }

    [Fact]
    public async Task ImportLocalProfileAsync_WhenUtf8IsInvalid_RejectsBeforeCoreImport()
    {
        using TempFile tempFile = new();
        await File.WriteAllBytesAsync(tempFile.Path, [0xC3, 0x28]);
        FakeProfileCatalogCoreConfiguration core = new();
        ProfileCatalogService service = CreateService(
            tempFile.Path + ".catalog",
            new FakeProfileCatalogSettings(),
            core);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            service.ImportLocalProfileAsync(tempFile.Path, CancellationToken.None));

        Assert.Empty(core.Imports);
    }

    [Fact]
    public async Task TryDeleteProfileAsync_WhenCatalogSaveFails_RestoresPointerAndRuntime()
    {
        using TempFile tempFile = new();
        await File.WriteAllTextAsync(tempFile.Path, "proxies: []\n");
        FakeProfileCatalogSettings settings = new();
        FakeProfileCatalogRuntime runtime = new();
        string catalogPath = tempFile.Path + ".catalog";
        ProfileCatalogService service = CreateService(
            catalogPath,
            settings,
            new FakeProfileCatalogCoreConfiguration(),
            runtime);
        ProfileImportResult imported = await service.ImportLocalProfileAsync(
            tempFile.Path,
            CancellationToken.None);
        Assert.True(await service.TryApplyActiveProfileAsync(imported.ProfileId, CancellationToken.None));
        File.Delete(catalogPath);
        Directory.CreateDirectory(catalogPath);

        Exception failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            service.TryDeleteProfileAsync(imported.ProfileId, CancellationToken.None));
        Assert.True(failure is IOException or UnauthorizedAccessException);

        Assert.Equal(imported.ProfileId, settings.ActiveProfileId);
        Assert.Equal(
            [imported.ProfileId, ProfileCatalogIds.BuiltInDirect, imported.ProfileId],
            runtime.AppliedProfileIds);
        Assert.Contains(service.GetProfiles(), profile => profile.Id == imported.ProfileId);
    }

    [Fact]
    public async Task TryDeleteProfileAsync_WhenPointerCommitFails_RestoresPointerAndRuntime()
    {
        using TempFile tempFile = new();
        await File.WriteAllTextAsync(tempFile.Path, "proxies: []\n");
        FakeProfileCatalogSettings settings = new();
        FakeProfileCatalogRuntime runtime = new();
        ProfileCatalogService service = CreateService(
            tempFile.Path + ".catalog",
            settings,
            new FakeProfileCatalogCoreConfiguration(),
            runtime);
        ProfileImportResult imported = await service.ImportLocalProfileAsync(
            tempFile.Path,
            CancellationToken.None);
        Assert.True(await service.TryApplyActiveProfileAsync(imported.ProfileId, CancellationToken.None));
        settings.FailNextValue = ProfileCatalogIds.BuiltInDirect;

        await Assert.ThrowsAsync<IOException>(() =>
            service.TryDeleteProfileAsync(imported.ProfileId, CancellationToken.None));

        Assert.Equal(imported.ProfileId, settings.ActiveProfileId);
        Assert.Equal(
            [imported.ProfileId, ProfileCatalogIds.BuiltInDirect, imported.ProfileId],
            runtime.AppliedProfileIds);
        Assert.Contains(service.GetProfiles(), profile => profile.Id == imported.ProfileId);
    }

    [Fact]
    public async Task TryDeleteProfileAsync_WhenCleanupFails_PersistsRetryTombstone()
    {
        using TempFile tempFile = new();
        await File.WriteAllTextAsync(tempFile.Path, "proxies: []\n");
        FakeProfileCatalogRuntime runtime = new()
        {
            DeleteException = new IOException("locked"),
        };
        ProfileCatalogService service = CreateService(
            tempFile.Path + ".catalog",
            new FakeProfileCatalogSettings(),
            new FakeProfileCatalogCoreConfiguration(),
            runtime);
        ProfileImportResult imported = await service.ImportLocalProfileAsync(
            tempFile.Path,
            CancellationToken.None);

        Assert.True(await service.TryDeleteProfileAsync(imported.ProfileId, CancellationToken.None));
        Assert.Equal(1, runtime.DeleteCallCount);

        runtime.DeleteException = null;
        service.ResetAfterDataDeletion();
        await service.RetryPendingProfileCleanupAsync(CancellationToken.None);
        Assert.Equal(2, runtime.DeleteCallCount);
        await service.RetryPendingProfileCleanupAsync(CancellationToken.None);
        Assert.Equal(2, runtime.DeleteCallCount);
    }

    private static ProfileCatalogService CreateService(
        string catalogPath,
        FakeProfileCatalogSettings settings,
        FakeProfileCatalogCoreConfiguration? core = null,
        FakeProfileCatalogRuntime? runtime = null,
        IProfileCatalogMutationCoordinator? coordinator = null,
        TimeSpan? downloadTimeout = null,
        Func<string, string>? getString = null)
    {
        return new ProfileCatalogService(
            catalogPath,
            Path.Combine(Path.GetDirectoryName(catalogPath)!, "mihomo", "history"),
            settings,
            core ?? new FakeProfileCatalogCoreConfiguration(),
            runtime ?? new FakeProfileCatalogRuntime(),
            new FakeProfileCatalogLog(),
            getString ?? (key => key switch
            {
                "ProfileCatalog.BuiltInDirect.Name" => "localized direct",
                "ProfileCatalog.Status.Available" => "localized available",
                _ => key,
            }),
            coordinator ?? UncoordinatedProfileCatalogMutationCoordinator.Instance,
            downloadTimeout);
    }

    private sealed class FakeProfileCatalogSettings : IProfileCatalogSettings
    {
        private string _activeProfileId = string.Empty;

        public string? FailNextValue { get; set; }

        public Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken)
        {
            ActiveProfileId = profileId;
            return Task.CompletedTask;
        }

        public string ActiveProfileId
        {
            get => _activeProfileId;
            set
            {
                _activeProfileId = value;
                if (StringComparer.Ordinal.Equals(FailNextValue, value))
                {
                    FailNextValue = null;
                    throw new IOException("simulated settings failure");
                }
            }
        }
    }

    private sealed class FakeProfileCatalogCoreConfiguration : IProfileCatalogCoreConfiguration
    {
        public List<ImportCall> Imports { get; } = [];

        public Task<ProfileImportResult> ImportProfileConfigurationAsync(
            string profileId,
            string profileName,
            string configurationText,
            CancellationToken cancellationToken)
        {
            Imports.Add(new ImportCall(profileId, profileName, configurationText));
            return Task.FromResult(new ProfileImportResult(
                profileId,
                profileName,
                profileId + ".yaml",
                2,
                3,
                "validated"));
        }

        public CoreConfigurationState EnsureDefaultConfiguration()
        {
            throw new NotSupportedException();
        }

        public Task<string?> ReadImportedProfileConfigurationAsync(
            string profileId,
            CancellationToken cancellationToken)
        {
            string? configuration = Imports
                .LastOrDefault(importCall => StringComparer.Ordinal.Equals(importCall.ProfileId, profileId))
                .ConfigurationText;
            return Task.FromResult<string?>(configuration);
        }

        public Task<ProfileImportResult> ValidateImportedProfileAsync(string profileId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public readonly record struct ImportCall(string ProfileId, string ProfileName, string ConfigurationText);
    }

    private sealed class FakeProfileCatalogLog : IProfileCatalogLog
    {
        public void AppendLog(string level, string category, string message, string? detail)
        {
        }
    }

    private sealed class FakeProfileCatalogRuntime : IProfileCatalogRuntime
    {
        public string? ObservedActiveProfileId { get; set; }

        public string ReadInstalledProfileId(string configuredProfileId) => ObservedActiveProfileId ?? configuredProfileId;

        public Task<string> ReadActiveProfileIdAsync(string configuredProfileId, CancellationToken cancellationToken) =>
            Task.FromResult(ObservedActiveProfileId ?? configuredProfileId);

        public Func<Task<bool>>? ApplyAsync { get; init; }

        public bool ApplyResult { get; set; } = true;

        public Exception? DeleteException { get; set; }

        public int DeleteCallCount { get; private set; }

        public List<string> AppliedProfileIds { get; } = [];

        public List<TunProviderRefresh> Refreshed { get; } = [];

        public Task<bool> RefreshTunProvidersAsync(TunProviderRefresh request, CancellationToken cancellationToken)
        {
            Refreshed.Add(request);
            return Task.FromResult(true);
        }

        public Task<bool> ApplyProfileAsync(string profileId, CancellationToken cancellationToken)
        {
            AppliedProfileIds.Add(profileId);
            return ApplyAsync?.Invoke() ?? Task.FromResult(ApplyResult);
        }

        public Task<ProfileCatalogRuntimeImportResult> ImportAndApplyProfileAsync(
            string profileId,
            string profileName,
            string configurationText,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new ProfileCatalogRuntimeImportResult(
                new ProfileImportResult(profileId, profileName, profileId + ".yaml", 2, 3, "validated"),
                true));
        }

        public Task<bool> DeleteImportedProfileAsync(string profileId, CancellationToken cancellationToken)
        {
            DeleteCallCount++;
            if (DeleteException is Exception exception)
            {
                throw exception;
            }

            return Task.FromResult(true);
        }
    }

    private sealed class TempFile : IDisposable
    {
        public TempFile()
        {
            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "clashsharp-profile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, "ProfileCatalog.json");
        }

        public string Path { get; }

        public void Dispose()
        {
            string? directory = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
