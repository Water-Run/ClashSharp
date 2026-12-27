using ClashSharp.ApplicationModel.Network;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for Windows network diagnostics.</summary>
public sealed class WindowsNetworkDiagnosticServiceTests
{
    [Fact]
    public async Task Repair_PreservesCompanyExclusionsAndResolvesAmbiguousWslDirectionsUntilReset()
    {
        const string original = "ROOT/p:HTTP_PROXY/p:HTTPS_PROXY/w:HTTP_PROXY/u:OTHER/l:ALL_PROXY";
        const string repaired = "ROOT/p:OTHER/l:HTTP_PROXY/u:HTTPS_PROXY/u:ALL_PROXY/u:NO_PROXY/u";
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["WSLENV"] = original;
        environment.Variables["NO_PROXY"] = "internal.invalid,LOCALHOST,%SUFFIX%";
        environment.Expandable.Add("NO_PROXY");
        WindowsNetworkDiagnosticService service = CreateService(environment);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            Assert.True((await service.ApplyAsync(WindowsDiagnosticTarget.Wsl, default)).IsHealthy);
            Assert.Equal(repaired, environment.Variables["WSLENV"]);
            Assert.Equal("internal.invalid,LOCALHOST,%SUFFIX%,127.0.0.1,::1", environment.Variables["NO_PROXY"]);
            Assert.Contains("NO_PROXY", environment.Expandable);
        }

