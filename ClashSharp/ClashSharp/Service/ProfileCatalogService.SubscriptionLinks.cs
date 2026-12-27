using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Adds a subscription link to the local profile catalog.</summary>
    /// <param name="name">User-facing link name. Must not be null or whitespace.</param>
    /// <param name="uri">Subscription URI. Must not be null, whitespace, or invalid.</param>
    /// <returns>The added subscription link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="uri"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is whitespace or <paramref name="uri"/> is invalid.</exception>
    private ProfileSubscriptionLink AddSubscriptionLinkCore(string name, string uri)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(uri);

        Uri parsedUri = ParseSubscriptionUri(uri);

        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            foreach (ProfileSubscriptionLink existingLink in document.Links)
            {
                if (ProfileSubscriptionLink.HasSameUri(existingLink.Uri, parsedUri.ToString()))
                {
                    throw new ArgumentException("Subscription link URI already exists.", nameof(uri));
                }
            }

            ProfileSubscriptionLink link = new(
                Guid.NewGuid().ToString("N"),
                string.IsNullOrWhiteSpace(name) ? parsedUri.Host : name.Trim(),
                parsedUri.ToString(),
                true,
                24,
                DateTimeOffset.MinValue,
                GetString("ProfileCatalog.Status.Added"),
                Revision: 1,
                UseProviderName: string.IsNullOrWhiteSpace(name));

            document.Links.Add(link);
            document.SubscriptionSchedules.Add(new ProfileSubscriptionScheduleState
            {
                LinkId = link.Id,
                NextAttemptAt = DateTimeOffset.Now,
                ConsecutiveFailures = 0,
                LastSuccessfulUpdateAt = null,
                LastAttemptAt = null,
            });
            SaveDocument(document);
            return link;
        }
    }

    /// <summary>Adds a subscription link inside process-wide mutation admission.</summary>
    public async Task<ProfileSubscriptionLink> AddSubscriptionLinkAsync(
        string name,
        string uri,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(AddSubscriptionLinkCore(name, uri));
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates editable subscription properties while retaining status and timestamps.</summary>
    private bool TryUpdateSubscriptionLinkCore(
        string linkId,
        string name,
        string uri,
        bool isEnabled,
        int updateIntervalHours)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(linkId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Uri parsedUri = ParseSubscriptionUri(uri);
        if (updateIntervalHours is < MinSubscriptionUpdateIntervalHours or > MaxSubscriptionUpdateIntervalHours)
        {
            throw new ArgumentOutOfRangeException(
                nameof(updateIntervalHours),
                updateIntervalHours,
                $"Subscription update interval must be between {MinSubscriptionUpdateIntervalHours} and {MaxSubscriptionUpdateIntervalHours} hours.");
        }

        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            int targetIndex = document.Links.FindIndex(link => StringComparer.Ordinal.Equals(link.Id, linkId));
            if (targetIndex < 0)
            {
                return false;
            }

            foreach (ProfileSubscriptionLink link in document.Links)
            {
                if (!StringComparer.Ordinal.Equals(link.Id, linkId)
                    && ProfileSubscriptionLink.HasSameUri(link.Uri, parsedUri.ToString()))
                {
                    throw new ArgumentException("Subscription link URI already exists.", nameof(uri));
                }
            }

            ProfileSubscriptionLink existingLink = document.Links[targetIndex];
            bool uriChanged = !ProfileSubscriptionLink.HasSameUri(
                existingLink.Uri,
                parsedUri.ToString());
            document.Links[targetIndex] = existingLink with
            {
                Name = name.Trim(),
                UseProviderName = string.Equals(name.Trim(), existingLink.Name, StringComparison.Ordinal)
                    ? existingLink.UseProviderName : false,
                Uri = parsedUri.ToString(),
                IsEnabled = isEnabled,
                UpdateIntervalHours = updateIntervalHours,
                Revision = checked(existingLink.Revision + 1),
                Usage = uriChanged ? null : existingLink.Usage,
                LastUpdatedAt = uriChanged ? DateTimeOffset.MinValue : existingLink.LastUpdatedAt,
                Status = SubscriptionStatusText.Normalize(existingLink.Status) == "ProfileCatalog.Subscription.Downloading"
                    ? ProfileStatusText.Canceled
                    : uriChanged ? "ProfileCatalog.Status.Added" : existingLink.Status,
            };
            ProfileSubscriptionScheduleState schedule = GetOrCreateScheduleState(document, existingLink);
            if (uriChanged)
            {
                schedule.NextAttemptAt = DateTimeOffset.Now;
                schedule.ConsecutiveFailures = 0;
                schedule.LastSuccessfulUpdateAt = null;
                schedule.LastAttemptAt = null;
            }
            // A rename or interval edit must not defeat a pending server or local retry delay.
            else if (isEnabled && schedule.ConsecutiveFailures == 0)
            {
                schedule.NextAttemptAt = schedule.LastSuccessfulUpdateAt is { } lastSuccessful
                    ? lastSuccessful.AddHours(updateIntervalHours)
                    : DateTimeOffset.Now;
            }
            SaveDocument(document);
            return true;
        }
    }

    /// <summary>Commits a new subscription revision so any older in-flight download is discarded.</summary>
    internal async Task<bool> TryUpdateSubscriptionLinkAsync(
        string linkId,
        string name,
        string uri,
        bool isEnabled,
        int updateIntervalHours,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) => Task.FromResult(TryUpdateSubscriptionLinkCore(
                    linkId,
                    name,
                    uri,
                    isEnabled,
                    updateIntervalHours)),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes one subscription link from the catalog.</summary>
    private bool TryDeleteSubscriptionLinkCore(string linkId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(linkId);

        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            int removed = document.Links.RemoveAll(link => StringComparer.Ordinal.Equals(link.Id, linkId));
            if (removed == 0)
            {
                return false;
            }

            document.SubscriptionSchedules.RemoveAll(state => StringComparer.Ordinal.Equals(state.LinkId, linkId));
            SaveDocument(document);
            return true;
        }
    }

    /// <summary>Deletes the subscription while in-flight downloads retain a detached snapshot.</summary>
    internal async Task<bool> TryDeleteSubscriptionLinkAsync(
        string linkId,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) => Task.FromResult(TryDeleteSubscriptionLinkCore(linkId)),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates the status and timestamp for one subscription link.</summary>
    /// <param name="linkId">Stable link identifier. Must not be null.</param>
    /// <param name="status">New status display text. Must not be null or whitespace.</param>
    /// <param name="usage">Provider metadata accepted by a successful check.</param>
    /// <param name="updateUsage">True to replace metadata along with the status.</param>
    /// <returns>True when the link exists and was updated; otherwise false.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="linkId"/> or <paramref name="status"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="status"/> is whitespace.</exception>
    private bool TryUpdateSubscriptionLinkStatus(
        string linkId, string status, SubscriptionUsage? usage = null, bool updateUsage = false)
    {
        ArgumentNullException.ThrowIfNull(linkId);
        ArgumentNullException.ThrowIfNull(status);

        if (string.IsNullOrWhiteSpace(status))
        {
            throw new ArgumentException("Subscription link status must not be whitespace.", nameof(status));
        }

        lock (_syncLock)
        {
            ProfileCatalogDocument document = CloneDocument(LoadDocument());
            for (int index = 0; index < document.Links.Count; index++)
            {
                ProfileSubscriptionLink link = document.Links[index];
                if (!StringComparer.Ordinal.Equals(link.Id, linkId))
                {
                    continue;
                }

                document.Links[index] = link with
                {
                    Status = status.Trim(),
                    Usage = updateUsage ? usage : link.Usage,
                };
                SaveDocument(document);
                return true;
            }

            return false;
        }
    }

    internal async Task<bool> TryUpdateSubscriptionLinkStatusAsync(
        string linkId,
        string status,
        CancellationToken cancellationToken)
    {
        using IDisposable operation = _operations.Enter();
        return await _mutationCoordinator.ExecuteAsync(
            Guid.NewGuid(),
            (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(TryUpdateSubscriptionLinkStatus(linkId, status));
            },
            cancellationToken).ConfigureAwait(false);
    }
}
