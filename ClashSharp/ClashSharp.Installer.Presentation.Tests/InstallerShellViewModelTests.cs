using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Presentation;
using ClashSharp.Installer.Runtime;

namespace ClashSharp.Installer.Presentation.Tests;

public sealed class InstallerShellViewModelTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UninstallDefaultsToRemovingOnlyOwnedCertificatesAndHonorsOptOut(bool keep, bool uninstallOnly)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            SupportsCertificateRetention = true,
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(InstallerProductState.Installed,
                allowedOperations: uninstallOnly ? [InstallerOperation.Uninstall] : [InstallerOperation.Repair, InstallerOperation.Uninstall])),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        Assert.False(viewModel.IsCertificateRemovalVisible);
        await viewModel.InitializeAsync();
        Assert.True(viewModel.IsCertificateRemovalVisible);
        Assert.True(viewModel.RemovePackageCertificates);
        if (keep) { viewModel.RemovePackageCertificates = false; }
        await (uninstallOnly ? viewModel.PrimaryActionCommand : viewModel.SecondaryActionCommand).ExecuteAsync();
        Assert.True(viewModel.IsStandaloneRemovalVisible);
        Assert.Empty(runtime.Operations);
        await viewModel.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        Assert.Equal(keep, runtime.KeptCertificates);
        Assert.Equal(InstallerOperation.Uninstall, Assert.Single(runtime.Operations));
        Assert.False(viewModel.IsCertificateRemovalVisible);
    }

    private static Exception WrapFatalPresentationFailure(string wrapper)
    {
        Exception fatal = new FatalPresentationTestException("fatal test sentinel");
        return wrapper switch
        {
            "aggregate" => new AggregateException(new IOException("Ordinary sibling"), fatal),
            "protocol" => new InstallerProtocolException("installer.test.wrapped_failure", fatal),
            "cancel" => new OperationCanceledException("Wrapper", fatal),
            _ => fatal,
        };
    }

    [Theory]
    [InlineData("installer.machine_certificate.ownership_conflict", false)]
    [InlineData("installer.machine_certificate.ownership_conflict", true)]
    [InlineData("installer.certificate.ownership_conflict", false)]
    [InlineData("installer.certificate.ownership_conflict", true)]
    public async Task CertificateConflictDistinguishesPreflightFromStartedRecovery(string diagnostic, bool recoveryPending)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromResult(new InstallerExecutionResult(
                recoveryPending ? InstallerExecutionOutcome.Failed : InstallerExecutionOutcome.Blocked,
                diagnostic,
                recoveryPending ? InstallerTransactionPhase.Prepared : null,
                RecoveryPending: recoveryPending)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal("需要使用原安装包", viewModel.StatusTitle);
        Assert.Contains(recoveryPending ? "启动该操作的 Setup.exe 继续恢复" : "原版本的 Setup.exe 卸载", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.Equal(recoveryPending ? "需要恢复或诊断。" : "操作未开始。", viewModel.ProgressStatus);
        Assert.False(viewModel.CanExecuteMutations);
    }

    [Theory]
    [InlineData("installer.machine_helper.session_unavailable", "无法建立安装会话", false)]
    [InlineData("installer.machine_helper.session_unavailable", "无法建立安装会话", true)]
    [InlineData("installer.concurrent_action_rejected", "已有安装操作正在执行", false)]
    [InlineData("installer.concurrent_action_rejected", "已有安装操作正在执行", true)]
    public async Task SessionFailureExplainsOtherOperationsAndRequiresFreshInspection(
        string diagnosticCode, string title, bool throwFailure)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => throwFailure
                ? throw new InstallerProtocolException(diagnosticCode, new IOException("private pipe details"))
                : Task.FromResult(new InstallerExecutionResult(
                    diagnosticCode == "installer.concurrent_action_rejected"
                        ? InstallerExecutionOutcome.Blocked : InstallerExecutionOutcome.Failed,
                    diagnosticCode,
                    LastDurablePhase: null,
                    RecoveryPending: false)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal(title, viewModel.StatusTitle);
        Assert.Equal(diagnosticCode, viewModel.DiagnosticCode);
        Assert.Contains("原安装器重新检查", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("private", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.False(viewModel.CanExecuteMutations);
        Assert.False(viewModel.PrimaryActionCommand.CanExecute(null));
        Assert.False(viewModel.SecondaryActionCommand.CanExecute(null));
    }

    [Fact]
    public async Task ContentConflictExplainsRequiredRecoveryWithoutEnablingBlindRetry()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromResult(new InstallerExecutionResult(
                InstallerExecutionOutcome.Failed,
                "installer.package.content_conflict",
                InstallerTransactionPhase.MachineReserved,
                RecoveryPending: true)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal("同版本安装包内容冲突", viewModel.StatusTitle);
        Assert.Contains("直接重试无法解决", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.Contains("备份应用数据", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.False(viewModel.CanExecuteMutations);
        Assert.False(viewModel.PrimaryActionCommand.CanExecute(null));
        Assert.False(viewModel.SecondaryActionCommand.CanExecute(null));
    }

    [Fact]
    public async Task UnconfirmedNetworkRestorationGivesRecoveryInstructionsInsteadOfRemovingData()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromResult(new InstallerExecutionResult(
                InstallerExecutionOutcome.Blocked, "installer.preferences.network_restore_unconfirmed", null, RecoveryPending: false)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();
        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal("请先还原网络修正", viewModel.StatusTitle);
        Assert.Contains("Microsoft Store", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.False(viewModel.CanExecuteMutations);
    }

    [Fact]
    public async Task ContentConflictPreflightExplainsThatMaintenanceDidNotStart()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromResult(new InstallerExecutionResult(
                InstallerExecutionOutcome.Blocked, "installer.package.content_conflict", null, RecoveryPending: false)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal("同版本安装包内容冲突", viewModel.StatusTitle);
        Assert.Contains("维护开始前停止", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("当前未完成", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.Equal("操作未开始。", viewModel.ProgressStatus);
        Assert.False(viewModel.CanExecuteMutations);
    }

    [Fact]
    public void DisposeReleasesRuntimeLifetimeExactlyOnce()
    {
        var runtime = new ScriptedInstallerRuntime();
        var viewModel = new InstallerShellViewModel(runtime);

        viewModel.Dispose();
        viewModel.Dispose();

        Assert.Equal(1, runtime.DisposeCount);
    }

    [Theory]
    [InlineData(InstallerProductState.Available, "安装")]
    [InlineData(InstallerProductState.Installed, "修复")]
    public async Task OrdinaryProductStateSelectsItsFixedPrimaryAction(
        InstallerProductState productState,
        string actionText)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(
                InstallerPresentationTestData.Readiness(productState)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.True(viewModel.CanExecuteMutations);
        Assert.Equal(actionText, viewModel.PrimaryActionText);
        Assert.Equal(productState == InstallerProductState.Installed ? "已安装" : "未安装", viewModel.StatusBadge);
        Assert.True(viewModel.PrimaryActionCommand.CanExecute(parameter: null));
        Assert.True(viewModel.IsPrimaryActionVisible);
        Assert.Equal(
            productState == InstallerProductState.Installed,
            viewModel.IsSecondaryActionVisible);
        Assert.False(viewModel.IsCancelActionVisible);
        Assert.Equal(
            productState == InstallerProductState.Installed,
            viewModel.HasSecondaryAction);
        Assert.Equal(
            productState == InstallerProductState.Installed,
            viewModel.SecondaryActionCommand.CanExecute(parameter: null));
        Assert.Single(viewModel.Capabilities);
    }

    [Fact]
    public async Task InstalledReadinessOffersRepairAndUninstallOnTheSameCard()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(
                InstallerProductState.Installed)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.Equal("修复", viewModel.PrimaryActionText);
        Assert.Equal("卸载", viewModel.SecondaryActionText);
        Assert.True(viewModel.HasSecondaryAction);
        Assert.True(viewModel.PrimaryActionCommand.CanExecute(parameter: null));
        Assert.True(viewModel.SecondaryActionCommand.CanExecute(parameter: null));
        Assert.True(viewModel.IsPrimaryActionVisible);
        Assert.True(viewModel.IsSecondaryActionVisible);
        Assert.False(viewModel.IsCancelActionVisible);

        await viewModel.SecondaryActionCommand.ExecuteAsync();
        Assert.True(viewModel.IsStandaloneRemovalVisible);
        Assert.Empty(runtime.Operations);
        await viewModel.ConfirmStandaloneRemovalCommand.ExecuteAsync();

        Assert.Equal(new[] { InstallerOperation.Uninstall }, runtime.Operations);
        Assert.False(viewModel.HasSecondaryAction);
        Assert.False(viewModel.SecondaryActionCommand.CanExecute(parameter: null));
    }

    [Fact]
    public async Task UninstallOnlyReadinessCannotExposeRepair()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(
                InstallerProductState.Installed,
                allowedOperations: [InstallerOperation.Uninstall])),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.Equal("卸载", viewModel.PrimaryActionText);
        Assert.False(viewModel.HasSecondaryAction);
        Assert.False(viewModel.IsSecondaryActionVisible);
        await viewModel.PrimaryActionCommand.ExecuteAsync();
        Assert.True(viewModel.IsStandaloneRemovalVisible);
        Assert.Empty(runtime.Operations);
        await viewModel.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        Assert.Equal([InstallerOperation.Uninstall], runtime.Operations);
    }

    [Theory]
    [InlineData(InstallerOperation.Install, "继续安装")]
    [InlineData(InstallerOperation.Repair, "继续修复")]
    [InlineData(InstallerOperation.Uninstall, "继续卸载")]
    public async Task DurableRecoveryExposesOnlyItsExactPrimaryOperation(
        InstallerOperation operation,
        string expectedLabel)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(
                InstallerProductState.RecoveryRequired,
                recoveryOperation: operation)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.Equal(expectedLabel, viewModel.PrimaryActionText);
        Assert.True(viewModel.IsPrimaryActionVisible);
        Assert.False(viewModel.IsSecondaryActionVisible);
        Assert.False(viewModel.HasSecondaryAction);

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal([operation], runtime.Operations);
    }

    [Theory]
    [InlineData(InstallerProductState.Available, null)]
    [InlineData(InstallerProductState.Installed, null)]
    [InlineData(InstallerProductState.RecoveryRequired, InstallerOperation.Install)]
    [InlineData(InstallerProductState.RecoveryRequired, InstallerOperation.Repair)]
    [InlineData(InstallerProductState.RecoveryRequired, InstallerOperation.Uninstall)]
    public async Task BlockedReadinessKeepsEveryStateMutationCommandHidden(
        InstallerProductState productState,
        InstallerOperation? recoveryOperation)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(
                productState,
                canExecute: false,
                diagnosticCode: "installer.environment.windows_11_required",
                recoveryOperation: recoveryOperation)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.False(viewModel.CanExecuteMutations);
        Assert.False(viewModel.PrimaryActionCommand.CanExecute(parameter: null));
        Assert.False(viewModel.IsPrimaryActionVisible);
        Assert.False(viewModel.IsSecondaryActionVisible);
        Assert.False(viewModel.IsCancelActionVisible);
        Assert.False(viewModel.HasSecondaryAction);
        Assert.Equal("installer.environment.windows_11_required", viewModel.DiagnosticCode);
        Assert.Equal("暂不可用", viewModel.StatusBadge);
    }

    [Theory]
    [InlineData("unknown_product_state")]
    [InlineData("unready_capability")]
    [InlineData("bad_diagnostic")]
    [InlineData("missing_capabilities")]
    [InlineData("recovery_missing_operation")]
    [InlineData("recovery_unknown_operation")]
    [InlineData("ordinary_has_recovery_operation")]
    [InlineData("can_execute_without_operation")]
    [InlineData("blocked_with_operation")]
    [InlineData("installed_repair_only")]
    public async Task InvalidReadinessFailsClosed(string invalidCase)
    {
        InstallerRuntimeReadiness readiness = invalidCase switch
        {
            "unknown_product_state" => InstallerPresentationTestData.Readiness() with
            {
                ProductState = (InstallerProductState)999,
            },
            "unready_capability" => InstallerPresentationTestData.Readiness(
                capabilities: [new("发布清单", "尚未验证。", false)]),
            "bad_diagnostic" => InstallerPresentationTestData.Readiness(
                diagnosticCode: "raw exception text"),
            "missing_capabilities" => InstallerPresentationTestData.Readiness() with
            {
                Capabilities = null!,
            },
            "recovery_missing_operation" => InstallerPresentationTestData.Readiness(
                InstallerProductState.RecoveryRequired),
            "recovery_unknown_operation" => InstallerPresentationTestData.Readiness(
                InstallerProductState.RecoveryRequired,
                recoveryOperation: (InstallerOperation)999),
            "ordinary_has_recovery_operation" => InstallerPresentationTestData.Readiness() with
            {
                RecoveryOperation = InstallerOperation.Uninstall,
            },
            "can_execute_without_operation" => InstallerPresentationTestData.Readiness(
                allowedOperations: []),
            "blocked_with_operation" => InstallerPresentationTestData.Readiness(
                canExecute: false,
                allowedOperations: [InstallerOperation.Install]),
            "installed_repair_only" => InstallerPresentationTestData.Readiness(
                InstallerProductState.Installed,
                allowedOperations: [InstallerOperation.Repair]),
            _ => throw new InvalidOperationException(),
        };
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(readiness),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.False(viewModel.CanExecuteMutations);
        Assert.False(viewModel.HasSecondaryAction);
        Assert.False(viewModel.SecondaryActionCommand.CanExecute(parameter: null));
        Assert.Equal("installer.runtime.readiness_invalid", viewModel.DiagnosticCode);
        Assert.Equal("已阻止", viewModel.StatusBadge);
    }

    [Fact]
    public async Task ReadinessCapabilitiesAreSnapshotted()
    {
        var capabilities = new List<InstallerCapabilityStatus>
        {
            new("Windows 11+ x64", "已验证。", true),
        };
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(
                capabilities: capabilities)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();
        capabilities.Clear();

        Assert.Single(viewModel.Capabilities);
    }

    [Fact]
    public async Task SuccessfulExecutionUsesFixedPrimaryOperationAndRequiresFreshReadiness()
    {
        var runtime = new ScriptedInstallerRuntime();
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal(new[] { InstallerOperation.Install }, runtime.Operations);
        Assert.Equal("已完成", viewModel.StatusBadge);
        Assert.Equal("操作已完成", viewModel.StatusTitle);
        Assert.Equal(100, viewModel.ProgressValue);
        Assert.Empty(viewModel.Capabilities);
        Assert.False(viewModel.CanExecuteMutations);
        Assert.False(viewModel.PrimaryActionCommand.CanExecute(parameter: null));
    }

    [Theory]
    [InlineData(InstallerExecutionOutcome.Blocked, false, "已阻止", "操作未开始。", "系统未被更改")]
    [InlineData(InstallerExecutionOutcome.Cancelled, true, "已取消", "操作已取消。", "本次操作所用的安装器")]
    [InlineData(InstallerExecutionOutcome.Uncertain, true, "需要恢复", "必须重新检查并恢复。", "本次操作所用的安装器")]
    [InlineData(InstallerExecutionOutcome.Failed, true, "失败", "需要恢复或诊断。", "本次操作所用的安装器")]
    public async Task NonSuccessOutcomesRemainFailClosed(
        InstallerExecutionOutcome outcome,
        bool recoveryPending,
        string expectedBadge,
        string expectedProgress,
        string expectedDetail)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromResult(InstallerPresentationTestData.Result(
                outcome,
                recoveryPending,
                InstallerTransactionPhase.Prepared)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal(expectedBadge, viewModel.StatusBadge);
        Assert.Equal(expectedProgress, viewModel.ProgressStatus);
        Assert.False(viewModel.CanExecuteMutations);
        Assert.Contains(
            expectedDetail,
            viewModel.StatusDetail,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, InstallerTransactionPhase.Verified)]
    [InlineData(false, InstallerTransactionPhase.Prepared)]
    public async Task InvalidSuccessResultIsRejected(
        bool recoveryPending,
        InstallerTransactionPhase phase)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromResult(InstallerPresentationTestData.Result(
                recoveryPending: recoveryPending,
                phase: phase)),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        await viewModel.PrimaryActionCommand.ExecuteAsync();

        Assert.Equal("installer.runtime.result_invalid", viewModel.DiagnosticCode);
        Assert.Equal("失败", viewModel.StatusBadge);
        Assert.False(viewModel.CanExecuteMutations);
    }

    [Fact]
    public async Task RuntimeExceptionsAreSanitizedAtBothPresentationBoundaries()
    {
        var inspectFailure = new ScriptedInstallerRuntime
        {
            Inspect = _ => throw new IOException("secret path"),
        };
        using var inspectionViewModel = new InstallerShellViewModel(inspectFailure);
        await inspectionViewModel.InitializeAsync();
        Assert.Equal("installer.runtime.inspection_failed", inspectionViewModel.DiagnosticCode);
        Assert.DoesNotContain("secret", inspectionViewModel.StatusDetail, StringComparison.Ordinal);

        var executeFailure = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => throw new IOException("secret path"),
        };
        using var executionViewModel = new InstallerShellViewModel(executeFailure);
        await executionViewModel.InitializeAsync();
        await executionViewModel.PrimaryActionCommand.ExecuteAsync();
        Assert.Equal("installer.runtime.execution_failed", executionViewModel.DiagnosticCode);
        Assert.DoesNotContain("secret", executionViewModel.StatusDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReleaseConflictExplainsWhichInstallerCanResumeAndKeepsMutationsBlocked()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => throw new InstallerProtocolException("installer.transaction.release_conflict"),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        await viewModel.InitializeAsync();

        Assert.Equal("请使用原安装器继续", viewModel.StatusTitle);
        Assert.Contains("启动该操作的安装器", viewModel.StatusDetail, StringComparison.Ordinal);
        Assert.False(viewModel.CanExecuteMutations);
        Assert.Equal("installer.transaction.release_conflict", viewModel.DiagnosticCode);
    }

    [Theory]
    [InlineData("direct")]
    [InlineData("aggregate")]
    [InlineData("protocol")]
    [InlineData("cancel")]
    public async Task FatalInspectionFailurePropagatesAfterReleasingTheSingleFlightGate(string wrapper)
    {
        Exception cause = WrapFatalPresentationFailure(wrapper);
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromException<InstallerRuntimeReadiness>(cause),
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        Assert.Same(cause, await Record.ExceptionAsync(viewModel.InitializeAsync));
        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.RefreshCommand.CanExecute(parameter: null));
    }

    [Theory]
    [InlineData("direct")]
    [InlineData("aggregate")]
    [InlineData("protocol")]
    [InlineData("cancel")]
    public async Task FatalExecutionFailurePropagatesAfterInvalidatingReadiness(string wrapper)
    {
        Exception cause = WrapFatalPresentationFailure(wrapper);
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = (_, _, _) => Task.FromException<InstallerExecutionResult>(cause),
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        Assert.Same(cause, await Record.ExceptionAsync(viewModel.PrimaryActionCommand.ExecuteAsync));
        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.CanExecuteMutations);
        Assert.False(viewModel.PrimaryActionCommand.CanExecute(parameter: null));
    }

    [Fact]
    public async Task CancelCommandCancelsTheOnlyActiveMutation()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = new ScriptedInstallerRuntime
        {
            Execute = async (_, _, cancellationToken) =>
            {
                entered.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            },
        };
        using var viewModel = new InstallerShellViewModel(runtime);
        await viewModel.InitializeAsync();

        Task execution = viewModel.PrimaryActionCommand.ExecuteAsync();
        await entered.Task;
        Assert.True(viewModel.IsBusy);
        Assert.True(viewModel.CancelCommand.CanExecute(parameter: null));
        Assert.False(viewModel.IsPrimaryActionVisible);
        Assert.False(viewModel.IsSecondaryActionVisible);
        Assert.True(viewModel.IsCancelActionVisible);
        viewModel.CancelCommand.Execute(parameter: null);
        await execution;

        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.IsPrimaryActionVisible);
        Assert.False(viewModel.IsSecondaryActionVisible);
        Assert.False(viewModel.IsCancelActionVisible);
        Assert.Equal("已取消", viewModel.StatusBadge);
        Assert.Equal("installer.cancelled", viewModel.DiagnosticCode);
    }

    [Fact]
    public async Task WindowShutdownCancellationUsesTheSameActiveGeneration()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = async cancellationToken =>
            {
                entered.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            },
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        Task inspection = viewModel.InitializeAsync();
        await entered.Task;
        viewModel.RequestCancellation();
        await inspection;

        Assert.False(viewModel.IsBusy);
        Assert.Equal("installer.cancelled", viewModel.DiagnosticCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationImmediatelyReportsDrainAndWindowDisposesOnlyAfterBackendExit(bool inspection)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int cancellationRequests = 0;
        var runtime = new ScriptedInstallerRuntime();
        async Task DrainAsync(CancellationToken token)
        {
            using CancellationTokenRegistration registration = token.Register(() => cancellationRequests++);
            entered.SetResult();
            await drain.Task;
            token.ThrowIfCancellationRequested();
        }
        if (inspection)
        {
            runtime.Inspect = async token =>
            {
                await DrainAsync(token);
                return InstallerPresentationTestData.Readiness();
            };
        }
        else
        {
            runtime.Execute = async (_, _, token) =>
            {
                await DrainAsync(token);
                return InstallerPresentationTestData.Result();
            };
        }
        using var viewModel = new InstallerShellViewModel(runtime);
        if (!inspection) { await viewModel.InitializeAsync(); }
        Task active = inspection ? viewModel.InitializeAsync() : viewModel.PrimaryActionCommand.ExecuteAsync();
        try
        {
            await entered.Task.WaitAsync(TestTimeouts.Completion);
            // This is the Window's close contract: request cancellation, dispose after IsBusy clears.
            viewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(viewModel.IsBusy) && !viewModel.IsBusy) { viewModel.Dispose(); }
            };
            viewModel.RequestCancellation();
            Assert.True(viewModel.IsCancellationRequested);
            Assert.True(viewModel.IsBusy);
            Assert.False(active.IsCompleted);
            Assert.Equal("正在取消操作", viewModel.StatusTitle);
            Assert.Equal("正在等待操作收尾…", viewModel.ProgressStatus);
            Assert.False(viewModel.CancelCommand.CanExecute(null));
            Assert.False(viewModel.PrimaryActionCommand.CanExecute(null));
            Assert.Equal(0, runtime.DisposeCount);
            viewModel.RequestCancellation();
            viewModel.CancelCommand.Execute(null);
            Assert.Equal(1, cancellationRequests);
        }
        finally
        {
            drain.TrySetResult();
            await active.WaitAsync(TestTimeouts.Completion);
        }
        Assert.False(viewModel.IsBusy);
        Assert.Equal("installer.cancelled", viewModel.DiagnosticCode);
        Assert.Equal(1, runtime.DisposeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposeDuringAcceptedOperationDefersRuntimeDisposalUntilDrain(bool inspection)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = new ScriptedInstallerRuntime();
        async Task DrainAsync(CancellationToken token)
        {
            entered.SetResult();
            await drain.Task;
            token.ThrowIfCancellationRequested();
        }
        if (inspection)
        {
            runtime.Inspect = async token =>
            {
                await DrainAsync(token);
                return InstallerPresentationTestData.Readiness();
            };
        }
        else
        {
            runtime.Execute = async (_, _, token) =>
            {
                await DrainAsync(token);
                return InstallerPresentationTestData.Result();
            };
        }
        using var viewModel = new InstallerShellViewModel(runtime);
        if (!inspection) { await viewModel.InitializeAsync(); }
        Task active = inspection ? viewModel.InitializeAsync() : viewModel.PrimaryActionCommand.ExecuteAsync();
        try
        {
            await entered.Task.WaitAsync(TestTimeouts.Completion);
            viewModel.Dispose();
            viewModel.Dispose();
            Assert.False(active.IsCompleted);
            Assert.Equal(0, runtime.DisposeCount);
        }
        finally
        {
            drain.TrySetResult();
            await active.WaitAsync(TestTimeouts.Completion);
        }
        Assert.Equal(1, runtime.DisposeCount);
    }

    [Fact]
    public async Task ConcurrentRefreshIsIgnoredByTheSingleFlightGate()
    {
        var readiness = new TaskCompletionSource<InstallerRuntimeReadiness>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => readiness.Task,
        };
        using var viewModel = new InstallerShellViewModel(runtime);

        Task first = viewModel.InitializeAsync();
        Task second = viewModel.InitializeAsync();
        Assert.True(second.IsCompletedSuccessfully);
        Assert.Equal(1, runtime.InspectionCount);
        Assert.False(viewModel.IsPrimaryActionVisible);
        Assert.False(viewModel.IsSecondaryActionVisible);
        Assert.True(viewModel.IsCancelActionVisible);
        readiness.SetResult(InstallerPresentationTestData.Readiness());
        await first;

        Assert.True(viewModel.CanExecuteMutations);
        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.IsPrimaryActionVisible);
        Assert.False(viewModel.IsSecondaryActionVisible);
        Assert.False(viewModel.IsCancelActionVisible);
    }

    [Fact]
    public async Task QueuedProgressCannotOverwriteTheFinalOutcome()
    {
        var context = new QueuedSynchronizationContext();
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var runtime = new ScriptedInstallerRuntime
            {
                Execute = (_, progress, _) =>
                {
                    progress.Report(InstallerProgress.Create(
                        InstallerTransactionPhase.PackageCommitted,
                        40,
                        "installer.progress.package"));
                    return Task.FromResult(InstallerPresentationTestData.Result());
                },
            };
            using var viewModel = new InstallerShellViewModel(runtime);
            await viewModel.InitializeAsync();

            await viewModel.PrimaryActionCommand.ExecuteAsync();
            Assert.Equal(100, viewModel.ProgressValue);
            Assert.Equal("操作完成。", viewModel.ProgressStatus);

            context.Drain();
            Assert.Equal(100, viewModel.ProgressValue);
            Assert.Equal("操作完成。", viewModel.ProgressStatus);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }
}
