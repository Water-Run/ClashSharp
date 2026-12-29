using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Imports a local mihomo-compatible configuration file into the profile catalog.</summary>
    /// <param name="filePath">Absolute local configuration file path. Must not be null or whitespace.</param>
    /// <param name="cancellationToken">Cancels file reading and validation.</param>
    /// <returns>Import result containing the imported profile path and estimated counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filePath"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="filePath"/> is whitespace.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="InvalidOperationException">Configuration validation fails.</exception>
    public async Task<ProfileImportResult> ImportLocalProfileAsync(string filePath, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) => ImportLocalProfileCoordinatedAsync(filePath, token),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProfileImportResult> ImportLocalProfileCoordinatedAsync(
        string filePath,
        CancellationToken cancellationToken,
        string? bundledContent = null)
    {
        ArgumentNullException.ThrowIfNull(filePath);

        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Profile file path must not be whitespace.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Profile file was not found.", filePath);
        }

        string configurationText = bundledContent ?? await ReadBoundedUtf8FileAsync(
            filePath,
            cancellationToken).ConfigureAwait(false);
        string profileName = Path.GetFileNameWithoutExtension(filePath);
        string profileId = $"local-{Guid.NewGuid():N}";
        PendingProfileHistory pendingHistory = StageProfileHistory(profileId, configurationText);
        ProfileImportResult importResult;
        try
        {
            importResult = await _coreConfiguration
                .ImportProfileConfigurationAsync(profileId, profileName, configurationText, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            DeletePendingHistory(pendingHistory);
            throw;
        }

        try
        {
            lock (_syncLock)
            {
                ProfileCatalogDocument document = CloneDocument(LoadDocument());
                UpsertImportedProfile(document, importResult, Path.GetFileName(filePath));
                ProfileHistoryCommit historyCommit = FinalizeProfileHistory(
                    document,
                    pendingHistory,
                    importResult,
                    Path.GetFileName(filePath),
                    ProfileHistoryApplyOutcome.Stored);
                try
                {
                    SaveDocument(document);
                }
                catch
                {
                    RollbackProfileHistoryCommit(historyCommit);
                    throw;
                }

                CompleteProfileHistoryCommit(historyCommit);
            }
        }
        catch (Exception catalogFailure) when (!ExceptionGraphClassifier.IsProcessFatal(catalogFailure))
        {
            await CompensateImportedConfigurationAsync(
                profileId,
                profileName,
                null,
                false,
                catalogFailure,
                "Local profile catalog persistence failed and its imported source could not be removed.")
                .ConfigureAwait(false);
            throw;
        }

        return importResult;
    }

    /// <summary>Reimports one retained profile version as a new current version.</summary>
    public async Task<ProfileImportResult> RollbackProfileAsync(
        ProfileHistoryEntry historyEntry,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) => RollbackProfileCoordinatedAsync(historyEntry, token),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProfileImportResult> RollbackProfileCoordinatedAsync(
        ProfileHistoryEntry historyEntry,
        CancellationToken cancellationToken)
    {
        await _profileMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RollbackProfileTransactionAsync(historyEntry, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _profileMutationGate.Release();
        }
    }

    private async Task<ProfileImportResult> RollbackProfileTransactionAsync(
        ProfileHistoryEntry historyEntry,
        CancellationToken cancellationToken)
    {
        ConfigurationProfile profile;
        string historyPath;
        lock (_syncLock)
        {
            ProfileCatalogDocument document = LoadDocument();
            if (!document.History.Contains(historyEntry)
                || !TryFindProfile(document, historyEntry.ProfileId, out profile))
            {
                throw new ArgumentException("Profile history entry does not exist in the catalog.", nameof(historyEntry));
            }

            historyPath = GetProfileHistoryPath(historyEntry.ProfileId, historyEntry.VersionId);
        }

        string configurationText = await ReadBoundedUtf8FileAsync(
            historyPath,
            cancellationToken).ConfigureAwait(false);
        string actualHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(configurationText)));
        if (!StringComparer.Ordinal.Equals(actualHash, historyEntry.ContentSha256))
        {
            throw new InvalidDataException("Profile history content hash does not match its catalog entry.");
        }
        bool isActive = StringComparer.Ordinal.Equals(
            await ReadObservedActiveProfileIdAsync(cancellationToken).ConfigureAwait(false), profile.Id);
        string? previousConfiguration = await _coreConfiguration
            .ReadImportedProfileConfigurationAsync(profile.Id, cancellationToken)
            .ConfigureAwait(false);
        if (previousConfiguration is null)
        {
            previousConfiguration = ReadLatestVerifiedHistoryContent(profile.Id)
                ?? throw new InvalidOperationException(
                    "Profile cannot be rolled back without a recoverable current source baseline.");
        }

        return await CommitProfileContentAsync(profile.Id, profile.Name, profile.SourceName, configurationText,
            previousConfiguration, isActive, ProfileHistoryApplyOutcome.RollbackApplied, cancellationToken).ConfigureAwait(false);
    }

    // The caller holds the profile mutation gate and the shared mutation coordinator through compensation.
    private async Task<ProfileImportResult> CommitProfileContentAsync(string profileId, string profileName, string sourceName,
        string configurationText, string? previousConfiguration, bool isActive, ProfileHistoryApplyOutcome outcome,
        CancellationToken cancellationToken, Func<bool>? mayEditActive = null)
    {
        PendingProfileHistory pendingHistory = StageProfileHistory(profileId, configurationText);
        ProfileImportResult importResult;
        try
        {
            ProfileCatalogRuntimeImportResult runtimeResult = await _runtime.ImportProfileContentAsync(
                profileId, profileName, configurationText, isActive, mayEditActive,
                token => _coreConfiguration.ImportProfileConfigurationAsync(profileId, profileName, configurationText, token),
                cancellationToken).ConfigureAwait(false);
            if (!runtimeResult.IsApplied)
            {
                throw new InvalidOperationException("Profile candidate did not become the verified runtime configuration.");
            }
            isActive = runtimeResult.WasActive;
            if (outcome is ProfileHistoryApplyOutcome.Applied or ProfileHistoryApplyOutcome.Stored)
            {
                outcome = isActive ? ProfileHistoryApplyOutcome.Applied : ProfileHistoryApplyOutcome.Stored;
            }
            importResult = runtimeResult.Profile;
        }
        catch
        {
            DeletePendingHistory(pendingHistory);
            throw;
        }

        try
        {
            lock (_syncLock)
            {
                ProfileCatalogDocument document = CloneDocument(LoadDocument());
                UpsertImportedProfile(document, importResult with { ProfileName = profileName }, sourceName);
                ProfileHistoryCommit historyCommit = FinalizeProfileHistory(
                    document,
                    pendingHistory,
                    importResult,
                    sourceName,
                    outcome);
                try
                {
                    SaveDocument(document);
                }
                catch
                {
                    RollbackProfileHistoryCommit(historyCommit);
                    throw;
                }

                CompleteProfileHistoryCommit(historyCommit);
            }
        }
        catch (Exception catalogFailure) when (!ExceptionGraphClassifier.IsProcessFatal(catalogFailure))
        {
            await CompensateImportedConfigurationAsync(
                profileId,
                profileName,
                previousConfiguration,
                isActive,
                catalogFailure,
                "Profile catalog persistence failed and its previous source could not be restored.")
                .ConfigureAwait(false);

            throw;
        }

        return importResult with { ProfileName = profileName };
    }

    /// <summary>Validates a catalog profile and updates its visible status.</summary>
    /// <param name="profile">Profile row to validate.</param>
    /// <param name="cancellationToken">Cancels external mihomo validation.</param>
    /// <returns>Import-style validation result containing current profile metrics.</returns>
    /// <exception cref="ArgumentException">The selected profile cannot be validated.</exception>
    /// <exception cref="FileNotFoundException">The profile configuration file is missing.</exception>
    /// <exception cref="InvalidOperationException">Configuration validation fails.</exception>
    public async Task<ProfileImportResult> ValidateProfileAsync(ConfigurationProfile profile, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) => ValidateProfileCoordinatedAsync(profile, token),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProfileImportResult> ValidateProfileCoordinatedAsync(
        ConfigurationProfile profile,
        CancellationToken cancellationToken)
    {
        if (StringComparer.Ordinal.Equals(profile.Id, ProfileCatalogIds.BuiltInDirect))
        {
            CoreConfigurationState state = _coreConfiguration.EnsureDefaultConfiguration();
            ProfileImportResult result = new(profile.Id, profile.Name, state.ConfigPath, 0, 1, GetString("ProfileCatalog.Profile.BuiltInDirectAvailable"));
            TryUpdateProfileStatus(profile.Id, ProfileStatusText.Available, result.NodeCount, result.RuleCount);
            return result;
        }

        try
        {
            ProfileImportResult result = await _coreConfiguration
                .ValidateImportedProfileAsync(profile.Id, cancellationToken)
                .ConfigureAwait(false);

            TryUpdateProfileStatus(profile.Id, ProfileStatusText.Validated, result.NodeCount, result.RuleCount);
            return result with { ProfileName = profile.Name };
        }
        catch
        {
            TryUpdateProfileStatus(
                profile.Id,
                cancellationToken.IsCancellationRequested
                    ? ProfileStatusText.Canceled
                    : ProfileStatusText.Invalid,
                profile.NodeCount,
                profile.RuleCount);
            throw;
        }
    }

    async Task<bool> IProfileCatalog.RefreshTunProvidersAsync(TunProviderRefresh request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProviderName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConfigurationIdentity);
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(Guid.NewGuid(), async (_, token) =>
        {
            await _profileMutationGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (request.ScheduledFrom is { } schedule && schedule.ProfileId.StartsWith("subscription-", StringComparison.Ordinal))
                {
                    lock (_syncLock)
                    {
                        if (!LoadDocument().Links.Exists(link => link.IsEnabled && "subscription-" + link.Id == schedule.ProfileId))
                        {
                            return false;
                        }
                    }
                }
                return await _runtime.RefreshTunProvidersAsync(request, token).ConfigureAwait(false);
            }
            finally { _profileMutationGate.Release(); }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Applies and readiness-verifies a profile before committing the legacy active pointer.</summary>
    public async Task<bool> TryApplyActiveProfileAsync(
        string profileId,
        CancellationToken cancellationToken) =>
        (await ApplyActiveProfileAsync(profileId, cancellationToken).ConfigureAwait(false)).Succeeded;

    /// <summary>Applies and readiness-verifies a profile, retaining any stable failure code on rejection.</summary>
    /// <param name="profileId">Profile identifier to activate.</param>
    /// <param name="cancellationToken">Cancels the profile activation transaction.</param>
    /// <returns>The verified activation outcome and any stable failure code.</returns>
    public async Task<ProfileActivationResult> ApplyActiveProfileAsync(
        string profileId,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (admissionLease, token) => ApplyActiveProfileCoordinatedAsync(
                profileId,
                admissionLease,
                token),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProfileActivationResult> ApplyActiveProfileCoordinatedAsync(
        string profileId,
        MutationAdmissionLease? admissionLease,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        await _profileMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string previousActiveProfileId = await ReadObservedActiveProfileIdAsync(cancellationToken).ConfigureAwait(false);
            lock (_syncLock)
            {
                if (!TryFindProfile(LoadDocument(), profileId, out _))
                {
                    return new ProfileActivationResult(false);
                }

            }

            ProfileActivationResult applied = await _runtime.ApplyProfileDetailedAsync(profileId, cancellationToken).ConfigureAwait(false);
            if (!applied.Succeeded)
            {
                return applied;
            }

            try
            {
                await SetActiveProfilePointerAsync(admissionLease, profileId).ConfigureAwait(false);
                return new ProfileActivationResult(true);
            }
            catch (Exception settingFailure) when (!ExceptionGraphClassifier.IsProcessFatal(settingFailure))
            {
                Exception? compensationFailure = await TryRestoreActiveProfileAsync(
                    previousActiveProfileId,
                    previousActiveProfileId,
                    admissionLease).ConfigureAwait(false);
                if (compensationFailure is not null)
                {
                    throw new AggregateException(
                        "Active profile pointer commit failed and runtime compensation also failed.",
                        settingFailure,
                        compensationFailure);
                }

                throw;
            }
        }
        finally
        {
            _profileMutationGate.Release();
        }
    }
}
