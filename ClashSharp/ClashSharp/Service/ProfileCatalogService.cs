using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Provides active profile settings for profile catalog rows.</summary>
internal interface IProfileCatalogSettings
{
    /// <summary>Gets the configured selection for catalog metadata; mutations independently observe the installed profile.</summary>
    string ActiveProfileId { get; }

    /// <summary>Awaits durable publication of an active profile identifier.</summary>
    Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken);
}

internal interface IProfileCatalogAdmittedSettings
{
    Task SetActiveProfileAdmittedAsync(
        MutationAdmissionLease admissionLease,
        string profileId,
        CancellationToken cancellationToken);
}

/// <summary>Imports, validates, and ensures profile configuration files.</summary>
internal interface IProfileCatalogCoreConfiguration
{
    /// <summary>Imports a downloaded or local configuration profile.</summary>
    Task<ProfileImportResult> ImportProfileConfigurationAsync(
        string profileId,
        string profileName,
        string configurationText,
        CancellationToken cancellationToken);

    /// <summary>Reads the currently committed source for one imported profile.</summary>
    Task<string?> ReadImportedProfileConfigurationAsync(
        string profileId,
        CancellationToken cancellationToken);

    /// <summary>Ensures the built-in default configuration exists.</summary>
    CoreConfigurationState EnsureDefaultConfiguration();

    /// <summary>Validates an already imported profile.</summary>
    Task<ProfileImportResult> ValidateImportedProfileAsync(string profileId, CancellationToken cancellationToken);
}

/// <summary>Persists profile catalog warning logs.</summary>
internal interface IProfileCatalogLog
{
    /// <summary>Appends a profile catalog log entry.</summary>
    void AppendLog(string level, string category, string message, string? detail);
}

/// <summary>Applies explicit profile candidates through the sole live runtime owner.</summary>
internal interface IProfileCatalogRuntime
{
    /// <summary>Reads the independently installed profile identity; isolated adapters can supply their configured identity.</summary>
    string ReadInstalledProfileId(string configuredProfileId) => configuredProfileId;

    Task<string> ReadActiveProfileIdAsync(string configuredProfileId, CancellationToken cancellationToken) =>
        Task.FromResult(configuredProfileId);

    Task<bool> ApplyProfileAsync(string profileId, CancellationToken cancellationToken);

    async Task<ProfileActivationResult> ApplyProfileDetailedAsync(string profileId, CancellationToken cancellationToken) =>
        new(await ApplyProfileAsync(profileId, cancellationToken).ConfigureAwait(false));

    Task<bool> RefreshTunProvidersAsync(TunProviderRefresh request, CancellationToken cancellationToken);

    Task<ProfileCatalogRuntimeImportResult> ImportAndApplyProfileAsync(
        string profileId,
        string profileName,
        string configurationText,
        CancellationToken cancellationToken);

    Task<bool> DeleteImportedProfileAsync(string profileId, CancellationToken cancellationToken);

    /// <summary>Checks live-edit permission while the runtime owns source promotion and any live application.</summary>
    async Task<ProfileCatalogRuntimeImportResult> ImportProfileContentAsync(
        string profileId, string profileName, string content, bool expectedActive,
        Func<bool>? mayEditActive, Func<CancellationToken, Task<ProfileImportResult>> importInactive,
        CancellationToken cancellationToken, bool protectDownloadedRoutes = false)
    {
        if (expectedActive && mayEditActive is not null && !mayEditActive())
        {
            throw new UnauthorizedAccessException("Active profile editing requires proxy control.");
        }
        return expectedActive
            ? (await ImportAndApplyProfileAsync(profileId, profileName, content, cancellationToken).ConfigureAwait(false)) with { WasActive = true }
            : new(await importInactive(cancellationToken).ConfigureAwait(false), true);
    }
}

/// <summary>Combined active-profile source import and live-apply outcome.</summary>
internal readonly record struct ProfileCatalogRuntimeImportResult(
    ProfileImportResult Profile,
    bool IsApplied)
{
    public bool WasActive { get; init; }
}

/// <summary>Localized fallback text captured before background profile-catalog aggregation.</summary>
internal readonly record struct ProfileCatalogFallbackStrings(
    string BuiltInProfileName,
    string AvailableStatus);

/// <summary>Profile and subscription counts normalized with production catalog semantics.</summary>
internal readonly record struct ProfileCatalogSummary(
    int ProfileCount,
    int SubscriptionCount,
    string ActiveProfileName = "",
    ProfileSubscriptionLink? ActiveSubscription = null,
    DateTimeOffset? ActiveProfileUpdatedAt = null);

