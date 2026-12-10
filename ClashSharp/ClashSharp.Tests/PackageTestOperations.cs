using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Service;

namespace ClashSharp.Tests;

internal static class PackageTestOperations
{
    internal static ValueTask<MutationAdmissionLease> AcquireLeaseAsync() =>
        new MutationAdmissionBarrier().CloseAndDrainAsync(MutationAdmissionClosure.Destructive, CancellationToken.None);

    internal static async Task ImportAndCommitAsync(this ClashDataPackageService service, string package, MutationAdmissionLease lease)
    {
        await using var receipt = await service.BeginImportAdmittedAsync(package, lease, CancellationToken.None);
        await receipt.CommitAsync(CancellationToken.None);
    }

    internal static async Task ResetAndCommitAsync(this ClashDataPackageService service, MutationAdmissionLease lease)
    {
        await using var receipt = service.BeginResetSettingsAdmitted(lease);
        await receipt.CommitAsync(CancellationToken.None);
    }
}
