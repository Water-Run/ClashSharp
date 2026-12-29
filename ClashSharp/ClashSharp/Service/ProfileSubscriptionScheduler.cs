using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Lifecycle;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.ApplicationModel.Supervision;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Catalog operations required by automatic subscription updates.</summary>
internal interface IProfileSubscriptionSchedulerCatalog
{
    IReadOnlyList<ProfileSubscriptionLink> GetDueSubscriptionLinks(DateTimeOffset now);

    Task<bool> RefreshDueTunProvidersAsync(DateTimeOffset now, IReadOnlyList<ProfileSubscriptionLink> attempted,
        CancellationToken cancellationToken) => Task.FromResult(false);

    Task RetryPendingProfileCleanupAsync(CancellationToken cancellationToken);

    Task<ProfileImportResult?> ImportDueSubscriptionLinkAsync(
        ProfileSubscriptionLink link,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>Periodically imports enabled subscription links whose persisted interval has elapsed.</summary>
internal sealed class ProfileSubscriptionScheduler : IRuntimeParticipant
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(15);

    private readonly IProfileSubscriptionSchedulerCatalog _catalog;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string, string, string, string?> _appendLog;
    private readonly SupervisedLoop _supervisor;
    private readonly Func<CancellationToken, Task> _waitForExecution;
    private readonly Action? _afterPass;

    internal ProfileSubscriptionScheduler(
        IProfileSubscriptionSchedulerCatalog catalog,
        TimeProvider timeProvider,
        Action<string, string, string, string?> appendLog,
        ISupervisorClock? clock = null,
        SupervisorBackoffPolicy? backoff = null,
        Func<CancellationToken, Task>? waitForExecution = null,
        Action? afterPass = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _appendLog = appendLog ?? throw new ArgumentNullException(nameof(appendLog));
        _waitForExecution = waitForExecution ?? (_ => Task.CompletedTask);
        _afterPass = afterPass;
        _supervisor = new SupervisedLoop(
            "profile-subscription-updates",
            UpdateDueSubscriptionsAsync,
            () => PollInterval,
            clock ?? SystemSupervisorClock.Instance,
            backoff ?? SupervisorBackoffPolicy.CreateProduction("profile-subscription-updates"),
            initialDelay: static () => TimeSpan.Zero);
    }

    public string Name => _supervisor.Name;

    /// <summary>Wakes the scheduler promptly after OS sleep/wake or network recovery so overdue items run without waiting.</summary>
    internal void SignalWake() => _supervisor.SignalWake();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _catalog.RetryPendingProfileCleanupAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or SecurityException
            && !ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            _appendLog(
                "Warning",
                "Profiles",
                "Pending profile cleanup could not be retried during scheduler startup.",
                exception.GetType().Name);
        }

        await _supervisor.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<QuiescedState> QuiesceAsync(CancellationToken cancellationToken)
    {
        return _supervisor.QuiesceAsync(cancellationToken);
    }

    public Task ResumeAsync(QuiescedState priorState, CancellationToken cancellationToken)
    {
        return _supervisor.ResumeAsync(priorState, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return _supervisor.StopAsync(cancellationToken);
    }

    /// <summary>Runs one deterministic scheduler pass, continuing after an individual link failure.</summary>
    internal async Task UpdateDueSubscriptionsAsync(CancellationToken cancellationToken)
    {
        await _waitForExecution(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ProfileSubscriptionLink> dueLinks = _catalog.GetDueSubscriptionLinks(
            _timeProvider.GetUtcNow());
        foreach (ProfileSubscriptionLink link in dueLinks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                ProfileImportResult? result = await _catalog
                    .ImportDueSubscriptionLinkAsync(
                        link,
                        _timeProvider.GetUtcNow(),
                        cancellationToken)
                    .ConfigureAwait(false);
                if (result is null)
                {
                    continue;
                }

                _appendLog(
                    "Info",
                    "Profiles",
                    "Automatic subscription update completed.",
                    result.Value.ProfileId);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (ProfileCatalogMutationCanceledException exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                // Admission closes before the participant supervisor is stopped. End this pass;
                // do not report a provider failure or attempt the remaining links during the drain.
                return;
            }
            catch (Exception exception) when (
                exception is ArgumentException
                    or HttpRequestException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or SecurityException
                    or InvalidOperationException
                    or AggregateException
                    or OperationCanceledException
                && !ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                _appendLog(
                    "Warning",
                    "Profiles",
                    "Automatic subscription update failed.",
                    $"{link.Id}:{exception.GetType().Name}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (await _catalog.RefreshDueTunProvidersAsync(_timeProvider.GetUtcNow(), dueLinks, cancellationToken).ConfigureAwait(false))
            {
                _appendLog("Info", "Profiles", "Scheduled TUN provider refresh completed.", null);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (ProfileCatalogMutationCanceledException failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure)) { return; }
        catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
        {
            _appendLog("Warning", "Profiles", "Scheduled TUN provider refresh failed.", failure.GetType().Name);
        }

        RunAfterPass();
    }

    /// <summary>
    /// Runs the follow-up work that reads the freshly updated catalog, such as subscription reminders. It is
    /// advisory: a failure is logged and never fails the update pass or the supervisor.
    /// </summary>
    private void RunAfterPass()
    {
        if (_afterPass is null) { return; }
        try
        {
            _afterPass();
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            _appendLog("Warning", "Profiles", "Subscription follow-up after an update pass failed.", exception.GetType().Name);
        }
    }
}

/// <summary>Adapts the profile catalog to the automatic update scheduler.</summary>
internal sealed class ProfileSubscriptionSchedulerCatalogAdapter(IProfileCatalog catalog, IUserOperationNotifications? notifications = null,
    Func<DateTimeOffset, TunProviderRefresh?>? getDueProviders = null) :
    IProfileSubscriptionSchedulerCatalog
{
    private readonly OperationNotificationRunner _notifications = new(notifications);
    public Task<bool> RefreshDueTunProvidersAsync(DateTimeOffset now, IReadOnlyList<ProfileSubscriptionLink> attempted,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (getDueProviders?.Invoke(now) is not { ScheduledFrom: { } schedule } request)
        {
            return Task.FromResult(false);
        }
        // Subscription application already resolves all HTTP sources. Do not issue
        // a second request in the same pass if that transaction was rejected.
        foreach (var link in attempted)
        {
            if (schedule.ProfileId == "subscription-" + link.Id) { return Task.FromResult(false); }
        }
        return catalog.RefreshTunProvidersAsync(request, cancellationToken);
    }

    public IReadOnlyList<ProfileSubscriptionLink> GetDueSubscriptionLinks(DateTimeOffset now)
    {
        return catalog.GetDueSubscriptionLinks(now);
    }

    public Task RetryPendingProfileCleanupAsync(CancellationToken cancellationToken)
    {
        return catalog.RetryPendingProfileCleanupAsync(cancellationToken);
    }

    public Task<ProfileImportResult?> ImportDueSubscriptionLinkAsync(
        ProfileSubscriptionLink link,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        return _notifications.ExecuteAsync(() => catalog.ImportDueSubscriptionLinkAsync(link, now, cancellationToken),
            "Nav.Links", "Links.Status.Updated", "Links.Status.UpdateFailed", cancellationToken);
    }
}
