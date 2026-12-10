using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.Settings;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Returns the first invalid editor field, or -1 when all targets can be saved.</summary>
    /// <param name="proxyUrl1">First proxy target draft.</param>
    /// <param name="proxyUrl2">Second proxy target draft.</param>
    /// <param name="directUrl">Direct target draft.</param>
    /// <returns>Zero-based field index, without modifying drafts or persisted settings.</returns>
    public static int GetInvalidConnectionTestUrlIndex(string proxyUrl1, string proxyUrl2, string directUrl)
    {
        if (!TryNormalizeConnectionTestUrl(proxyUrl1, out _))
        {
            return 0;
        }

        if (!TryNormalizeConnectionTestUrl(proxyUrl2, out _))
        {
            return 1;
        }

        return TryNormalizeConnectionTestUrl(directUrl, out _) ? -1 : 2;
    }

    private string FormatConnectionTestUrlSummaryPart(string url)
    {
        string host = ExtractNormalizedHost(url);
        foreach ((string resourceKey, string[] hosts) in KnownConnectionTestUrlHosts)
        {
            foreach (string knownHost in hosts)
            {
                if (host.Equals(knownHost, StringComparison.OrdinalIgnoreCase)
                    || host.EndsWith($".{knownHost}", StringComparison.OrdinalIgnoreCase))
                {
                    return _getString(resourceKey);
                }
            }
        }

        return ConnectionTestSiteCatalog.Find(host) ?? _getString("Settings.ConnectionTestUrl.Provider.Custom");
    }

    private static string ExtractNormalizedHost(string value)
    {
        if (!TryNormalizeConnectionTestUrl(value, out string normalizedUrl)
            || !Uri.TryCreate(normalizedUrl, UriKind.Absolute, out Uri? uri))
        {
            return string.Empty;
        }

        string host = uri.IdnHost.TrimEnd('.');
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }

    private static bool TryNormalizeConnectionTestUrl(string value, out string normalizedUrl)
    {
        SettingNormalizationResult normalized = SettingsRegistry.Default.Get(SettingsRegistry.Keys.ConnectionTestProxyUrl1.Value)
            .NormalizeValue(value);
        normalizedUrl = normalized.Value?.Get<string>() ?? string.Empty;
        return normalized.IsSuccess;
    }

    /// <summary>Runs a connection test against the persisted connection-test URLs.</summary>
    /// <param name="cancellationToken">Cancels the test when requested.</param>
    /// <returns>Structured target rows and localized summary text.</returns>
    public async Task<ConnectionTestReport> RunConnectionTestAsync(CancellationToken cancellationToken)
    {
        if (IsConnectionTestRunning) { throw new InvalidOperationException("A connection test is already running."); }
        List<ConnectionTestTargetResult> results = [];
        try
        {
            IsConnectionTestRunning = true;
            (string LabelKey, string Url)[] targets =
            [
                ("Settings.ConnectionTestUrl.Proxy1", ConnectionTestProxyUrl1),
                ("Settings.ConnectionTestUrl.Proxy2", ConnectionTestProxyUrl2),
                ("Settings.ConnectionTestUrl.Direct", ConnectionTestDirectUrl),
            ];

            // DNS/proxy discovery can block before the HTTP port's first await. Own that preamble
            // on a worker while retaining one awaited, cancellable batch and the caller's UI context.
            results.AddRange(await Task.Run(() => Task.WhenAll(targets.Select(target =>
                RunConnectionTestTargetAsync(target.LabelKey, target.Url, cancellationToken))), cancellationToken));

            ConnectionTestSummaryState summaryState = BuildConnectionTestSummaryState(results);
            ConnectionTestReport report = new(results.AsReadOnly(), BuildConnectionTestSummary(results, summaryState), summaryState)
            {
                SummarySource = summaryState switch
                {
                    ConnectionTestSummaryState.AllPassed => new("Settings.ConnectionTest.AllPassed"),
                    ConnectionTestSummaryState.AllFailed => new("Settings.ConnectionTest.AllFailed"),
                    _ => new("Settings.ConnectionTest.PartialPassed.Format", results.Count(static result => result.Succeeded), results.Count),
                },
            };
            AppendConnectionTestLog(report);
            string[] timedOut = results.Where(static result => result.WasTimeout).Select(static result => result.Label).ToArray();
            if (timedOut.Length > 0) { _notifyConnectionTestTimeout(string.Join(", ", timedOut)); }
            else if (summaryState == ConnectionTestSummaryState.AllPassed)
            {
                _userNotifications?.ReportOperation("Settings.ConnectionTestUrl.Title", "Settings.ConnectionTest.AllPassed", false);
            }
            else
            {
                _userNotifications?.ReportOperation("Settings.ConnectionTestUrl.Title",
                    summaryState == ConnectionTestSummaryState.AllFailed ? "Settings.ConnectionTest.AllFailed" : "Settings.ConnectionTest.PartialPassed.Format",
                    true, summaryState == ConnectionTestSummaryState.AllFailed ? [] : [results.Count(static result => result.Succeeded), results.Count]);
            }
            return report;
        }
        finally
        {
            IsConnectionTestRunning = false;
        }
    }

    private async Task<ConnectionTestTargetResult> RunConnectionTestTargetAsync(string labelKey, string url, CancellationToken cancellationToken)
    {
        string label = _getString(labelKey);
        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            Uri uri = new(url);
            int statusCode = await _testConnectionAsync(uri, cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();
            bool succeeded = statusCode is >= 200 and < 400;
            return new ConnectionTestTargetResult(
                label,
                url,
                succeeded,
                string.Format(CultureInfo.CurrentCulture, _getString("Settings.ConnectionTest.StatusHttp.Format"), statusCode),
                FormatLatency(stopwatch.Elapsed),
                (int)Math.Round(stopwatch.Elapsed.TotalMilliseconds))
            {
                LabelSource = new(labelKey),
                StatusSource = new("Settings.ConnectionTest.StatusHttp.Format", statusCode),
                ObservedElapsedMilliseconds = Math.Max(0, (int)Math.Round(stopwatch.Elapsed.TotalMilliseconds)),
            };
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            stopwatch.Stop();
            return new ConnectionTestTargetResult(
                label,
                url,
                false,
                _getString("Settings.ConnectionTest.TimedOut"),
                FormatLatency(stopwatch.Elapsed),
                null)
            {
                LabelSource = new(labelKey),
                StatusSource = new("Settings.ConnectionTest.TimedOut"),
                WasTimeout = true,
                ObservedElapsedMilliseconds = Math.Max(0, (int)Math.Round(stopwatch.Elapsed.TotalMilliseconds)),
            };
        }
        catch (Exception exception) when (
            exception is HttpRequestException or UriFormatException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            stopwatch.Stop();
            // This batch publishes one aggregate outcome. Keep per-target diagnostics
            // while preventing the general error boundary from raising extra toasts.
            if (_userNotifications is not null) { OperationNotificationRunner.MarkFailureReported(exception); }
            await ReportUnexpectedAsync("settings-connection-test-target", exception);
            return new ConnectionTestTargetResult(
                label,
                url,
                false,
                string.Format(
                    CultureInfo.CurrentCulture,
                    _getString("Settings.ConnectionTest.Failed.Format"),
                    _getString("Application.UnexpectedError")),
                FormatLatency(stopwatch.Elapsed),
                null)
            {
                LabelSource = new(labelKey),
                StatusSource = new("Settings.ConnectionTest.Failed.Format", new LocalizedDisplayText("Application.UnexpectedError")),
                ObservedElapsedMilliseconds = Math.Max(0, (int)Math.Round(stopwatch.Elapsed.TotalMilliseconds)),
            };
        }
    }

    private void AppendConnectionTestLog(ConnectionTestReport report)
    {
        string level = report.SummaryState == ConnectionTestSummaryState.AllPassed ? "Info" : "Warning";
        string detail = string.Join(
            Environment.NewLine,
            report.Results.Select(result => $"{result.Label} | {result.StatusText} | {result.LatencyText}"));
        _appendLog(level, "ConnectionTest", report.SummaryText, detail);
    }

    private static ConnectionTestSummaryState BuildConnectionTestSummaryState(IReadOnlyList<ConnectionTestTargetResult> results)
    {
        if (results.All(static result => result.Succeeded))
        {
            return ConnectionTestSummaryState.AllPassed;
        }

        if (results.All(static result => !result.Succeeded))
        {
            return ConnectionTestSummaryState.AllFailed;
        }

        return ConnectionTestSummaryState.PartialFailed;
    }

    private string BuildConnectionTestSummary(IReadOnlyList<ConnectionTestTargetResult> results, ConnectionTestSummaryState summaryState)
    {
        if (summaryState is ConnectionTestSummaryState.AllPassed)
        {
            return _getString("Settings.ConnectionTest.AllPassed");
        }

        if (summaryState is ConnectionTestSummaryState.AllFailed)
        {
            return _getString("Settings.ConnectionTest.AllFailed");
        }

        int passed = results.Count(static result => result.Succeeded);
        return string.Format(CultureInfo.CurrentCulture, _getString("Settings.ConnectionTest.PartialPassed.Format"), passed, results.Count);
    }

    private static string FormatLatency(TimeSpan elapsed)
    {
        int milliseconds = Math.Max(0, (int)Math.Round(elapsed.TotalMilliseconds));
        return $"{milliseconds} ms";
    }
}
