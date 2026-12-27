using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Execution;
using ClashSharp.Installer.Transactions;

namespace ClashSharp.Installer.Tests;

public sealed class InstallerDistributionTests
{
    [Theory]
    [InlineData(InstallerOperation.Install, false)]
    [InlineData(InstallerOperation.Install, true)]
    [InlineData(InstallerOperation.Repair, false)]
    [InlineData(InstallerOperation.Repair, true)]
    [InlineData(InstallerOperation.Uninstall, false)]
    public async Task StoreCannotAuthorizeMachinePackageOrCertificateMutation(InstallerOperation operation, bool standalone)
    {
        InstallerScenario scenario = new()
        {
            Environment = Snapshot(standalone),
        };
        using InstallerCoordinator coordinator = scenario.CreateCoordinator();

        InstallerExecutionResult result = await coordinator.ExecuteAsync(
            InstallerTestData.Request(operation), null, CancellationToken.None);

        Assert.Equal(InstallerExecutionOutcome.Blocked, result.Outcome);
        Assert.Equal(standalone ? "installer.package.channels_conflict" : "installer.package.store_managed", result.DiagnosticCode);
        Assert.All(scenario.Events, item => Assert.True(item is
            "environment.inspect" or "release.verify" or "release.dispose" or "journal.load", item));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StorePermitsOnlyStandaloneRemovalOrItsOwnUnfinishedCleanup(bool resumed)
    {
        InstallerRequest request = InstallerTestData.Request(InstallerOperation.Uninstall);
        var scenario = new InstallerScenario(resumed ? InstallerTransactionJournal.Create(request) : null)
        {
            Environment = Snapshot(!resumed),
        };
        using InstallerCoordinator coordinator = scenario.CreateCoordinator();

        InstallerExecutionResult result = await coordinator.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(InstallerExecutionOutcome.Succeeded, result.Outcome);
        Assert.Contains("package.apply:Uninstall", scenario.Events);
        Assert.DoesNotContain("package.apply:Install", scenario.Events);
    }

    [Fact]
    public void InspectionRejectsUntrustedStoreVersion()
    {
        var inspection = new InstallerRuntimeInspection(Snapshot(false) with
        {
            Store = new InstallerStoreRegistration("1.0\nmalformed", true, false),
        }, null, "1.0.0.0");

        Assert.Throws<InstallerProtocolException>(inspection.Validate);
    }

    private static InstallerEnvironmentSnapshot Snapshot(bool standalone) =>
        new(true, standalone ? "1.0.0.0" : null, false, null)
        {
            Store = new InstallerStoreRegistration("1.0.0.123", true, false),
        };
}
