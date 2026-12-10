using System.Xml.Linq;

namespace ClashSharp.Tests.Architecture;

/// <summary>
/// Guards the generation-backed production authority and the boundaries of legacy recovery.
/// </summary>
public sealed class SettingsAuthorityArchitectureTests
{
    [Fact]
    public void SettingsPage_RuntimeChoicesStayStagedAndFeedbackCloseUsesOnlyTransientState()
    {
        XDocument page = XDocument.Parse(ReadApplicationSource("View/Settings.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement feedback = Assert.Single(page.Descendants(),
            element => (string?)element.Attribute(xaml + "Name") == "McpFeedbackBar");
        Assert.Equal(page.Root!.Name.Namespace + "InfoBar", feedback.Name);
        XAttribute closeBinding = Assert.Single(feedback.Attributes(),
            attribute => attribute.Value.Contains("Mode=TwoWay", StringComparison.Ordinal));
        Assert.Equal("IsOpen", closeBinding.Name.LocalName);
        Assert.Equal("{Binding IsMessageOpen, Mode=TwoWay}", closeBinding.Value);
        string[] actual = page.Descendants()
            .Where(element => element != feedback)
            .Where(element => element.Attributes().Any(attribute => attribute.Value.Contains("Mode=TwoWay", StringComparison.Ordinal)))
            .Select(element => (string)element.Attribute(xaml + "Name")!)
            .Order(StringComparer.Ordinal).ToArray();
        string[] expected = ["LaunchAtStartupToggle", "TransparentProxyToggle", "MixedPortBox", "ConnectionSamplingToggle", "ConnectionSamplingIntervalBox",
            "McpEnabledToggle", "McpPortBox", "McpScopeCheckBox"];
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual);
    }

    private static readonly string ApplicationRoot = Path.Combine(
        FindRepositoryRoot(),
        "ClashSharp",
        "ClashSharp");

