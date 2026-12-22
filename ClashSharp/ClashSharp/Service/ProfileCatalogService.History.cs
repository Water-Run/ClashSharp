using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Forgets the cached catalog after local profile data has been deleted externally.</summary>
    internal void ResetAfterDataDeletion()
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            _cachedDocument = null;
        }
    }

    /// <summary>Retries durable post-delete source/history cleanup without reopening a committed delete.</summary>
    internal async Task RetryPendingProfileCleanupAsync(CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        _ = await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            async (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                await RetryPendingProfileCleanupCoreAsync().ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task RetryPendingProfileCleanupCoreAsync()
    {
        SweepInterruptedHistoryStaging();
        IReadOnlyList<string> pendingProfileIds;
        lock (_syncLock)
        {
            pendingProfileIds = [.. LoadDocument().PendingCleanupProfileIds];
        }

        foreach (string profileId in pendingProfileIds)
        {
            bool historyRemoved = TryDeleteProfileHistoryDirectory(profileId);
            bool sourceRemoved = true;
            try
            {
                _ = await _runtime
                    .DeleteImportedProfileAsync(profileId, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                sourceRemoved = false;
                TryAppendMaintenanceWarning(
                    "A deleted profile source directory could not be removed; cleanup remains pending.",
                    exception);
            }

            if (!historyRemoved || !sourceRemoved)
            {
                continue;
            }

            try
            {
                lock (_syncLock)
                {
                    ProfileCatalogDocument document = CloneDocument(LoadDocument());
                    if (document.PendingCleanupProfileIds.RemoveAll(id =>
                            StringComparer.Ordinal.Equals(id, profileId)) > 0)
                    {
                        SaveDocument(document);
                    }
                }
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                TryAppendMaintenanceWarning(
                    "Completed profile cleanup could not be acknowledged; it will be retried.",
                    exception);
            }
        }
    }

    /// <summary>Reads and hash-verifies the newest recoverable version for one profile.</summary>
    private string? ReadLatestVerifiedHistoryContent(string profileId)
    {
        ProfileHistoryEntry? latest;
        lock (_syncLock)
        {
            latest = LoadDocument().History
                .Where(entry => StringComparer.Ordinal.Equals(entry.ProfileId, profileId))
                .OrderByDescending(entry => entry.CreatedAt)
                .Cast<ProfileHistoryEntry?>()
                .FirstOrDefault();
        }

        if (latest is not { } entry)
        {
            return null;
        }

        string content = File.ReadAllText(GetProfileHistoryPath(entry.ProfileId, entry.VersionId));
        string actualHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        if (!StringComparer.Ordinal.Equals(actualHash, entry.ContentSha256))
        {
            throw new InvalidDataException("Profile history content hash does not match its catalog entry.");
        }

        return content;
    }

    /// <summary>Restores or removes a profile source after durable catalog persistence fails.</summary>
    private async Task CompensateImportedConfigurationAsync(
        string profileId,
        string profileName,
        string? previousConfiguration,
        bool applyRuntime,
        Exception catalogFailure,
        string failureMessage)
    {
        try
        {
            if (previousConfiguration is null)
            {
                await _runtime
                    .DeleteImportedProfileAsync(profileId, CancellationToken.None)
                    .ConfigureAwait(false);
                return;
            }

            ProfileCatalogRuntimeImportResult restored = await _runtime.ImportProfileContentAsync(
                profileId, profileName, previousConfiguration, applyRuntime, null,
                token => _coreConfiguration.ImportProfileConfigurationAsync(profileId, profileName, previousConfiguration, token),
                CancellationToken.None).ConfigureAwait(false);
            if (!restored.IsApplied)
            {
                throw new InvalidOperationException("The previous profile source could not be restored.");
            }
        }
        catch (Exception compensationFailure) when (!ExceptionGraphClassifier.IsProcessFatal(compensationFailure))
        {
            throw new AggregateException(failureMessage, catalogFailure, compensationFailure);
        }
    }

    /// <summary>Deletes staged profile text that a process exit left between staging and promotion.</summary>
    /// <remarks>
    /// Staging, promotion and this cleanup all run inside the catalog's mutation gate, so no staged file can
    /// belong to a live transaction here. The text is a complete profile including node credentials, and the
    /// transaction that owned it ended with the process; keeping it would only retain secrets nobody tracks.
    /// </remarks>
    private void SweepInterruptedHistoryStaging()
    {
        string pendingDirectory = Path.Combine(_historyRoot, ".pending");
        if (!Directory.Exists(pendingDirectory))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(pendingDirectory, "*.yaml"))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                TryAppendMaintenanceWarning(
                    "A profile version staged by an interrupted import could not be removed; cleanup retries at the next start.",
                    exception);
            }
        }
    }

    /// <summary>Stages configuration text before the core import can mutate the current profile.</summary>
    private PendingProfileHistory StageProfileHistory(string profileId, string configurationText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        ArgumentNullException.ThrowIfNull(configurationText);

        string pendingDirectory = Path.Combine(_historyRoot, ".pending");
        Directory.CreateDirectory(pendingDirectory);
        string versionId = Guid.NewGuid().ToString("N");
        string pendingPath = Path.Combine(pendingDirectory, versionId + ".yaml");
        DurableAtomicFile.WriteAllTextDurably(pendingPath, configurationText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        string contentSha256 = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(configurationText)));
        return new PendingProfileHistory(profileId, versionId, DateTimeOffset.Now, pendingPath, contentSha256);
    }

    /// <summary>Promotes staged text and records a successful immutable profile version.</summary>
    private ProfileHistoryCommit FinalizeProfileHistory(
        ProfileCatalogDocument document,
        PendingProfileHistory pendingHistory,
        ProfileImportResult importResult,
        string sourceName,
        ProfileHistoryApplyOutcome applyOutcome)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sourceName);
        if (!StringComparer.Ordinal.Equals(pendingHistory.ProfileId, importResult.ProfileId))
        {
            DeletePendingHistory(pendingHistory);
            throw new InvalidOperationException("Imported profile identifier does not match the staged profile history.");
        }

        if (applyOutcome != ProfileHistoryApplyOutcome.RollbackApplied
            && pendingHistory.ProfileId.StartsWith("subscription-", StringComparison.Ordinal)
            && HasIdenticalSubscriptionHistory(document, pendingHistory))
        {
            DeletePendingHistory(pendingHistory);
            return new ProfileHistoryCommit(null, []);
        }

        string historyPath = GetProfileHistoryPath(pendingHistory.ProfileId, pendingHistory.VersionId);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(historyPath)!);
            File.Move(pendingHistory.PendingPath, historyPath);
        }
        catch (Exception promotionFailure) when (!ExceptionGraphClassifier.IsProcessFatal(promotionFailure))
        {
            // The staged text is owned by this transaction until it is promoted; never leave it behind.
            try
            {
                DeletePendingHistory(pendingHistory);
            }
            catch (Exception cleanupFailure) when (!ExceptionGraphClassifier.IsProcessFatal(cleanupFailure))
            {
                TryAppendMaintenanceWarning("A staged profile history file could not be removed.", cleanupFailure);
            }

            throw;
        }

        document.History.Add(new ProfileHistoryEntry(
            pendingHistory.VersionId,
            pendingHistory.ProfileId,
            pendingHistory.CreatedAt,
            sourceName,
            importResult.NodeCount,
            importResult.RuleCount,
            pendingHistory.ContentSha256,
            applyOutcome));
        IReadOnlyList<string> obsoletePaths = PruneProfileHistory(document, pendingHistory.ProfileId);
        return new ProfileHistoryCommit(historyPath, obsoletePaths);
    }

    // Never suppress a fresh recovery copy if the last version has disappeared or been damaged.
    private bool HasIdenticalSubscriptionHistory(ProfileCatalogDocument document, PendingProfileHistory pending)
    {
        ProfileHistoryEntry previous = document.History.LastOrDefault(entry => entry.ProfileId == pending.ProfileId);
        if (previous.ContentSha256 != pending.ContentSha256)
        {
            return false;
        }

        try
        {
            using FileStream stream = File.OpenRead(GetProfileHistoryPath(previous.ProfileId, previous.VersionId));
            return stream.Length <= MaxProfileConfigurationBytes
                && Convert.ToHexStringLower(SHA256.HashData(stream)) == pending.ContentSha256;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    /// <summary>Retains only the newest bounded set of versions for one profile.</summary>
    private IReadOnlyList<string> PruneProfileHistory(ProfileCatalogDocument document, string profileId)
    {
        List<ProfileHistoryEntry> obsoleteEntries = [.. document.History
            .Where(entry => StringComparer.Ordinal.Equals(entry.ProfileId, profileId))
            .OrderByDescending(entry => entry.CreatedAt)
            .Skip(MaxProfileHistoryEntriesPerProfile)];
        List<string> obsoletePaths = [];
        foreach (ProfileHistoryEntry entry in obsoleteEntries)
        {
            document.History.Remove(entry);
            obsoletePaths.Add(GetProfileHistoryPath(entry.ProfileId, entry.VersionId));
        }

        return obsoletePaths;
    }

    private void CompleteProfileHistoryCommit(ProfileHistoryCommit commit)
    {
        try
        {
            foreach (string obsoletePath in commit.ObsoletePaths)
            {
                try
                {
                    File.Delete(obsoletePath);
                }
                catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
                {
                    TryAppendMaintenanceWarning(
                        "An obsolete profile history file could not be removed.",
                        exception);
                }
            }
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            TryAppendMaintenanceWarning(
                "Profile history post-commit maintenance did not complete.",
                exception);
        }
    }

    private void TryAppendMaintenanceWarning(string message, Exception exception)
    {
        try
        {
            _log.AppendLog(
                "Warning",
                "Profiles",
                message,
                exception.GetType().Name);
        }
        catch (Exception loggingFailure) when (!ExceptionGraphClassifier.IsProcessFatal(loggingFailure))
        {
            // Post-commit maintenance and its diagnostics must never reopen a committed transaction.
        }
    }

    private void RollbackProfileHistoryCommit(ProfileHistoryCommit commit)
    {
        if (commit.NewHistoryPath is null) { return; }
        try
        {
            File.Delete(commit.NewHistoryPath);
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            TryAppendMaintenanceWarning(
                "A profile history rollback file could not be removed.",
                exception);
        }
    }

    /// <summary>Deletes a staged history file after import failure.</summary>
    private static void DeletePendingHistory(PendingProfileHistory pendingHistory)
    {
        File.Delete(pendingHistory.PendingPath);
    }

    /// <summary>Builds a path from generated identifiers without placing user text in a path segment.</summary>
    private string GetProfileHistoryPath(string profileId, string versionId)
    {
        if (!Guid.TryParseExact(versionId, "N", out _))
        {
            throw new InvalidDataException("Profile history version identifier is invalid.");
        }

        string profileDirectoryName = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(profileId))).ToLowerInvariant();
        return Path.Combine(_historyRoot, profileDirectoryName, versionId + ".yaml");
    }

    /// <summary>Removes retained configuration versions for a deleted profile.</summary>
    private bool TryDeleteProfileHistoryDirectory(string profileId)
    {
        string samplePath = GetProfileHistoryPath(profileId, Guid.Empty.ToString("N"));
        string? profileDirectory = Path.GetDirectoryName(samplePath);
        try
        {
            if (!string.IsNullOrWhiteSpace(profileDirectory) && Directory.Exists(profileDirectory))
            {
                Directory.Delete(profileDirectory, recursive: true);
            }

            return true;
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            TryAppendMaintenanceWarning(
                "Deleted profile history could not be removed.",
                exception);
            return false;
        }
    }
}
