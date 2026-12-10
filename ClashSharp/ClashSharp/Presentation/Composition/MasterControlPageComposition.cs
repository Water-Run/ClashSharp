using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Infrastructure.Networking;
using ClashSharp.Model;
using ClashSharp.Presentation.Adapters;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.Service;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Composition;

/// <summary>Injected dependencies used by the master-control view's platform-only interactions.</summary>
internal sealed record MasterControlPageDependencies(
    MasterControlViewModel ViewModel,
    Func<string, string> GetString,
    IApplicationErrorSink ErrorSink,
    MasterControlTileActionSession TileActions,
    IStartupGuidePresenter StartupGuide,
    Func<Microsoft.UI.Xaml.XamlRoot, CancellationToken, Task> ShowStartupConflicts,
    DataPackageDialogPresenter DataPackages,
    MasterInfoTileEditorPresenter TileEditor,
    MasterHeroStatusEditorPresenter HeroEditor,
    MasterControlDiagnosticsPresenter Diagnostics,
    Func<Action, IDisposable> SubscribeToDataChanges,
    Func<Guid?> GetDataGenerationId);

/// <summary>Builds the explicit dependency graph for the master-control page.</summary>
internal static class MasterControlPageComposition
{
    private static readonly HttpClient ReleaseHttpClient = GitHubReleaseUpdateChecker.CreateHttpClient();

    /// <summary>Creates one page dependency graph from the AppHost-owned page context.</summary>
    public static MasterControlPageDependencies Create(
        PageCompositionContext context,
        Action<string>? navigateToPage = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        AppSettingsService settings = context.Settings;
        LocalizationService localization = context.Localization;
        ApplicationActionService applicationActions = context.ApplicationActions;
        StartupConflictDetectionService conflictDetection = context.StartupConflicts;
        ProxyNodeCatalogService proxyNodes = context.ProxyNodes;
        ProxyLatencyService proxyLatency = context.ProxyLatency;
        ICoreConfigurationStore coreConfiguration = context.CoreConfiguration;
        StartupRestoreFallbackService startupRestoreFallback = context.StartupRestoreFallback;
        IProfileCatalog profileCatalog = context.Profiles;
        ILogStorage logStorage = context.LogStorage;
        MihomoCoreService mihomoCore = context.MihomoCore;
        MihomoServiceManager mihomoServiceManager = context.MihomoService;
        RuntimeTrafficRateService runtimeTrafficRate = context.RuntimeTraffic;
        IApplicationErrorSink errorSink = context.ErrorSink;
        MasterControlTileActionSession tileActions = new(errorSink);
        IMasterControlRuntimeSnapshotSource runtimeSnapshotSource = new MasterControlRuntimeSnapshotSource(
            () => coreConfiguration.ObserveRuntimeConfigurationIntegrity() is { IsKnown: true, AppliedPlan: { } plan }
                ? plan.ProfileId : string.Empty,
            coreConfiguration.GetState,
            profileId => coreConfiguration.TryReadProfileConfigurationText(
                profileId,
                out string? configurationText)
                    ? configurationText
                    : null,
            profileCatalog,
            logStorage,
            localization.GetString,
            mihomoServiceManager.GetLatestStatus,
            startupRestoreFallback.GetStatusAsync,
            runtimeTrafficRate.GetLatestSnapshot,
            context.TriggerPresentation.GetSummary,
            GetWorkingSetBytes,
            () => mihomoCore.IsRunning && !mihomoCore.HasOwnershipFault,
            () => settings.TransparentProxyEnabled
                && settings.CurrentMode is ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover,
            coreConfiguration.ObserveRuntimeConfigurationIntegrity);
        DashboardNetworkProbe networkProbe = new(() =>
        {
            WindowsProxyState proxy = context.WindowsProxy.GetCurrentState();
            HttpClientHandler handler = new() { UseProxy = proxy.IsEnabled };
            if (proxy.IsEnabled && !proxy.ProxyServer.Contains(';', StringComparison.Ordinal)
                && Uri.TryCreate($"http://{proxy.ProxyServer}", UriKind.Absolute, out Uri? address))
            {
                handler.Proxy = new WebProxy(address);
            }
            return new HttpClient(handler);
        });
        MasterControlViewModel viewModel = new(
            new MasterControlLocalizationAdapter(localization, context.CreateDisplayFormatter()),
            new MasterControlCoreAdapter(mihomoCore),
            new MasterControlWindowsProxyAdapter(context.WindowsProxy),
            new MasterControlSettingsAdapter(settings),
            new MasterControlTakeoverAdapter(applicationActions),
            new MasterControlLogAdapter(logStorage),
            new MasterInfoTileLayoutService(settings),
            new MasterHeroStatusLayoutService(settings),
            errorSink,
            tileActions.ExecuteAsync,
            tileActions.RunAsync,
            new MasterControlTrayStatusAdapter(context.TrayStatus),
            new MasterControlRuntimeAdapter(runtimeSnapshotSource, context.NetworkState),
            new MasterControlActionsAdapter(applicationActions),
            mode => applicationActions.PublishProxyModeAppliedAsync(mode, CancellationToken.None),
            getRuntimeTrafficAsync: runtimeTrafficRate.GetSnapshotAsync,
            probeWebsiteAsync: networkProbe.CheckWebsiteAsync,
            probePublicIpAsync: networkProbe.GetPublicIpAsync,
            updateChecker: new GitHubReleaseUpdateChecker(ReleaseHttpClient, ApplicationVersion.Current),
            navigateToPage: navigateToPage, notifications: context.Notifications);

        return new MasterControlPageDependencies(
            viewModel,
            localization.GetString,
            errorSink,
            tileActions,
            context.StartupGuide.Create(errorSink, navigateToPage),
            async (xamlRoot, cancellationToken) =>
            {
                IReadOnlyList<StartupConflictIssue> issues = await conflictDetection
                    .CheckConflictsAsync(settings.MixedPort, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                await StartupConflictDialogPresenter.ShowAsync(
                    xamlRoot,
                    issues,
                    localization.GetString,
                    errorSink,
                    cancellationToken);
            },
            new DataPackageDialogPresenter(SettingsPageComposition.CreateOperations(context), localization.GetString),
            new MasterInfoTileEditorPresenter(viewModel, localization.GetString, errorSink),
            new MasterHeroStatusEditorPresenter(viewModel, localization.GetString, tileActions, errorSink),
            new MasterControlDiagnosticsPresenter(viewModel, localization.GetString, errorSink, proxyNodes.GetNodes,
                new ProxyLatencyTesterAdapter(proxyLatency, context.Notifications).TestNodesAsync, context.MainlandChinaTextDisplay.Apply),
            changed => new DataGenerationSubscription(settings, changed),
            settings.GetBoundDataGenerationId);
    }

    private static long GetWorkingSetBytes()
    {
        using Process process = Process.GetCurrentProcess();
        return process.WorkingSet64;
    }
}
