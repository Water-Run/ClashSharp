using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Renames one user profile.</summary>
    private bool TryRenameProfileCore(string profileId, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (StringComparer.Ordinal.Equals(profileId, ProfileCatalogIds.BuiltInDirect))
        {
            return false;
        }

        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            for (int index = 0; index < document.Profiles.Count; index++)
            {
                ConfigurationProfile profile = document.Profiles[index];
                if (!StringComparer.Ordinal.Equals(profile.Id, profileId))
                {
                    continue;
                }

                document.Profiles[index] = profile with { Name = name.Trim() };
                int linkIndex = document.Links.FindIndex(link => string.Equals(profileId, "subscription-" + link.Id, StringComparison.Ordinal));
                if (linkIndex >= 0)
                {
                    ProfileSubscriptionLink link = document.Links[linkIndex];
                    document.Links[linkIndex] = link with { Name = name.Trim(), UseProviderName = false, Revision = checked(link.Revision + 1) };
                }
                SaveDocument(document);
                return true;
            }

            return false;
        }
    }

    /// <summary>Serializes a profile rename against activation, rollback, update, and deletion.</summary>
    public async Task<bool> TryRenameProfileAsync(
        string profileId,
        string name,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            async (_, token) =>
            {
                await _profileMutationGate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    return TryRenameProfileCore(profileId, name);
                }
                finally
                {
                    _profileMutationGate.Release();
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a user profile after moving any active runtime to the built-in profile.</summary>
    public async Task<bool> TryDeleteProfileAsync(string profileId, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (admissionLease, token) => TryDeleteProfileCoordinatedAsync(
                profileId,
                admissionLease,
                token),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> TryDeleteProfileCoordinatedAsync(
        string profileId,
        MutationAdmissionLease? admissionLease,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        if (StringComparer.Ordinal.Equals(profileId, ProfileCatalogIds.BuiltInDirect))
        {
            return false;
        }

        await _profileMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            bool isActive;
            string previousActiveProfileId = await ReadObservedActiveProfileIdAsync(cancellationToken).ConfigureAwait(false);
            ProfileCatalogDocument updatedDocument;
            lock (_syncLock)
            {
                ProfileCatalogDocument document = LoadDocument();
                if (!TryFindProfile(document, profileId, out _))
                {
                    return false;
                }

                isActive = StringComparer.Ordinal.Equals(previousActiveProfileId, profileId);
                updatedDocument = CloneDocument(document);
                updatedDocument.Profiles.RemoveAll(profile => StringComparer.Ordinal.Equals(profile.Id, profileId));
                updatedDocument.History.RemoveAll(entry => StringComparer.Ordinal.Equals(entry.ProfileId, profileId));
                // Keep the reusable URL, but a queued refresh must not recreate a deleted profile.
                int linkIndex = updatedDocument.Links.FindIndex(link =>
                    StringComparer.Ordinal.Equals("subscription-" + link.Id, profileId));
                if (linkIndex >= 0)
                {
                    ProfileSubscriptionLink link = updatedDocument.Links[linkIndex];
                    updatedDocument.Links[linkIndex] = link with
                    {
                        IsEnabled = false,
                        Revision = checked(link.Revision + 1),
                        LastUpdatedAt = DateTimeOffset.MinValue,
                        Status = "ProfileCatalog.Status.Added",
                    };
                    updatedDocument.SubscriptionSchedules.RemoveAll(state => state.LinkId == link.Id);
                }
                if (!updatedDocument.PendingCleanupProfileIds.Contains(profileId, StringComparer.Ordinal))
                {
                    updatedDocument.PendingCleanupProfileIds.Add(profileId);
                }
            }

            if (isActive)
            {
                bool applied = await _runtime
                    .ApplyProfileAsync(ProfileCatalogIds.BuiltInDirect, cancellationToken)
                    .ConfigureAwait(false);
                if (!applied)
                {
                    return false;
                }

                try
                {
                    await SetActiveProfilePointerAsync(admissionLease, ProfileCatalogIds.BuiltInDirect).ConfigureAwait(false);
                }
                catch (Exception settingFailure) when (!ExceptionGraphClassifier.IsProcessFatal(settingFailure))
                {
                    Exception? compensationFailure = await TryRestoreActiveProfileAsync(
                        profileId,
                        previousActiveProfileId,
                        admissionLease).ConfigureAwait(false);
                    if (compensationFailure is not null)
                    {
                        throw new AggregateException(
                            "Active profile pointer commit failed and compensation also failed.",
                            settingFailure,
                            compensationFailure);
                    }

                    throw;
                }
            }

            try
            {
                lock (_syncLock)
                {
                    SaveDocument(updatedDocument);
                }
            }
            catch (Exception catalogFailure) when (isActive && !ExceptionGraphClassifier.IsProcessFatal(catalogFailure))
            {
                Exception? compensationFailure = await TryRestoreActiveProfileAsync(
                    profileId,
                    previousActiveProfileId,
                    admissionLease).ConfigureAwait(false);
                if (compensationFailure is not null)
                {
                    throw new AggregateException(
                        "Profile deletion catalog persistence failed and active-profile compensation also failed.",
                        catalogFailure,
                        compensationFailure);
                }

                throw;
            }

            try
            {
                await RetryPendingProfileCleanupCoreAsync().ConfigureAwait(false);
            }
            catch (Exception maintenanceFailure) when (!ExceptionGraphClassifier.IsProcessFatal(maintenanceFailure))
            {
                TryAppendMaintenanceWarning(
                    "Committed profile deletion cleanup could not run; its tombstone remains pending.",
                    maintenanceFailure);
            }

            return true;
        }
        finally
        {
            _profileMutationGate.Release();
        }
    }

    private async Task SetActiveProfilePointerAsync(
        MutationAdmissionLease? admissionLease,
        string profileId)
    {
        if (admissionLease is null)
        {
            await _settings.SetActiveProfileAsync(profileId, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            IProfileCatalogAdmittedSettings admittedSettings = _admittedSettings
                ?? throw new InvalidOperationException(
                    "The configured profile settings do not support admitted writes.");
            await admittedSettings.SetActiveProfileAdmittedAsync(admissionLease, profileId, CancellationToken.None).ConfigureAwait(false);
        }

        if (!StringComparer.Ordinal.Equals(GetActiveProfileId(), profileId))
        {
            throw new InvalidOperationException("The active profile pointer did not persist the requested identifier.");
        }
    }

    private async Task<Exception?> TryRestoreActiveProfileAsync(
        string runtimeProfileId,
        string previousActiveProfileId,
        MutationAdmissionLease? admissionLease)
    {
        List<Exception> failures = [];
        try
        {
            await SetActiveProfilePointerAsync(admissionLease, previousActiveProfileId).ConfigureAwait(false);
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            failures.Add(exception);
        }

        try
        {
            bool restored = await _runtime
                .ApplyProfileAsync(runtimeProfileId, CancellationToken.None)
                .ConfigureAwait(false);
            if (!restored)
            {
                failures.Add(new InvalidOperationException(
                    "The previous active profile runtime could not be restored."));
            }
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            failures.Add(exception);
        }

        return failures.Count switch
        {
            0 => null,
            1 => failures[0],
            _ => new AggregateException(failures),
        };
    }
}
