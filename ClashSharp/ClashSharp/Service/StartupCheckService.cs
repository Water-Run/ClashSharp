using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Builds a localized startup-health snapshot from background system probes.</summary>
/// <remarks>
/// Localization is captured before background work starts so every row uses one consistent
/// language snapshot and probe code remains display-independent. Probe failures become localized
/// unavailable rows and are sent to the application error sink; exception text is never returned
/// as display content.
/// </remarks>
public sealed class StartupCheckService
{
    private readonly IStartupCheckProbe _probe;
    private readonly Func<string, string> _getString;
    private readonly IApplicationErrorSink _errorSink;
    private readonly IUserOperationNotifications? _notifications;

    internal StartupCheckService(
        IStartupCheckProbe probe,
        Func<string, string> getString,
        IApplicationErrorSink errorSink,
        IUserOperationNotifications? notifications = null)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        _errorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
        _notifications = notifications;
    }

    /// <summary>
    /// Collects subscription, transparent-proxy, fallback, and stale-proxy checks once.
    /// </summary>
    /// <param name="cancellationToken">Cancels the current presentation-owned collection.</param>
    /// <returns>An immutable, localized four-row startup-health snapshot.</returns>
    public async Task<IReadOnlyList<StartupCheckItem>> GetChecksAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StartupCheckText text = CaptureLocalizedText();

        CheckEvaluation[] evaluations = await Task.Run(
            () => EvaluateChecksAsync(text, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        foreach (CheckEvaluation evaluation in evaluations)
        {
            if (evaluation.Error is not null)
            {
                await ReportProbeFailureAsync(
                    evaluation.OperationName,
                    evaluation.Error).ConfigureAwait(false);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        List<StartupCheckItem> checks = new(evaluations.Length);
        foreach (CheckEvaluation evaluation in evaluations)
        {
            checks.Add(evaluation.Item);
        }

        bool needsAttention = checks.Any(static item => !item.IsHealthy && !item.IsOptional
            && item.Kind != StartupCheckKind.Subscription);
        _notifications?.ReportOperation("Notification.Runtime.Title", needsAttention
            ? "Notification.Startup.Attention" : "Notification.Startup.Checked", needsAttention);
        return checks.AsReadOnly();
    }

    internal static StartupCheckItem BuildTransparentProxyCheck(
        bool transparentProxyEnabled,
        MihomoServiceStatus status,
        string title,
        string disabledDescription,
        string missingDescription,
        string unknownDescription,
        string? stoppedDescription = null,
        string? protocolIncompatibleDescription = null,
        string? unavailableDescription = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(disabledDescription);
        ArgumentNullException.ThrowIfNull(missingDescription);
        ArgumentNullException.ThrowIfNull(unknownDescription);
        if (!transparentProxyEnabled)
        {
            return new StartupCheckItem(true, title, disabledDescription)
            {
                Kind = StartupCheckKind.TransparentProxy,
                TitleSource = new("StartupPrompt.Check.TransparentProxy.Title"),
                DescriptionSource = new("StartupPrompt.Check.TransparentProxy.Disabled"),
            };
        }

        string statusMessage = string.IsNullOrWhiteSpace(status.Message)
            ? unknownDescription
            : status.Message;
        bool isProtocolIncompatible = status.IsKnown && status.IsInstalled && status.IsScmRunning
            && StringComparer.Ordinal.Equals(status.IpcFailureCode, RuntimeFailureDiagnostics.ServiceProtocolIncompatible);
        bool isIpcFaulted = status.IsKnown && status.IsInstalled && status.IsScmRunning
            && status.IpcFailureCode is not null;
        bool isStopped = status.IsKnown && status.IsInstalled && !status.IsScmRunning;
        bool isHealthy = status.IsKnown && status.IsInstalled && status.IsScmRunning && status.IpcFailureCode is null;

        string description;
        LocalizedDisplayText? descriptionSource;
        if (!status.IsKnown)
        {
            description = statusMessage;
            descriptionSource = string.IsNullOrWhiteSpace(status.Message)
                ? new("MihomoService.Status.Unknown")
                : status.MessageResourceKey is string key ? new(key) : null;
        }
        else if (!status.IsInstalled)
        {
            description = missingDescription;
            descriptionSource = new("StartupPrompt.Check.TransparentProxy.Missing");
        }
        else if (isStopped)
        {
            description = !string.IsNullOrWhiteSpace(stoppedDescription) ? stoppedDescription : statusMessage;
            descriptionSource = !string.IsNullOrWhiteSpace(stoppedDescription)
                ? new("StartupPrompt.Check.TransparentProxy.Stopped")
                : status.MessageResourceKey is string key ? new(key) : null;
        }
        else if (isProtocolIncompatible)
        {
            description = !string.IsNullOrWhiteSpace(protocolIncompatibleDescription) ? protocolIncompatibleDescription : statusMessage;
            descriptionSource = !string.IsNullOrWhiteSpace(protocolIncompatibleDescription)
                ? new("StartupPrompt.Check.TransparentProxy.ProtocolIncompatible")
                : status.MessageResourceKey is string key ? new(key) : null;
        }
        else if (isIpcFaulted)
        {
            description = !string.IsNullOrWhiteSpace(unavailableDescription) ? unavailableDescription : statusMessage;
            descriptionSource = !string.IsNullOrWhiteSpace(unavailableDescription)
                ? new("StartupPrompt.Check.TransparentProxy.Unavailable")
                : status.MessageResourceKey is string key ? new(key) : null;
        }
        else
        {
            description = statusMessage;
            descriptionSource = string.IsNullOrWhiteSpace(status.Message)
                ? new("MihomoService.Status.Unknown")
                : status.MessageResourceKey is string key ? new(key) : null;
        }

        return new StartupCheckItem(
            isHealthy,
            title,
            description)
        {
            Kind = StartupCheckKind.TransparentProxy,
            IsUnavailable = !status.IsKnown,
            TitleSource = new("StartupPrompt.Check.TransparentProxy.Title"),
            DescriptionSource = descriptionSource,
        };
    }

    private async Task<CheckEvaluation[]> EvaluateChecksAsync(
        StartupCheckText text,
        CancellationToken cancellationToken)
    {
        return
        [
            EvaluateSubscriptionCheck(text, cancellationToken),
            EvaluateTransparentProxyCheck(text, cancellationToken),
            await EvaluateFallbackCheckAsync(text, cancellationToken).ConfigureAwait(false),
            EvaluateStaleProxyCheck(text, cancellationToken),
        ];
    }

    private CheckEvaluation EvaluateSubscriptionCheck(
        StartupCheckText text,
        CancellationToken cancellationToken)
    {
        const string operationName = "startup-check-subscription";
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool hasSubscription = _probe.HasSubscription(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return CheckEvaluation.Succeeded(
                new StartupCheckItem(
                    hasSubscription,
                    text.SubscriptionTitle,
                    hasSubscription
                        ? text.SubscriptionReady
                        : text.SubscriptionMissing)
                {
                    Kind = StartupCheckKind.Subscription,
                    IsOptional = !hasSubscription,
                    TitleSource = new("StartupPrompt.Check.Subscription.Title"),
                    DescriptionSource = new(hasSubscription ? "StartupPrompt.Check.Subscription.Ready" : "StartupPrompt.Check.Subscription.Missing"),
                },
                operationName);
        }
        catch (Exception exception) when (CanContain(exception, cancellationToken))
        {
            return CheckEvaluation.Failed(
                new StartupCheckItem(false, text.SubscriptionTitle, text.Unavailable)
                {
                    Kind = StartupCheckKind.Subscription,
                    IsUnavailable = true,
                    TitleSource = new("StartupPrompt.Check.Subscription.Title"),
                    DescriptionSource = new("StartupPrompt.Check.Unavailable"),
                },
                operationName,
                exception);
        }
    }

    private CheckEvaluation EvaluateTransparentProxyCheck(
        StartupCheckText text,
        CancellationToken cancellationToken)
    {
        const string operationName = "startup-check-transparent-proxy";
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isEnabled = _probe.IsTransparentProxyEnabled(cancellationToken);
            MihomoServiceStatus status = isEnabled
                ? _probe.GetMihomoStatus(cancellationToken)
                : default;
            cancellationToken.ThrowIfCancellationRequested();
            return CheckEvaluation.Succeeded(
                BuildTransparentProxyCheck(
                    isEnabled,
                    status,
                    text.TransparentProxyTitle,
                    text.TransparentProxyDisabled,
                    text.TransparentProxyMissing,
                    text.MihomoStatusUnknown,
                    text.TransparentProxyStopped,
                    text.TransparentProxyProtocolIncompatible,
                    text.TransparentProxyUnavailable),
                operationName);
        }
        catch (Exception exception) when (CanContain(exception, cancellationToken))
        {
            return CheckEvaluation.Failed(
                new StartupCheckItem(false, text.TransparentProxyTitle, text.Unavailable)
                {
                    Kind = StartupCheckKind.TransparentProxy,
                    IsUnavailable = true,
                    TitleSource = new("StartupPrompt.Check.TransparentProxy.Title"),
                    DescriptionSource = new("StartupPrompt.Check.Unavailable"),
                },
                operationName,
                exception);
        }
    }

    private async Task<CheckEvaluation> EvaluateFallbackCheckAsync(
        StartupCheckText text,
        CancellationToken cancellationToken)
    {
        const string operationName = "startup-check-fallback";
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isRegistered = await _probe.IsFallbackRegisteredAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return CheckEvaluation.Succeeded(
                new StartupCheckItem(
                    isRegistered,
                    text.FallbackTitle,
                    isRegistered
                        ? text.FallbackRegistered
                        : text.FallbackNotRegistered)
                {
                    Kind = StartupCheckKind.StartupRecovery,
                    IsOptional = !isRegistered,
                    TitleSource = new("StartupPrompt.Check.Fallback.Title"),
                    DescriptionSource = new(isRegistered ? "StartupPrompt.Check.Fallback.Registered" : "StartupPrompt.Check.Fallback.NotRegistered"),
                },
                operationName);
        }
        catch (Exception exception) when (CanContain(exception, cancellationToken))
        {
            return CheckEvaluation.Failed(
                new StartupCheckItem(false, text.FallbackTitle, text.Unavailable)
                {
                    Kind = StartupCheckKind.StartupRecovery,
                    IsUnavailable = true,
                    TitleSource = new("StartupPrompt.Check.Fallback.Title"),
                    DescriptionSource = new("StartupPrompt.Check.Unavailable"),
                },
                operationName,
                exception);
        }
    }

    private CheckEvaluation EvaluateStaleProxyCheck(
        StartupCheckText text,
        CancellationToken cancellationToken)
    {
        const string operationName = "startup-check-stale-proxy";
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            WindowsProxyState state = _probe.GetWindowsProxyState(cancellationToken);
            int mixedPort = _probe.GetMixedPort(cancellationToken);
            bool hasStaleProxy = _probe.IsStaleProxy(
                state,
                mixedPort,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return CheckEvaluation.Succeeded(
                new StartupCheckItem(
                    !hasStaleProxy,
                    text.StaleProxyTitle,
                    hasStaleProxy
                        ? text.StaleProxyDetected
                        : text.StaleProxyClean)
                {
                    Kind = StartupCheckKind.SystemProxy,
                    TitleSource = new("StartupPrompt.Check.StaleProxy.Title"),
                    DescriptionSource = new(hasStaleProxy ? "StartupPrompt.Check.StaleProxy.Detected" : "StartupPrompt.Check.StaleProxy.Clean"),
                },
                operationName);
        }
        catch (Exception exception) when (CanContain(exception, cancellationToken))
        {
            return CheckEvaluation.Failed(
                new StartupCheckItem(false, text.StaleProxyTitle, text.Unavailable)
                {
                    Kind = StartupCheckKind.SystemProxy,
                    IsUnavailable = true,
                    TitleSource = new("StartupPrompt.Check.StaleProxy.Title"),
                    DescriptionSource = new("StartupPrompt.Check.Unavailable"),
                },
                operationName,
                exception);
        }
    }

    private StartupCheckText CaptureLocalizedText()
    {
        return new StartupCheckText(
            _getString("StartupPrompt.Check.Subscription.Title"),
            _getString("StartupPrompt.Check.Subscription.Ready"),
            _getString("StartupPrompt.Check.Subscription.Missing"),
            _getString("StartupPrompt.Check.TransparentProxy.Title"),
            _getString("StartupPrompt.Check.TransparentProxy.Disabled"),
            _getString("StartupPrompt.Check.TransparentProxy.Missing"),
            _getString("StartupPrompt.Check.TransparentProxy.Stopped"),
            _getString("StartupPrompt.Check.TransparentProxy.ProtocolIncompatible"),
            _getString("StartupPrompt.Check.TransparentProxy.Unavailable"),
            _getString("MihomoService.Status.Unknown"),
            _getString("StartupPrompt.Check.Fallback.Title"),
            _getString("StartupPrompt.Check.Fallback.Registered"),
            _getString("StartupPrompt.Check.Fallback.NotRegistered"),
            _getString("StartupPrompt.Check.StaleProxy.Title"),
            _getString("StartupPrompt.Check.StaleProxy.Clean"),
            _getString("StartupPrompt.Check.StaleProxy.Detected"),
            _getString("StartupPrompt.Check.Unavailable"));
    }

    private async Task ReportProbeFailureAsync(string operationName, Exception exception)
    {
        try
        {
            await _errorSink.ReportAsync(
                new ApplicationError(operationName, exception),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception sinkException) when (
            !ExceptionGraphClassifier.IsProcessFatal(sinkException))
        {
            // The primary diagnostic sink has no independent fallback channel.
        }
    }

    private static bool CanContain(
        Exception exception,
        CancellationToken cancellationToken)
    {
        return !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken);
    }

    private sealed record StartupCheckText(
        string SubscriptionTitle,
        string SubscriptionReady,
        string SubscriptionMissing,
        string TransparentProxyTitle,
        string TransparentProxyDisabled,
        string TransparentProxyMissing,
        string TransparentProxyStopped,
        string TransparentProxyProtocolIncompatible,
        string TransparentProxyUnavailable,
        string MihomoStatusUnknown,
        string FallbackTitle,
        string FallbackRegistered,
        string FallbackNotRegistered,
        string StaleProxyTitle,
        string StaleProxyClean,
        string StaleProxyDetected,
        string Unavailable);

    private readonly record struct CheckEvaluation(
        StartupCheckItem Item,
        string OperationName,
        Exception? Error)
    {
        public static CheckEvaluation Succeeded(
            StartupCheckItem item,
            string operationName)
        {
            return new CheckEvaluation(item, operationName, null);
        }

        public static CheckEvaluation Failed(
            StartupCheckItem item,
            string operationName,
            Exception error)
        {
            return new CheckEvaluation(item, operationName, error);
        }
    }
}
