using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies durable choices across owners, profiles, cancellation, and persistence failures.</summary>
public sealed class ProxySelectionServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ClashSharp-ProxySelections", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Restore_OnlyPromotesANonDirectChoiceForImplicitGlobalWithoutAStoredSelection()
    {
        const string text = """
            proxies: [{ name: Proxy B, type: http, server: 127.0.0.1, port: 8888 }]
            rules: ['MATCH,Proxy B']
            """;
        FakeController controller = new();
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        ProxySelectionService service = new(store, controller.ReadAsync, controller.SelectAsync,
            () => new(true, Plan("profile-a")), UncoordinatedProfileCatalogMutationCoordinator.Instance, () => text);
        await service.RestoreAsync(Plan("profile-a"), default);
        Assert.Equal("Proxy B", controller.Selection);
        Assert.Empty(store.Read("profile-a"));
        store.Save("profile-a", "GLOBAL", "DIRECT");
        await service.RestoreAsync(Plan("profile-a"), default);
        Assert.Equal("DIRECT", controller.Selection);
    }

    [Fact]
    public void DefaultsPreferDeclaredSelectionAndResolveNestedRoutes()
    {
        var policy = ProfileRoutePolicy.Parse("""
            proxies: [{name: Exit, type: socks5, server: 127.0.0.1, port: 7890}]
            proxy-groups:
              - { name: Main, type: select, proxies: [DIRECT, Exit], default-selected: Exit }
            rules: ['MATCH,Main']
            """);
        MihomoProxyGroup main = new("Main", "Selector", "DIRECT", ["DIRECT", "Exit"]);
        MihomoProxyGroup global = new("GLOBAL", "Selector", "DIRECT", ["DIRECT", "REJECT", "Exit", "Main"]);
        var groups = new Dictionary<string, MihomoProxyGroup> { ["Main"] = main, ["GLOBAL"] = global };
        var saved = new Dictionary<string, string>();
        Assert.Equal("Exit", policy.InitialSelection(main, Plan("profile-a"), groups, saved));
        Assert.Equal("Main", policy.InitialSelection(global, Plan("profile-a"), groups, saved));
        Assert.Equal("DIRECT", policy.InitialSelection(global, Plan("profile-a") with { Mode = ClashSharpMode.RuleTakeover }, groups, saved));
    }

    [Theory]
    [InlineData("inline", "payload: [{name: Exit, type: http}, {name: Local, type: DIRECT}]", "Exit")]
    [InlineData("HTTP", "url: 'https://example.invalid/list'", "Live")]
    public void FullTakeoverFindsProviderExitsEvenWithDirectFirst(string type, string fields, string expected)
    {
        var policy = ProfileRoutePolicy.Parse($"proxy-providers: {{p: {{type: {type}, {fields}}}}}\nrules: ['match,DIRECT']\n");
        MihomoProxyGroup global = new("GLOBAL", "Selector", "DIRECT", ["DIRECT", "REJECT", "COMPATIBLE", "Live", "Local", "Exit"]);
        Assert.Equal(expected, policy.InitialSelection(global, Plan("profile-a"),
            new Dictionary<string, MihomoProxyGroup> { ["GLOBAL"] = global }, new Dictionary<string, string>()));
    }

    [Theory]
    [InlineData("URLTest")]
    [InlineData("Fallback")]
    public void AutomaticGroupWithPendingFirstHealthCheckCanBeSelected(string type)
    {
        var policy = ProfileRoutePolicy.Parse("""
            proxies: [{name: Exit, type: http}]
            proxy-groups:
              - {name: Backup, type: select, proxies: [Exit]}
              - {name: Main, type: url-test, proxies: [Exit]}
            rules: ['match,Main']
            """);
        MihomoProxyGroup main = new("Main", type, "COMPATIBLE", ["Exit"]);
        MihomoProxyGroup global = new("GLOBAL", "Selector", "DIRECT", ["DIRECT", "Backup", "Main"]);
        var groups = new Dictionary<string, MihomoProxyGroup> { ["Main"] = main, ["GLOBAL"] = global };
        Assert.Equal("Main", policy.InitialSelection(global, Plan("profile-a"), groups, new Dictionary<string, string>()));
        _ = RuntimeDnsConfigurationReader.Read("rules: ['match,Main']", out string? fallback);
        Assert.Equal("Main", fallback);
    }

    [Fact]
    public void FullTakeoverDoesNotTreatLocalOrCircularRoutesAsExits()
    {
        var policy = ProfileRoutePolicy.Parse("""
            proxy-providers: {p: {type: inline, payload: [{name: Local, type: direct}, {name: Missing, type: http}]}}
            """);
        MihomoProxyGroup cycle = new("Cycle", "URLTest", "COMPATIBLE", ["Local", "Cycle"]);
        MihomoProxyGroup global = new("GLOBAL", "Selector", "DIRECT", ["DIRECT", "REJECT", "Cycle", "Local"]);
        var groups = new Dictionary<string, MihomoProxyGroup> { ["Cycle"] = cycle, ["GLOBAL"] = global };
        Assert.Throws<SubscriptionRouteLossException>(() =>
            policy.InitialSelection(global, Plan("profile-a"), groups, new Dictionary<string, string>()));
    }

    [Fact]
    public async Task ReadGroups_ReturnsDetachedChoicesWithoutSavingOrSelecting()
    {
        List<string> candidates = ["DIRECT", "Proxy B"];
        List<MihomoProxyGroup> groups = [new("GLOBAL", "Selector", "DIRECT", candidates)];
        FakeController controller = new();
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        ProxySelectionService service = new(store, _ => Task.FromResult<IReadOnlyList<MihomoProxyGroup>>(groups), controller.SelectAsync,
            () => new(true, Plan("profile-a"), 1, new string('a', 64)), UncoordinatedProfileCatalogMutationCoordinator.Instance);

        ProxyGroupSnapshot snapshot = Assert.IsType<ProxyGroupSnapshot>(await service.ReadGroupsAsync(CancellationToken.None));
        candidates.Clear();
        groups.Clear();

        Assert.Equal("profile-a", snapshot.ProfileId);
        Assert.Equal(["DIRECT", "Proxy B"], Assert.Single(snapshot.Groups).Candidates);
        Assert.Empty(controller.Writes);
        Assert.Empty(store.Read("profile-a"));
    }

    [Theory]
    [InlineData(false, ClashSharpMode.FullTakeover)]
    [InlineData(true, ClashSharpMode.Disabled)]
    public async Task ReadGroups_UnavailableRuntimeDoesNotContactTheController(bool known, ClashSharpMode mode)
    {
        FakeController controller = new();
        ProxySelectionService service = new(new FailingStore(), controller.ReadAsync, controller.SelectAsync,
            () => new(known, new(mode, false, 10000, "profile-a"), 1, new string('a', 64)),
            UncoordinatedProfileCatalogMutationCoordinator.Instance);

        Assert.Null(await service.ReadGroupsAsync(CancellationToken.None));
        Assert.Equal(0, controller.Reads);
        Assert.Empty(controller.Writes);
    }

    [Fact]
    public async Task ReadGroups_ChangedRuntimeDiscardsTheStaleControllerResponse()
    {
        int observations = 0;
        FakeController controller = new();
        ProxySelectionService service = new(new FailingStore(), controller.ReadAsync, controller.SelectAsync,
            () => new(true, Plan(++observations == 1 ? "profile-a" : "profile-b"), 1, new string('a', 64)),
            UncoordinatedProfileCatalogMutationCoordinator.Instance);

        Assert.Null(await service.ReadGroupsAsync(CancellationToken.None));
        Assert.Equal(1, controller.Reads);
        Assert.Empty(controller.Writes);
    }

    [Theory]
    [InlineData(513, false)]
    [InlineData(512, true)]
    public async Task ReadGroups_OnlyExposesBoundedNamesThatCanBeSelected(int length, bool valid)
    {
        string name = new('x', length);
        ProxySelectionService service = new(new FailingStore(),
            _ => Task.FromResult<IReadOnlyList<MihomoProxyGroup>>([new(name, "Selector", "DIRECT", ["DIRECT"])]),
            (_, _, _) => throw new InvalidOperationException("Read must not select."),
            () => new(true, Plan("profile-a"), 1, new string('a', 64)), UncoordinatedProfileCatalogMutationCoordinator.Instance);

        Assert.Equal(valid, await service.ReadGroupsAsync(CancellationToken.None) is not null);
    }

    /// <summary>Verifies a fresh store and a restarted controller recover choices only for their profile.</summary>
    [Fact]
    public async Task SelectAndRestore_PersistsAcrossInstancesAndSeparatesProfiles()
    {
        FakeController controller = new();
        string path = Path.Combine(_root, "selections.json");
        ProxySelectionStore store = new(path);
        ProxySelectionService service = Create(store, controller);
        await service.SelectAsync("GLOBAL", "Proxy B", CancellationToken.None);
        Assert.Equal("Proxy B", new ProxySelectionStore(path).Read("profile-a")["GLOBAL"]);

        // The other profile can inherit a same-named cache entry from the old owner's core.
        controller.Selection = "Proxy B";
        ProxySelectionService restarted = Create(new ProxySelectionStore(path), controller);
        await restarted.RestoreAsync(Plan("profile-b"), CancellationToken.None);
        Assert.Equal("DIRECT", controller.Selection);
        await restarted.RestoreAsync(Plan("profile-a"), CancellationToken.None);
        Assert.Equal("Proxy B", controller.Selection);
    }

    /// <summary>Verifies a removed subscription candidate is never sent back to the controller.</summary>
    [Fact]
    public async Task Restore_RemovedCandidateKeepsCurrentValidChoice()
    {
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        store.Save("profile-a", "GLOBAL", "Removed node");
        FakeController controller = new();
        await Create(store, controller).RestoreAsync(Plan("profile-a"), CancellationToken.None);
        Assert.Empty(controller.Writes);
        Assert.Equal("DIRECT", controller.Selection);
    }

    /// <summary>Verifies a failed durable write restores the live selection and does not claim success.</summary>
    [Fact]
    public async Task Select_WhenStoreFails_RestoresAndVerifiesPreviousChoice()
    {
        FakeController controller = new();
        ProxySelectionService service = Create(new FailingStore(), controller);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SelectAsync("GLOBAL", "Proxy B", CancellationToken.None));
        Assert.Equal(["Proxy B", "DIRECT"], controller.Writes);
        Assert.Equal("DIRECT", controller.Selection);
    }

    /// <summary>Verifies caller cancellation after dispatch cannot strand an unpersisted selection.</summary>
    [Fact]
    public async Task Select_WhenCancelledAfterDispatch_RestoresWithoutSaving()
    {
        using CancellationTokenSource cancellation = new();
        FakeController controller = new() { AfterSelection = selected => { if (selected == "Proxy B") { cancellation.Cancel(); } } };
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create(store, controller).SelectAsync("GLOBAL", "Proxy B", cancellation.Token));
        Assert.Equal("DIRECT", controller.Selection);
        Assert.Empty(store.Read("profile-a"));
    }

    /// <summary>Verifies stale UI candidates are rejected before either durable or live state changes.</summary>
    [Fact]
    public async Task Select_InvalidCandidateHasNoSideEffects()
    {
        FakeController controller = new();
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(store, controller).SelectAsync("GLOBAL", "Missing node", CancellationToken.None));
        Assert.Empty(controller.Writes);
        Assert.Empty(store.Read("profile-a"));
    }

    /// <summary>Verifies an acknowledgement without the selected runtime value is not persisted.</summary>
    [Fact]
    public async Task Select_ControllerIgnoresChoice_IsRejected()
    {
        FakeController controller = new() { IgnoreSelection = true };
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(store, controller).SelectAsync("GLOBAL", "Proxy B", CancellationToken.None));
        Assert.Empty(store.Read("profile-a"));
    }

    /// <summary>Verifies a stale request cannot select a node in a newly activated profile.</summary>
    [Fact]
    public async Task Select_WhenRuntimeChangesBeforeDispatch_DoesNotMutate()
    {
        int observations = 0;
        FakeController controller = new();
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        ProxySelectionService service = new(store, controller.ReadAsync, controller.SelectAsync,
            () => new(true, Plan(++observations == 1 ? "profile-a" : "profile-b"), 1, new string('a', 64)),
            UncoordinatedProfileCatalogMutationCoordinator.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SelectAsync("GLOBAL", "Proxy B", CancellationToken.None));
        Assert.Empty(controller.Writes);
        Assert.Empty(store.Read("profile-a"));
        Assert.Empty(store.Read("profile-b"));
    }

    /// <summary>Verifies rollback never overwrites a different owner's runtime after dispatch.</summary>
    [Fact]
    public async Task Select_WhenRuntimeChangesAfterDispatch_DoesNotPersistOrRollbackNewOwner()
    {
        bool switched = false;
        FakeController controller = new() { AfterSelection = _ => switched = true };
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        ProxySelectionService service = new(store, controller.ReadAsync, controller.SelectAsync,
            () => new(true, Plan(switched ? "profile-b" : "profile-a"), switched ? 2 : 1, new string('a', 64)),
            UncoordinatedProfileCatalogMutationCoordinator.Instance);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SelectAsync("GLOBAL", "Proxy B", CancellationToken.None));
        Assert.IsType<AggregateException>(error.InnerException);
        Assert.Equal(["Proxy B"], controller.Writes);
        Assert.Empty(store.Read("profile-a"));
        Assert.Empty(store.Read("profile-b"));
    }

    /// <summary>Verifies an unacknowledged restore blocks activation instead of reporting success.</summary>
    [Fact]
    public async Task Restore_WhenControllerIgnoresSavedChoice_Fails()
    {
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        store.Save("profile-a", "GLOBAL", "Proxy B");
        FakeController controller = new() { IgnoreSelection = true };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(store, controller).RestoreAsync(Plan("profile-a"), CancellationToken.None));
        Assert.Equal("DIRECT", controller.Selection);
        Assert.Equal("Proxy B", store.Read("profile-a")["GLOBAL"]);
    }

    /// <summary>Verifies shutdown admission prevents new node mutations.</summary>
    [Fact]
    public async Task Select_WhenAdmissionClosed_DoesNotContactController()
    {
        MutationAdmissionBarrier admission = new();
        FairAsyncMutationGate gate = new();
        await using MutationAdmissionLease closure = await admission.CloseAndDrainAsync(
            MutationAdmissionClosure.Shutdown, CancellationToken.None);
        FakeController controller = new();
        ProxySelectionStore store = new(Path.Combine(_root, "selections.json"));
        ProxySelectionService service = new(store, controller.ReadAsync, controller.SelectAsync,
            () => new(true, Plan("profile-a"), 1, new string('a', 64)),
            new ProfileCatalogMutationCoordinator(admission, gate));

        await Assert.ThrowsAsync<MutationAdmissionRejectedException>(() => service.SelectAsync("GLOBAL", "Proxy B", CancellationToken.None));
        Assert.Empty(controller.Writes);
        Assert.Equal(0, controller.Reads);
    }

    /// <summary>Verifies import/reset replacement is observed without restarting the store.</summary>
    [Fact]
    public void Store_ReadsReplacedDataAndKeepsOtherProfiles()
    {
        string path = Path.Combine(_root, "selections.json");
        ProxySelectionStore store = new(path);
        store.Save("profile-a", "GLOBAL", "Proxy B");
        store.Save("profile-b", "GLOBAL", "DIRECT");
        Assert.Equal("Proxy B", store.Read("profile-a")["GLOBAL"]);
        Assert.Equal("DIRECT", store.Read("profile-b")["GLOBAL"]);
        File.WriteAllText(path, "{\"version\":1,\"profiles\":{}}");
        Assert.Empty(store.Read("profile-a"));
    }

    /// <summary>Verifies corrupt backups are rejected without silently resetting or overwriting saved choices.</summary>
    [Theory]
    [InlineData("{\"version\":2,\"profiles\":{}}")]
    [InlineData("{\"version\":1,\"profiles\":{\"p\":{},\"p\":{}}}")]
    [InlineData("{\"version\":1,\"profiles\":{\"p\":{\"GLOBAL\":\"A\",\"GLOBAL\":\"B\"}}}")]
    [InlineData("{\"version\":1,\"profiles\":{\"p\":{\"GLOBAL\":null}}}")]
    public void Store_InvalidDocumentDoesNotOverwrite(string json)
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, "selections.json");
        File.WriteAllText(path, json);
        ProxySelectionStore store = new(path);
        Assert.Throws<InvalidDataException>(() => store.Save("profile-a", "GLOBAL", "B"));
        Assert.Equal(json, File.ReadAllText(path));
    }

    private static ProxySelectionService Create(IProxySelectionStore store, FakeController controller) =>
        new(store, controller.ReadAsync, controller.SelectAsync,
            () => new(true, Plan("profile-a"), 1, new string('a', 64)),
            UncoordinatedProfileCatalogMutationCoordinator.Instance);

    private static RuntimeConfigurationActivationPlan Plan(string profile) => new(ClashSharpMode.FullTakeover, false, 10000, profile);

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_root)) { Directory.Delete(_root, recursive: true); }
    }

    private sealed class FailingStore : IProxySelectionStore
    {
        public IReadOnlyDictionary<string, string> Read(string profileId) => new Dictionary<string, string>();

        public void Save(string profileId, string groupName, string proxyName) => throw new IOException("Disk unavailable.");
    }

    private sealed class FakeController
    {
        public string Selection { get; set; } = "DIRECT";
        public List<string> Writes { get; } = [];
        public int Reads { get; private set; }
        public bool IgnoreSelection { get; init; }
        public Action<string>? AfterSelection { get; init; }

        public Task<IReadOnlyList<MihomoProxyGroup>> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Reads++;
            return Task.FromResult<IReadOnlyList<MihomoProxyGroup>>(
                [new("GLOBAL", "Selector", Selection, ["DIRECT", "Proxy B"])]);
        }

        public Task SelectAsync(string groupName, string proxyName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal("GLOBAL", groupName);
            Writes.Add(proxyName);
            if (!IgnoreSelection) { Selection = proxyName; }
            AfterSelection?.Invoke(proxyName);
            return Task.CompletedTask;
        }
    }
}
