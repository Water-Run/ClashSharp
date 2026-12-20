using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for full WinINet baseline and ownership semantics.</summary>
public sealed class WindowsProxyServiceTests
{
    [Fact]
    public void ConfirmedExternalRepairAndCompensation_OnlyChangeTheSwitchWithoutClaimingOwnership()
    {
        const string server = "127.0.0.1:18080";
        WindowsProxyRegistrySnapshot initial = Snapshot(true, server, "<local>;corp.example", "https://example.test/proxy.pac");
        FakeWindowsProxyRegistryStore registry = new(initial);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);

        service.DisableProxy();
        Assert.Equal(initial, registry.Current);
        service.SetConfirmedManualProxyEnabled(server, enabled: false);
        Assert.Equal(initial with { ProxyEnable = new(true, 0) }, registry.Current);
        Assert.Null(journal.Read());

        service.SetConfirmedManualProxyEnabled(server, enabled: true);
        Assert.Equal(initial, registry.Current);
        Assert.Null(journal.Read());
        Assert.Equal(2, registry.SwitchWrites);
        Assert.Equal(0, registry.WriteCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmedExternalRepairOrCompensation_RejectsReplacementProxy(bool enabled)
    {
        WindowsProxyRegistrySnapshot initial = Snapshot(!enabled, "127.0.0.1:18081", null, null);
        FakeWindowsProxyRegistryStore registry = new(initial);
        WindowsProxyService service = new(registry, new FakeWindowsProxyMutationJournalStore());
        Assert.Throws<InvalidOperationException>(() =>
            service.SetConfirmedManualProxyEnabled("127.0.0.1:18080", enabled));
        Assert.Equal(initial, registry.Current);
        Assert.Equal(0, registry.SwitchWrites);
    }

    [Fact]
    public void ConfirmedExternalRepair_RefusesAnOwnedProxy()
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(false, null, null, null));
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);
        service.EnableProxy("127.0.0.1:10000");
        Assert.Throws<InvalidOperationException>(() =>
            service.SetConfirmedManualProxyEnabled("127.0.0.1:10000", enabled: false));
        Assert.NotNull(journal.Read());
        Assert.True(service.GetCurrentState().IsEnabled);
        Assert.Equal(0, registry.SwitchWrites);
    }

    /// <summary>
    /// Every loopback form and every dotless local name must match the written exception list under WinINet's own
    /// matching rules, so no client that honors the list sends a local service to the proxy.
    /// </summary>
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.1.2.3")]
    [InlineData("127.255.255.254")]
    [InlineData("localhost")]
    [InlineData("[::1]")]
    [InlineData("intranet")]
    public void EnableProxy_WritesAnExceptionListThatKeepsLocalTrafficOutOfTheProxy(string host)
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(false, null, null, null));
        WindowsProxyService service = new(registry, new FakeWindowsProxyMutationJournalStore());

        service.EnableProxy("127.0.0.1:19090");

        Assert.True(BypassesProxy(registry.Current.ProxyOverride.Value!, host), host);
    }

    /// <summary>Simulates a mode change still in flight when Windows ends the session and the proxy was restored.</summary>
    /// <remarks>The process ends soon; enabling the proxy again would leave WinINet pointing at a core that dies with it.</remarks>
    [Fact]
    public void EnableProxy_AfterTheSessionEndRestore_IsRefusedAndTheRestoredValuesStay()
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(false, null, null, null));
        WindowsProxyService service = new(registry, new FakeWindowsProxyMutationJournalStore());
        service.EnableProxy("127.0.0.1:19090");

        service.RestoreOwnedProxyForEndingSession();

        Assert.False(registry.Current.ProxyEnable.Value == 1);
        Assert.Throws<InvalidOperationException>(() => service.EnableProxy("127.0.0.1:19090"));
        Assert.False(registry.Current.ProxyEnable.Value == 1);
    }

    /// <summary>A routable address must not be swallowed by the loopback entries.</summary>
    [Theory]
    [InlineData("128.0.0.1")]
    [InlineData("192.168.1.10")]
    [InlineData("example.com")]
    [InlineData("12.7.0.1")]
    public void EnableProxy_ExceptionListStillProxiesEverythingThatIsNotLocal(string host)
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(false, null, null, null));
        WindowsProxyService service = new(registry, new FakeWindowsProxyMutationJournalStore());

        service.EnableProxy("127.0.0.1:19090");

        Assert.False(BypassesProxy(registry.Current.ProxyOverride.Value!, host), host);
    }

    /// <summary>
    /// A proxy that an earlier build applied and a crash left behind carries the old exception list; the new build
    /// still recognizes it as its own, so recovery and the startup checks keep working across an upgrade.
    /// </summary>
    [Fact]
    public void MatchesOwnedProxy_RecognizesTheTupleAnEarlierBuildApplied()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(false, null, null, null);
        WindowsProxyRegistrySnapshot applied = Snapshot(true, "127.0.0.1:19090", WindowsProxyService.LegacyBypassList, null);
        WindowsProxyOwnershipObservation legacy = new(applied, new WindowsProxyMutationJournal(
            WindowsProxyMutationJournal.CurrentSchemaVersion, baseline, applied));
        WindowsProxyRegistrySnapshot current = Snapshot(true, "127.0.0.1:19090", WindowsProxyService.BypassList, null);
        WindowsProxyOwnershipObservation modern = new(current, new WindowsProxyMutationJournal(
            WindowsProxyMutationJournal.CurrentSchemaVersion, baseline, current));
        WindowsProxyRegistrySnapshot foreign = Snapshot(true, "127.0.0.1:19090", "localhost;corp.example", null);
        WindowsProxyOwnershipObservation unrelated = new(foreign, new WindowsProxyMutationJournal(
            WindowsProxyMutationJournal.CurrentSchemaVersion, baseline, foreign));

        Assert.True(legacy.MatchesOwnedProxy("127.0.0.1:19090"));
        Assert.True(modern.MatchesOwnedProxy("127.0.0.1:19090"));
        Assert.False(unrelated.MatchesOwnedProxy("127.0.0.1:19090"));
    }

    /// <summary>WinINet matching of one host against an exception list: ';' separates entries, '*' is a wildcard, and
    /// &lt;local&gt; matches names without a dot. This independent oracle does not reuse the production constant.</summary>
    private static bool BypassesProxy(string list, string host)
    {
        foreach (string entry in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (entry == "<local>")
            {
                if (!host.Contains('.', StringComparison.Ordinal) && !host.StartsWith('[')) { return true; }
                continue;
            }

            string pattern = "^" + System.Text.RegularExpressions.Regex.Escape(entry).Replace("\\*", ".*", StringComparison.Ordinal) + "$";
            if (System.Text.RegularExpressions.Regex.IsMatch(host, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            {
                return true;
            }
        }

        return false;
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "corporate.example:8080")]
    public void StartupRecovery_WhenProxyWasReplacedExternally_RetiresJournalAndPreservesTheCompleteExternalTuple(bool enabled, string? server)
    {
        var baseline = Snapshot(false, null, null, null);
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService proxy = new(registry, journal);
        proxy.EnableProxy("127.0.0.1:19090");
        var external = Snapshot(enabled, server, "external-bypass", "https://external.example/proxy.pac");
        registry.Current = external;
        ProxyRecoveryService recovery = new();

        if (recovery.RequiresStartupRecovery(proxy.GetCurrentState(), 19090, proxy.ObserveOwnership().Journal is not null))
        {
            proxy.DisableProxy();
        }

        Assert.Equal(external, registry.Current);
        Assert.Null(journal.Current);
        Assert.True(proxy.ObserveOwnership().HasReleasedOwnership);
    }

    [Fact]
    public void EnableProxy_AfterAnEnabledExternalServerReplacement_RestoresTheNewExternalBaselineOnExit()
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(false, null, null, null));
        WindowsProxyService proxy = new(registry, new FakeWindowsProxyMutationJournalStore());
        proxy.EnableProxy("127.0.0.1:19090");
        var external = Snapshot(true, "corporate.example:8080", "corp-bypass", "https://external.example/proxy.pac");
        registry.Current = external;

        proxy.EnableProxy("127.0.0.1:20000");
        proxy.DisableProxy();

        Assert.Equal(external, registry.Current);
    }

    [Fact]
    public void RestoreOwnedProxy_AfterCrashBeforeTheManualServerWrite_RestoresThePendingEnableSwitch()
    {
        var baseline = Snapshot(false, "corporate.example:8080", "corp-bypass", null);
        var pending = baseline with
        {
            ProxyEnable = new WindowsProxyDwordValue(true, 1),
            ProxyServer = StringValue("127.0.0.1:19090"),
        };
        FakeWindowsProxyRegistryStore registry = new(baseline with { ProxyEnable = pending.ProxyEnable });
        FakeWindowsProxyMutationJournalStore journal = new();
        journal.Write(new(WindowsProxyMutationJournal.CurrentSchemaVersion, baseline, baseline, WindowsProxyMutationPhase.Applying, pending));
        WindowsProxyService proxy = new(registry, journal);

        proxy.RestoreOwnedProxy();

        Assert.Equal(baseline, registry.Current);
        Assert.Null(journal.Current);
    }


    [Theory]
    [InlineData(false, null)]
    [InlineData(false, "corporate:8080")]
    [InlineData(true, "corporate:8080")]
    public void PreviewDisabledState_PredictsOwnedReleaseWithoutChangingOwnership(bool enabled, string? server)
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(enabled, server, "corp", null));
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);
        service.EnableProxy("127.0.0.1:10000");
        WindowsProxyMutationJournal? ownership = journal.Current;
        int writes = registry.WriteCount;

        ClashSharp.Model.WindowsProxyState projected = service.PreviewDisabledState();

        Assert.Equal(enabled, projected.IsEnabled);
        Assert.Equal(server ?? string.Empty, projected.ProxyServer);
        Assert.Same(ownership, journal.Current);
        Assert.Equal(writes, registry.WriteCount);
        service.DisableProxy();
        Assert.Equal(projected, service.GetCurrentState());
    }

    [Theory]
    [InlineData("127.0.0.1:10000", false)]
    [InlineData("external:8080", true)]
    public void PreviewDisabledState_RespectsUnownedProxyAndLegacyEndpoint(string server, bool expectedEnabled)
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(true, server, null, null));
        WindowsProxyService service = new(registry, new FakeWindowsProxyMutationJournalStore(), () => 10000);

        ClashSharp.Model.WindowsProxyState projected = service.PreviewDisabledState();

        Assert.Equal(expectedEnabled, projected.IsEnabled);
        Assert.Equal(0, registry.WriteCount);
        service.DisableProxy();
        Assert.Equal(projected, service.GetCurrentState());
    }

    [Fact]
    public void DisableProxy_AfterOwnedEnable_RestoresCompleteBaseline()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(
            enabled: false,
            server: "corporate.example:8080",
            proxyOverride: "<local>;intranet.example",
            autoConfigUrl: "https://pac.example/proxy.pac");
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);

        service.EnableProxy("127.0.0.1:19090");
        Assert.Equal(WindowsProxyService.BypassList, registry.Current.ProxyOverride.Value);
        Assert.False(registry.Current.AutoConfigUrl.Exists);
        service.DisableProxy();

        Assert.Equal(baseline, registry.Current);
        Assert.Null(journal.Current);
    }

    [Fact]
    public void DisableProxy_WhenTupleChangedExternally_DoesNotOverwriteExternalState()
    {
        FakeWindowsProxyRegistryStore registry = new(Snapshot(false, "old", "<local>", null));
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);
        service.EnableProxy("127.0.0.1:19090");
        WindowsProxyRegistrySnapshot external = registry.Current with
        {
            AutoConfigUrl = StringValue("https://external.example/pac"),
        };
        registry.Current = external;

        service.DisableProxy();

        Assert.Equal(external.AutoConfigUrl, registry.Current.AutoConfigUrl);
        Assert.Equal(0, registry.Current.ProxyEnable.Value);
        Assert.Equal("old", registry.Current.ProxyServer.Value);
        Assert.Equal("<local>", registry.Current.ProxyOverride.Value);
        Assert.Null(journal.Current);
    }

    [Fact]
    public void EnableProxy_WhenRepeated_PreservesOriginalBaseline()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(true, "corporate:8080", "<local>", null);
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);

        service.EnableProxy("127.0.0.1:10000");
        service.EnableProxy("127.0.0.1:20000");
        Assert.Equal(WindowsProxyMutationPhase.Applied, journal.Current?.Phase);
        Assert.Null(journal.Current?.PendingApplied);
        service.DisableProxy();

        Assert.Equal(baseline, registry.Current);
    }

    [Fact]
    public void EnableProxy_WhenRepeatedWriteFailsPartially_RestoresOriginalBaseline()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(false, "corporate:8080", "corp", "https://corp/proxy.pac");
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);
        service.EnableProxy("127.0.0.1:10000");
        registry.FailNextWritePartially = true;

        Assert.Throws<IOException>(() => service.EnableProxy("127.0.0.1:20000"));

        Assert.Equal(baseline, registry.Current);
        Assert.Null(journal.Current);
    }

    [Fact]
    public void DisableProxy_AfterCrashWithRepeatedApplyPending_RestoresOriginalBaseline()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(false, "corporate:8080", "corp", null);
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);
        service.EnableProxy("127.0.0.1:10000");
        journal.ThrowAfterNextWrite = true;

        Assert.Throws<IOException>(() => service.EnableProxy("127.0.0.1:20000"));
        Assert.Equal("127.0.0.1:10000", registry.Current.ProxyServer.Value);
        Assert.Equal(WindowsProxyMutationPhase.Applying, journal.Current?.Phase);
        Assert.Equal("127.0.0.1:10000", journal.Current?.Applied.ProxyServer.Value);
        Assert.Equal("127.0.0.1:20000", journal.Current?.PendingApplied?.ProxyServer.Value);
        WindowsProxyStringValue externalPac = StringValue("https://external.example/proxy.pac");
        registry.Current = registry.Current with { AutoConfigUrl = externalPac };

        new WindowsProxyService(registry, journal).DisableProxy();

        Assert.Equal(baseline.ProxyEnable, registry.Current.ProxyEnable);
        Assert.Equal(baseline.ProxyServer, registry.Current.ProxyServer);
        Assert.Equal(baseline.ProxyOverride, registry.Current.ProxyOverride);
        Assert.Equal(externalPac, registry.Current.AutoConfigUrl);
        Assert.Null(journal.Current);
    }

    [Fact]
    public void EnableProxy_WhenExternalPacChanges_RollsBaselineForwardPerField()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(false, "corporate:8080", "corp", "https://old/pac");
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);
        service.EnableProxy("127.0.0.1:10000");
        WindowsProxyStringValue externalPac = StringValue("https://external/new.pac");
        registry.Current = registry.Current with { AutoConfigUrl = externalPac };

        service.EnableProxy("127.0.0.1:20000");
        service.DisableProxy();

        Assert.Equal(0, registry.Current.ProxyEnable.Value);
        Assert.Equal("corporate:8080", registry.Current.ProxyServer.Value);
        Assert.Equal("corp", registry.Current.ProxyOverride.Value);
        Assert.Equal(externalPac, registry.Current.AutoConfigUrl);
    }

    [Fact]
    public void DisableProxy_WithoutOwnershipJournal_DoesNotMutateWinInet()
    {
        WindowsProxyRegistrySnapshot external = Snapshot(true, "external:3128", "<local>", null);
        FakeWindowsProxyRegistryStore registry = new(external);
        WindowsProxyService service = new(registry, new FakeWindowsProxyMutationJournalStore());

        service.DisableProxy();

        Assert.Equal(external, registry.Current);
        Assert.Equal(0, registry.WriteCount);
    }

    [Fact]
    public void DisableProxy_WithoutJournalButExactLegacyEndpoint_DisablesOnlyLegacyEndpoint()
    {
        WindowsProxyRegistrySnapshot legacy = Snapshot(true, "127.0.0.1:19090", "<local>", null);
        FakeWindowsProxyRegistryStore registry = new(legacy);
        WindowsProxyService service = new(
            registry,
            new FakeWindowsProxyMutationJournalStore(),
            getManagedPort: () => 19090);

        service.DisableProxy();

        Assert.Equal(0, registry.Current.ProxyEnable.Value);
        Assert.Equal(legacy.ProxyServer, registry.Current.ProxyServer);
    }

    [Fact]
    public void DisableProxy_AfterPartialApplyFailure_FailsClosedWithoutOverwritingTuple()
    {
        WindowsProxyRegistrySnapshot baseline = Snapshot(false, "old", "<local>", null);
        FakeWindowsProxyRegistryStore registry = new(baseline) { FailNextWritePartially = true };
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);

        Assert.Throws<IOException>(() => service.EnableProxy("127.0.0.1:19090"));

        Assert.Equal(baseline, registry.Current);
        Assert.Null(journal.Current);
    }

    [Fact]
    public void DisableProxy_RestoresRegistryPresenceAndStringKindsExactly()
    {
        WindowsProxyRegistrySnapshot baseline = new(
            new WindowsProxyDwordValue(false, 0),
            new WindowsProxyStringValue(false, null, WindowsProxyStringKind.None),
            new WindowsProxyStringValue(true, "%USERPROFILE%\\intranet", WindowsProxyStringKind.ExpandString),
            new WindowsProxyStringValue(true, "%CORP_PAC%", WindowsProxyStringKind.ExpandString));
        FakeWindowsProxyRegistryStore registry = new(baseline);
        FakeWindowsProxyMutationJournalStore journal = new();
        WindowsProxyService service = new(registry, journal);

        service.EnableProxy("127.0.0.1:19090");
        service.DisableProxy();

        Assert.Equal(baseline, registry.Current);
    }

    private static WindowsProxyRegistrySnapshot Snapshot(
        bool enabled,
        string? server,
        string? proxyOverride,
        string? autoConfigUrl)
    {
        return new WindowsProxyRegistrySnapshot(
            new WindowsProxyDwordValue(true, enabled ? 1 : 0),
            StringValue(server),
            StringValue(proxyOverride),
            StringValue(autoConfigUrl));
    }

    private static WindowsProxyStringValue StringValue(string? value)
    {
        return value is null
            ? new WindowsProxyStringValue(false, null, WindowsProxyStringKind.None)
            : new WindowsProxyStringValue(true, value, WindowsProxyStringKind.String);
    }

    private sealed class FakeWindowsProxyRegistryStore(WindowsProxyRegistrySnapshot initial) : IWindowsProxyRegistryStore
    {
        public WindowsProxyRegistrySnapshot Current { get; set; } = initial;

        public bool FailNextWritePartially { get; set; }

        public int WriteCount { get; private set; }

        public int SwitchWrites { get; private set; }

        public void SetManualProxyEnabled(string expectedServer, bool enabled)
        {
            Assert.Equal(expectedServer, Current.ProxyServer.Value);
            SwitchWrites++;
            Current = Current with { ProxyEnable = new(true, enabled ? 1 : 0) };
        }

        public WindowsProxyRegistrySnapshot Read()
        {
            return Current;
        }

        public void Write(WindowsProxyRegistrySnapshot snapshot)
        {
            WriteCount++;
            if (FailNextWritePartially)
            {
                FailNextWritePartially = false;
                Current = Current with
                {
                    ProxyEnable = snapshot.ProxyEnable,
                    ProxyServer = snapshot.ProxyServer,
                };
                throw new IOException("simulated registry write failure");
            }

            Current = snapshot;
        }
    }

    private sealed class FakeWindowsProxyMutationJournalStore : IWindowsProxyMutationJournalStore
    {
        public WindowsProxyMutationJournal? Current { get; private set; }

        public bool ThrowAfterNextWrite { get; set; }

        public WindowsProxyMutationJournal? Read()
        {
            return Current;
        }

        public void Write(WindowsProxyMutationJournal journal)
        {
            Current = journal;
            if (ThrowAfterNextWrite)
            {
                ThrowAfterNextWrite = false;
                throw new IOException("simulated process crash after durable journal write");
            }
        }

        public void Clear()
        {
            Current = null;
        }
    }
}