/// <summary>Provides local configuration profile and subscription-link data for WinUI pages.</summary>
/// <remarks>
/// Invariants: At least one built-in profile is always available.
/// Thread safety: Public members serialize mutable state through a private lock.
/// Side effects: Reads and writes the local profile catalog JSON file; persists active profile selection to application settings.
/// </remarks>
public sealed partial class ProfileCatalogService : IProfileCatalog, IAsyncDisposable
{
    private readonly RepositoryOperationLifetime _operations;

    /// <summary>Synchronization object guarding active profile mutations for this service lifetime.</summary>
    private readonly object _syncLock = new();

    /// <summary>Absolute path to the profile catalog JSON file.</summary>
    private readonly string _catalogPath;

    /// <summary>Absolute root containing immutable profile configuration versions.</summary>
    private readonly string _historyRoot;

    /// <summary>Cached catalog document loaded from disk during this service lifetime.</summary>
    private ProfileCatalogDocument? _cachedDocument;

    // Set while the catalog file exists but could not be read; see LoadDocument and SaveDocument.
    private bool _catalogUnreadable;

    /// <summary>Per-link leases span download through durable commit and release idle keys after their last waiter.</summary>
    private readonly ProfileOperationGate _subscriptionUpdateGates = new();

    /// <summary>Serializes live profile activation, active updates, rollback, and deletion.</summary>
    private readonly SemaphoreSlim _profileMutationGate = new(1, 1);

    private readonly IProfileCatalogSettings _settings;

    private readonly IProfileCatalogAdmittedSettings? _admittedSettings;

    private readonly IProfileCatalogCoreConfiguration _coreConfiguration;

    private readonly IProfileCatalogLog _log;

    private readonly IProfileCatalogRuntime _runtime;

    private readonly IProfileCatalogMutationCoordinator _mutationCoordinator;

    private readonly Func<string, string> _getString;

    /// <summary>Bounds the complete download, including streamed response content.</summary>
    private readonly TimeSpan _subscriptionDownloadTimeout;

    /// <summary>Obsolete preview profile identifier removed from early catalog builds.</summary>
    private const string ObsoleteSampleProfileId = "sample-rule-profile";

    /// <summary>Maximum accepted local or subscription profile size in bytes.</summary>
    private const int MaxProfileConfigurationBytes = 4 * 1024 * 1024;

    private const int MaxSubscriptionDownloadBytes = MaxProfileConfigurationBytes;

    /// <summary>Maximum retained successful versions for each profile.</summary>
    private const int MaxProfileHistoryEntriesPerProfile = 20;

    /// <summary>Minimum accepted automatic subscription update interval.</summary>
    private const int MinSubscriptionUpdateIntervalHours = 1;

    /// <summary>Maximum accepted automatic subscription update interval.</summary>
    private const int MaxSubscriptionUpdateIntervalHours = 24 * 365;

    private static readonly TimeSpan MinimumSubscriptionRetryDelay = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan MaximumSubscriptionRetryDelay = TimeSpan.FromHours(6);

    // A valid Retry-After may extend the local backoff, but a server cannot silence updates indefinitely.
    private static readonly TimeSpan MaximumServerRetryDelay = TimeSpan.FromDays(1);

    // How far the clock may step back after a schedule was set before the schedule counts as set by a wrong clock.
    private static readonly TimeSpan ScheduleClockCorrectionAllowance = TimeSpan.FromHours(1);

    /// <summary>Shared HTTP connections with request-scoped recovery from a refused loopback proxy.</summary>
    private readonly SubscriptionHttpTransport _subscriptionTransport;

