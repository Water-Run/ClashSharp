using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Profile operations required by the profiles presentation model.</summary>
internal interface IProfileManagementCatalog
{
    IReadOnlyList<ConfigurationProfile> GetProfiles();

    Task<IReadOnlyList<ProfileHistoryPreview>> GetProfileHistoryPreviewsAsync(string profileId, CancellationToken cancellationToken);

    Task<ProfileImportResult> ImportLocalProfileAsync(
        string filePath,
        CancellationToken cancellationToken);

    Task<ProfileImportResult> ImportLocalBundleAsync(IReadOnlyList<string> files, CancellationToken cancellationToken) =>
        throw new ProfileDependencyException();

    Task<ProfileImportResult> ValidateProfileAsync(
        ConfigurationProfile profile,
        CancellationToken cancellationToken);

    Task<bool> TrySetActiveProfileAsync(
        string profileId,
        CancellationToken cancellationToken);

    async Task<ProfileActivationResult> SetActiveProfileAsync(
        string profileId,
        CancellationToken cancellationToken) =>
        new(await TrySetActiveProfileAsync(profileId, cancellationToken).ConfigureAwait(false));

    Task<bool> TryRenameProfileAsync(
        string profileId,
        string name,
        CancellationToken cancellationToken);

    Task<bool> TryDeleteProfileAsync(
        string profileId,
        CancellationToken cancellationToken);

    Task<ProfileImportResult> RollbackProfileAsync(
        ProfileHistoryEntry historyEntry,
        CancellationToken cancellationToken);
}
