using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Runtime;

namespace ClashSharp.Installer.Presentation;

/// <summary>Coordinates accessible UI state without acquiring package or machine authority.</summary>
public sealed partial class InstallerShellViewModel : INotifyPropertyChanged, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> ProgressMessages =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["installer.progress.preflight"] = "正在检查系统与已安装版本…",
            ["installer.progress.prepared"] = "正在准备操作…",
            ["installer.progress.machine_prepare"] = "正在准备系统组件…",
            ["installer.progress.certificate"] = "正在核验并配置用户证书…",
            ["installer.progress.package"] = "正在安装应用…",
            ["installer.progress.machine"] = "正在配置系统服务…",
            ["installer.progress.machine_remove_authorize"] = "正在准备移除系统组件…",
            ["installer.progress.machine_remove"] = "正在移除系统级组件…",
            ["installer.progress.package_remove"] = "正在移除用户应用包…",
            ["installer.progress.certificate_remove"] = "正在处理软件包证书…",
            ["installer.progress.verifying"] = "正在检查完成状态…",
            ["installer.progress.completed"] = "操作完成。",
            ["installer.progress.restoring_original"] = "正在恢复原安装…",
            ["installer.progress.verifying_original"] = "正在核验原安装与服务状态…",
            ["installer.progress.original_restored"] = "原安装已保留。",
        };

    private readonly IInstallerRuntime _runtime;
    private readonly InstallerText _text;
    private readonly bool _isInternalCandidate;
    private bool _hasStartedOperation;
    // Dedicated account operations can inspect a foreign owner's protected journal separately.
    // Keep that recovery entry for an unreadable journal, but hide it after bootstrap failures.
    private bool _accountActionsBlocked;
    private bool _canRestoreOriginal;
    private readonly object _operationSync = new();
    private CancellationTokenSource? _activeCancellation;
    private long _generation;
    private bool _disposed;
    private bool _shutdownRequested;
    private bool _runtimeDisposePending;
    private bool _isBusy;
    private bool _isCancellationRequested;
    private bool _canExecuteMutations;
    private bool _isProgressIndeterminate;
    private int _progressValue;
    private string _statusTitle;
    private string _statusDetail;
    private string _statusBadge;
    private string _displayVersion = "—";
    private string _diagnosticCode = "installer.runtime.not_inspected";
    private string _progressStatus;
    private string _primaryActionText;
    private string _secondaryActionText = string.Empty;
    private bool _hasSecondaryAction;
    private bool _isUpgrade;
    private InstallerOperation _primaryOperation = InstallerOperation.Install;
    private InstallerOperation? _secondaryOperation;
    private bool _offersCertificateRemoval;
    private bool _removePackageCertificates = true;

    /// <summary>Only a new uninstall can change the certificate choice. Recovery uses the recorded choice.</summary>
    public bool IsCertificateRemovalVisible => _offersCertificateRemoval && CanStartOperation && CanExecuteMutations;

    /// <summary>Remove installer-owned package certificates by default.</summary>
    public bool RemovePackageCertificates
    {
        get => _removePackageCertificates;
        set
        {
            if (IsCertificateRemovalVisible) { SetProperty(ref _removePackageCertificates, value); }
        }
    }
    private TaskCompletionSource<bool>? _ownerTransferDecision;
    private bool _isOwnerTransferConfirmationVisible;
    private string _ownerTransferConfirmationTitle = string.Empty;
    private IReadOnlyList<InstallerCapabilityStatus> _capabilities = Array.Empty<InstallerCapabilityStatus>();

    /// <summary>Initializes the shell against an explicit readiness/execution port.</summary>
    /// <param name="runtime">Runtime that owns inspection and mutation authority.</param>
    /// <param name="packageVersion">Display-only version from the executable's embedded manifest, independent of successful inspection.</param>
    /// <param name="isInternalCandidate">Whether the executable was built as an internal test candidate.</param>
    /// <param name="text">Localized text shared with the window; Simplified Chinese when omitted.</param>
    /// <param name="distributionLinks">Optional fixed navigation destinations provided by Windows.</param>
    public InstallerShellViewModel(IInstallerRuntime runtime, string? packageVersion = null, bool isInternalCandidate = false,
        InstallerText? text = null, IInstallerDistributionLinks? distributionLinks = null)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        _runtime = runtime;
        _text = text ?? new InstallerText();
        _statusTitle = T("正在准备");
        _statusDetail = T("正在检查系统与已安装版本。");
        _statusBadge = T("检查中");
        _progressStatus = T("等待就绪检查");
        _primaryActionText = T("安装");
        if (packageVersion is not null)
        {
            InstallerProtocolValidation.ValidatePackageVersion(packageVersion);
            _displayVersion = packageVersion;
        }
        _isInternalCandidate = isInternalCandidate;
        _distributionLinks = distributionLinks;
        OpenStoreCommand = new AsyncDelegateCommand(() => OpenDistributionLinkAsync(false),
            () => IsStoreLinkVisible, SetUnhandledCommandFailure);
        OpenInstalledAppsCommand = new AsyncDelegateCommand(() => OpenDistributionLinkAsync(true),
            () => IsInstalledAppsLinkVisible, SetUnhandledCommandFailure);
        LaunchApplicationCommand = new AsyncDelegateCommand(LaunchInstalledApplicationAsync,
            () => IsLaunchApplicationVisible, SetUnhandledCommandFailure);
        CompletePreferencesCommand = new AsyncDelegateCommand(
            () => ExecuteOperationAsync(null, completePreferences: true), () => IsCompletePreferencesVisible, SetUnhandledCommandFailure);
        ResetInstallPreferencesCommand = new DelegateCommand(ResetInstallPreferences,
            () => CanEditInstallPreferences && HasCustomInstallPreferences);
        ConfirmStandaloneRemovalCommand = new AsyncDelegateCommand(ConfirmStandaloneRemovalAsync,
            () => IsStandaloneRemovalVisible, SetUnhandledCommandFailure);
        DeclineStandaloneRemovalCommand = new DelegateCommand(DeclineStandaloneRemoval, () => IsStandaloneRemovalVisible);
        RefreshCommand = new AsyncDelegateCommand(
            RefreshAsync,
            () => CanStartOperation,
            SetUnhandledCommandFailure);
        PrimaryActionCommand = new AsyncDelegateCommand(
            ExecutePrimaryOperationAsync,
            () => CanStartOperation && CanExecuteMutations,
            SetUnhandledCommandFailure);
        SecondaryActionCommand = new AsyncDelegateCommand(
            ExecuteSecondaryOperationAsync,
            () => CanStartOperation && CanExecuteMutations && HasSecondaryAction,
            SetUnhandledCommandFailure);
        RestoreOriginalCommand = new AsyncDelegateCommand(
            () => ExecuteOperationAsync(InstallerOperation.Repair, originalRestore: true),
            () => IsOriginalRestoreActionVisible, SetUnhandledCommandFailure);
        CancelCommand = new DelegateCommand(CancelActiveOperation, () => IsBusy && !IsCancellationRequested);
        OwnerTransferCommand = new AsyncDelegateCommand(
            () => ExecuteOperationAsync(null, ownerTransfer: true), () => IsOwnerTransferActionVisible, SetUnhandledCommandFailure);
        ConfirmOwnerTransferCommand = new DelegateCommand(
            () => _ownerTransferDecision?.TrySetResult(true), () => IsOwnerTransferConfirmationVisible);
        DeclineOwnerTransferCommand = new DelegateCommand(
            () => _ownerTransferDecision?.TrySetResult(false), () => IsOwnerTransferConfirmationVisible);
        RetiredUninstallCommand = new AsyncDelegateCommand(
            () => ExecuteOperationAsync(null, retiredUninstall: true), () => IsRetiredUninstallActionVisible, SetUnhandledCommandFailure);
        ConfirmRetiredUninstallCommand = new DelegateCommand(
            () => _retiredUninstallDecision?.TrySetResult(true), () => IsRetiredUninstallConfirmationVisible);
        DeclineRetiredUninstallCommand = new DelegateCommand(
            () => _retiredUninstallDecision?.TrySetResult(false), () => IsRetiredUninstallConfirmationVisible);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Gets the command that re-evaluates trusted runtime readiness.</summary>
    public AsyncDelegateCommand RefreshCommand { get; }

    /// <summary>Gets the operation recommended by trusted installed-state inspection.</summary>
    public AsyncDelegateCommand PrimaryActionCommand { get; }

    /// <summary>Gets the optional second operation authorized for the same product card.</summary>
    public AsyncDelegateCommand SecondaryActionCommand { get; }

    /// <summary>Gets the independently verified original-installation preservation action.</summary>
    public AsyncDelegateCommand RestoreOriginalCommand { get; }

    /// <summary>Gets the command that cooperatively cancels the active generation.</summary>
    public DelegateCommand CancelCommand { get; }

    /// <summary>Gets the distinct user-initiated account transfer action.</summary>
    public AsyncDelegateCommand OwnerTransferCommand { get; }

    /// <summary>Gets the explicit decision to accept the currently displayed offer.</summary>
    public DelegateCommand ConfirmOwnerTransferCommand { get; }

    /// <summary>Gets the decision to decline without creating transfer state.</summary>
    public DelegateCommand DeclineOwnerTransferCommand { get; }

    /// <summary>Gets whether this trusted composition supplies an idle dedicated transfer action.</summary>
    public bool IsOwnerTransferActionVisible => !_accountActionsBlocked && CanStartOperation && _runtime is IInstallerOwnerTransferRuntime { SupportsOwnerTransfer: true }
        && (!_offersInstallPreferences || _installPreferences.InstallTransparentProxyService);

    /// <summary>Gets whether the current operation is waiting for explicit user consent.</summary>
    public bool IsOwnerTransferConfirmationVisible
    {
        get => _isOwnerTransferConfirmationVisible;
        private set
        {
            if (SetProperty(ref _isOwnerTransferConfirmationVisible, value))
            {
                OnPropertyChanged(nameof(IsCancelActionVisible));
                OnPropertyChanged(nameof(IsOperationSummaryVisible));
                ConfirmOwnerTransferCommand.NotifyCanExecuteChanged();
                DeclineOwnerTransferCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Gets the localized new-transfer or recovery confirmation heading.</summary>
    public string OwnerTransferConfirmationTitle
    {
        get => _ownerTransferConfirmationTitle;
        private set => SetProperty(ref _ownerTransferConfirmationTitle, value);
    }

    /// <summary>Gets whether any readiness or mutation task owns the single-flight gate.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                NotifyActionVisibility();
                NotifyCommandAvailability();
                OnPropertyChanged(nameof(CanChangeLanguage));
            }
        }
    }

    /// <summary>Gets whether the trusted idle state exposes its one primary mutation.</summary>
    public bool IsPrimaryActionVisible => CanStartOperation && CanExecuteMutations;

    /// <summary>Prevents an unintentional Enter key from confirming a destructive removal.</summary>
    public bool IsPrimaryActionDefault => IsPrimaryActionVisible && _primaryOperation != InstallerOperation.Uninstall;

    /// <summary>Gets whether the trusted installed state exposes its secondary mutation.</summary>
    public bool IsSecondaryActionVisible => IsPrimaryActionVisible && HasSecondaryAction;

    /// <summary>Gets whether this exact pending repair can attempt original preservation.</summary>
    public bool IsOriginalRestoreActionVisible => CanStartOperation && CanExecuteMutations && _canRestoreOriginal
        && _runtime is IInstallerOriginalRestorationRuntime { SupportsOriginalRestoration: true };

    /// <summary>Gets whether the single active generation exposes cancellation as its only action.</summary>
    public bool IsCancelActionVisible => IsBusy && !IsOwnerTransferConfirmationVisible && !IsRetiredUninstallConfirmationVisible;

    /// <summary>Gets whether the ordinary status and diagnostics are shown instead of an explicit confirmation.</summary>
    public bool IsOperationSummaryVisible => !IsOwnerTransferConfirmationVisible && !IsRetiredUninstallConfirmationVisible
        && !IsStandaloneRemovalVisible;

    /// <summary>Gets whether this generation is waiting for a requested cancellation to finish.</summary>
    public bool IsCancellationRequested
    {
        get => _isCancellationRequested;
        private set
        {
            if (SetProperty(ref _isCancellationRequested, value))
            {
                CancelCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Gets whether the trusted runtime proved every mutation prerequisite.</summary>
    public bool CanExecuteMutations
    {
        get => _canExecuteMutations;
        private set
        {
            if (SetProperty(ref _canExecuteMutations, value))
            {
                NotifyActionVisibility();
                NotifyCommandAvailability();
            }
        }
    }

    /// <summary>Gets whether the progress bar represents an unbounded inspection.</summary>
    public bool IsProgressIndeterminate
    {
        get => _isProgressIndeterminate;
        private set => SetProperty(ref _isProgressIndeterminate, value);
    }

    /// <summary>Gets completed progress in the inclusive zero-to-one-hundred range.</summary>
    public int ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, Math.Clamp(value, 0, 100));
    }

    /// <summary>Gets the current high-level readiness or outcome.</summary>
    public string StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    /// <summary>Gets the sanitized explanation of the current state.</summary>
    public string StatusDetail
    {
        get => _statusDetail;
        private set => SetProperty(ref _statusDetail, value);
    }

    /// <summary>Gets a short visible state independent of color.</summary>
    public string StatusBadge
    {
        get => _statusBadge;
        private set => SetProperty(ref _statusBadge, value);
    }

    /// <summary>Gets the trusted release version or an explicit placeholder.</summary>
    public string DisplayVersion
    {
        get => _displayVersion;
        private set => SetProperty(ref _displayVersion, value);
    }

    /// <summary>Gets the build channel suffix independently of installed-state inspection.</summary>
    public string ReleaseChannelText => _isInternalCandidate ? T(" · 内部测试版") : string.Empty;

    /// <summary>Gets the localized text shared with the window.</summary>
    public InstallerText Text => _text;

    /// <summary>Gets the installer languages by their native names, in <see cref="InstallerLanguage"/> order.</summary>
    public IReadOnlyList<string> LanguageOptions => InstallerText.LanguageNames;

    /// <summary>
    /// Gets whether the language can still be changed. Once an operation has started, its progress and outcome
    /// were written in the language it started with, so the choice is fixed for the rest of the session.
    /// </summary>
    public bool CanChangeLanguage => CanStartOperation && !_hasStartedOperation;

    /// <summary>Gets or sets the installer language; changing it re-reads the installation state in that language.</summary>
    public int LanguageIndex
    {
        get => (int)_text.Language;
        set
        {
            if (value == (int)_text.Language) { return; }
            if (!Enum.IsDefined((InstallerLanguage)value)) { throw new ArgumentOutOfRangeException(nameof(value)); }
            if (!CanChangeLanguage)
            {
                // Keep the selector on the language in use; the window binding re-reads the current value.
                OnPropertyChanged();
                return;
            }

            _text.Language = (InstallerLanguage)value;
            OnPropertyChanged();
            // The localized action prefix can change even when the button label stays the same.
            OnPropertyChanged(nameof(PrimaryActionAutomationName));
            OnPropertyChanged(nameof(SecondaryActionAutomationName));
            OnPropertyChanged(nameof(ReleaseChannelText));
            OnPropertyChanged(nameof(NotificationPresetOptions));
            OnPropertyChanged(nameof(NotificationPresetIndex));
            NotifyPreferenceDescriptions();
            if (RefreshCommand.CanExecute(null)) { RefreshCommand.Execute(null); }
        }
    }

    /// <summary>Gets a stable code suitable for support and automated diagnosis.</summary>
    public string DiagnosticCode
    {
        get => _diagnosticCode;
        private set => SetProperty(ref _diagnosticCode, value);
    }

    /// <summary>Gets localized progress text.</summary>
    public string ProgressStatus
    {
        get => _progressStatus;
        private set => SetProperty(ref _progressStatus, value);
    }

    /// <summary>Gets the trusted primary operation label.</summary>
    public string PrimaryActionText
    {
        get => _primaryActionText;
        private set
        {
            if (SetProperty(ref _primaryActionText, value)) { OnPropertyChanged(nameof(PrimaryActionAutomationName)); }
        }
    }

    /// <summary>Gets the label for the optional second installed-state operation.</summary>
    public string SecondaryActionText
    {
        get => _secondaryActionText;
        private set
        {
            if (SetProperty(ref _secondaryActionText, value)) { OnPropertyChanged(nameof(SecondaryActionAutomationName)); }
        }
    }

    /// <summary>Gets the accessible name of the primary action button.</summary>
    public string PrimaryActionAutomationName => F("执行{0}", PrimaryActionText);

    /// <summary>Gets the accessible name of the secondary action button.</summary>
    public string SecondaryActionAutomationName => F("执行{0}", SecondaryActionText);

    /// <summary>Gets whether the trusted readiness snapshot authorizes a second operation.</summary>
    public bool HasSecondaryAction
    {
        get => _hasSecondaryAction;
        private set
        {
            if (SetProperty(ref _hasSecondaryAction, value))
            {
                OnPropertyChanged(nameof(IsSecondaryActionVisible));
                NotifyCommandAvailability();
            }
        }
    }

    /// <summary>Gets the visible list of independently checked capabilities.</summary>
    public IReadOnlyList<InstallerCapabilityStatus> Capabilities
    {
        get => _capabilities;
        private set => SetProperty(ref _capabilities, value);
    }

    /// <summary>Performs the initial readiness inspection.</summary>
    public Task InitializeAsync() => RefreshCommand.ExecuteAsync();

    /// <summary>
    /// Permanently stops admitting work for this window and requests cancellation of its active operation.
    /// The window must still wait for <see cref="IsBusy"/> to clear before disposing the runtime.
    /// </summary>
    public void RequestShutdown()
    {
        lock (_operationSync)
        {
            if (_disposed || _shutdownRequested)
            {
                return;
            }

            // Closing is a one-way admission boundary, unlike cancelling a retryable operation.
            // Latch it before notifications can re-enter a command or an operation finishes.
            _shutdownRequested = true;
        }

        NotifyActionVisibility();
        NotifyCommandAvailability();
        RequestCancellation();
    }

    /// <summary>
    /// Requests cooperative cancellation while allowing an explicit retry after the operation drains.
    /// A closing window must use <see cref="RequestShutdown"/> to also prevent new work.
    /// </summary>
    public void RequestCancellation()
    {
        CancellationTokenSource? cancellation;
        lock (_operationSync)
        {
            if (_disposed || _activeCancellation is null || IsCancellationRequested)
            {
                return;
            }

            cancellation = _activeCancellation;
            IsCancellationRequested = true;
        }

        StatusBadge = T("正在取消");
        StatusTitle = T("正在取消操作");
        StatusDetail = T("已请求取消，正在等待当前操作安全结束。");
        ProgressStatus = T("正在等待操作收尾…");
        IsProgressIndeterminate = true;
        cancellation.Cancel();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        CancellationTokenSource? cancellation;
        IDisposable? runtimeLifetime;
        lock (_operationSync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _generation++;
            cancellation = _activeCancellation;
            _runtimeDisposePending = cancellation is not null;
            runtimeLifetime = _runtimeDisposePending ? null : _runtime as IDisposable;
        }

        cancellation?.Cancel();
        runtimeLifetime?.Dispose();
    }

    private async Task RefreshAsync()
    {
        OperationGeneration? operation = TryBeginOperation();
        if (operation is null)
        {
            return;
        }

        IsCancellationRequested = false;
        IsBusy = true;
        IsProgressIndeterminate = true;
        StatusTitle = T("正在检查安装状态");
        StatusDetail = T("正在检查系统与已安装版本。");
        ProgressStatus = T("正在检查安装状态…");
        StatusBadge = T("检查中");

        try
        {
            InstallerRuntimeReadiness readiness = await _runtime
                .InspectReadinessAsync(operation.Cancellation.Token);
            if (!IsCurrent(operation))
            {
                return;
            }

            ValidateReadiness(readiness);
            SetDistribution(readiness);
            _canLaunchApplication = !_storeInstalled && readiness.ProductState == InstallerProductState.Installed
                && _runtime is IInstallerApplicationLaunchRuntime { SupportsApplicationLaunch: true };
            _accountActionsBlocked = _storeInstalled;
            _canRestoreOriginal = readiness.CanRestoreOriginal;
            _hasPendingUserPreferences = readiness.PendingUserPreferences && readiness.CanExecute && readiness.ProductState == InstallerProductState.Installed;
            CanExecuteMutations = readiness.CanExecute;
            DiagnosticCode = readiness.DiagnosticCode;
            StatusTitle = readiness.StatusTitle;
            StatusDetail = readiness.StatusDetail;
            DisplayVersion = readiness.DisplayVersion;
            Capabilities = readiness.Capabilities.ToArray();
            ApplyProductState(readiness);
            StatusBadge = _storeInstalled ? T("商店版") : readiness.CanExecute
                ? readiness.ProductState switch
                {
                    InstallerProductState.Available => T("未安装"),
                    InstallerProductState.Installed when readiness.IsUpgrade => T("可更新"),
                    InstallerProductState.Installed => T("已安装"),
                    InstallerProductState.RecoveryRequired => T("待恢复"),
                    _ => throw new InstallerProtocolException("installer.runtime.readiness_invalid"),
                }
                : T("暂不可用");
            ProgressStatus = readiness.CanExecute
                ? T("准备就绪。")
                : T("请查看上方提示。");
            ProgressValue = 0;
        }
        catch (OperationCanceledException exception) when (operation.Cancellation.IsCancellationRequested && !ClashSharp.Installer.Contracts.InstallerExceptionPolicy.IsProcessFatal(exception))
        {
            SetCancelledIfCurrent(operation);
        }
        catch (InstallerProtocolException exception) when (!ClashSharp.Installer.Contracts.InstallerExceptionPolicy.IsProcessFatal(exception))
        {
            SetInspectionFailureIfCurrent(operation, exception.DiagnosticCode);
        }
        catch (Exception exception)
            when (InstallerPresentationExceptionPolicy.IsRecoverable(exception))
        {
            SetInspectionFailureIfCurrent(operation, "installer.runtime.inspection_failed");
        }
        finally
        {
            CompleteOperation(operation);
        }
    }

    private Task ExecutePrimaryOperationAsync() => RequestOperationAsync(_primaryOperation);

    private Task ExecuteSecondaryOperationAsync() => RequestOperationAsync(_secondaryOperation);

    private async Task ExecuteOperationAsync(InstallerOperation? requestedOperation, bool ownerTransfer = false,
        bool retiredUninstall = false, bool originalRestore = false, bool completePreferences = false)
    {
        IInstallerOwnerTransferRuntime? transfer = ownerTransfer ? _runtime as IInstallerOwnerTransferRuntime : null;
        IInstallerRetiredUninstallRuntime? retired = retiredUninstall ? _runtime as IInstallerRetiredUninstallRuntime : null;
        IInstallerOriginalRestorationRuntime? restoration = originalRestore ? _runtime as IInstallerOriginalRestorationRuntime : null;
        if (completePreferences ? !IsCompletePreferencesVisible : originalRestore ? !IsOriginalRestoreActionVisible : ownerTransfer ? transfer?.SupportsOwnerTransfer != true
            : retiredUninstall ? retired?.SupportsRetiredUninstall != true : !CanExecuteMutations || requestedOperation is null)
        {
            StatusBadge = T("已阻止");
            StatusTitle = T("暂时无法继续");
            StatusDetail = T("当前检查尚未通过，请重新检查安装状态。系统未被更改。");
            DiagnosticCode = requestedOperation is null
                ? "installer.runtime.operation_not_available"
                : "installer.runtime.not_ready";
            return;
        }

        OperationGeneration? generation = TryBeginOperation();
        if (generation is null)
        {
            return;
        }

        InstallerPreferences? installPreferences = _offersInstallPreferences
            && (ownerTransfer || requestedOperation == InstallerOperation.Install && !_isUpgrade) ? _installPreferences : null;
        bool keepCertificates = requestedOperation == InstallerOperation.Uninstall
            && _offersCertificateRemoval && !RemovePackageCertificates;

        IsCancellationRequested = false;
        _hasStartedOperation = true;
        IsBusy = true;
        (string startingText, string runningTitle) = completePreferences ? (T("正在开始安装选项…"), T("正在安装选项"))
            : originalRestore ? (T("正在开始恢复原安装…"), T("正在恢复原安装"))
            : requestedOperation switch
            {
                InstallerOperation.Install => (T("正在开始安装…"), T("正在安装")),
                InstallerOperation.Repair when _isUpgrade => (T("正在开始更新…"), T("正在更新")),
                InstallerOperation.Repair => (T("正在开始修复…"), T("正在修复")),
                InstallerOperation.Uninstall => (T("正在开始卸载…"), T("正在卸载")),
                _ => (T("正在开始执行…"), T("正在执行")),
            };
        InvalidateReadiness();
        IsProgressIndeterminate = ownerTransfer || retiredUninstall;
        ProgressValue = 0;
        ProgressStatus = ownerTransfer ? T("正在检查使用账户…") : retiredUninstall ? T("等待确认。") : startingText;
        StatusTitle = ownerTransfer ? T("正在准备切换账户") : retiredUninstall ? T("卸载此账户副本") : runningTitle;
        StatusDetail = ownerTransfer ? T("完成身份检查后，将在此处请你确认切换。")
            : retiredUninstall ? T("移除当前账户已不再使用的 Clash# 副本。") : T("正在处理应用及所需组件。");
        StatusBadge = T("执行中");
        int acceptProgress = 1;
        TaskScheduler confirmationScheduler = SynchronizationContext.Current is null
            ? TaskScheduler.Current : TaskScheduler.FromCurrentSynchronizationContext();
        bool retiredStarted = false;

        try
        {
            var progress = new Progress<InstallerProgress>(value =>
            {
                if (Volatile.Read(ref acceptProgress) == 0 || !IsCurrent(generation) || IsCancellationRequested)
                {
                    return;
                }

                ProgressValue = value.Percent;
                IsProgressIndeterminate = false;
                ProgressStatus = retiredUninstall ? DescribeRetiredUninstallProgress(value.MessageKey)
                    : ProgressMessages.TryGetValue(value.MessageKey, out string? message)
                    ? T(message)
                    : T("正在执行当前操作…");
            });

            if (retiredUninstall)
            {
                if (!await ConfirmRetiredUninstallAsync(generation, generation.Cancellation.Token))
                {
                    throw new InstallerUserCancelledException("installer.retired_uninstall.declined");
                }
                generation.Cancellation.Token.ThrowIfCancellationRequested();
                retiredStarted = true;
            }
            Func<InstallerOwnerTransferConfirmation, CancellationToken, Task<bool>> confirmTransfer = (confirmation, token) =>
                Task.Factory.StartNew(() => ConfirmOwnerTransferAsync(confirmation, generation, token),
                    CancellationToken.None, TaskCreationOptions.DenyChildAttach, confirmationScheduler).Unwrap();
            InstallerExecutionResult result = completePreferences
                ? await ((IInstallerPreferencesRuntime)_runtime).CompletePreferencesAsync(progress, generation.Cancellation.Token)
                : ownerTransfer
                ? installPreferences is not null && _runtime is IInstallerPreferencesRuntime transferPreferences
                    ? await transferPreferences.TransferWithPreferencesAsync(installPreferences, confirmTransfer, progress, generation.Cancellation.Token)
                    : await transfer!.TransferAndExecuteAsync(confirmTransfer, progress, generation.Cancellation.Token)
                : retiredUninstall
                    ? await retired!.UninstallRetiredAccountAsync(progress, generation.Cancellation.Token)
                    : originalRestore
                        ? await restoration!.RestoreOriginalAsync(progress, generation.Cancellation.Token)
                        : installPreferences is not null && _runtime is IInstallerPreferencesRuntime preferencesRuntime
                            ? await preferencesRuntime.InstallWithPreferencesAsync(installPreferences, progress, generation.Cancellation.Token)
                            : keepCertificates
                                ? await ((IInstallerCertificateRetention)_runtime).UninstallKeepingCertificatesAsync(progress, generation.Cancellation.Token)
                                : await _runtime.ExecuteAsync(requestedOperation!.Value, progress, generation.Cancellation.Token);
            Interlocked.Exchange(ref acceptProgress, 0);
            if (!IsCurrent(generation))
            {
                return;
            }

            ValidateExecutionResult(result, ownerTransfer || retiredUninstall || completePreferences ? null : requestedOperation);
            if (originalRestore && result.Outcome == InstallerExecutionOutcome.Succeeded
                && result.LastDurablePhase != InstallerTransactionPhase.OriginalRestored)
            {
                throw new InstallerProtocolException("installer.runtime.result_invalid");
            }
            ApplyExecutionResult(result);
            if (_storeInstalled && requestedOperation == InstallerOperation.Uninstall
                && result.Outcome == InstallerExecutionOutcome.Succeeded && result.DirectoryCleanupReport is null)
            {
                StatusDetail = T("独立版已移除。商店版仍由 Windows 管理。");
            }
            ApplyPreferencesWarnings(result, requestedOperation);
            OfferInstalledApplication(result, !originalRestore && !retiredUninstall
                && (ownerTransfer || completePreferences || requestedOperation is InstallerOperation.Install or InstallerOperation.Repair));
            if (retiredUninstall)
            {
                ApplyRetiredUninstallResult(result);
            }
        }
        catch (OperationCanceledException exception) when (generation.Cancellation.IsCancellationRequested && !ClashSharp.Installer.Contracts.InstallerExceptionPolicy.IsProcessFatal(exception))
        {
            SetCancelledIfCurrent(generation);
        }
        catch (InstallerUserCancelledException)
        {
            SetCancelledIfCurrent(generation);
        }
        catch (InstallerProtocolException exception) when (!ClashSharp.Installer.Contracts.InstallerExceptionPolicy.IsProcessFatal(exception))
        {
            SetExecutionFailureIfCurrent(generation, exception.DiagnosticCode);
        }
        catch (Exception exception)
            when (InstallerPresentationExceptionPolicy.IsRecoverable(exception))
        {
            SetExecutionFailureIfCurrent(generation, "installer.runtime.execution_failed");
        }
        finally
        {
            Interlocked.Exchange(ref acceptProgress, 0);
            if (retiredUninstall && IsCurrent(generation) && StatusBadge == T("已取消"))
            {
                StatusDetail = retiredStarted ? RetiredUninstallRecoveryDetail : T("尚未开始卸载此账户副本。");
            }
            else if (retiredUninstall && IsCurrent(generation) && StatusBadge == T("失败"))
            {
                StatusDetail = DescribeRetiredUninstallFailure(DiagnosticCode);
            }
            CompleteOperation(generation);
        }
    }

    /// <summary>Runs on the captured UI scheduler, owns its cancellation registration, and drains before the generation ends.</summary>
    private async Task<bool> ConfirmOwnerTransferAsync(InstallerOwnerTransferConfirmation confirmation,
        OperationGeneration generation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCurrent(generation) || _ownerTransferDecision is not null)
        {
            throw new InstallerProtocolException("installer.owner_transfer.confirmation_unavailable");
        }
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ownerTransferDecision = decision;
        OwnerTransferConfirmationTitle = confirmation.IsRecovery ? T("继续切换到当前账户？") : T("切换到当前账户？");
        IsOwnerTransferConfirmationVisible = true;
        ProgressStatus = T("等待确认，尚未开始本次切换。");
        using CancellationTokenRegistration registration = cancellationToken.Register(() => decision.TrySetCanceled(cancellationToken));
        try
        {
            return await decision.Task;
        }
        finally
        {
            _ownerTransferDecision = null;
            if (!_disposed)
            {
                IsOwnerTransferConfirmationVisible = false;
                ProgressStatus = cancellationToken.IsCancellationRequested ? T("正在收尾…") : T("正在处理账户切换…");
            }
        }
    }

    private bool CanStartOperation => !_disposed && !_shutdownRequested && !_awaitingRemoval && !IsBusy;

    private OperationGeneration? TryBeginOperation()
    {
        lock (_operationSync)
        {
            if (_disposed || _shutdownRequested || _awaitingRemoval || _activeCancellation is not null)
            {
                return null;
            }

            var cancellation = new CancellationTokenSource();
            _activeCancellation = cancellation;
            return new OperationGeneration(++_generation, cancellation);
        }
    }

    private bool IsCurrent(OperationGeneration operation)
    {
        lock (_operationSync)
        {
            return !_disposed
                && operation.Generation == _generation
                && ReferenceEquals(_activeCancellation, operation.Cancellation);
        }
    }

    private void CompleteOperation(OperationGeneration operation)
    {
        bool wasCurrent;
        IDisposable? runtimeLifetime = null;
        lock (_operationSync)
        {
            wasCurrent = ReferenceEquals(_activeCancellation, operation.Cancellation);
            if (wasCurrent)
            {
                _activeCancellation = null;
                if (_runtimeDisposePending)
                {
                    _runtimeDisposePending = false;
                    runtimeLifetime = _runtime as IDisposable;
                }
            }
        }

        operation.Cancellation.Dispose();
        runtimeLifetime?.Dispose();
        if (wasCurrent && !_disposed)
        {
            IsBusy = false;
            IsProgressIndeterminate = false;
        }
    }

    private void CancelActiveOperation() => RequestCancellation();

    private void SetCancelledIfCurrent(OperationGeneration operation)
    {
        if (!IsCurrent(operation))
        {
            return;
        }

        InvalidateReadiness();
        StatusBadge = T("已取消");
        StatusTitle = T("操作已取消");
        StatusDetail = T("取消请求已处理。重新检查后可继续未完成的操作。");
        DiagnosticCode = "installer.cancelled";
        ProgressStatus = T("操作已取消。");
    }

    private void SetInspectionFailureIfCurrent(OperationGeneration operation, string diagnosticCode)
    {
        if (!IsCurrent(operation))
        {
            return;
        }

        InvalidateReadiness();
        StatusBadge = T("已阻止");
        _accountActionsBlocked = diagnosticCode != "installer.transaction.root_verification_failed";
        bool releaseConflict = diagnosticCode == "installer.transaction.release_conflict";
        StatusTitle = releaseConflict ? T("请使用原安装器继续") : T("无法检查安装状态");
        StatusDetail = releaseConflict
            ? T("另一个版本的安装器留下了未完成的操作。请关闭此窗口，打开启动该操作的安装器，重新检查并继续。")
            : T("请重新检查；若问题持续，可展开详情查看诊断代码。");
        DiagnosticCode = diagnosticCode;
        ProgressStatus = T("就绪检查失败。");
        ApplyFailureGuidance(diagnosticCode);
    }

    private void SetExecutionFailureIfCurrent(OperationGeneration operation, string diagnosticCode)
    {
        if (!IsCurrent(operation))
        {
            return;
        }

        InvalidateReadiness();
        StatusBadge = T("失败");
        StatusTitle = T("操作未完成");
        StatusDetail = T("请使用本次操作所用的安装器重新检查，或保留诊断代码以便排查。");
        DiagnosticCode = diagnosticCode;
        ProgressStatus = T("需要恢复或诊断。");
        ApplyFailureGuidance(diagnosticCode);
    }

    private void ApplyExecutionResult(InstallerExecutionResult result)
    {
        // Every mutation or recovery attempt invalidates the readiness snapshot. A fresh trusted
        // inspection is required before the primary command can be enabled again.
        InvalidateReadiness();
        DiagnosticCode = result.DiagnosticCode;
        (StatusBadge, StatusTitle, StatusDetail, ProgressStatus) = result.Outcome switch
        {
            InstallerExecutionOutcome.Succeeded =>
                (T("已完成"), T("操作已完成"), T("可以关闭安装器，或重新检查以管理此应用。"), T("操作完成。")),
            InstallerExecutionOutcome.Blocked =>
                (T("已阻止"), T("暂时无法继续"), T("当前检查未通过，系统未被更改。请展开详情查看原因。"), T("操作未开始。")),
            InstallerExecutionOutcome.Cancelled =>
                (T("已取消"), T("操作已取消"), GetRecoveryDetail(result), T("操作已取消。")),
            InstallerExecutionOutcome.Uncertain =>
                (T("需要恢复"), T("操作状态尚未确认"), GetRecoveryDetail(result), T("必须重新检查并恢复。")),
            InstallerExecutionOutcome.Failed =>
                (T("失败"), T("操作未完成"), GetRecoveryDetail(result), T("需要恢复或诊断。")),
            _ =>
                (T("失败"), T("结果协议无效"), T("运行时返回了未知结果；安装器已保持禁用。"), T("需要诊断。")),
        };

        if (result.Outcome is InstallerExecutionOutcome.Failed or InstallerExecutionOutcome.Blocked
            && result.DiagnosticCode == "installer.package.content_conflict")
        {
            StatusTitle = T("同版本安装包内容冲突");
            StatusDetail = Sentences(T("候选包与系统中同版本软件包的内容不一致，直接重试无法解决。请保留诊断代码和安装包，联系发布者提供可维护的更新包。"),
                result.RecoveryPending
                    ? T("请备份应用数据。当前未完成的操作仍需使用此安装器恢复，不能直接换用另一个安装包。")
                    : T("检查已在维护开始前停止，现有应用和服务保留。可关闭安装器后继续使用应用。"));
            ProgressStatus = result.RecoveryPending ? T("需要恢复或诊断。") : T("操作未开始。");
        }

        if (result.Outcome is InstallerExecutionOutcome.Failed or InstallerExecutionOutcome.Blocked)
        {
            ApplyFailureGuidance(result.DiagnosticCode);
            if (result.DiagnosticCode is "installer.machine_certificate.ownership_conflict"
                or "installer.certificate.ownership_conflict")
            {
                StatusTitle = T("需要使用原安装包");
                StatusDetail = result.RecoveryPending
                    ? T("现有操作尚未完成。请用启动该操作的 Setup.exe 继续恢复。")
                    : T("检查已在维护开始前停止。若要换用此版本，请先备份应用数据，再用原版本的 Setup.exe 卸载，随后安装此版本。");
                ProgressStatus = result.RecoveryPending ? T("需要恢复或诊断。") : T("操作未开始。");
            }
        }

        if (result.Outcome == InstallerExecutionOutcome.Succeeded)
        {
            ProgressValue = 100;
            if (result.LastDurablePhase == InstallerTransactionPhase.OriginalRestored)
            {
                StatusTitle = T("已保留原安装");
                StatusDetail = T("原应用、文件和服务状态已核验，可以关闭安装器并继续使用原版本。");
                ProgressStatus = T("原安装已恢复。");
            }
            if (result.DirectoryCleanupReport is { } cleanup)
            {
                ApplyDirectoryCleanupReport(cleanup);
            }
        }
    }

    private void ApplyFailureGuidance(string diagnosticCode)
    {
        if (diagnosticCode is "installer.package.store_managed" or "installer.package.channels_conflict"
            or "installer.package.store_identity_invalid")
        {
            _accountActionsBlocked = true;
            StatusTitle = T("请检查安装渠道");
            StatusDetail = T("无法确认安装渠道。请在 Windows 设置中检查已安装的 Clash#，然后重新检查。");
        }
        else if (diagnosticCode == "installer.preferences.network_restore_unconfirmed")
        {
            StatusTitle = T("请先还原网络修正");
            StatusDetail = T("无法确认网络修正已还原，已停止卸载。请在 Clash# 的设置中打开 Windows 集成，还原终端、WSL 和 Microsoft Store 的修正，然后退出应用并重试。");
        }
        else if (diagnosticCode == "installer.transaction.root_verification_failed")
        {
            StatusTitle = T("无法读取现有安装记录");
            StatusDetail = T("如果此前由其他 Windows 账户安装，可在“详细信息”中检查并切换使用账户，或卸载旧账户副本。否则请保留诊断代码并反馈。");
        }
        else if (diagnosticCode == "installer.elevation.certificate_untrusted")
        {
            StatusTitle = T("安装包签名尚未受信任");
            StatusDetail = T("Windows 未能确认此安装包的来源。请从项目的 GitHub Release 重新下载完整压缩包，完整解压后运行 Setup.exe。若仍失败，请向提供者反馈诊断代码。");
        }
        else if (diagnosticCode == "installer.elevation.certificate_expired")
        {
            StatusTitle = T("安装包签名证书已过期");
            StatusDetail = T("请检查电脑的日期和时间，并向安装包提供者获取新版本。完整解压新安装包后，再运行 Setup.exe。");
        }
        else if (diagnosticCode == "installer.elevation.certificate_revoked")
        {
            StatusTitle = T("安装包签名证书已被撤销");
            StatusDetail = T("请向安装包提供者获取使用有效证书签名的新版本，完整解压后运行 Setup.exe。");
        }
        else if (diagnosticCode == "installer.elevation.authenticode_missing")
        {
            StatusTitle = T("安装包缺少有效签名");
            StatusDetail = T("请重新获取完整安装包，完整解压后运行其中的 Setup.exe，并保留随附文件。");
        }
        else if (diagnosticCode is "installer.elevation.authenticode_invalid" or "installer.elevation.signer_mismatch")
        {
            StatusTitle = T("安装包签名校验失败");
            StatusDetail = T("安装器文件可能已损坏、被修改，或与安装载荷不属于同一版本。请重新获取完整安装包，完整解压后运行其中的 Setup.exe。");
        }
        else if (diagnosticCode.StartsWith("installer.recovery.original_", StringComparison.Ordinal)
            || diagnosticCode is "installer.recovery.phase_invalid" or "installer.recovery.capability_unavailable")
        {
            StatusTitle = T("无法确认原安装可恢复");
            StatusDetail = T("原包、文件或服务状态已改变，或恢复记录不完整。请使用此安装器重新检查并继续完成安装。");
        }
        else if (diagnosticCode == "installer.release.locked_file_hash_mismatch")
        {
            StatusTitle = T("安装文件校验失败");
            StatusDetail = T("文件可能已损坏或与此安装器不匹配。请重新获取同一版本的完整安装包，完整解压后运行其中的安装器，并保留全部随附文件。");
        }
        else if (diagnosticCode is "installer.release.payload_file_set_invalid"
            or "installer.release.payload_directory_set_invalid" or "installer.release.payload_reparse_rejected")
        {
            StatusTitle = T("安装文件不完整或不匹配");
            StatusDetail = T("请重新获取同一版本的完整安装包，完整解压后运行其中的安装器，并保留全部随附文件，不要混用其他版本的文件。");
        }
        else if (diagnosticCode is "installer.release.payload_lock_failed" or "installer.elevation.executable_lock_failed")
        {
            StatusTitle = T("无法读取安装文件");
            StatusDetail = T("请关闭正在使用这份安装包的其他程序，将完整压缩包解压到新的本机文件夹，再从该目录运行 Setup.exe。");
        }
        else if (diagnosticCode == "installer.concurrent_action_rejected")
        {
            StatusTitle = T("已有安装操作正在执行");
            StatusDetail = T("请等待另一项安装、修复或卸载操作完成，再使用原安装器重新检查。");
        }
        else if (diagnosticCode == "installer.machine_helper.session_unavailable")
        {
            StatusTitle = T("无法建立安装会话");
            StatusDetail = T("请确认没有其他安装器正在执行操作；如有，请等待其完成，再使用原安装器重新检查。如果仍然失败，请保留诊断代码以便排查。");
        }
        else if (diagnosticCode == "installer.package.downgrade_rejected")
        {
            StatusTitle = T("已安装更新的版本");
            StatusDetail = T("此电脑上的 Clash# 比此安装包更新，安装器不会降级，系统未被更改。如需修复，请使用相同或更新版本的安装包；也可以重新检查后在此卸载。");
        }
    }

    private void ApplyDirectoryCleanupReport(InstallerDirectoryCleanupReport cleanup)
    {
        ProgressStatus = T("卸载完成。");
        if (!cleanup.HasRetained)
        {
            StatusTitle = T("卸载已完成");
            StatusDetail = _storeInstalled ? T("独立版已移除。商店版仍由 Windows 管理。")
                : T("Clash# 已从此电脑移除。可以关闭安装器，或重新检查以再次安装。");
            return;
        }

        StatusTitle = T("卸载已完成，部分目录已保留");
        StatusDetail = T("以下目录含有其他内容，或无法确认由安装器创建，因此已保留：")
            + Environment.NewLine
            + string.Join(Environment.NewLine, cleanup.Entries
                .Where(static entry => entry.Disposition is
                    InstallerDirectoryCleanupDisposition.RetainedNonEmpty
                    or InstallerDirectoryCleanupDisposition.RetainedUnprovenOwnership)
                .Select(entry => entry.Disposition == InstallerDirectoryCleanupDisposition.RetainedNonEmpty
                    ? F("{0}：包含其他内容。", GetDirectoryLabel(entry.Role))
                    : F("{0}：无法确认由安装器创建。", GetDirectoryLabel(entry.Role))))
            + Environment.NewLine + T("可以关闭安装器。");
    }

    private string GetDirectoryLabel(InstallerDirectoryRole role) => role switch
    {
        InstallerDirectoryRole.ProgramFilesProduct => T("程序目录（Program Files\\ClashSharp）"),
        InstallerDirectoryRole.ProgramDataProduct => T("共享数据目录（ProgramData\\ClashSharp）"),
        InstallerDirectoryRole.InstallerRoot => T("安装记录目录（ProgramData\\ClashSharp\\Installer）"),
        InstallerDirectoryRole.InstallerVersion => T("安装记录子目录（ProgramData\\ClashSharp\\Installer\\v2）"),
        InstallerDirectoryRole.AuthorityRoot => T("安装管理目录（ProgramData\\ClashSharp\\InstallerAuthority）"),
        InstallerDirectoryRole.AuthorityVersion => T("安装管理子目录（ProgramData\\ClashSharp\\InstallerAuthority\\v1）"),
        _ => throw new InstallerProtocolException("installer.runtime.result_invalid"),
    };

    private string GetRecoveryDetail(InstallerExecutionResult result) => result.RecoveryPending
        ? T("进度已保留。请使用本次操作所用的安装器重新检查并继续。")
        : T("操作尚未完成，请重新检查安装状态。");

    private void SetUnhandledCommandFailure()
    {
        InvalidateReadiness();
        StatusBadge = T("失败");
        StatusTitle = T("界面命令未完成");
        StatusDetail = T("请重新检查后重试，或展开详情查看诊断代码。");
        DiagnosticCode = "installer.presentation.command_failed";
    }

    private void InvalidateReadiness()
    {
        _offersCertificateRemoval = false;
        _offerStore = false;
        LinkFailure = string.Empty;
        _canLaunchApplication = false;
        _canRestoreOriginal = false;
        Capabilities = Array.Empty<InstallerCapabilityStatus>();
        CanExecuteMutations = false;
        _isUpgrade = false;
        _secondaryOperation = null;
        SecondaryActionText = string.Empty;
        HasSecondaryAction = false;
    }

    private void NotifyCommandAvailability()
    {
        ConfirmStandaloneRemovalCommand.NotifyCanExecuteChanged();
        DeclineStandaloneRemovalCommand.NotifyCanExecuteChanged();
        OpenStoreCommand.NotifyCanExecuteChanged();
        OpenInstalledAppsCommand.NotifyCanExecuteChanged();
        LaunchApplicationCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        PrimaryActionCommand.NotifyCanExecuteChanged();
        SecondaryActionCommand.NotifyCanExecuteChanged();
        RestoreOriginalCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        OwnerTransferCommand.NotifyCanExecuteChanged();
        RetiredUninstallCommand.NotifyCanExecuteChanged();
        CompletePreferencesCommand.NotifyCanExecuteChanged();
        ResetInstallPreferencesCommand.NotifyCanExecuteChanged();
    }

    private void NotifyActionVisibility()
    {
        OnPropertyChanged(nameof(StandaloneRemovalDetail));
        OnPropertyChanged(nameof(IsStandaloneRemovalVisible));
        OnPropertyChanged(nameof(IsStoreLinkVisible));
        OnPropertyChanged(nameof(IsInstalledAppsLinkVisible));
        OnPropertyChanged(nameof(IsLaunchApplicationVisible));
        OnPropertyChanged(nameof(IsLaunchApplicationEmphasized));
        OnPropertyChanged(nameof(IsLaunchApplicationSecondary));
        OnPropertyChanged(nameof(IsPrimaryActionVisible));
        OnPropertyChanged(nameof(IsPrimaryActionDefault));
        OnPropertyChanged(nameof(IsSecondaryActionVisible));
        OnPropertyChanged(nameof(IsOriginalRestoreActionVisible));
        OnPropertyChanged(nameof(IsCancelActionVisible));
        OnPropertyChanged(nameof(IsOwnerTransferActionVisible));
        OnPropertyChanged(nameof(IsRetiredUninstallActionVisible));
        OnPropertyChanged(nameof(IsInstallPreferencesVisible));
        OnPropertyChanged(nameof(IsCertificateRemovalVisible));
        OnPropertyChanged(nameof(CanEditInstallPreferences));
        OnPropertyChanged(nameof(IsCompletePreferencesVisible));
    }

    private void ApplyProductState(InstallerRuntimeReadiness readiness)
    {
        _isUpgrade = readiness.IsUpgrade;
        _resumeRemoval = readiness.RecoveryOperation == InstallerOperation.Uninstall;
        _offersCertificateRemoval = readiness.ProductState == InstallerProductState.Installed
            && readiness.AllowedOperations.Contains(InstallerOperation.Uninstall)
            && _runtime is IInstallerCertificateRetention { SupportsCertificateRetention: true };
        OnPropertyChanged(nameof(IsCertificateRemovalVisible));
        _offersInstallPreferences = !_storeInstalled && readiness.ProductState == InstallerProductState.Available
            && _runtime is IInstallerPreferencesRuntime { SupportsInstallPreferences: true };
        InstallerOperation fallbackOperation = readiness.ProductState switch
        {
            InstallerProductState.Available => InstallerOperation.Install,
            InstallerProductState.Installed => InstallerOperation.Repair,
            InstallerProductState.RecoveryRequired => readiness.RecoveryOperation!.Value,
            _ => throw new InstallerProtocolException(
                "installer.runtime.readiness_invalid"),
        };
        _primaryOperation = readiness.AllowedOperations.Count > 0
            ? readiness.AllowedOperations[0]
            : fallbackOperation;
        _secondaryOperation = readiness.AllowedOperations.Count > 1
            ? readiness.AllowedOperations[1]
            : null;
        PrimaryActionText = _storeInstalled && _primaryOperation == InstallerOperation.Uninstall
            ? T("仅卸载独立版")
            : readiness.ProductState == InstallerProductState.RecoveryRequired
            ? GetContinueLabel(_primaryOperation)
            : GetOperationLabel(_primaryOperation, _isUpgrade);
        SecondaryActionText = _secondaryOperation is { } secondary
            ? GetOperationLabel(secondary)
            : string.Empty;

        HasSecondaryAction = readiness.CanExecute
            && _secondaryOperation is not null;
    }

    private string GetOperationLabel(InstallerOperation operation, bool isUpgrade = false) => operation switch
    {
        InstallerOperation.Install => T("安装"),
        InstallerOperation.Repair => isUpgrade ? T("更新") : T("修复"),
        InstallerOperation.Uninstall => T("卸载"),
        _ => T("执行"),
    };

    private string GetContinueLabel(InstallerOperation operation) => operation switch
    {
        InstallerOperation.Install => T("继续安装"),
        InstallerOperation.Repair => T("继续修复"),
        InstallerOperation.Uninstall => T("继续卸载"),
        _ => T("继续执行"),
    };

    /// <summary>
    /// Joins complete sentences: Chinese text runs them together, the other languages separate them with a space.
    /// </summary>
    private string Sentences(params string[] sentences) => _text.JoinSentences(sentences);

    /// <summary>Translates one Simplified Chinese source text into the current installer language.</summary>
    private string T(string source) => _text[source];

    /// <summary>Translates a Simplified Chinese source format and fills in its arguments.</summary>
    private string F(string source, params object?[] arguments) => _text.Format(source, arguments);

    private static void ValidateReadiness(InstallerRuntimeReadiness readiness)
    {
        if (readiness is null
            || !HasValidProductState(readiness)
            || !HasValidAllowedOperations(readiness)
            || readiness.Store is not null && (readiness.CanRestoreOriginal || readiness.PendingUserPreferences
                || readiness.AllowedOperations.Any(static operation => operation != InstallerOperation.Uninstall))
            || readiness.IsUpgrade && (!readiness.CanExecute || readiness.ProductState != InstallerProductState.Installed
                || !readiness.AllowedOperations.Contains(InstallerOperation.Repair))
            || readiness.CanRestoreOriginal && (!readiness.CanExecute || readiness.ProductState != InstallerProductState.RecoveryRequired
                || readiness.RecoveryOperation != InstallerOperation.Repair)
            || !IsValidDiagnosticCode(readiness.DiagnosticCode)
            || !IsValidDisplayText(readiness.StatusTitle, 160)
            || !IsValidDisplayText(readiness.StatusDetail, 1_024)
            || !IsValidDisplayText(readiness.DisplayVersion, 128)
            || readiness.Capabilities is null
            || readiness.Capabilities.Count is < 1 or > 16)
        {
            throw new InstallerProtocolException("installer.runtime.readiness_invalid");
        }

        foreach (InstallerCapabilityStatus? capability in readiness.Capabilities)
        {
            if (capability is null
                || !IsValidDisplayText(capability.Name, 128)
                || !IsValidDisplayText(capability.Detail, 512)
                || (readiness.CanExecute && !capability.IsReady))
            {
                throw new InstallerProtocolException("installer.runtime.readiness_invalid");
            }
        }
    }

    private static bool HasValidProductState(InstallerRuntimeReadiness readiness) =>
        InstallerProductStatePolicy.IsValid(
            readiness.ProductState,
            readiness.RecoveryOperation);

    private static bool HasValidAllowedOperations(InstallerRuntimeReadiness readiness)
    {
        if (readiness.AllowedOperations is null
            || readiness.AllowedOperations.Count > 2
            || readiness.AllowedOperations.Any(static operation => !Enum.IsDefined(operation))
            || readiness.AllowedOperations.Distinct().Count()
                != readiness.AllowedOperations.Count
            || readiness.CanExecute != (readiness.AllowedOperations.Count > 0))
        {
            return false;
        }

        return readiness.ProductState switch
        {
            InstallerProductState.Available =>
                readiness.AllowedOperations.Count == 0
                || readiness.AllowedOperations.SequenceEqual(
                    [InstallerOperation.Install]),
            InstallerProductState.Installed =>
                readiness.AllowedOperations.Count == 0
                || readiness.AllowedOperations.SequenceEqual(
                    [InstallerOperation.Uninstall])
                || readiness.AllowedOperations.SequenceEqual(
                    [InstallerOperation.Repair, InstallerOperation.Uninstall]),
            InstallerProductState.RecoveryRequired =>
                readiness.AllowedOperations.Count == 0
                || readiness.AllowedOperations.SequenceEqual(
                    [readiness.RecoveryOperation!.Value]),
            _ => false,
        };
    }

    private static void ValidateExecutionResult(InstallerExecutionResult result, InstallerOperation? ordinaryOperation)
    {
        bool originalRestored = result is
        {
            Outcome: InstallerExecutionOutcome.Succeeded,
            LastDurablePhase: InstallerTransactionPhase.OriginalRestored,
            DiagnosticCode: "installer.recovery.original_restored", DirectoryCleanupReport: null
        }
            && ordinaryOperation == InstallerOperation.Repair;
        if (result is null
            || !Enum.IsDefined(result.Outcome)
            || (result.PreferencesWarnings & ~(InstallerPreferencesWarnings.StartupDenied | InstallerPreferencesWarnings.ProxyRecoveryDenied
                | InstallerPreferencesWarnings.ExistingSettingsPreserved | InstallerPreferencesWarnings.NativePinConfirmationPending
                | InstallerPreferencesWarnings.UserSetupPending)) != 0
            || !IsValidDiagnosticCode(result.DiagnosticCode)
            || (result.LastDurablePhase is { } phase && !Enum.IsDefined(phase))
            || (result.Outcome == InstallerExecutionOutcome.Succeeded
                && (result.RecoveryPending
                    || !originalRestored && result.LastDurablePhase != InstallerTransactionPhase.Verified))
            || (result.LastDurablePhase == InstallerTransactionPhase.OriginalRestored && ordinaryOperation != InstallerOperation.Repair)
            || (result.DiagnosticCode == "installer.recovery.original_restored" && !originalRestored))
        {
            throw new InstallerProtocolException("installer.runtime.result_invalid");
        }

        if (result.DirectoryCleanupReport is { } cleanup)
        {
            if (result.Outcome != InstallerExecutionOutcome.Succeeded
                || ordinaryOperation != InstallerOperation.Uninstall)
            {
                throw new InstallerProtocolException("installer.runtime.result_invalid");
            }
            cleanup.Validate();
        }
    }

    private static bool IsValidDiagnosticCode(string value) =>
        value is { Length: >= 1 and <= 160 }
        && value.StartsWith("installer.", StringComparison.Ordinal)
        && value.All(static character => character is >= 'a' and <= 'z'
            or >= '0' and <= '9'
            or '.'
            or '_');

    private static bool IsValidDisplayText(string value, int maximumLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximumLength;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(storage, value))
        {
            return false;
        }

        storage = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private sealed record OperationGeneration(long Generation, CancellationTokenSource Cancellation);
}