    /// <summary>Shared serializer settings for human-readable catalog persistence.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    /// <summary>Initializes the profile catalog service.</summary>
    internal ProfileCatalogService(
        string catalogPath,
        string historyRoot,
        IProfileCatalogSettings settings,
        IProfileCatalogCoreConfiguration coreConfiguration,
        IProfileCatalogRuntime runtime,
        IProfileCatalogLog log,
        Func<string, string> getString,
        IProfileCatalogMutationCoordinator mutationCoordinator,
        TimeSpan? subscriptionDownloadTimeout = null,
        SubscriptionHttpTransport? subscriptionTransport = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(historyRoot);

        _catalogPath = Path.GetFullPath(catalogPath);
        _historyRoot = Path.GetFullPath(historyRoot);
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _admittedSettings = settings as IProfileCatalogAdmittedSettings;
        _coreConfiguration = coreConfiguration ?? throw new ArgumentNullException(nameof(coreConfiguration));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        _mutationCoordinator = mutationCoordinator
            ?? throw new ArgumentNullException(nameof(mutationCoordinator));
        _subscriptionDownloadTimeout = subscriptionDownloadTimeout ?? TimeSpan.FromSeconds(30);
        _subscriptionTransport = subscriptionTransport ?? SubscriptionHttpTransport.Shared;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_subscriptionDownloadTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            _subscriptionDownloadTimeout, TimeSpan.FromMilliseconds(uint.MaxValue - 1));
        _operations = new RepositoryOperationLifetime(this);
    }

    /// <summary>Rejects new catalog work and waits for accepted imports, commits, and compensation to finish.</summary>
    public ValueTask DisposeAsync() => _operations.DisposeAsync();

    /// <summary>Verifies generation-owned catalog storage without replacing a missing or corrupt published catalog with defaults.</summary>
    internal void OpenGenerationStorage(bool allowCreate)
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            ProfileCatalogDocument document;
            try
            {
                using FileStream stream = new(_catalogPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                document = JsonSerializer.Deserialize<ProfileCatalogDocument>(stream)
                    ?? throw new InvalidDataException("The generation profile catalog contains no document.");
            }
            catch (FileNotFoundException) when (allowCreate)
            {
                SaveDocument(BuildDefaultDocument(GetString));
                return;
            }
            catch (DirectoryNotFoundException) when (allowCreate)
            {
                SaveDocument(BuildDefaultDocument(GetString));
                return;
            }

            _cachedDocument = EnsureBuiltInProfile(document, GetString);
        }
    }

    /// <summary>Returns all known configuration profiles with active-profile state applied.</summary>
    /// <returns>A read-only snapshot of known configuration profiles.</returns>
    public IReadOnlyList<ConfigurationProfile> GetProfiles()
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            ProfileCatalogDocument document = LoadDocument();
            string activeProfileId = _runtime.ReadInstalledProfileId(GetActiveProfileId());
            List<ConfigurationProfile> profiles = [];

            foreach (ConfigurationProfile profile in document.Profiles)
            {
                profiles.Add(profile with
                {
                    IsActive = StringComparer.Ordinal.Equals(profile.Id, activeProfileId),
                    Name = StringComparer.Ordinal.Equals(profile.Id, ProfileCatalogIds.BuiltInDirect)
                        ? GetString("ProfileCatalog.BuiltInDirect.Name") : profile.Name,
                    Status = ProfileStatusText.Localize(profile.Status, GetString),
                });
            }

            return profiles;
        }
    }

    /// <summary>Returns all known subscription links.</summary>
    /// <returns>A read-only snapshot of known subscription links.</returns>
    public IReadOnlyList<ProfileSubscriptionLink> GetSubscriptionLinks()
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            ProfileCatalogDocument document = LoadDocument();
            Dictionary<string, DateTimeOffset> attempts = new(StringComparer.Ordinal);
            foreach (var state in document.SubscriptionSchedules)
            {
                if (state.LastAttemptAt.HasValue || state.LastSuccessfulUpdateAt.HasValue)
                {
                    attempts.TryAdd(state.LinkId, state.NextAttemptAt);
                }
            }
            return [.. document.Links.Select(link => link with
            {
                Status = SubscriptionStatusText.Localize(link.Status, GetString),
                NextAttemptAt = link.IsEnabled && attempts.TryGetValue(link.Id, out var time) ? time : null,
            })];
        }
    }

    /// <summary>Returns retained versions for one profile, newest first.</summary>
    public IReadOnlyList<ProfileHistoryEntry> GetProfileHistory(string profileId)
    {
        using IDisposable operation = _operations.Enter();
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);

        lock (_syncLock)
        {
            return [.. LoadDocument().History
                .FindAll(entry => StringComparer.Ordinal.Equals(entry.ProfileId, profileId))
                .OrderByDescending(entry => entry.CreatedAt)];
        }
    }

    /// <summary>Returns enabled subscription links whose update interval has elapsed.</summary>
    public IReadOnlyList<ProfileSubscriptionLink> GetDueSubscriptionLinks(DateTimeOffset now)
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            ProfileCatalogDocument document = LoadDocument();
            List<ProfileSubscriptionLink> dueLinks = [];
            foreach (ProfileSubscriptionLink link in document.Links)
            {
                if (link.IsEnabled && IsAttemptDue(link, FindScheduleState(document, link.Id), now))
                {
                    dueLinks.Add(link);
                }
            }

            return dueLinks;
        }
    }

    /// <summary>Persists scheduler success or bounded retry backoff independently from visible attempt timestamps.</summary>
    private void RecordSubscriptionUpdateOutcome(
        string linkId,
        bool succeeded,
        DateTimeOffset attemptedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(linkId);
        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            RecordSubscriptionUpdateOutcome(document, linkId, succeeded, attemptedAt);
            SaveDocument(document);
        }
    }

    internal async Task RecordSubscriptionUpdateOutcomeAsync(
        string linkId,
        bool succeeded,
        DateTimeOffset attemptedAt,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        _ = await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                RecordSubscriptionUpdateOutcome(linkId, succeeded, attemptedAt);
                return Task.FromResult(true);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns normalized catalog counts without invoking this service's localization dependency.
    /// </summary>
    /// <remarks>
    /// Thread safety: Serialized by the catalog lock. The supplied strings must be captured on the
    /// localization-owning thread before this method is dispatched to a worker.
    /// </remarks>
    internal ProfileCatalogSummary GetSummary(
        ProfileCatalogFallbackStrings fallbackStrings,
        string? activeProfileId = null)
    {
        using IDisposable operation = _operations.Enter();
        lock (_syncLock)
        {
            ProfileCatalogDocument document = LoadDocument(key => key switch
            {
                "ProfileCatalog.BuiltInDirect.Name" => fallbackStrings.BuiltInProfileName,
                "ProfileCatalog.Status.Available" => fallbackStrings.AvailableStatus,
                _ => key,
            });
            ConfigurationProfile? activeProfile = document.Profiles.Find(
                profile => StringComparer.Ordinal.Equals(profile.Id, activeProfileId));
            return new ProfileCatalogSummary(
                document.Profiles.Count,
                document.Links.Count,
                activeProfile?.Name ?? string.Empty,
                document.Links.Cast<ProfileSubscriptionLink?>().FirstOrDefault(link =>
                    StringComparer.Ordinal.Equals($"subscription-{link!.Value.Id}", activeProfileId)),
                activeProfile?.UpdatedAt);
        }
    }

    private string GetString(string key)
    {
        return _getString(key);
    }

    private string FormatString(string key, params object[] args)
    {
        return string.Format(CultureInfo.CurrentCulture, GetString(key), args);
    }

    /// <summary>Serializable profile catalog document stored on disk.</summary>
    private sealed class ProfileCatalogDocument
    {
        /// <summary>Gets or sets configuration profile rows.</summary>
        /// <value>Mutable list used by the catalog service; never null after construction.</value>
        public List<ConfigurationProfile> Profiles { get; set; } = [];

        /// <summary>Gets or sets subscription link rows.</summary>
        /// <value>Mutable list used by the catalog service; never null after construction.</value>
        public List<ProfileSubscriptionLink> Links { get; set; } = [];

        /// <summary>Gets or sets immutable successful profile-version metadata.</summary>
        public List<ProfileHistoryEntry> History { get; set; } = [];

        /// <summary>Gets or sets durable automatic-update schedule state.</summary>
        public List<ProfileSubscriptionScheduleState> SubscriptionSchedules { get; set; } = [];

        /// <summary>Gets or sets durable post-catalog cleanup tombstones.</summary>
        public List<string> PendingCleanupProfileIds { get; set; } = [];
    }

    /// <summary>Durable per-link scheduler state kept separate from legacy visible timestamps.</summary>
    private sealed class ProfileSubscriptionScheduleState
    {
        public string LinkId { get; set; } = string.Empty;

        public DateTimeOffset NextAttemptAt { get; set; }

        public int ConsecutiveFailures { get; set; }

        public DateTimeOffset? LastSuccessfulUpdateAt { get; set; }

        public DateTimeOffset? LastAttemptAt { get; set; }
    }

    /// <summary>Configuration text staged until a core import succeeds.</summary>
    private readonly record struct PendingProfileHistory(
        string ProfileId,
        string VersionId,
        DateTimeOffset CreatedAt,
        string PendingPath,
        string ContentSha256);

    private readonly record struct ProfileHistoryCommit(
        string? NewHistoryPath,
        IReadOnlyList<string> ObsoletePaths);
}
