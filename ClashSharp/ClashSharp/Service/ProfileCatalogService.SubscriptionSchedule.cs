using System;
using System.Linq;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProfileCatalogService
{
    /// <summary>Re-resolves a caller snapshot after the per-link gate and rejects stale definitions.</summary>
    private ProfileSubscriptionLink ResolveCurrentSubscriptionLink(
        ProfileSubscriptionLink expectedLink,
        bool requireEnabled)
    {
        lock (_syncLock)
        {
            ProfileSubscriptionLink? current = LoadDocument().Links
                .Cast<ProfileSubscriptionLink?>()
                .FirstOrDefault(candidate => candidate is { } value
                    && StringComparer.Ordinal.Equals(value.Id, expectedLink.Id));
            if (current is not { } currentLink)
            {
                throw new InvalidOperationException("The subscription link was deleted before the operation started.");
            }

            if (!currentLink.HasSameDefinition(expectedLink))
            {
                throw new InvalidOperationException("The subscription link definition changed before the operation started.");
            }

            if (requireEnabled && !currentLink.IsEnabled)
            {
                throw new InvalidOperationException("The subscription link was disabled before the import started.");
            }

            return currentLink;
        }
    }

    /// <summary>Rechecks persisted enabled/due state while the per-link gate is still held.</summary>
    private bool IsSubscriptionLinkDue(ProfileSubscriptionLink expectedLink, DateTimeOffset now)
    {
        lock (_syncLock)
        {
            ProfileCatalogDocument document = LoadDocument();
            ProfileSubscriptionLink? current = document.Links
                .Cast<ProfileSubscriptionLink?>()
                .FirstOrDefault(candidate => candidate is { } value
                    && StringComparer.Ordinal.Equals(value.Id, expectedLink.Id));
            if (current is not { } currentLink
                || !currentLink.IsEnabled
                || !currentLink.HasSameDefinition(expectedLink))
            {
                return false;
            }

            DateTimeOffset nextAttemptAt = FindScheduleState(document, currentLink.Id)?.NextAttemptAt
                ?? GetInitialNextAttemptAt(currentLink, now);
            return IsAttemptDue(currentLink, nextAttemptAt, now);
        }
    }

    /// <summary>Decides whether a link is due, treating a schedule beyond any legitimate wait as due.</summary>
    /// <remarks>
    /// Schedules are wall-clock times. Every legitimate one is at most one update interval, or one maximum retry
    /// delay, after the attempt that set it. A schedule further from now than that, plus an hour for ordinary clock
    /// corrections, was computed while the clock ran ahead, for example after a failed RTC battery or a mistyped
    /// year. Waiting for it could stop updates for years without any sign, so the link is due and the next
    /// attempt anchors the schedule to the corrected clock.
    /// </remarks>
    private static bool IsAttemptDue(ProfileSubscriptionLink link, DateTimeOffset nextAttemptAt, DateTimeOffset now)
    {
        if (nextAttemptAt <= now)
        {
            return true;
        }

        TimeSpan interval = TimeSpan.FromHours(Math.Max(1, link.UpdateIntervalHours));
        TimeSpan longestLegitimateWait = (interval > MaximumSubscriptionRetryDelay ? interval : MaximumSubscriptionRetryDelay)
            + ScheduleClockCorrectionAllowance;
        return nextAttemptAt - now > longestLegitimateWait;
    }

    private static ProfileSubscriptionScheduleState? FindScheduleState(
        ProfileCatalogDocument document,
        string linkId)
    {
        return document.SubscriptionSchedules.Find(state =>
            StringComparer.Ordinal.Equals(state.LinkId, linkId));
    }

    private static DateTimeOffset GetInitialNextAttemptAt(
        ProfileSubscriptionLink link,
        DateTimeOffset now)
    {
        return link.LastUpdatedAt > DateTimeOffset.UnixEpoch
            ? link.LastUpdatedAt.AddHours(Math.Max(1, link.UpdateIntervalHours))
            : now;
    }

    /// <summary>Updates one persisted scheduler state after an attempted subscription import.</summary>
    private static void RecordSubscriptionUpdateOutcome(
        ProfileCatalogDocument document,
        string linkId,
        bool succeeded,
        DateTimeOffset attemptedAt)
    {
        ProfileSubscriptionLink? link = document.Links
            .Cast<ProfileSubscriptionLink?>()
            .FirstOrDefault(candidate => candidate is { } value && StringComparer.Ordinal.Equals(value.Id, linkId));
        if (link is not { } existingLink)
        {
            return;
        }

        ProfileSubscriptionScheduleState state = GetOrCreateScheduleState(document, existingLink);
        state.LastAttemptAt = attemptedAt;
        if (succeeded)
        {
            state.ConsecutiveFailures = 0;
            state.LastSuccessfulUpdateAt = attemptedAt;
            state.NextAttemptAt = attemptedAt.AddHours(existingLink.UpdateIntervalHours);
            return;
        }

        state.ConsecutiveFailures = Math.Min(state.ConsecutiveFailures + 1, 31);
        int exponent = Math.Min(state.ConsecutiveFailures - 1, 10);
        double retryMinutes = MinimumSubscriptionRetryDelay.TotalMinutes * Math.Pow(2, exponent);
        TimeSpan retryDelay = TimeSpan.FromMinutes(Math.Min(
            retryMinutes,
            MaximumSubscriptionRetryDelay.TotalMinutes));
        state.NextAttemptAt = attemptedAt.Add(retryDelay);
    }

    /// <summary>Finds or migrates persisted scheduler state for one link.</summary>
    private static ProfileSubscriptionScheduleState GetOrCreateScheduleState(
        ProfileCatalogDocument document,
        ProfileSubscriptionLink link)
    {
        foreach (ProfileSubscriptionScheduleState state in document.SubscriptionSchedules)
        {
            if (StringComparer.Ordinal.Equals(state.LinkId, link.Id))
            {
                return state;
            }
        }

        DateTimeOffset? lastSuccessful = link.LastUpdatedAt > DateTimeOffset.UnixEpoch
            ? link.LastUpdatedAt
            : null;
        ProfileSubscriptionScheduleState migrated = new()
        {
            LinkId = link.Id,
            NextAttemptAt = lastSuccessful is { } value
                ? value.AddHours(Math.Max(1, link.UpdateIntervalHours))
                : DateTimeOffset.Now,
            ConsecutiveFailures = 0,
            LastSuccessfulUpdateAt = lastSuccessful,
            LastAttemptAt = null,
        };
        document.SubscriptionSchedules.Add(migrated);
        return migrated;
    }
}
