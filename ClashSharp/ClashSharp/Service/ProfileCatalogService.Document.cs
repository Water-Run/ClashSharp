using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security;
using System.Security.Cryptography;
using System.Text;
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
            }
            catch (JsonException exception)
            {
                _log.AppendLog("Warning", "Profiles", "Profile catalog JSON could not be read.", exception.Message);
            }
            catch (IOException exception)
            {
                _log.AppendLog("Warning", "Profiles", "Profile catalog file could not be read.", exception.Message);
            }
        }

        _cachedDocument = BuildDefaultDocument(getString);
        return _cachedDocument;
    }

    /// <summary>Saves the profile catalog document to disk and updates the in-memory cache.</summary>
    /// <param name="document">Profile catalog document to save. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    private void SaveDocument(ProfileCatalogDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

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
