using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Checks that a subscription link is reachable without importing it.</summary>
    /// <param name="link">Subscription link to check.</param>
    /// <param name="cancellationToken">Cancels the HTTP request.</param>
    /// <returns>Status message written to the link row.</returns>
    /// <exception cref="HttpRequestException">The subscription endpoint cannot be reached successfully.</exception>
    public async Task<string> CheckSubscriptionLinkAsync(ProfileSubscriptionLink link, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        using IDisposable updateLease = await _subscriptionUpdateGates.EnterAsync(link.Id, cancellationToken).ConfigureAwait(false);
        return await _mutationCoordinator.ExecutePreparedAsync(
                Guid.NewGuid(), async token =>
                {
                    ProfileSubscriptionLink current = ResolveCurrentSubscriptionLink(link, requireEnabled: false);
                    EnsureLinkHasHttpUri(current);
                    using CancellationTokenSource check = CancellationTokenSource.CreateLinkedTokenSource(token);
                    check.CancelAfter(_subscriptionDownloadTimeout);
                    using HttpRequestMessage request = new(HttpMethod.Head, current.Uri);
                    using HttpResponseMessage response = await SendWithGetFallbackAsync(request, check.Token).ConfigureAwait(false);
                    response.EnsureSuccessStatusCode();
                    return (Status: SubscriptionStatusText.CheckSucceeded((int)response.StatusCode), Usage: ReadSubscriptionUsage(response));
                },
                (checkedLink, _, token) =>
                {
                    ResolveCurrentSubscriptionLink(link, requireEnabled: false);
                    TryUpdateSubscriptionLinkStatus(link.Id, checkedLink.Status, checkedLink.Usage, updateUsage: checkedLink.Usage is not null);
                    return Task.FromResult(SubscriptionStatusText.Localize(checkedLink.Status, GetString));
                }, cancellationToken, failure => RecordSubscriptionFailure(link, failure, cancellationToken, checkOnly: true)).ConfigureAwait(false);
    }

    /// <summary>Downloads, validates, and imports the selected subscription link into the local profile catalog.</summary>
    /// <param name="link">Subscription link to import.</param>
    /// <param name="cancellationToken">Cancels the download and validation operation.</param>
    /// <returns>Import result containing the imported profile path and estimated counts.</returns>
    /// <exception cref="HttpRequestException">The subscription endpoint cannot be reached successfully.</exception>
    /// <exception cref="ArgumentException">The downloaded configuration is invalid.</exception>
    /// <exception cref="InvalidOperationException">Configuration validation fails.</exception>
    public async Task<ProfileImportResult> ImportSubscriptionLinkAsync(ProfileSubscriptionLink link, CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        ProfileImportResult? result = await ImportSubscriptionAsync(link, false, DateTimeOffset.MinValue, cancellationToken).ConfigureAwait(false);
        return result
            ?? throw new InvalidOperationException("The subscription link is no longer eligible for import.");
    }

    /// <summary>Imports a scheduler snapshot only if the same enabled revision is still due.</summary>
    internal async Task<ProfileImportResult?> ImportDueSubscriptionLinkAsync(
        ProfileSubscriptionLink link,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await ImportSubscriptionAsync(link, true, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProfileImportResult?> ImportSubscriptionAsync(
        ProfileSubscriptionLink link, bool requireDue, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using IDisposable updateLease = await _subscriptionUpdateGates.EnterAsync(link.Id, cancellationToken).ConfigureAwait(false);
        return await _mutationCoordinator.ExecutePreparedAsync<DownloadedSubscription?, ProfileImportResult?>(
                Guid.NewGuid(), token => PrepareSubscriptionAsync(link, requireDue, now, token),
                async (downloaded, _, token) =>
                {
                    if (downloaded is null) { return null; }
                    try { ResolveCurrentSubscriptionLink(downloaded.Link, requireDue); }
                    catch (InvalidOperationException) when (requireDue) { return null; }
                    if (requireDue && !IsSubscriptionLinkDue(downloaded.Link, now)) { return null; }
                    return await ImportSubscriptionLinkCoreAsync(downloaded, token).ConfigureAwait(false);
                }, cancellationToken, failure => RecordSubscriptionFailure(link, failure, cancellationToken)).ConfigureAwait(false);
    }

    // The coordinator invokes this before releasing admission, including cancellation while waiting for the fair gate.
    private void RecordSubscriptionFailure(ProfileSubscriptionLink link, Exception failure, CancellationToken caller,
        bool checkOnly = false)
    {
        if (failure is OperationCanceledException && (caller.IsCancellationRequested || failure is ProfileCatalogMutationCanceledException))
        {
            TryRecordSubscriptionCancellation(link);
        }
        else if (failure is ArgumentException or HttpRequestException or InvalidOperationException or IOException
            or InvalidDataException or UnauthorizedAccessException or SecurityException or OperationCanceledException
            or AggregateException)
        {
            if (checkOnly) { TryRecordSubscriptionStatus(link, GetString("ProfileCatalog.Subscription.CheckFailed")); }
            else { TryRecordSubscriptionFailure(link, FindSubscriptionDownloadException(failure), DateTimeOffset.Now); }
        }
    }

    private static SubscriptionDownloadException? FindSubscriptionDownloadException(Exception failure)
    {
        Stack<Exception> pending = new();
        pending.Push(failure);
        int inspected = 0;
        while (pending.Count > 0 && inspected++ < 32)
        {
            Exception current = pending.Pop();
            if (current is SubscriptionDownloadException download)
            {
                return download;
            }
            if (current is AggregateException aggregate)
            {
                foreach (Exception inner in aggregate.InnerExceptions)
                {
                    pending.Push(inner);
                }
            }
            else if (current.InnerException is { } inner)
            {
                pending.Push(inner);
            }
        }
        return null;
    }

    private async Task<DownloadedSubscription?> PrepareSubscriptionAsync(
        ProfileSubscriptionLink link,
        bool requireDue,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ProfileSubscriptionLink currentLink;
        try
        {
            currentLink = ResolveCurrentSubscriptionLink(link, requireEnabled: requireDue);
        }
        catch (InvalidOperationException) when (requireDue)
        {
            return null;
        }

        if (requireDue && !IsSubscriptionLinkDue(currentLink, now))
        {
            return null;
        }

        EnsureLinkHasHttpUri(currentLink);
        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            if (!MatchesSubscriptionSnapshot(document, currentLink)) { return null; }
            UpdateLinkStatus(document, currentLink.Id, GetString("ProfileCatalog.Subscription.Downloading"));
            SaveDocument(document);
        }
        (string text, SubscriptionUsage? usage, string? providerName, int? interval) = await ReadSubscriptionConfigurationAsync(
            new Uri(currentLink.Uri), cancellationToken).ConfigureAwait(false);
        return new(currentLink, text, usage, providerName, interval);
    }

    private async Task<ProfileImportResult> ImportSubscriptionLinkCoreAsync(
        DownloadedSubscription downloaded,
        CancellationToken cancellationToken)
    {
        await _profileMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ImportSubscriptionLinkTransactionAsync(downloaded, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _profileMutationGate.Release();
        }
    }

    private async Task<ProfileImportResult> ImportSubscriptionLinkTransactionAsync(
        DownloadedSubscription downloaded,
        CancellationToken cancellationToken)
    {
        ProfileSubscriptionLink link = downloaded.Link;
        string configurationText = downloaded.Content;
        SubscriptionUsage? usage = downloaded.Usage;
        string? providerName = downloaded.ProviderName;
        bool automaticName = link.UseProviderName ?? string.Equals(link.Name, new Uri(link.Uri).Host, StringComparison.OrdinalIgnoreCase);
        string resolvedName = automaticName && providerName is not null ? providerName : link.Name;
        string profileId = $"subscription-{link.Id}";
        bool isActive = StringComparer.Ordinal.Equals(
            await ReadObservedActiveProfileIdAsync(cancellationToken).ConfigureAwait(false), profileId);
        string? previousConfiguration = await _coreConfiguration
            .ReadImportedProfileConfigurationAsync(profileId, cancellationToken)
            .ConfigureAwait(false);
        if (isActive && previousConfiguration is null)
        {
            previousConfiguration = ReadLatestVerifiedHistoryContent(profileId)
                ?? throw new InvalidOperationException(
                    "Active subscription cannot be updated without a recoverable source baseline.");
        }

        // Apply this to network updates only. A user rollback or compensation after a failed
        // catalog write must still be able to restore an intentionally direct baseline.
        ProfileRoutePolicy.CheckReplacement(previousConfiguration, configurationText);
        PendingProfileHistory pendingHistory = StageProfileHistory(profileId, configurationText);
        ProfileImportResult importResult;
        try
        {
            ProfileCatalogRuntimeImportResult runtimeResult = await _runtime.ImportProfileContentAsync(
                profileId, resolvedName, configurationText, isActive, null,
                token => _coreConfiguration.ImportProfileConfigurationAsync(profileId, resolvedName, configurationText, token),
                cancellationToken, protectDownloadedRoutes: true).ConfigureAwait(false);
            if (!runtimeResult.IsApplied)
            {
                throw new InvalidOperationException("Subscription candidate did not become verified.");
            }
            isActive = runtimeResult.WasActive;
            importResult = runtimeResult.Profile;
        }
        catch
        {
            DeletePendingHistory(pendingHistory);
            throw;
        }

        try
        {
            lock (_syncLock)
            {
                ProfileCatalogDocument document = CloneDocument(LoadDocument());
                UpsertImportedProfile(document, importResult, resolvedName);
                int linkIndex = document.Links.FindIndex(candidate => candidate.Id == link.Id);
                if (linkIndex >= 0)
                {
                    ProfileSubscriptionLink existing = document.Links[linkIndex];
                    document.Links[linkIndex] = existing with
                    {
                        Name = resolvedName,
                        UseProviderName = automaticName,
                        UpdateIntervalHours = existing is { Revision: 1, IsEnabled: true }
                            && existing.LastUpdatedAt == DateTimeOffset.MinValue
                            && downloaded.IntervalHours is int interval ? interval : existing.UpdateIntervalHours,
                    };
                }
                ProfileHistoryCommit historyCommit = FinalizeProfileHistory(
                    document,
                    pendingHistory,
                    importResult,
                    resolvedName,
                    isActive ? ProfileHistoryApplyOutcome.Applied : ProfileHistoryApplyOutcome.Stored);
                UpdateLinkStatus(
                    document,
                    link.Id,
                    GetString("ProfileCatalog.Subscription.Updated"),
                    markSuccessfulUpdate: true,
                    usage: usage);
                RecordSubscriptionUpdateOutcome(document, link.Id, succeeded: true, DateTimeOffset.Now);
                try
                {
                    SaveDocument(document);
                }
                catch
                {
                    RollbackProfileHistoryCommit(historyCommit);
                    throw;
                }

                CompleteProfileHistoryCommit(historyCommit);
            }
        }
        catch (Exception catalogFailure) when (!ExceptionGraphClassifier.IsProcessFatal(catalogFailure))
        {
            await CompensateImportedConfigurationAsync(
                profileId,
                link.Name,
                previousConfiguration,
                isActive,
                catalogFailure,
                "Subscription catalog persistence failed and its previous source could not be restored.")
                .ConfigureAwait(false);

            throw;
        }

        return importResult;
    }

    private sealed record DownloadedSubscription(ProfileSubscriptionLink Link, string Content,
        SubscriptionUsage? Usage, string? ProviderName, int? IntervalHours);

    /// <summary>Records a canceled status without changing the last completed attempt or retry backoff.</summary>
    private void TryRecordSubscriptionCancellation(ProfileSubscriptionLink link)
        => TryRecordSubscriptionStatus(link, GetString("ProfileCatalog.Status.Canceled"));

    private void TryRecordSubscriptionStatus(ProfileSubscriptionLink link, string status)
    {
        try
        {
            lock (_syncLock)
            {
                ProfileCatalogDocument document = CloneDocument(LoadDocument());
                if (!MatchesSubscriptionSnapshot(document, link)) { return; }
                UpdateLinkStatus(document, link.Id, status);
                SaveDocument(document);
            }
        }
        catch (Exception maintenanceFailure) when (!ExceptionGraphClassifier.IsProcessFatal(maintenanceFailure))
        {
            TryAppendMaintenanceWarning("Subscription status could not be persisted.", maintenanceFailure);
        }
    }

    private void TryRecordSubscriptionFailure(
        ProfileSubscriptionLink link,
        SubscriptionDownloadException? responseFailure,
        DateTimeOffset attemptedAt)
    {
        try
        {
            lock (_syncLock)
            {
                ProfileCatalogDocument document = CloneDocument(LoadDocument());
                if (!MatchesSubscriptionSnapshot(document, link)) { return; }
                bool gone = responseFailure?.StatusCode == HttpStatusCode.Gone;
                if (gone)
                {
                    int index = document.Links.FindIndex(link.HasSameDefinition);
                    document.Links[index] = document.Links[index] with { IsEnabled = false };
                }
                UpdateLinkStatus(document, link.Id, gone ? "Subscription.Error.LinkExpired" : "ProfileCatalog.Subscription.UpdateFailed");
                RecordSubscriptionUpdateOutcome(document, link.Id, succeeded: false, attemptedAt, responseFailure?.RetryDelay);
                SaveDocument(document);
            }
        }
        catch (Exception maintenanceFailure) when (!ExceptionGraphClassifier.IsProcessFatal(maintenanceFailure))
        {
            TryAppendMaintenanceWarning(
                "Subscription failure status/backoff could not be persisted.",
                maintenanceFailure);
        }
    }

    private static bool MatchesSubscriptionSnapshot(ProfileCatalogDocument document, ProfileSubscriptionLink link) =>
        document.Links.Any(link.HasSameDefinition);

    /// <summary>Sends a HEAD request and falls back to GET when the server does not support HEAD.</summary>
    /// <param name="request">HEAD request to send. Must not be null.</param>
    /// <param name="cancellationToken">Cancels the HTTP request.</param>
    /// <returns>HTTP response owned by the caller.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    private async Task<HttpResponseMessage> SendWithGetFallbackAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        HttpResponseMessage response = await _subscriptionTransport.SendAsync(request.Method, request.RequestUri!, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is not (HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented or HttpStatusCode.Forbidden))
        {
            return response;
        }

        response.Dispose();
        return await _subscriptionTransport.SendAsync(HttpMethod.Get, request.RequestUri!, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Bounds response headers and streamed content by one deadline and a hard byte limit.</summary>
    private async Task<(string ConfigurationText, SubscriptionUsage? Usage, string? ProviderName, int? IntervalHours)> ReadSubscriptionConfigurationAsync(
        Uri uri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);

        // HttpClient.Timeout ends at the headers when ResponseHeadersRead is used.
        using CancellationTokenSource download = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        download.CancelAfter(_subscriptionDownloadTimeout);
        CancellationToken downloadToken = download.Token;
        using HttpResponseMessage response = await _subscriptionTransport.SendAsync(HttpMethod.Get, uri, downloadToken).ConfigureAwait(false);
        // Only the subscription server can retire the link or request a later retry. A downstream
        // provider or runtime failure must never be interpreted as the subscription expiring.
        if (response.StatusCode is HttpStatusCode.Gone or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
        {
            var retry = response.Headers.RetryAfter;
            TimeSpan? delay = response.StatusCode == HttpStatusCode.Gone ? null
                : retry?.Delta ?? retry?.Date - DateTimeOffset.UtcNow;
            throw new SubscriptionDownloadException(response.StatusCode, delay);
        }
        SubscriptionHttpTransport.RequireCompleteDocument(response);

        if (response.Content.Headers.ContentLength is long contentLength
            && contentLength > MaxSubscriptionDownloadBytes)
        {
            throw new InvalidOperationException("Subscription profile is larger than the supported limit.");
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync(downloadToken).ConfigureAwait(false);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[8192];
        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(chunk, downloadToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + bytesRead > MaxSubscriptionDownloadBytes)
            {
                throw new InvalidOperationException("Subscription profile is larger than the supported limit.");
            }

            buffer.Write(chunk, 0, bytesRead);
        }

        int? interval = response.Headers.TryGetValues("Profile-Update-Interval", out IEnumerable<string>? values)
            && int.TryParse(string.Join(',', values).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int hours)
            && hours is >= MinSubscriptionUpdateIntervalHours and <= MaxSubscriptionUpdateIntervalHours
            ? hours : null;
        return (DecodeStrictUtf8(buffer.ToArray()), ReadSubscriptionUsage(response), SubscriptionProfileName.Read(response), interval);
    }

    private sealed class SubscriptionDownloadException(HttpStatusCode status, TimeSpan? retryDelay)
        : HttpRequestException("The subscription endpoint rejected the download.", null, status)
    {
        internal TimeSpan? RetryDelay { get; } = retryDelay;
    }

    private static SubscriptionUsage? ReadSubscriptionUsage(HttpResponseMessage response)
    {
        const string Header = "Subscription-Userinfo";
        if (!response.Headers.TryGetValues(Header, out IEnumerable<string>? values))
        {
            // Object stores expose custom metadata with a provider-specific prefix.
            // Do not combine counters from unrelated headers or let one override the standard field.
            foreach (var entry in response.Headers)
            {
                if (entry.Key.Length <= Header.Length + 1
                    || !entry.Key.EndsWith("-" + Header, StringComparison.OrdinalIgnoreCase)) { continue; }
                if (values is not null) { return null; }
                values = entry.Value;
            }
        }
        return values is null ? null : SubscriptionUsage.Parse(string.Join(';', values));
    }

    /// <summary>Reads a local profile with byte-growth protection and strict UTF-8 decoding.</summary>
    private static async Task<string> ReadBoundedUtf8FileAsync(
        string filePath,
        CancellationToken cancellationToken) =>
        DecodeStrictUtf8(await ReadProfileBytesAsync(filePath, MaxProfileConfigurationBytes, cancellationToken).ConfigureAwait(false));

    // Enforce the remaining bundle budget on raw bytes, including any UTF-8 signature.
    private static async Task<byte[]> ReadProfileBytesAsync(string filePath, int remaining, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using FileStream stream = new(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 8192,
            options: FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > remaining)
        {
            throw new InvalidDataException("Profile configuration is larger than the supported limit.");
        }

        using MemoryStream buffer = new();
        byte[] chunk = new byte[8192];
        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + bytesRead > remaining)
            {
                throw new InvalidDataException("Profile configuration is larger than the supported limit.");
            }

            buffer.Write(chunk, 0, bytesRead);
        }

        return buffer.ToArray();
    }

    private static string DecodeStrictUtf8(byte[] bytes)
    {
        try
        {
            string text = StrictUtf8.GetString(bytes);
            return text.Length > 0 && text[0] == '\uFEFF'
                ? text[1..]
                : text;
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Profile configuration must be valid UTF-8.", exception);
        }
    }

    /// <summary>Validates that <paramref name="link"/> contains an absolute HTTP or HTTPS URI.</summary>
    /// <param name="link">Subscription link to validate.</param>
    /// <exception cref="ArgumentException">The link URI is invalid.</exception>
    private static void EnsureLinkHasHttpUri(ProfileSubscriptionLink link)
    {
        if (!Uri.TryCreate(link.Uri, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Subscription link URI must be an absolute HTTP or HTTPS URI.", nameof(link));
        }
    }

    /// <summary>Parses and validates a subscription URI.</summary>
    private static Uri ParseSubscriptionUri(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsedUri)
            || (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Subscription link URI must be an absolute HTTP or HTTPS URI.", nameof(uri));
        }

        return parsedUri;
    }
}