    /// <summary>
    /// Keeps physical settings persistence in the scoped factory and exclusive candidate preparation.
    /// Runtime ownership and the rejection of legacy writers are also exercised against the compiled host.
    /// </summary>
    [Fact]
    public void ProductionSettingsPersistence_IsConfinedToGenerationCreationAndCandidatePreparation()
    {
        string[] writers = EnumerateApplicationSources()
            .Where(path => File.ReadAllText(path).Contains("new JsonSettingsRepository", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(ApplicationRoot, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["AppHost/Data/AppDataGenerationFactory.cs", "AppHost/Data/GenerationDataCandidatePreparer.cs"], writers);
        foreach (string writer in writers)
        {
            Assert.Contains("EnsureActiveExclusiveLease", ReadApplicationSource(writer), StringComparison.Ordinal);
        }
        string host = ReadApplicationSource("AppHost/ClashSharpAppHostFactory.cs");
        Assert.DoesNotContain("AddSingleton<ISettingsRepository", host, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<SettingsAuthoritySession", host, StringComparison.Ordinal);
        Assert.Contains("BindAuthority", ReadApplicationSource("AppHost/Startup/DataGenerationStartupStep.cs"), StringComparison.Ordinal);
        Assert.Contains("if (_authority is not null)", ReadApplicationSource("Service/AppSettingsService.Mutations.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ControllerCredentials_AreOwnedSeparatelyFromPreferencesAndOpenedBeforeRuntimeRecovery()
    {
        string preferences = ReadApplicationSource("Service/AppSettingsService.cs")
            + ReadApplicationSource("Service/AppSettingsService.Mutations.cs");
        Assert.DoesNotContain("MihomoControllerSecret", preferences, StringComparison.Ordinal);
        Assert.DoesNotContain("GetOrCreateInternalSecret", preferences, StringComparison.Ordinal);
        Assert.DoesNotContain("RandomNumberGenerator", preferences, StringComparison.Ordinal);
        string configuration = ReadApplicationSource("Service/CoreConfigurationService.cs");
        Assert.Contains("IControllerCredentialProvider", configuration, StringComparison.Ordinal);
        Assert.DoesNotContain("_settings.MihomoControllerSecret", configuration, StringComparison.Ordinal);
        string host = ReadApplicationSource("AppHost/ClashSharpAppHostFactory.cs");
        Assert.Contains("AddSingleton<IControllerCredentialStore, WindowsControllerCredentialStore>()", host, StringComparison.Ordinal);
        Assert.Contains("AddDeferredStartupStep<ControllerCredentialStartupStep>(\"controller-credential\", 140)", host, StringComparison.Ordinal);
        string startup = ReadApplicationSource("AppHost/Startup/ControllerCredentialStartupStep.cs");
        Assert.Contains("Order => 140", startup, StringComparison.Ordinal);
        Assert.Contains("Order => 125", ReadApplicationSource("AppHost/Startup/InstallerTransactionStartupGate.cs"), StringComparison.Ordinal);
        Assert.Contains("Order => 150", ReadApplicationSource("AppHost/Startup/MutationRecoveryStartupStep.cs"), StringComparison.Ordinal);
        Assert.Contains("AddDeferredStartupStep<RuntimeShutdownOwnershipStartupStep>(\"runtime-shutdown-ownership\", 145)", host, StringComparison.Ordinal);
        string shutdownOwnership = ReadApplicationSource("AppHost/Startup/RuntimeShutdownOwnershipStartupStep.cs");
        Assert.Contains("Order => 145", shutdownOwnership, StringComparison.Ordinal);
        Assert.Contains("runtime.RegisterNetwork(network, intents.CreateShutdown)", shutdownOwnership, StringComparison.Ordinal);
        Assert.Contains("GetRequiredService<RuntimeLifetimeRegistry>()", host, StringComparison.Ordinal);
        Assert.DoesNotContain("GetServices<IRuntimeParticipant>()", host, StringComparison.Ordinal);
        Assert.Contains("_credentials.ClearAll", ReadApplicationSource("Service/AppDataMaintenanceService.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsImportAndReset_UseTheScopeOwnedExclusiveAuthority()
    {
        string pageComposition = ReadApplicationSource(
            "Presentation/Composition/SettingsPageComposition.cs");
        Assert.Contains("ISettingsDataReplacement dataReplacement", pageComposition, StringComparison.Ordinal);
        Assert.Contains("dataReplacement.PrepareImportAsync(packagePath, cancellationToken)", pageComposition, StringComparison.Ordinal);
        Assert.Contains("dataReplacement.ImportAsync(import, cancellationToken)", pageComposition, StringComparison.Ordinal);
        Assert.Contains("replaceAllSettingsAsync: context.DataReplacement.ResetAllSettingsAsync", pageComposition, StringComparison.Ordinal);
        Assert.DoesNotContain("SettingsImportOperationAdapter", pageComposition, StringComparison.Ordinal);
        string replacement = ReadApplicationSource("AppHost/Data/GenerationSettingsDataReplacement.cs");
        Assert.Contains("coordinator.PrepareImportAsync", replacement, StringComparison.Ordinal);
        Assert.Contains("coordinator.ImportPreparedAsync", replacement, StringComparison.Ordinal);
        Assert.Contains("coordinator.ResetAllSettingsAsync", replacement, StringComparison.Ordinal);
        Assert.DoesNotContain("receipt.CommitAsync", pageComposition, StringComparison.Ordinal);
        Assert.DoesNotContain("receipt.RollbackAsync", pageComposition, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "dataPackages.BeginImportAsync(packagePath, cancellationToken)",
            pageComposition,
            StringComparison.Ordinal);

        string settingsViewModel = PartialTypeSource.Read(ApplicationRoot, "ViewModel/SettingsViewModel");
        Assert.Contains("SettingsResetCoordinator", settingsViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("resetReceipt.CommitAsync", settingsViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("resetReceipt.RollbackAsync", settingsViewModel, StringComparison.Ordinal);
        string resetOperation = ReadApplicationSource("ViewModel/SettingsViewModel.ResetOperation.cs");
        Assert.Contains(
            "runtimeMutation.BeginResetSettings()",
            resetOperation,
            StringComparison.Ordinal);
        Assert.Contains(
            "runtimeMutation.BeginResetStartupSettings()",
            resetOperation,
            StringComparison.Ordinal);
        Assert.Contains(
            "runtimeMutation.BeginResetNetworkSettings(scope, transparentProxyEnabled)",
            resetOperation,
            StringComparison.Ordinal);

        string runtimeAdapter = ReadApplicationSource(
            "AppHost/Compatibility/SettingsRuntimeMutationAdapter.cs");
        Assert.DoesNotContain("ClashDataPackageService", runtimeAdapter, StringComparison.Ordinal);
        Assert.DoesNotContain("BeginDestructiveMutationAsync", runtimeAdapter, StringComparison.Ordinal);
        Assert.DoesNotContain("WriteAdmitted", runtimeAdapter, StringComparison.Ordinal);
        Assert.Contains("runtimeGroupReset: context.RuntimeGroupReset", pageComposition, StringComparison.Ordinal);
        Assert.DoesNotContain("AsyncLocal", runtimeAdapter, StringComparison.Ordinal);

        string dataPackages = ReadApplicationSource("Service/ClashDataPackageService.cs");
        string dataTransactions = ReadApplicationSource(
            "Service/ClashDataPackageService.Transaction.cs");
        Assert.Contains("#if UNIT_TESTS", dataPackages, StringComparison.Ordinal);
        Assert.Contains("#if UNIT_TESTS", dataTransactions, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupDataRecovery_HoldsExclusiveAdmissionForAdmittedReplay()
    {
        string recoveryStep = ReadApplicationSource(
            "AppHost/Startup/DataPackageRecoveryStartupStep.cs");
        Assert.Contains("CloseAndDrainAsync", recoveryStep, StringComparison.Ordinal);
        Assert.Contains(
            "MutationAdmissionClosure.Destructive",
            recoveryStep,
            StringComparison.Ordinal);
        Assert.Contains(
            "ReconcilePendingTransactionAdmittedAsync(recoveryLease",
            recoveryStep,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StartupChanges_ShareTheSettingsAuthorityWithoutPagePersistence()
    {
        string host = ReadApplicationSource("AppHost/ClashSharpAppHostFactory.cs");
        Assert.Contains("AddSingleton<GenerationSettingsAuthority>()", host, StringComparison.Ordinal);
        Assert.Contains("AddSingleton<IRuntimeSettingsAuthority>", host, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<StartupSettingsCoordinator>", host, StringComparison.Ordinal);
        string actions = ReadApplicationSource("Service/ApplicationActionService.cs");
        Assert.Contains("_settings.ApplyRuntimeChangesAsync", actions, StringComparison.Ordinal);
        Assert.Contains("SettingsRegistry.Keys.LaunchAtStartupEnabled", actions, StringComparison.Ordinal);
        string triggers = ReadApplicationSource("Service/TriggerActionRuntimeAdapter.cs");
        Assert.Contains("_settings.ApplyRuntimeChangesAdmittedAsync", triggers, StringComparison.Ordinal);
        Assert.Contains("SettingsRegistry.Keys.LaunchAtStartupEnabled", triggers, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupSettingsCoordinator", actions + triggers, StringComparison.Ordinal);
        string viewModel = PartialTypeSource.Read(ApplicationRoot, "ViewModel/SettingsViewModel");
        int start = viewModel.IndexOf("public void SetLaunchAtStartupEnabled", StringComparison.Ordinal);
        int end = viewModel.IndexOf("public bool SetMixedPort", start, StringComparison.Ordinal);
        Assert.DoesNotContain("_settings.LaunchAtStartupEnabled =", viewModel[start..end], StringComparison.Ordinal);
        Assert.Contains("ReloadCommittedLaunchAtStartup", viewModel[start..end], StringComparison.Ordinal);
    }

    [Fact]
    public void ProductionSettingsWriters_UseImmediateOrExplicitAdmission()
    {
        string settingsService = ReadApplicationSource("Service/AppSettingsService.cs");
        string settingsMutations = ReadApplicationSource(
            "Service/AppSettingsService.Mutations.cs");
        Assert.Contains("WriteOrdinary(editor =>", settingsService, StringComparison.Ordinal);
        Assert.Contains("admission.AcquireOrdinary()", settingsMutations, StringComparison.Ordinal);
        Assert.Contains("EnsureActiveLease(admissionLease)", settingsMutations, StringComparison.Ordinal);
        Assert.DoesNotContain("AsyncLocal", settingsMutations, StringComparison.Ordinal);
        Assert.DoesNotContain(".Wait(", settingsMutations, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAwaiter().GetResult()", settingsMutations, StringComparison.Ordinal);

        string networkCommitter = ReadApplicationSource(
            "AppHost/Compatibility/LegacyNetworkStateCommitter.cs");
        string triggerRuntime = ReadApplicationSource("Service/TriggerActionRuntimeAdapter.cs");
        string applicationActions = ReadApplicationSource("Service/ApplicationActionService.cs");
        string profileCatalog = PartialTypeSource.Read(ApplicationRoot, "Service/ProfileCatalogService");
        Assert.Contains("settings.WriteAdmitted", networkCommitter, StringComparison.Ordinal);
        Assert.Contains("_settings.ApplyRuntimeChangesAdmittedAsync", triggerRuntime, StringComparison.Ordinal);
        Assert.Contains("_settings.ApplyRuntimeChangesAsync", applicationActions, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSettingsService", triggerRuntime + applicationActions, StringComparison.Ordinal);
        Assert.Contains("_settings.WriteAdmitted", ReadApplicationSource("AppHost/Compatibility/ConnectionSamplingSettingsOperationAdapter.cs"), StringComparison.Ordinal);
        Assert.Contains("SetActiveProfileAdmitted", profileCatalog, StringComparison.Ordinal);
    }

    [Fact]
    public void SamplingChanges_ShareAuthorityAndKeepPageChoicesUnpersisted()
    {
        string host = ReadApplicationSource("AppHost/ClashSharpAppHostFactory.cs");
        Assert.Contains("AddSingleton<IRuntimeSettingsAuthority>", host, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<ConnectionSamplingSettingsCoordinator>", host, StringComparison.Ordinal);
        string page = PartialTypeSource.Read(ApplicationRoot, "ViewModel/SettingsViewModel");
        Assert.DoesNotContain("_settings.ConnectionSamplingEnabled =", page, StringComparison.Ordinal);
        Assert.DoesNotContain("_settings.ConnectionSamplingIntervalSeconds =", page, StringComparison.Ordinal);
        Assert.Contains("_applyConnectionSamplingAsync(desired.Enabled, desired.IntervalSeconds, cancellationToken)", page, StringComparison.Ordinal);
        string trigger = ReadApplicationSource("Service/TriggerActionRuntimeAdapter.cs");
        Assert.Contains("SettingsRegistry.Keys.ConnectionSamplingEnabled", trigger, StringComparison.Ordinal);
        Assert.Contains("_settings.ApplyRuntimeChangesAdmittedAsync", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("ConnectionSamplingSettingsCoordinator", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("editor.ConnectionSamplingEnabled =", trigger, StringComparison.Ordinal);
        string adapter = ReadApplicationSource("AppHost/Compatibility/ConnectionSamplingSettingsOperationAdapter.cs");
        Assert.DoesNotContain(".StopAsync(", adapter, StringComparison.Ordinal);
        Assert.Contains("_sampling.QuiesceAsync", adapter, StringComparison.Ordinal);
    }

    private static IEnumerable<string> EnumerateApplicationSources()
    {
        return Directory
            .EnumerateFiles(ApplicationRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
            {
                string relative = Path.GetRelativePath(ApplicationRoot, path).Replace('\\', '/');
                return !relative.StartsWith("bin/", StringComparison.Ordinal)
                    && !relative.StartsWith("obj/", StringComparison.Ordinal);
            });
    }

    private static string ReadApplicationSource(string relativePath)
    {
        string path = Path.Combine(
            ApplicationRoot,
            relativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(path), $"Missing application source: {relativePath}");
        return File.ReadAllText(path);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ClashSharp", "ClashSharp.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the ClashSharp repository root.");
    }
}
