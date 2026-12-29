using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Shared singleton instance created once at type initialization.</summary>
    /// <value>A non-null <see cref="ProfileCatalogService"/> instance.</value>
    public static ProfileCatalogService Instance { get; } = ProfileCatalogServiceFactory.CreateDefault();
}

/// <summary>Creates profile catalog services with production dependencies.</summary>
internal static class ProfileCatalogServiceFactory
{
    /// <summary>Creates the default service used by profiles, links, statistics, and maintenance flows.</summary>
    public static ProfileCatalogService CreateDefault()
    {
        return CreateForDirectory(
            AppDataPathService.ResolveLocalDataDirectory(),
            new ProfileCatalogSettingsAdapter(AppSettingsService.Instance),
            new ProfileCatalogCoreConfigurationAdapter(RuntimeDataServices.Configuration),
            new ProfileCatalogRuntimeAdapter(
                RuntimeDataServices.Configuration,
                NetworkTakeoverService.Instance,
                WindowsProxyService.Instance),
            new ProfileCatalogLogAdapter(RuntimeDataServices.Logs),
            LocalizationService.Instance.GetString,
            LateBoundProfileCatalogMutationCoordinator.Instance);
    }

    /// <summary>Creates one catalog for an explicit data root with dependencies owned by the same host or generation.</summary>
    public static ProfileCatalogService CreateForDirectory(
        string dataDirectory,
        IProfileCatalogSettings settings,
        IProfileCatalogCoreConfiguration coreConfiguration,
        IProfileCatalogRuntime runtime,
        IProfileCatalogLog log,
        Func<string, string> getString,
        IProfileCatalogMutationCoordinator mutationCoordinator)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        if (!Path.IsPathFullyQualified(dataDirectory))
        {
            throw new ArgumentException("The catalog data directory must be absolute.", nameof(dataDirectory));
        }

        string root = Path.GetFullPath(dataDirectory);
        return new ProfileCatalogService(
            Path.Combine(root, "ProfileCatalog.json"),
            Path.Combine(root, "mihomo", "history"),
            settings,
            coreConfiguration,
            runtime,
            log,
            getString,
            mutationCoordinator);
    }
}

internal sealed class ProfileCatalogRuntimeAdapter(
    ICoreConfigurationStore configuration,
    NetworkTakeoverService takeover,
    WindowsProxyService proxy) : IProfileCatalogRuntime
{
    public string ReadInstalledProfileId(string configuredProfileId) =>
        configuration.ObserveRuntimeConfigurationIntegrity() is { IsKnown: true, AppliedPlan: { } plan } ? plan.ProfileId : string.Empty;

    public async Task<string> ReadActiveProfileIdAsync(string configuredProfileId, CancellationToken cancellationToken) =>
        (await takeover.ObserveNetworkSettingsAsync(configuration.ObserveRuntimeConfigurationIntegrity,
            proxy.ObserveOwnership, cancellationToken).ConfigureAwait(false)).ProfileId;

    public Task<bool> RefreshTunProvidersAsync(TunProviderRefresh request, CancellationToken cancellationToken) =>
        takeover.RefreshTunProvidersAsync(configuration, request, proxy.ObserveOwnership, cancellationToken);

    public async Task<bool> ApplyProfileAsync(string profileId, CancellationToken cancellationToken) =>
        (await ApplyProfileDetailedAsync(profileId, cancellationToken).ConfigureAwait(false)).Succeeded;

    public async Task<ProfileActivationResult> ApplyProfileDetailedAsync(string profileId, CancellationToken cancellationToken)
    {
        RuntimeConfigurationTransactionResult result = await takeover.ApplyProfileConfigurationAsync(
            configuration,
            profileId,
            proxy.ObserveOwnership,
            cancellationToken).ConfigureAwait(false);
        string? code = !result.IsApplied && result.Failure is { } failure
            && RuntimeFailureDiagnostics.TryExtractCode(failure, out string? extracted)
            ? extracted
            : null;
        return new ProfileActivationResult(result.IsApplied, code);
    }

    public async Task<ProfileCatalogRuntimeImportResult> ImportAndApplyProfileAsync(
        string profileId,
        string profileName,
        string configurationText,
        CancellationToken cancellationToken)
    {
        ProfileRuntimeConfigurationTransactionResult result = await takeover
            .ImportAndApplyProfileConfigurationAsync(
                configuration,
                profileId,
                profileName,
                configurationText,
                proxy.ObserveOwnership,
                cancellationToken)
            .ConfigureAwait(false);
        return new ProfileCatalogRuntimeImportResult(result.Profile, result.IsApplied);
    }

    public Task<bool> DeleteImportedProfileAsync(string profileId, CancellationToken cancellationToken)
    {
        return takeover.DeleteObservedProfileAsync(configuration, profileId, proxy.ObserveOwnership, cancellationToken);
    }

    public Task<ProfileCatalogRuntimeImportResult> ImportProfileContentAsync(string profileId, string profileName,
        string content, bool expectedActive, Func<bool>? mayEditActive,
        Func<CancellationToken, Task<ProfileImportResult>> importInactive, CancellationToken cancellationToken,
        bool protectDownloadedRoutes = false) =>
        takeover.ImportObservedProfileContentAsync(configuration, profileId, profileName, content,
            mayEditActive, proxy.ObserveOwnership, cancellationToken, protectDownloadedRoutes);
}

internal sealed class ProfileCatalogSettingsAdapter(AppSettingsService settings) :
    IProfileCatalogSettings,
    IProfileCatalogAdmittedSettings
{
    public string ActiveProfileId
    {
        get => settings.ActiveProfileId;
        set => settings.ActiveProfileId = value;
    }

    public Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        settings.ActiveProfileId = profileId;
        return Task.CompletedTask;
    }

    public Task SetActiveProfileAdmittedAsync(
        MutationAdmissionLease admissionLease,
        string profileId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        settings.WriteAdmitted(
            admissionLease,
            editor => editor.ActiveProfileId = profileId);
        return Task.CompletedTask;
    }
}

internal sealed class ProfileCatalogCoreConfigurationAdapter(ICoreConfigurationStore coreConfiguration) : IProfileCatalogCoreConfiguration
{
    public Task<ProfileImportResult> ImportProfileConfigurationAsync(
        string profileId,
        string profileName,
        string configurationText,
        CancellationToken cancellationToken)
    {
        return coreConfiguration.ImportProfileConfigurationAsync(profileId, profileName, configurationText, cancellationToken);
    }

    public Task<string?> ReadImportedProfileConfigurationAsync(
        string profileId,
        CancellationToken cancellationToken)
    {
        return coreConfiguration.ReadImportedProfileConfigurationAsync(profileId, cancellationToken);
    }

    public CoreConfigurationState EnsureDefaultConfiguration()
    {
        return coreConfiguration.EnsureDefaultConfiguration();
    }

    public Task<ProfileImportResult> ValidateImportedProfileAsync(string profileId, CancellationToken cancellationToken)
    {
        return coreConfiguration.ValidateImportedProfileAsync(profileId, cancellationToken);
    }
}

internal sealed class ProfileCatalogLogAdapter(ILogStorage logStorage) : IProfileCatalogLog
{
    public void AppendLog(string level, string category, string message, string? detail)
    {
        logStorage.AppendLog(level, category, message, detail);
    }
}
