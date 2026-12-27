using System;
using System.Globalization;
using System.Linq;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable presentation row for a subscription link.</summary>
internal sealed class ProfileSubscriptionLinkDisplay(
    ProfileSubscriptionLink model,
    string nameDisplay,
    string uriDisplay,
    string statusDisplay) : ObservableObject
{
    private string _scheduleDisplay = string.Empty;
    private string _updatedSummary = string.Empty;
    private string _nextAttemptDisplay = string.Empty;
    private string _usageDisplay = string.Empty;
    private string _expiryDisplay = string.Empty;
    private string _statusDisplay = statusDisplay;
    public ProfileSubscriptionLink Model { get; } = model;
    public string NameDisplay { get; } = nameDisplay;
    public string UriDisplay { get; } = uriDisplay;
    public string StatusDisplay { get => _statusDisplay; private set => SetProperty(ref _statusDisplay, value); }
    internal Func<Func<string, string>, string>? StatusTextFactory { get; init; }
    internal DisplayFormatter Formatter { get; init; } = new();
    public bool IsEnabled => Model.IsEnabled;

    public int UpdateIntervalHours => Model.UpdateIntervalHours;

    public DateTimeOffset LastUpdatedAt => Model.LastUpdatedAt;

    public string LastUpdatedDisplay => Model.LastUpdatedAt <= DateTimeOffset.UnixEpoch
        ? "—"
        : Formatter.Timestamp(Model.LastUpdatedAt, includeSeconds: false);

    public string ScheduleDisplay { get => _scheduleDisplay; private set => SetProperty(ref _scheduleDisplay, value); }

    public string UpdatedSummary { get => _updatedSummary; private set => SetProperty(ref _updatedSummary, value); }

    public string NextAttemptDisplay { get => _nextAttemptDisplay; private set => SetProperty(ref _nextAttemptDisplay, value); }

    public bool HasNextAttempt => Model.IsEnabled && Model.NextAttemptAt.HasValue;

    public string UsageDisplay { get => _usageDisplay; private set => SetProperty(ref _usageDisplay, value); }

    public string ExpiryDisplay { get => _expiryDisplay; private set => SetProperty(ref _expiryDisplay, value); }

    /// <summary>Gets whether the provider reported both used traffic and a positive quota.</summary>
    public bool HasUsageQuota => Model.Usage is { UploadBytes: >= 0, DownloadBytes: >= 0, TotalBytes: > 0 };

    /// <summary>Gets provider-reported used traffic as a 0 to 100 share of the quota; zero when no quota is known.</summary>
    public double UsagePercent
    {
        get
        {
            if (!HasUsageQuota || Model.Usage is not { } usage)
            {
                return 0;
            }

            decimal used = (decimal)usage.UploadBytes!.Value + usage.DownloadBytes!.Value;
            return (double)Math.Clamp(used / usage.TotalBytes!.Value * 100m, 0m, 100m);
        }
    }

    /// <summary>Adds localized labels without changing provider data or filtered display text.</summary>
    public ProfileSubscriptionLinkDisplay WithDetails(Func<string, string> getString)
    {
        ProfileSubscriptionLinkDisplay row = new(Model, NameDisplay, UriDisplay, StatusDisplay)
        { Formatter = Formatter, StatusTextFactory = StatusTextFactory };
        row.RefreshLocalization(getString);
        return row;
    }

    /// <summary>Updates labels while preserving the selected link, provider reply and immutable model.</summary>
    public void RefreshLocalization(Func<string, string> getString)
    {
        ArgumentNullException.ThrowIfNull(getString);
        if (StatusTextFactory is not null) { StatusDisplay = StatusTextFactory(getString); }
        SubscriptionUsage? usage = Model.Usage;
        string missing = getString("Links.Metadata.NotProvided");
        string used = usage is { UploadBytes: >= 0, DownloadBytes: >= 0 }
            ? FormatBytes((decimal)usage.UploadBytes.Value + usage.DownloadBytes.Value) : missing;
        string total = usage?.TotalBytes is >= 0 ? FormatBytes(usage.TotalBytes.Value) : missing;
        string expiry = usage?.ExpireUnixSeconds switch
        {
            0 => getString("Links.Metadata.NoExpiry"),
            > 0 and <= 253402300799 => Formatter.Timestamp(DateTimeOffset.FromUnixTimeSeconds(usage.ExpireUnixSeconds.Value), includeSeconds: false),
            _ => missing,
        };
        ScheduleDisplay = Model.IsEnabled
                ? string.Format(CultureInfo.CurrentCulture, getString("Links.Schedule.Automatic.Format"), Model.UpdateIntervalHours)
                : getString("Links.Schedule.Manual");
        UpdatedSummary = string.Format(CultureInfo.CurrentCulture, getString("Links.Updated.Format"), LastUpdatedDisplay);
        NextAttemptDisplay = HasNextAttempt && Model.NextAttemptAt is { } scheduled
            ? string.Format(CultureInfo.CurrentCulture, getString("Links.NextAttempt.Format"), Formatter.Timestamp(scheduled, includeSeconds: false))
            : string.Empty;
        UsageDisplay = string.Format(CultureInfo.CurrentCulture, getString("Links.Usage.Format"), used, total);
        ExpiryDisplay = string.Format(CultureInfo.CurrentCulture, getString("Links.Expiry.Format"), expiry);
        OnPropertyChanged(nameof(LastUpdatedDisplay));
    }

    private string FormatBytes(decimal bytes) => Formatter.Bytes(bytes);

    /// <summary>Gives screen readers a meaningful row name; the default would be the CLR type name.</summary>
    public override string ToString() => string.Join(", ", new[]
    {
        NameDisplay, StatusDisplay, UsageDisplay, ExpiryDisplay, ScheduleDisplay, UpdatedSummary, NextAttemptDisplay,
    }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
