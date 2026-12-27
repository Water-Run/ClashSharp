using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;

namespace ClashSharp.ViewModel;

/// <summary>Bindable view model for the about page.</summary>
/// <remarks>
/// Invariants: Static labels are available immediately and mihomo status is non-null.
/// Thread safety: Not thread-safe; intended for UI-thread binding.
/// Side effects: Commands can launch external URIs and load can probe the core binary.
/// </remarks>
internal sealed class AboutViewModel : ObservableObject, ILocalizedPresentation
{
    /// <summary>Refreshes current page text without reloading data or changing user choices.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PageTitleText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(InformationTitleText));
        OnPropertyChanged(nameof(AppDescriptionText));
        OnPropertyChanged(nameof(AppNameText));
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(VersionSummaryText));
        OnPropertyChanged(nameof(VersionLabelText));
        OnPropertyChanged(nameof(RuntimeTitleText));
        OnPropertyChanged(nameof(RuntimeValueText));
        OnPropertyChanged(nameof(AuthorTitleText));
        OnPropertyChanged(nameof(AuthorValueText));
        OnPropertyChanged(nameof(OpenSourceTitleText));
        OnPropertyChanged(nameof(OpenSourceDescriptionText));
        OnPropertyChanged(nameof(ProtocolTitleText));
        OnPropertyChanged(nameof(ProtocolValueText));
        OnPropertyChanged(nameof(LicenseTitleText));
        OnPropertyChanged(nameof(LicenseValueText));
        OnPropertyChanged(nameof(LicenseNoticeText));
        OnPropertyChanged(nameof(GitHubTitleText));
        OnPropertyChanged(nameof(GitHubDescriptionText));
        OnPropertyChanged(nameof(GitHubButtonText));
        OnPropertyChanged(nameof(UpdateTitleText));
        OnPropertyChanged(nameof(UpdateDescriptionText));
        OnPropertyChanged(nameof(OpenReleasesButtonText));
        OnPropertyChanged(nameof(MihomoTitleText));
        OnPropertyChanged(nameof(MihomoDescriptionText));
        OnPropertyChanged(nameof(MihomoButtonText));
        OnPropertyChanged(nameof(ProxyInformationTitleText));
        OnPropertyChanged(nameof(ProxyInformationDescriptionText));
        OnPropertyChanged(nameof(ProxyInformationButtonText));
        OnPropertyChanged(nameof(ProxyEntryText));
        OnPropertyChanged(nameof(CoreTitleText));
        OnPropertyChanged(nameof(BuildTimeTitleText));
        OnPropertyChanged(nameof(BuildTimeValueText));
        OnPropertyChanged(nameof(LocalProxyValueText));
        OnPropertyChanged(nameof(CopyText));
        OnPropertyChanged(nameof(CopiedText));
        OnPropertyChanged(nameof(CopyFailedText));
        OnPropertyChanged(nameof(RelatedTitleText));
        RefreshCoreStatusText();
        RefreshUpdateStatusText();
    }

    /// <summary>Clash# repository URL.</summary>
    private static readonly Uri GitHubUri = new("https://github.com/Water-Run/ClashSharp");

    private static readonly Uri LicenseUri = new("https://github.com/Water-Run/ClashSharp/blob/main/LICENSE");

    /// <summary>mihomo upstream repository URL.</summary>
    private static readonly Uri MihomoUri = new("https://github.com/MetaCubeX/mihomo");

    /// <summary>Localization provider used by this view model.</summary>
    private readonly IDisplayPageLocalization _localization;

    /// <summary>Core provider used by status loading.</summary>
    private readonly IAboutCore _core;

    /// <summary>Read-only application release checker.</summary>
    private readonly IApplicationUpdateChecker _updateChecker;

    /// <summary>URI launcher used by link commands.</summary>
    private readonly IUriLauncher _launcher;
    private readonly IUserOperationNotifications? _notifications;

    /// <summary>Backing field for <see cref="MihomoStatusText"/>.</summary>
    private string _mihomoStatusText = string.Empty;

    /// <summary>Backing field for <see cref="UpdateStatusText"/>.</summary>
    private string _updateStatusText = string.Empty;
    private string? _coreVersion;
    private bool _coreProbeFinished;
    private ApplicationUpdateCheckResult? _updateResult;
    private int? _mixedPort;
    private readonly string? _sourceRevision;
    private readonly DateTimeOffset? _buildTimestamp;

    /// <summary>Initializes an about view model.</summary>
    /// <param name="localization">Localization provider. Must not be null.</param>
    /// <param name="core">Core provider. Must not be null.</param>
    /// <param name="updateChecker">Read-only release checker. Must not be null.</param>
    /// <param name="launcher">URI launcher. Must not be null.</param>
    /// <param name="errorSink">Boundary sink for unexpected command failures. Must not be null.</param>
    /// <param name="notifications">User-policy update notifications.</param>
    /// <param name="sourceRevision">Abbreviated source commit stamped into the build, when known.</param>
    /// <param name="buildTimestamp">UTC build instant stamped into the build, when known.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public AboutViewModel(
        IDisplayPageLocalization localization,
        IAboutCore core,
        IApplicationUpdateChecker updateChecker,
        IUriLauncher launcher,
        IApplicationErrorSink errorSink,
        IUserOperationNotifications? notifications = null,
        string? sourceRevision = null,
        DateTimeOffset? buildTimestamp = null)
    {
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _updateChecker = updateChecker ?? throw new ArgumentNullException(nameof(updateChecker));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _notifications = notifications;
        _sourceRevision = string.IsNullOrWhiteSpace(sourceRevision) ? null : sourceRevision;
        _buildTimestamp = buildTimestamp;
        ArgumentNullException.ThrowIfNull(errorSink);
        RefreshCoreStatusText();
        RefreshUpdateStatusText();
        OpenGitHubCommand = new AsyncRelayCommand(
            (_, token) => _launcher.LaunchAsync(GitHubUri, token),
            errorSink,
            operationName: "about-open-github");
        OpenLicenseCommand = new AsyncRelayCommand(
            (_, token) => _launcher.LaunchAsync(LicenseUri, token),
            errorSink,
            operationName: "about-open-license");
        OpenMihomoCommand = new AsyncRelayCommand(
            (_, token) => _launcher.LaunchAsync(MihomoUri, token),
            errorSink,
            operationName: "about-open-mihomo");
        OpenReleasesCommand = new AsyncRelayCommand(
            (_, token) => UpdateDestination is { } uri ? _launcher.LaunchAsync(uri, token) : Task.CompletedTask,
            errorSink,
            canExecute: () => HasUpdateDestination,
            operationName: "about-open-releases");
    }

    /// <summary>Gets the page title text.</summary>
    /// <value>Localized page title.</value>
    public string PageTitleText => _localization.GetString("Nav.About");

    /// <summary>Gets the heading for the expandable application metadata.</summary>
    public string InformationTitleText => _localization.GetString("About.Information.Title");

    /// <summary>Gets the page description text.</summary>
    /// <value>Localized page description.</value>
    public string DescriptionText => _localization.GetString("Page.About.Description");

    /// <summary>Gets the app description text.</summary>
    /// <value>Localized app description.</value>
    public string AppDescriptionText => _localization.GetString("About.App.Description");

    /// <summary>Gets the application name text.</summary>
    /// <value>Application display name.</value>
    public string AppNameText => "Clash#";

    /// <summary>Gets the application version text.</summary>
    /// <value>Application package or assembly version.</value>
    public string VersionText => _updateChecker.CurrentVersion;

    /// <summary>Gets the application version summary text.</summary>
    /// <value>Localized version summary.</value>
    public string VersionSummaryText => string.Format(CultureInfo.CurrentCulture, _localization.GetString("About.Version.Value.Format"), VersionText);

    /// <summary>Gets the version label text.</summary>
    /// <value>Localized version field label.</value>
    public string VersionLabelText => _localization.GetString("About.Version.Title");

    /// <summary>Gets the runtime title text.</summary>
    /// <value>Localized runtime field label.</value>
    public string RuntimeTitleText => _localization.GetString("About.Runtime.Title");

    /// <summary>Gets the runtime value text.</summary>
    /// <value>Runtime stack summary for this application.</value>
    public string RuntimeValueText => _localization.GetString("About.Runtime.Value");

    /// <summary>Gets the author title text.</summary>
    /// <value>Localized author title.</value>
    public string AuthorTitleText => _localization.GetString("About.Author.Title");

    /// <summary>Gets the author value text.</summary>
    /// <value>Localized author value.</value>
    public string AuthorValueText => _localization.GetString("About.Author.Value");

    /// <summary>Gets the open-source title text.</summary>
    /// <value>Localized open-source title.</value>
    public string OpenSourceTitleText => _localization.GetString("About.OpenSource.Title");

    /// <summary>Gets the open-source description text.</summary>
    /// <value>Localized open-source description.</value>
    public string OpenSourceDescriptionText => _localization.GetString("About.OpenSource.Description");

    /// <summary>Gets the protocol title text.</summary>
    /// <value>Localized protocol title.</value>
    public string ProtocolTitleText => _localization.GetString("About.Protocol.Title");

    /// <summary>Gets the protocol value text.</summary>
    /// <value>Localized protocol value.</value>
    public string ProtocolValueText => _localization.GetString("About.Protocol.Value");

    /// <summary>Gets the license title text.</summary>
    /// <value>Localized license field label.</value>
    public string LicenseTitleText => _localization.GetString("About.License.Title");

    /// <summary>Gets the license value text.</summary>
    /// <value>Localized license value.</value>
    public string LicenseValueText => _localization.GetString("About.Protocol.Value");

    /// <summary>Gets the short license notice displayed with the link to its full terms.</summary>
    public string LicenseNoticeText => _localization.GetString("About.License.Notice");

    /// <summary>Gets the GitHub title text.</summary>
    /// <value>Localized GitHub title.</value>
    public string GitHubTitleText => _localization.GetString("About.GitHub.Title");

    /// <summary>Gets the GitHub description text.</summary>
    /// <value>Localized GitHub description.</value>
    public string GitHubDescriptionText => _localization.GetString("About.GitHub.Description");

    /// <summary>Gets the GitHub button text.</summary>
    /// <value>Localized GitHub button text.</value>
    public string GitHubButtonText => _localization.GetString("About.OpenGitHub");

    /// <summary>Gets the software update title.</summary>
    public string UpdateTitleText => _localization.GetString("About.Update.Title");

    /// <summary>Gets the software update policy description.</summary>
    public string UpdateDescriptionText => _localization.GetString(UpdateDescriptionKey);

    internal static string UpdateDescriptionKey => Distribution.AppDistribution.IsStorePreview
        ? "About.Update.PreviewDescription"
        : Distribution.AppDistribution.IsStore ? "About.Update.StoreDescription" : "About.Update.Description";

    internal static string StoreStatusKey => Distribution.AppDistribution.IsStorePreview
        ? "About.Update.PreviewStatus" : "About.Update.StoreManaged";

    /// <summary>Hides the action until a verified and published destination is available.</summary>
    public bool HasUpdateDestination { get; } = UpdateDestination is not null;

    /// <summary>Gets the button text for the fixed project releases page.</summary>
    public string OpenReleasesButtonText => _localization.GetString(Distribution.AppDistribution.IsStore
        ? "About.Update.OpenStore" : "About.Update.OpenReleases");

    /// <summary>Gets the mihomo title text.</summary>
    /// <value>Localized mihomo title.</value>
    public string MihomoTitleText => _localization.GetString("About.Mihomo.Title");

    /// <summary>Gets the mihomo description text.</summary>
    /// <value>Localized mihomo description.</value>
    public string MihomoDescriptionText => _localization.GetString("About.Mihomo.Description");

    /// <summary>Gets the mihomo button text.</summary>
    /// <value>Localized mihomo button text.</value>
    public string MihomoButtonText => _localization.GetString("About.OpenMihomo");

    /// <summary>Gets the local proxy information title text.</summary>
    /// <value>Localized proxy information title.</value>
    public string ProxyInformationTitleText => _localization.GetString("About.ProxyInformation.Title");

    /// <summary>Gets the local proxy information description text.</summary>
    /// <value>Localized proxy information description.</value>
    public string ProxyInformationDescriptionText => _localization.GetString("About.ProxyInformation.Description");

    /// <summary>Gets the proxy information button text.</summary>
    /// <value>Localized proxy information button text.</value>
    public string ProxyInformationButtonText => _localization.GetString("About.ProxyInformation.Open");

    /// <summary>Gets the configured local proxy endpoint without implying that the core is running.</summary>
    public string ProxyEntryText => _mixedPort is int port
        ? string.Format(CultureInfo.CurrentCulture, _localization.GetString("Settings.ProxyInformation.LocalEntry.Format"), port)
        : string.Empty;

    /// <summary>Gets the version with its abbreviated source commit, for example <c>1.0.0 (abf589f)</c>.</summary>
    public string VersionDetailText => _sourceRevision is null ? VersionText : VersionText + " (" + _sourceRevision + ")";

    /// <summary>Gets the label for the build-time row.</summary>
    public string BuildTimeTitleText => _localization.GetString("About.BuildTime.Title");

    /// <summary>Gets the build time in UTC (as labelled) in the user's selected time format, or a dash when the build carried no stamp.</summary>
    public string BuildTimeValueText => _buildTimestamp is DateTimeOffset timestamp
        ? _localization.Formatter.UtcTimestamp(timestamp)
        : "—";

    /// <summary>Gets the label for the bundled core row in the application information card.</summary>
    public string CoreTitleText => _localization.GetString("About.Core.Title");

    /// <summary>Gets the bundled core name and version, or its probe state while the version is unknown.</summary>
    public string CoreValueText => !_coreProbeFinished
        ? _localization.GetString("About.Mihomo.Loading")
        : _coreVersion is null ? _localization.GetString("About.Mihomo.Unavailable") : "mihomo " + _coreVersion;

    /// <summary>Gets the configured loopback endpoint as a copyable value, without implying that the core runs.</summary>
    public string LocalProxyValueText => _mixedPort is int port
        ? "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture)
        : "—";

    /// <summary>Gets the copy command label for the application information card.</summary>
    public string CopyText => _localization.GetString("About.Copy");

    /// <summary>Gets the transient confirmation shown after application information reaches the clipboard.</summary>
    public string CopiedText => _localization.GetString("About.Copied");

    /// <summary>Gets the transient message shown when another process holds the clipboard.</summary>
    public string CopyFailedText => _localization.GetString("About.CopyFailed");

    /// <summary>Gets the heading above update, local proxy and project rows.</summary>
    public string RelatedTitleText => _localization.GetString("About.Related.Title");

    /// <summary>Gets non-sensitive identity lines in Windows "label, tab, value" form for support requests.</summary>
    public string CopyInformationText => string.Join(Environment.NewLine,
        AppNameText,
        VersionLabelText + "\t" + VersionDetailText,
        BuildTimeTitleText + "\t" + BuildTimeValueText,
        CoreTitleText + "\t" + CoreValueText,
        RuntimeTitleText + "\t" + RuntimeValueText,
        ProxyInformationTitleText + "\t" + LocalProxyValueText);

    /// <summary>Publishes the current configured port when the page enters its owned load session.</summary>
    /// <param name="port">Configured local proxy port, between 1 and 65535 inclusive.</param>
    public void SetProxyPort(int port)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        if (_mixedPort == port) { return; }
        _mixedPort = port;
        OnPropertyChanged(nameof(ProxyEntryText));
        OnPropertyChanged(nameof(LocalProxyValueText));
    }

    /// <summary>Gets bundled mihomo status text.</summary>
    /// <value>Status text; never null.</value>
    public string MihomoStatusText
    {
        get => _mihomoStatusText;
        private set => SetProperty(ref _mihomoStatusText, value);
    }

    /// <summary>Gets the current application release availability text.</summary>
    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    /// <summary>Gets the command that opens the project repository.</summary>
    /// <value>Asynchronous URI launch command.</value>
    public AsyncRelayCommand OpenGitHubCommand { get; }

    /// <summary>Opens the license in the project's repository.</summary>
    public AsyncRelayCommand OpenLicenseCommand { get; }

    /// <summary>Gets the command that opens the upstream mihomo repository.</summary>
    /// <value>Asynchronous URI launch command.</value>
    public AsyncRelayCommand OpenMihomoCommand { get; }

    /// <summary>Gets the command that opens the fixed project releases page.</summary>
    public AsyncRelayCommand OpenReleasesCommand { get; }

    /// <summary>Loads bundled mihomo version status.</summary>
    /// <param name="cancellationToken">Cancels version probing when requested.</param>
    /// <returns>A task that completes after status text is updated.</returns>
    /// <remarks>
    /// Cancellation semantics: Passed through to the core provider.
    /// Thread / reentrancy: The owning page serializes visits through its page-load session.
    /// </remarks>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(
            LoadCoreStatusAsync(cancellationToken),
            LoadUpdateStatusAsync(cancellationToken));
    }

    private async Task LoadCoreStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            string versionText = CoreVersionDisplayFormatter.Format(await _core.GetVersionTextAsync(cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            _coreVersion = versionText;
            _coreProbeFinished = true;
            RefreshCoreStatusText();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                or TimeoutException or InvalidOperationException or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            _coreVersion = null;
            _coreProbeFinished = true;
            RefreshCoreStatusText();
        }
    }

    private async Task LoadUpdateStatusAsync(CancellationToken cancellationToken)
    {
        ApplicationUpdateCheckResult result;
        try
        {
            result = await _updateChecker.CheckAsync(cancellationToken);
        }
        catch (Exception exception) when (
            !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            result = ApplicationUpdateCheckResult.Unavailable();
        }

        cancellationToken.ThrowIfCancellationRequested();
        _updateResult = result;
        RefreshUpdateStatusText();
        if (result.Availability == ApplicationUpdateAvailability.StoreManaged) { return; }
        if (result.Availability == ApplicationUpdateAvailability.UpdateAvailable)
        {
            _notifications?.ReportAvailability("Nav.About", "Notification.Update.Available", false);
        }
        else
        {
            _notifications?.ReportOperation("Nav.About",
                result.Availability == ApplicationUpdateAvailability.Current ? "About.Update.Current" : "About.Update.Unavailable",
                result.Availability != ApplicationUpdateAvailability.Current);
        }
    }

    private void RefreshCoreStatusText()
    {
        MihomoStatusText = !_coreProbeFinished
            ? _localization.GetString("About.Mihomo.Loading") : _coreVersion is null
                ? _localization.GetString("About.Mihomo.Unavailable")
                : string.Format(CultureInfo.CurrentCulture, _localization.GetString("About.Mihomo.Available.Format"), _coreVersion);
        OnPropertyChanged(nameof(CoreValueText));
    }

    private void RefreshUpdateStatusText()
    {
        UpdateStatusText = _updateResult?.Availability switch
        {
            null => _localization.GetString("About.Update.Checking"),
            ApplicationUpdateAvailability.StoreManaged => _localization.GetString(StoreStatusKey),
            ApplicationUpdateAvailability.Current => _localization.GetString("About.Update.Current"),
            ApplicationUpdateAvailability.UpdateAvailable => string.Format(
                CultureInfo.CurrentCulture,
                _localization.GetString("About.Update.Available.Format"),
                _updateResult.LatestVersion),
            _ => _localization.GetString("About.Update.Unavailable"),
        };
    }

    private static Uri? UpdateDestination => Distribution.AppDistribution.IsStore
        ? Distribution.AppDistribution.StoreIdentity?.Listing : GitHubReleaseUpdateCheckerUri;

    /// <summary>Fixed human-facing releases URI; never obtained from a remote response.</summary>
    private static readonly Uri GitHubReleaseUpdateCheckerUri =
        new("https://github.com/Water-Run/ClashSharp/releases/latest");

}
