using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Finds a profile by stable identifier in an already-loaded document.</summary>
    private static bool TryFindProfile(
        ProfileCatalogDocument document,
        string profileId,
        out ConfigurationProfile profile)
    {
        foreach (ConfigurationProfile candidate in document.Profiles)
        {
            if (StringComparer.Ordinal.Equals(candidate.Id, profileId))
            {
                profile = candidate;
                return true;
            }
        }

        profile = default;
        return false;
    }

    /// <summary>Upserts an imported profile row into the catalog document.</summary>
    /// <param name="document">Catalog document to mutate. Must not be null.</param>
    /// <param name="importResult">Import result used for profile metadata.</param>
    /// <param name="sourceName">Profile source display name. Must not be null.</param>
    private void UpsertImportedProfile(ProfileCatalogDocument document, ProfileImportResult importResult, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sourceName);

        ConfigurationProfile profile = new(
            importResult.ProfileId,
            importResult.ProfileName,
            sourceName,
            ProfileStatusText.Available,
            DateTimeOffset.Now,
            importResult.NodeCount,
            importResult.RuleCount,
            false);

        document.PendingCleanupProfileIds.RemoveAll(id =>
            StringComparer.Ordinal.Equals(id, profile.Id));

        for (int index = 0; index < document.Profiles.Count; index++)
        {
            if (StringComparer.Ordinal.Equals(document.Profiles[index].Id, profile.Id))
            {
                document.Profiles[index] = profile;
                return;
            }
        }

        document.Profiles.Add(profile);
    }

    /// <summary>Updates one link status in an already-loaded catalog document.</summary>
    /// <param name="document">Catalog document to mutate. Must not be null.</param>
    /// <param name="linkId">Stable link identifier. Must not be null.</param>
    /// <param name="status">New link status. Must not be null.</param>
    /// <param name="markSuccessfulUpdate">Whether to record the current time as a completed update.</param>
    /// <param name="usage">Metadata committed with a successful download; failure paths retain prior metadata.</param>
    private static void UpdateLinkStatus(
        ProfileCatalogDocument document,
        string linkId,
        string status,
        bool markSuccessfulUpdate = false,
        SubscriptionUsage? usage = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(linkId);
        ArgumentNullException.ThrowIfNull(status);

        for (int index = 0; index < document.Links.Count; index++)
        {
            ProfileSubscriptionLink link = document.Links[index];
            if (!StringComparer.Ordinal.Equals(link.Id, linkId))
            {
                continue;
            }

            document.Links[index] = link with
            {
                LastUpdatedAt = markSuccessfulUpdate ? DateTimeOffset.Now : link.LastUpdatedAt,
                Status = status,
                Usage = markSuccessfulUpdate ? usage : link.Usage,
            };
            return;
        }
    }

    /// <summary>Updates one profile status and metrics when the profile exists.</summary>
    /// <param name="profileId">Stable profile identifier. Must not be null.</param>
    /// <param name="status">New profile status. Must not be null.</param>
    /// <param name="nodeCount">Current node count.</param>
    /// <param name="ruleCount">Current rule count.</param>
    /// <returns>True when the profile exists and was updated; otherwise false.</returns>
    private bool TryUpdateProfileStatus(string profileId, string status, int nodeCount, int ruleCount)
    {
        ArgumentNullException.ThrowIfNull(profileId);
        ArgumentNullException.ThrowIfNull(status);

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

                document.Profiles[index] = profile with
                {
                    Status = status,
                    UpdatedAt = DateTimeOffset.Now,
                    NodeCount = nodeCount,
                    RuleCount = ruleCount,
                };
                SaveDocument(document);
                return true;
            }

            return false;
        }
    }

    /// <summary>Reads the active profile identifier, normalizing missing values to the built-in profile.</summary>
    /// <returns>Active profile identifier; never null.</returns>
    private string GetActiveProfileId()
    {
        string activeProfileId = _settings.ActiveProfileId;
        return string.IsNullOrWhiteSpace(activeProfileId) ? ProfileCatalogIds.BuiltInDirect : activeProfileId;
    }

    private Task<string> ReadObservedActiveProfileIdAsync(CancellationToken cancellationToken) =>
        _runtime.ReadActiveProfileIdAsync(GetActiveProfileId(), cancellationToken);

    /// <summary>Loads the profile catalog document from disk, creating a default document when needed.</summary>
    /// <returns>Loaded profile catalog document; never null.</returns>
    private ProfileCatalogDocument LoadDocument()
    {
        return LoadDocument(GetString);
    }

    /// <summary>Loads the catalog with an explicit fallback text source.</summary>
    private ProfileCatalogDocument LoadDocument(Func<string, string> getString)
    {
        ArgumentNullException.ThrowIfNull(getString);

        if (_cachedDocument is not null)
        {
            return _cachedDocument;
        }

        bool keptUnreadableCatalogAside = false;
        _catalogUnreadable = false;
        if (File.Exists(_catalogPath))
        {
            try
            {
                string json = File.ReadAllText(_catalogPath);
                ProfileCatalogDocument? document = JsonSerializer.Deserialize<ProfileCatalogDocument>(json);
                if (document is not null)
                {
                    _cachedDocument = EnsureBuiltInProfile(document, getString);
                    return _cachedDocument;
                }

                keptUnreadableCatalogAside = QuarantineUnreadableCatalog("Profile catalog JSON is null.");
            }
            catch (JsonException exception)
            {
                _log.AppendLog("Warning", "Profiles", "Profile catalog JSON could not be read.", exception.GetType().Name);
                keptUnreadableCatalogAside = QuarantineUnreadableCatalog(exception.GetType().Name);
            }
            catch (IOException exception)
            {
                // The file may be intact and only held by another process. Serve a default catalog without
                // caching it, so the next call reads again, and refuse to save over the file until then.
                _log.AppendLog("Warning", "Profiles", "Profile catalog file could not be read.", exception.GetType().Name);
                _catalogUnreadable = true;
                return BuildDefaultDocument(getString);
            }
            if (!keptUnreadableCatalogAside)
            {
                // Read sharing does not imply delete sharing. If a scanner blocked the rename,
                // never cache a replacement that could overwrite the original after it lets go.
                _catalogUnreadable = true;
                return BuildDefaultDocument(getString);
            }
        }

        _cachedDocument = BuildDefaultDocument(getString);
        if (keptUnreadableCatalogAside)
        {
            // An established data generation must keep a catalog: snapshots of it require the file.
            try
            {
                SaveDocument(_cachedDocument);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log.AppendLog("Warning", "Profiles", "Default profile catalog could not be saved.", exception.GetType().Name);
            }
        }

        return _cachedDocument;
    }

    /// <summary>Moves a catalog that does not parse aside before the default catalog replaces it.</summary>
    /// <remarks>
    /// The catalog is the only record of the profiles, links and history the user has. The next save would
    /// overwrite an unreadable one with the default catalog, so it is kept as <c>&lt;catalog&gt;.corrupt.&lt;guid&gt;</c>,
    /// the name the settings repository uses, where support or the user can recover it.
    /// </remarks>
    /// <param name="reason">Why the catalog could not be used.</param>
    /// <returns>True when the catalog was moved aside; false when it is still in place.</returns>
    private bool QuarantineUnreadableCatalog(string reason)
    {
        string destination = $"{_catalogPath}.corrupt.{Guid.NewGuid():N}";
        try
        {
            File.Move(_catalogPath, destination);
            _log.AppendLog("Warning", "Profiles", "Unreadable profile catalog was kept aside and the default catalog was loaded.", Path.GetFileName(destination) + " (" + reason + ")");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.AppendLog("Error", "Profiles", "Unreadable profile catalog could not be kept aside. Saving is suspended.", exception.GetType().Name);
            return false;
        }
    }

    /// <summary>Saves the profile catalog document to disk and updates the in-memory cache.</summary>
    /// <param name="document">Profile catalog document to save. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    private void SaveDocument(ProfileCatalogDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        // Every save follows a load in the same lock; one that served an uncached default must not replace the file.
        if (_cachedDocument is null && _catalogUnreadable && File.Exists(_catalogPath))
        {
            throw new IOException("The profile catalog could not be read, so it is not overwritten.");
        }

        EnsureCatalogDirectoryExists();
        for (int index = 0; index < document.Profiles.Count; index++)
        {
            ConfigurationProfile profile = document.Profiles[index];
            document.Profiles[index] = profile with { Status = ProfileStatusText.Normalize(profile.Status) };
        }

        for (int index = 0; index < document.Links.Count; index++)
        {
            ProfileSubscriptionLink link = document.Links[index];
            document.Links[index] = link with { Status = SubscriptionStatusText.Normalize(link.Status) };
        }

        string json = JsonSerializer.Serialize(document, JsonOptions);
        DurableAtomicFile.WriteText(_catalogPath, json);
        _cachedDocument = document;
    }

    private static ProfileCatalogDocument CloneDocument(ProfileCatalogDocument document)
    {
        string json = JsonSerializer.Serialize(document, JsonOptions);
        return JsonSerializer.Deserialize<ProfileCatalogDocument>(json)
            ?? throw new InvalidDataException("Profile catalog clone could not be created.");
    }

    private void EnsureCatalogDirectoryExists()
    {
        string? dataDirectory = Path.GetDirectoryName(_catalogPath);
        if (!string.IsNullOrWhiteSpace(dataDirectory))
        {
            Directory.CreateDirectory(dataDirectory);
        }
    }

    /// <summary>Ensures the catalog document contains the built-in direct profile.</summary>
    /// <param name="document">Catalog document to inspect. Must not be null.</param>
    /// <param name="getString">Localization resolver for built-in profile display metadata.</param>
    /// <returns>The original document with the built-in profile inserted when necessary.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    private ProfileCatalogDocument EnsureBuiltInProfile(
        ProfileCatalogDocument document,
        Func<string, string> getString)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(getString);

        document.Profiles ??= [];
        document.Links ??= [];
        document.History ??= [];
        document.SubscriptionSchedules ??= [];
        document.PendingCleanupProfileIds ??= [];
        document.PendingCleanupProfileIds = [.. document.PendingCleanupProfileIds
            .Where(id => !string.IsNullOrWhiteSpace(id)
                && !StringComparer.Ordinal.Equals(id, ProfileCatalogIds.BuiltInDirect))
            .Distinct(StringComparer.Ordinal)];
        document.SubscriptionSchedules.RemoveAll(state =>
            state is null
            || string.IsNullOrWhiteSpace(state.LinkId)
            || !document.Links.Exists(link => StringComparer.Ordinal.Equals(link.Id, state.LinkId)));
        foreach (ProfileSubscriptionLink link in document.Links)
        {
            _ = GetOrCreateScheduleState(document, link);
        }
        RemoveObsoletePreviewProfiles(document.Profiles);

        foreach (ConfigurationProfile profile in document.Profiles)
        {
            if (StringComparer.Ordinal.Equals(profile.Id, ProfileCatalogIds.BuiltInDirect))
            {
                return document;
            }
        }

        document.Profiles.Insert(0, BuildDefaultProfile(getString));
        return document;
    }

    /// <summary>Builds the default catalog document used on first run.</summary>
    /// <returns>A catalog document containing the built-in direct profile and no user links.</returns>
    private ProfileCatalogDocument BuildDefaultDocument(Func<string, string> getString)
    {
        ArgumentNullException.ThrowIfNull(getString);

        return new ProfileCatalogDocument
        {
            Profiles =
            [
                BuildDefaultProfile(getString),
            ],
            Links = [],
            History = [],
            SubscriptionSchedules = [],
            PendingCleanupProfileIds = [],
        };
    }

    /// <summary>Removes obsolete preview profiles from catalogs created by earlier development builds.</summary>
    /// <param name="profiles">Mutable catalog profile list. Must not be null.</param>
    private static void RemoveObsoletePreviewProfiles(List<ConfigurationProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        profiles.RemoveAll(profile => StringComparer.Ordinal.Equals(profile.Id, ObsoleteSampleProfileId));
    }

    /// <summary>Builds the built-in direct profile.</summary>
    /// <returns>The built-in direct profile row.</returns>
    private ConfigurationProfile BuildDefaultProfile(Func<string, string> getString)
    {
        ArgumentNullException.ThrowIfNull(getString);

        return new ConfigurationProfile(
            ProfileCatalogIds.BuiltInDirect,
            getString("ProfileCatalog.BuiltInDirect.Name"),
            "Clash#",
            ProfileStatusText.Available,
            DateTimeOffset.Now,
            0,
            1,
            false);
    }
}