        environment.Variables["WSLENV"] += ":HTTP_PROXY/w";
        Assert.False((await service.DiagnoseAsync(WindowsDiagnosticTarget.Wsl, default)).IsHealthy);
        environment.Variables["WSLENV"] = repaired;
        await service.ResetAsync(WindowsDiagnosticTarget.Wsl, default);
        Assert.Equal(original, environment.Variables["WSLENV"]);
        Assert.Equal("internal.invalid,LOCALHOST,%SUFFIX%", environment.Variables["NO_PROXY"]);
    }

    [Fact]
    public async Task WildcardExclusion_IsRetainedWithoutReportingAnEffectiveProxy()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["NO_PROXY"] = "*";
        WindowsNetworkDiagnosticService service = CreateService(environment);
        Assert.False((await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, default)).IsHealthy);
        Assert.Equal("*,localhost,127.0.0.1,::1", environment.Variables["NO_PROXY"]);
        await service.ResetAsync(WindowsDiagnosticTarget.Terminal, default);
        Assert.Equal("*", environment.Variables["NO_PROXY"]);
    }

    [Fact]
    public async Task SharedRepair_RestoresLiteralTemplatesAndTypesAcrossRestart_WithoutReclaimingRetypedValues()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["HTTP_PROXY"] = "http://%COMPUTERNAME%:1188";
        environment.Variables["ALL_PROXY"] = string.Empty;
        environment.Variables["WSLENV"] = "KEEP/p:%EXTRA%";
        environment.Expandable.UnionWith(["HTTP_PROXY", "WSLENV"]);
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(environment, journal);
        await service.ApplyAsync(WindowsDiagnosticTarget.Wsl, default);
        await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, default);
        Assert.DoesNotContain("HTTP_PROXY", environment.Expandable);
        Assert.Contains("WSLENV", environment.Expandable);
        // This third-party edit only changed the registry type, not the endpoint text.
        environment.Expandable.Add("HTTPS_PROXY");
        await CreateService(environment, journal).ResetAsync(WindowsDiagnosticTarget.Wsl, default);
        Assert.Equal("KEEP/p:%EXTRA%", environment.Variables["WSLENV"]);
        await CreateService(environment, journal).ResetAsync(WindowsDiagnosticTarget.Terminal, default);
        Assert.Equal("http://%COMPUTERNAME%:1188", environment.Variables["HTTP_PROXY"]);
        Assert.Equal("http://127.0.0.1:19090", environment.Variables["HTTPS_PROXY"]);
        Assert.Equal(string.Empty, environment.Variables["ALL_PROXY"]);
        Assert.True(environment.Expandable.SetEquals(["HTTP_PROXY", "HTTPS_PROXY", "WSLENV"]));
        Assert.True(journal.State.IsEmpty);
    }

    [Fact]
    public async Task IgnoredSecondPortWrite_PreservesThePendingRecordAndCanRestoreTheOriginalProxy()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["HTTP_PROXY"] = "http://before.invalid:1188";
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        FakeWindowsDiagnosticSettings settings = new() { MixedPort = 19090 };
        WindowsNetworkDiagnosticService service = CreateService(environment, journal, settings: settings);
        await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, default);
        settings.MixedPort++;
        environment.IgnoreWrites = true;
        await Assert.ThrowsAsync<IOException>(() => service.ApplyAsync(WindowsDiagnosticTarget.Terminal, default));
        Assert.Equal(WindowsDiagnosticMutationPhase.Applying, journal.State.EnvironmentVariables["HTTP_PROXY"].Phase);
        environment.IgnoreWrites = false;
        await CreateService(environment, journal).ResetAsync(WindowsDiagnosticTarget.Terminal, default);
        Assert.Equal("http://before.invalid:1188", Assert.Single(environment.Variables).Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TextOnlyJournals_KeepTheirBaselineAndUpgradeOnNextSave(int version)
    {
        string path = Path.Combine(Path.GetTempPath(), $"windows-diagnostic-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, $$$"""
                {"SchemaVersion":{{{version}}},"EnvironmentVariables":{"HTTP_PROXY":{"BaselineExists":true,
                "BaselineValue":"prior","AppliedValue":"applied","Owners":1}},"MicrosoftStore":null}
                """);
            WindowsDiagnosticMutationJournalFileStore store = new(path);
            WindowsDiagnosticMutationJournal journal = store.Read();
            Assert.Equal(WindowsDiagnosticMutationJournal.CurrentSchemaVersion, journal.SchemaVersion);
            Assert.False(journal.EnvironmentVariables["HTTP_PROXY"].BaselineExpandable);
            store.Write(journal);
            Assert.Equal("prior", store.Read().EnvironmentVariables["HTTP_PROXY"].BaselineValue);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("PATH")]
    [InlineData("WSLENV")]
    public void JournalRejectsNonProxyAndTerminalOwnedWslVariables(string name)
    {
        WindowsDiagnosticMutationJournal journal = WindowsDiagnosticMutationJournal.Empty();
        journal.EnvironmentVariables[name] = new(false, null, "value", WindowsDiagnosticMutationOwner.Terminal);
        Assert.Throws<InvalidDataException>(journal.Validate);
    }

    /// <summary>Verifies terminal diagnosis reads injected environment variables and localized text.</summary>
    [Fact]
    public async Task DiagnoseAsync_WhenTerminalProxyEnvironmentMatchesConfiguredPort_ReturnsReady()
    {
        FakeWindowsDiagnosticEnvironment environment = new()
        {
            Variables =
            {
                ["HTTP_PROXY"] = "http://127.0.0.1:19090",
                ["HTTPS_PROXY"] = "http://127.0.0.1:19090",
                ["ALL_PROXY"] = "http://127.0.0.1:19090",
                ["NO_PROXY"] = "localhost,127.0.0.1,::1",
            },
        };
        WindowsNetworkDiagnosticService service = CreateService(environment);

        WindowsDiagnosticResult result = await service.DiagnoseAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.Equal(WindowsDiagnosticTarget.Terminal, result.Target);
        Assert.Equal("terminal target", result.DisplayName);
        Assert.True(result.IsHealthy);
        Assert.Equal("terminal ready", result.Message);
        Assert.Equal("WindowsDiagnostic.Terminal.Ready", result.MessageResourceKey);
        Assert.Contains("HTTP_PROXY=set", result.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TerminalDiagnostic_DoesNotLogProxyCredentialsOrBypassDomains()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["HTTP_PROXY"] = "https://user:secret@host.invalid:1234";
        environment.Variables["NO_PROXY"] = "private.invalid";
        WindowsDiagnosticResult result = await CreateService(environment)
            .DiagnoseAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);
        Assert.Equal("HTTP_PROXY=set; HTTPS_PROXY=unset; ALL_PROXY=unset; NO_PROXY=set", result.Detail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisabledWsl_DoesNotOverwriteExistingProxyEvenWhenDistroMetadataRemains(bool versionOne)
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["HTTP_PROXY"] = "http://existing.invalid";
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        FakeWindowsDiagnosticProcessRunner runner = new() { WslUnavailable = true };
        WindowsNetworkDiagnosticService service = CreateService(environment, journal, runner,
            new FakeWindowsDiagnosticSettings { MixedPort = 19090, IsDefaultWslVersionOne = versionOne });

        WindowsDiagnosticResult result = await service.ApplyAsync(WindowsDiagnosticTarget.Wsl, CancellationToken.None);

        Assert.Equal("WindowsDiagnostic.Wsl.Unavailable", result.MessageResourceKey);
        Assert.False(result.IsHealthy);
        Assert.Equal(0, environment.SetCallCount);
        Assert.Equal("http://existing.invalid", environment.Variables["HTTP_PROXY"]);
        Assert.True(journal.State.IsEmpty);
    }

    [Theory]
    [InlineData("MIRRORED\r\n", true)]
    [InlineData("\uFEFFm\0i\0r\0r\0o\0r\0e\0d\0", true)]
    [InlineData("nat", false)]
    [InlineData("virtioproxy", false)]
    [InlineData("mirrored\nunknown", false)]
    public async Task WslBridge_OnlyWritesForSupportedNetworkingAndRestoresUnrelatedTokens(string mode, bool supported)
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        environment.Variables["WSLENV"] = "ROOT/p:DATA/l";
        FakeWindowsDiagnosticProcessRunner runner = new() { WslNetworkMode = mode };
        WindowsNetworkDiagnosticService service = CreateService(environment, processRunner: runner);

        WindowsDiagnosticResult result = await service.ApplyAsync(WindowsDiagnosticTarget.Wsl, CancellationToken.None);

        Assert.Equal(supported, result.IsHealthy);
        if (supported)
        {
            Assert.Equal("ROOT/p:DATA/l:HTTP_PROXY/u:HTTPS_PROXY/u:ALL_PROXY/u:NO_PROXY/u", environment.Variables["WSLENV"]);
            await service.ResetAsync(WindowsDiagnosticTarget.Wsl, CancellationToken.None);
        }
        else { Assert.Equal(0, environment.SetCallCount); }
        Assert.Equal("ROOT/p:DATA/l", Assert.Single(environment.Variables).Value);
    }

    [Fact]
    public async Task UnregisteredStore_NeverAddsAnExemptionAndDoesNotClaimAnExistingOne()
    {
        FakeWindowsDiagnosticProcessRunner runner = new() { StoreExemptionPresent = true };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(new(), journal, runner, new() { StoreInstalled = false });
        foreach (WindowsDiagnosticResult result in new[]
        {
            await service.DiagnoseAsync(WindowsDiagnosticTarget.MicrosoftStore, default),
            await service.ApplyAsync(WindowsDiagnosticTarget.MicrosoftStore, default),
            await service.ResetAsync(WindowsDiagnosticTarget.MicrosoftStore, default),
        })
        {
            Assert.False(result.IsHealthy);
            Assert.Equal("WindowsDiagnostic.MicrosoftStore.Unavailable", result.MessageResourceKey);
        }
        Assert.Equal(0, runner.AddCalls + runner.DeleteCalls);
        Assert.True(journal.State.IsEmpty);
    }

    [Theory]
    [InlineData("Name: Microsoft.WindowsStore_8wekyb3d8bbwe\r\n", true)]
    [InlineData("名称：microsoft.windowsstore_8wekyb3d8bbwe", true)]
    [InlineData("Other.Microsoft.WindowsStore_8wekyb3d8bbwe", false)]
    [InlineData("Microsoft.WindowsStore_8wekyb3d8bbwe_test", false)]
    public async Task StoreLookup_MatchesOnlyTheCompleteFamilyAndOmitsOtherExemptions(string text, bool expected)
    {
        FakeWindowsDiagnosticProcessRunner runner = new() { StoreOutput = text + "\nOther.Private_123" };
        WindowsDiagnosticResult result = await CreateService(new(), processRunner: runner)
            .DiagnoseAsync(WindowsDiagnosticTarget.MicrosoftStore, default);
        Assert.Equal(expected, result.IsHealthy);
        Assert.DoesNotContain("Private", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StoreApply_AnIgnoredAddCannotFinalizeAnUnverifiedExemption()
    {
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        FakeWindowsDiagnosticProcessRunner runner = new() { StoreOutput = string.Empty };
        WindowsNetworkDiagnosticService service = CreateService(new(), journal, runner);
        await Assert.ThrowsAsync<IOException>(() => service.ApplyAsync(WindowsDiagnosticTarget.MicrosoftStore, default));
        Assert.Equal(WindowsDiagnosticMutationPhase.Applying, journal.State.MicrosoftStore!.Phase);
        await service.ResetAsync(WindowsDiagnosticTarget.MicrosoftStore, default);
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies applying terminal repair writes proxy environment variables through the injected environment.</summary>
    [Fact]
    public async Task ApplyAsync_WhenTerminalTarget_SetsProxyEnvironmentVariablesAndReturnsReady()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        WindowsNetworkDiagnosticService service = CreateService(environment);

        WindowsDiagnosticResult result = await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.True(result.IsHealthy);
        Assert.Equal("terminal ready", result.Message);
        Assert.Equal("http://127.0.0.1:19090", environment.Variables["HTTP_PROXY"]);
        Assert.Equal("http://127.0.0.1:19090", environment.Variables["HTTPS_PROXY"]);
        Assert.Equal("http://127.0.0.1:19090", environment.Variables["ALL_PROXY"]);
        Assert.Equal("localhost,127.0.0.1,::1", environment.Variables["NO_PROXY"]);
    }

    /// <summary>Verifies a completed apply finalizes every pending environment mutation.</summary>
    [Fact]
    public async Task ApplyAsync_WhenEnvironmentWritesComplete_FinalizesJournal()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        FakeWindowsDiagnosticMutationJournalStore journal = new();

        await CreateService(environment, journal).ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.All(journal.State.EnvironmentVariables.Values, mutation =>
        {
            Assert.Equal(WindowsDiagnosticMutationPhase.Applied, mutation.Phase);
            Assert.Null(mutation.PendingAppliedValue);
            Assert.NotNull(mutation.AppliedValue);
        });
    }

    /// <summary>Verifies reset restores the exact durable environment baseline rather than clearing user values.</summary>
    [Fact]
    public async Task ResetAsync_AfterTerminalApply_RestoresExactBaselineAcrossServiceInstances()
    {
        FakeWindowsDiagnosticEnvironment environment = new()
        {
            Variables =
            {
                ["HTTP_PROXY"] = "http://corporate.example:8080",
                ["ALL_PROXY"] = "socks5://corporate.example:1080",
                ["NO_PROXY"] = "intranet.example",
            },
        };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        await CreateService(environment, journal).ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        await CreateService(environment, journal).ResetAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.Equal("http://corporate.example:8080", environment.Variables["HTTP_PROXY"]);
        Assert.False(environment.Variables.ContainsKey("HTTPS_PROXY"));
        Assert.Equal("socks5://corporate.example:1080", environment.Variables["ALL_PROXY"]);
        Assert.Equal("intranet.example", environment.Variables["NO_PROXY"]);
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies reset does not overwrite a value changed by another owner after Clash# apply.</summary>
    [Fact]
    public async Task ResetAsync_WhenEnvironmentChangedExternally_PreservesExternalValue()
    {
        FakeWindowsDiagnosticEnvironment environment = new();
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(environment, journal);
        await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);
        environment.Variables["HTTP_PROXY"] = "http://external.example:3128";

        await service.ResetAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.Equal("http://external.example:3128", environment.Variables["HTTP_PROXY"]);
        Assert.False(environment.Variables.ContainsKey("HTTPS_PROXY"));
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies a partially failed apply restores only fields that still equal the planned Clash# values.</summary>
    [Fact]
    public async Task ResetAsync_AfterPartialEnvironmentApplyFailure_RestoresOnlyOwnedAppliedFields()
    {
        FakeWindowsDiagnosticEnvironment environment = new()
        {
            Variables = { ["HTTP_PROXY"] = "http://baseline.example:8080" },
            FailOnSetCall = 2,
        };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(environment, journal);
        Assert.Throws<IOException>(() =>
            service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None).GetAwaiter().GetResult());
        environment.FailOnSetCall = null;

        await service.ResetAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.Equal("http://baseline.example:8080", environment.Variables["HTTP_PROXY"]);
        Assert.False(environment.Variables.ContainsKey("HTTPS_PROXY"));
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies a failed second apply recognizes both old-port and new-port fields as owned.</summary>
    [Fact]
    public async Task ResetAsync_AfterRepeatedApplyPartiallyWritesNewPort_RestoresOriginalBaseline()
    {
        FakeWindowsDiagnosticEnvironment environment = new()
        {
            Variables =
            {
                ["HTTP_PROXY"] = "http://corporate.example:8080",
                ["ALL_PROXY"] = "socks5://corporate.example:1080",
                ["NO_PROXY"] = "intranet.example",
            },
        };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        FakeWindowsDiagnosticSettings settings = new() { MixedPort = 19090 };
        WindowsNetworkDiagnosticService service = CreateService(environment, journal, settings: settings);
        await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);
        settings.MixedPort = 20000;
        environment.FailOnSetCall = environment.SetCallCount + 2;

        await Assert.ThrowsAsync<IOException>(() =>
            service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None));
        environment.FailOnSetCall = null;
        await CreateService(environment, journal, settings: settings)
            .ResetAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.Equal("http://corporate.example:8080", environment.Variables["HTTP_PROXY"]);
        Assert.False(environment.Variables.ContainsKey("HTTPS_PROXY"));
        Assert.Equal("socks5://corporate.example:1080", environment.Variables["ALL_PROXY"]);
        Assert.Equal("intranet.example", environment.Variables["NO_PROXY"]);
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies recovery after a crash immediately after the second pending journal write.</summary>
    [Fact]
    public async Task ResetAsync_AfterCrashWithRepeatedApplyPending_RestoresOriginalBaseline()
    {
        FakeWindowsDiagnosticEnvironment environment = new()
        {
            Variables = { ["HTTP_PROXY"] = "http://corporate.example:8080" },
        };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        FakeWindowsDiagnosticSettings settings = new() { MixedPort = 19090 };
        WindowsNetworkDiagnosticService service = CreateService(environment, journal, settings: settings);
        await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);
        settings.MixedPort = 20000;
        journal.ThrowAfterNextWrite = true;

        await Assert.ThrowsAsync<IOException>(() =>
            service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None));
        Assert.All(journal.State.EnvironmentVariables.Values, mutation =>
        {
            Assert.Equal(WindowsDiagnosticMutationPhase.Applying, mutation.Phase);
        });
        Assert.Equal("http://127.0.0.1:20000", journal.State.EnvironmentVariables["HTTP_PROXY"].PendingAppliedValue);
        Assert.Equal("http://127.0.0.1:20000", journal.State.EnvironmentVariables["HTTPS_PROXY"].PendingAppliedValue);
        Assert.Equal("http://127.0.0.1:20000", journal.State.EnvironmentVariables["ALL_PROXY"].PendingAppliedValue);
        Assert.Equal("localhost,127.0.0.1,::1", journal.State.EnvironmentVariables["NO_PROXY"].PendingAppliedValue);
        environment.Variables["ALL_PROXY"] = "socks5://external.example:1080";

        await CreateService(environment, journal, settings: settings)
            .ResetAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.Equal("http://corporate.example:8080", environment.Variables["HTTP_PROXY"]);
        Assert.False(environment.Variables.ContainsKey("HTTPS_PROXY"));
        Assert.Equal("socks5://external.example:1080", environment.Variables["ALL_PROXY"]);
        Assert.False(environment.Variables.ContainsKey("NO_PROXY"));
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies shared environment values remain applied until their final diagnostic owner resets them.</summary>
    [Fact]
    public async Task ResetAsync_WithWslAndTerminalOwners_RestoresOnlyAfterFinalOwnerReleases()
    {
        FakeWindowsDiagnosticEnvironment environment = new()
        {
            Variables = { ["WSLENV"] = "USERPROFILE/up" },
        };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(environment, journal);
        await service.ApplyAsync(WindowsDiagnosticTarget.Wsl, CancellationToken.None);
        await service.ApplyAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        await service.ResetAsync(WindowsDiagnosticTarget.Wsl, CancellationToken.None);

        Assert.Equal("http://127.0.0.1:19090", environment.Variables["HTTP_PROXY"]);
        Assert.Equal("USERPROFILE/up", environment.Variables["WSLENV"]);

        await service.ResetAsync(WindowsDiagnosticTarget.Terminal, CancellationToken.None);

        Assert.False(environment.Variables.ContainsKey("HTTP_PROXY"));
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies a preexisting Store exemption is never removed by reset.</summary>
    [Fact]
    public async Task ResetAsync_WhenStoreExemptionPreexists_PreservesExemption()
    {
        FakeWindowsDiagnosticProcessRunner processRunner = new() { StoreExemptionPresent = true };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(new FakeWindowsDiagnosticEnvironment(), journal, processRunner);

        await service.ApplyAsync(WindowsDiagnosticTarget.MicrosoftStore, CancellationToken.None);
        await service.ResetAsync(WindowsDiagnosticTarget.MicrosoftStore, CancellationToken.None);

        Assert.True(processRunner.StoreExemptionPresent);
        Assert.Equal(0, processRunner.AddCalls);
        Assert.Equal(0, processRunner.DeleteCalls);
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies an exemption created by Clash# is removed when it remains Clash#-owned.</summary>
    [Fact]
    public async Task ResetAsync_WhenStoreExemptionWasAdded_RestoresAbsentBaseline()
    {
        FakeWindowsDiagnosticProcessRunner processRunner = new();
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(new FakeWindowsDiagnosticEnvironment(), journal, processRunner);

        await service.ApplyAsync(WindowsDiagnosticTarget.MicrosoftStore, CancellationToken.None);
        await service.ResetAsync(WindowsDiagnosticTarget.MicrosoftStore, CancellationToken.None);

        Assert.False(processRunner.StoreExemptionPresent);
        Assert.Equal(1, processRunner.AddCalls);
        Assert.Equal(1, processRunner.DeleteCalls);
        Assert.True(journal.State.IsEmpty);
    }

    /// <summary>Verifies a failed Store apply leaves a pending journal that reset can safely release.</summary>
    [Fact]
    public async Task ResetAsync_AfterStoreApplyFails_RecoversPendingJournal()
    {
        FakeWindowsDiagnosticProcessRunner processRunner = new() { FailNextAdd = true };
        FakeWindowsDiagnosticMutationJournalStore journal = new();
        WindowsNetworkDiagnosticService service = CreateService(new FakeWindowsDiagnosticEnvironment(), journal, processRunner);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApplyAsync(WindowsDiagnosticTarget.MicrosoftStore, CancellationToken.None));
        Assert.Equal(WindowsDiagnosticMutationPhase.Applying, journal.State.MicrosoftStore?.Phase);
        Assert.True(journal.State.MicrosoftStore?.PendingAppliedPresent is true);

        await service.ResetAsync(WindowsDiagnosticTarget.MicrosoftStore, CancellationToken.None);

        Assert.False(processRunner.StoreExemptionPresent);
        Assert.True(journal.State.IsEmpty);
    }

    [Theory]
    [InlineData(WindowsDiagnosticTarget.Wsl)]
    [InlineData(WindowsDiagnosticTarget.Terminal)]
    [InlineData(WindowsDiagnosticTarget.MicrosoftStore)]
    public async Task DiagnosticOnlyEditionNeverWritesOrRemovesPersistentNetworkChanges(WindowsDiagnosticTarget target)
    {
        var environment = new FakeWindowsDiagnosticEnvironment();
        environment.Variables["HTTP_PROXY"] = "http://example.invalid:9876";
        var journal = new FakeWindowsDiagnosticMutationJournalStore();
        var runner = new FakeWindowsDiagnosticProcessRunner();
        var service = new WindowsNetworkDiagnosticService(new FakeWindowsDiagnosticSettings { MixedPort = 19090 },
            environment, runner, journal, static key => key, allowPersistentRepairs: false);

        Assert.Equal(target, (await service.DiagnoseAsync(target, default)).Target);
        Assert.Equal("Settings.WindowsNative.StoreDescription", (await service.ApplyAsync(target, default)).MessageResourceKey);
        Assert.Equal("Settings.WindowsNative.StoreDescription", (await service.ResetAsync(target, default)).MessageResourceKey);
        Assert.Equal("http://example.invalid:9876", Assert.Single(environment.Variables).Value);
        Assert.Equal(0, runner.AddCalls);
        Assert.Equal(0, runner.DeleteCalls);
        Assert.True(journal.State.IsEmpty);
    }

    private static WindowsNetworkDiagnosticService CreateService(
        FakeWindowsDiagnosticEnvironment environment,
        FakeWindowsDiagnosticMutationJournalStore? journal = null,
        FakeWindowsDiagnosticProcessRunner? processRunner = null,
        FakeWindowsDiagnosticSettings? settings = null)
    {
        return new WindowsNetworkDiagnosticService(
            settings ?? new FakeWindowsDiagnosticSettings { MixedPort = 19090 },
            environment,
            processRunner ?? new FakeWindowsDiagnosticProcessRunner(),
            journal ?? new FakeWindowsDiagnosticMutationJournalStore(),
            key => key switch
            {
                "WindowsDiagnostic.Target.Terminal" => "terminal target",
                "WindowsDiagnostic.Terminal.Ready" => "terminal ready",
                "WindowsDiagnostic.Terminal.ProxyEnvironmentMissing" => "terminal missing",
                _ => key,
            });
    }

    private sealed class FakeWindowsDiagnosticMutationJournalStore : IWindowsDiagnosticMutationJournalStore
    {
        public WindowsDiagnosticMutationJournal State { get; private set; } = WindowsDiagnosticMutationJournal.Empty();

        public bool ThrowAfterNextWrite { get; set; }

        public WindowsDiagnosticMutationJournal Read()
        {
            return Clone(State);
        }

        public void Write(WindowsDiagnosticMutationJournal journal)
        {
            State = Clone(journal);
            if (ThrowAfterNextWrite)
            {
                ThrowAfterNextWrite = false;
                throw new IOException("simulated process crash after durable journal write");
            }
        }

        private static WindowsDiagnosticMutationJournal Clone(WindowsDiagnosticMutationJournal journal)
        {
            return journal with
            {
                EnvironmentVariables = new Dictionary<string, WindowsDiagnosticEnvironmentMutation>(
                    journal.EnvironmentVariables,
                    StringComparer.OrdinalIgnoreCase),
            };
        }
    }

    private sealed class FakeWindowsDiagnosticSettings : IWindowsDiagnosticSettings
    {
        public bool StoreInstalled { get; set; } = true;
        public bool IsPackageRegistered(string packageFamilyName) =>
            StoreInstalled && packageFamilyName == "Microsoft.WindowsStore_8wekyb3d8bbwe";
        public int MixedPort { get; set; }
        public NetworkStateSnapshot? Network { get; set; }
        public bool IsDefaultWslVersionOne { get; set; }
        public Task<NetworkStateSnapshot> ReadNetworkAsync(CancellationToken cancellationToken) => Task.FromResult(Network
            ?? new(ClashSharpMode.Standby, true, false, false, MixedPort, "observed"));
    }

    private sealed class FakeWindowsDiagnosticEnvironment : IWindowsDiagnosticEnvironment
    {
        private int _setCallCount;

        public Dictionary<string, string?> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int? FailOnSetCall { get; set; }

        public int SetCallCount => _setCallCount;

        public HashSet<string> Expandable { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool IgnoreWrites { get; set; }
        public WindowsDiagnosticEnvironmentValue GetUserEnvironmentVariable(string name) =>
            new(Variables.GetValueOrDefault(name), Expandable.Contains(name));

        public void SetUserEnvironmentVariable(string name, WindowsDiagnosticEnvironmentValue setting)
        {
            if (IgnoreWrites) { return; }
            _setCallCount++;
            if (_setCallCount == FailOnSetCall)
            {
                throw new IOException("simulated environment write failure");
            }

            if (setting.Expandable) { Expandable.Add(name); } else { Expandable.Remove(name); }
            if (setting.Text is null)
            {
                Variables.Remove(name);
                return;
            }

            Variables[name] = setting.Text;
        }
    }

    private sealed class FakeWindowsDiagnosticProcessRunner : IWindowsDiagnosticProcessRunner
    {
        public bool WslUnavailable { get; init; }
        public string? StoreOutput { get; init; }
        public string WslNetworkMode { get; set; } = "mirrored";
        public bool StoreExemptionPresent { get; set; }

        public int AddCalls { get; private set; }

        public int DeleteCalls { get; private set; }

        public bool FailNextAdd { get; set; }

        public Task<WindowsDiagnosticProcessResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(fileName, "CheckNetIsolation.exe"))
            {
                if (arguments.Contains("-a", StringComparer.Ordinal))
                {
                    AddCalls++;
                    if (FailNextAdd)
                    {
                        FailNextAdd = false;
                        return Task.FromResult(new WindowsDiagnosticProcessResult(1, string.Empty, "simulated add failure"));
                    }

                    StoreExemptionPresent = true;
                }
                else if (arguments.Contains("-d", StringComparer.Ordinal))
                {
                    DeleteCalls++;
                    StoreExemptionPresent = false;
                }

                string output = StoreExemptionPresent
                    ? "Microsoft.WindowsStore_8wekyb3d8bbwe"
                    : string.Empty;
                return Task.FromResult(new WindowsDiagnosticProcessResult(0, StoreOutput ?? output, string.Empty));
            }

            if (WslUnavailable && arguments.Contains("--status"))
            {
                return Task.FromResult(new WindowsDiagnosticProcessResult(-1, string.Empty, "Wsl/ERROR_SERVICE_DISABLED"));
            }
            return Task.FromResult(new WindowsDiagnosticProcessResult(0, arguments.Contains("--networking-mode", StringComparer.Ordinal) ? WslNetworkMode : string.Empty, string.Empty));
        }
    }
}
