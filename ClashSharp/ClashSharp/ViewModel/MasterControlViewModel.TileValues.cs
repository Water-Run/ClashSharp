using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class MasterControlViewModel
{
    private void BuildInfoTiles()
    {
        _infoTiles.Clear();
        _visibleInfoTiles.Clear();
        IReadOnlyList<MasterTileDefinition> definitions = MasterTileCatalog.Create(this);
        foreach (MasterTileDefinition tile in definitions)
        {
            MasterControlTileNavigationTarget? destination = tile.Command is null && _navigateToPage is not null
                ? MasterControlTileNavigationCatalog.Resolve(tile.Id) : null;
            MasterControlInfoTileViewModel viewModel = new(
                tile.Id,
                tile.Title,
                string.Empty,
                string.Empty,
                tile.Glyph,
                tile.Description,
                tile.TypeText,
                tile.IsToggleVisible,
                tile.IsToggleOn,
                tile.Command)
            {
                ReorderHint = _localization.GetString("Master.Tile.ReorderHint"),
                ToggleOnText = _localization.GetString("Master.Status.On"),
                ToggleOffText = _localization.GetString("Master.Status.Off"),
                NavigationText = destination is null ? string.Empty : _localization.GetString(destination.LabelKey),
                NavigationCommand = destination is null ? null : new RelayCommand(() => _navigateToPage!(destination.Tag)),
            };
            _infoTiles.Add(viewModel);
        }

        string[] availableTileIds = definitions.Select(static tile => tile.Id).ToArray();
        ApplyInfoTileLayout(_infoTileLayout.GetLayout(availableTileIds));
    }

    private void ApplyInfoTileLayout(IReadOnlyList<string> tileIds)
    {
        Dictionary<string, MasterControlInfoTileViewModel> tilesById = _infoTiles
            .ToDictionary(static tile => tile.Id, StringComparer.Ordinal);
        HashSet<string> visibleIds = tileIds.ToHashSet(StringComparer.Ordinal);

        _committedInfoTileIds = tileIds.ToArray();
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            tile.IsVisible = visibleIds.Contains(tile.Id);
        }
        if (!_visibleInfoTiles.Select(static tile => tile.Id).SequenceEqual(tileIds))
        {
            _visibleInfoTiles.Clear();
            foreach (string tileId in tileIds)
            {
                if (tilesById.TryGetValue(tileId, out MasterControlInfoTileViewModel? tile))
                {
                    _visibleInfoTiles.Add(tile);
                }
            }
        }
        OnPropertyChanged(nameof(VisibleInfoTiles));
    }

    private void BuildHeroStatusItems()
    {
        _heroStatusItems.Clear();
        _heroStatusSlots.Clear();
        // The overview is fixed. Retain persisted legacy layout data without applying it.
        ApplyHeroStatusLayout(_heroStatusLayout.GetDefaultLayout());
    }

    private void ApplyHeroStatusLayout(IReadOnlyList<MasterHeroStatusItemKind> layout)
    {
        for (int index = 0; index < layout.Count; index++)
        {
            MasterHeroStatusItemKind kind = layout[index];
            string title = GetHeroStatusTitle(kind);
            string value = GetHeroStatusValue(kind);
            if (index < _heroStatusItems.Count)
            {
                _heroStatusItems[index].Kind = kind;
                _heroStatusItems[index].Title = title;
                _heroStatusItems[index].Value = value;
            }
            else
            {
                _heroStatusItems.Add(new MasterHeroStatusItemViewModel(kind, title, value));
            }

            if (index < _heroStatusSlots.Count)
            {
                _heroStatusSlots[index].SelectedKind = kind;
            }
            else
            {
                _heroStatusSlots.Add(new MasterHeroStatusSlotViewModel(index, GetHeroStatusSlotTitle(index), kind, _heroStatusOptions));
            }
        }

        while (_heroStatusItems.Count > layout.Count)
        {
            _heroStatusItems.RemoveAt(_heroStatusItems.Count - 1);
        }

        while (_heroStatusSlots.Count > layout.Count)
        {
            _heroStatusSlots.RemoveAt(_heroStatusSlots.Count - 1);
        }
    }

    private void RefreshTileValues(bool recordTrafficHistory = true)
    {
        string unavailable = _localization.GetString("Master.Status.Unavailable");
        SetTile("proxy-address", string.IsNullOrWhiteSpace(_systemProxyAddress) ? SystemProxyStatusText : _systemProxyAddress,
            $"HTTP / SOCKS · 127.0.0.1:{_settings.MixedPort}");
        SetTile("core-memory", RuntimeTraffic.CoreMemoryBytes is long memory ? FormatBytes(memory) : unavailable,
            _localization.GetString("Master.Tile.Description.CoreMemory"));
        SetTile("core-uptime", RuntimeTraffic.CoreStartedAt is DateTimeOffset startedAt && _getNow() >= startedAt
                ? (_getNow() - startedAt).ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture) : unavailable,
            _localization.Formatter.Timestamp(RuntimeTraffic.CoreStartedAt) ?? string.Empty);
        SetTile("core-owner", _localization.GetString(!RuntimeOwnershipMatchesNetwork
                ? "Master.Status.Unavailable" : $"Master.Runtime.Owner.{_runtimeSnapshot.EffectiveOwner}"),
            GetMihomoServiceStatusText());
        SetTile("system-info", System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            $"{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        RefreshSubscriptionTiles();
        SetTile("core", GetCoreTileStatusText(), string.Empty);
        SetTile("mihomo-version", _mihomoVersionText, string.Empty);
        SetTile("system-proxy", SystemProxyStatusText, string.Empty);
        SetTile("transparent-proxy", FormatSwitch(_settings.TransparentProxyEnabled),
            Distribution.AppDistribution.IsStore ? _localization.GetString("MihomoService.Status.StoreEdition") : string.Format(CultureInfo.CurrentCulture,
                _localization.GetString("Master.Status.CurrentRuntime.Format"), TransparentProxyStatusText),
            _settings.TransparentProxyEnabled);
        SetTile("latency", LatencySummaryText, CurrentNodeText);
        SetTile("startup-launch", _settings.LaunchAtStartupEnabled
            ? _localization.GetString("Master.Status.StartupLaunchOn")
            : _localization.GetString("Master.Status.StartupLaunchOff"), string.Empty, _settings.LaunchAtStartupEnabled);
        SetTile("connection-sampling", _settings.ConnectionSamplingEnabled
            ? _localization.GetString("Master.Status.On")
            : _localization.GetString("Master.Status.Off"), string.Empty, _settings.ConnectionSamplingEnabled);
        SetTile("blocked-url", _settings.MainlandChinaUrlBlockingEnabled
            ? _localization.GetString("Master.Status.On")
            : _localization.GetString("Master.Status.Off"), string.Empty, _settings.MainlandChinaUrlBlockingEnabled);
        SetTile("active-profile", GetActiveProfileDisplayName(), string.Empty);
        SetTile("port", _settings.MixedPort.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Empty);
        RefreshNetworkDiagnosticTiles();
        SetTile("app-update", UpdateStatus, _localization.Formatter.Timestamp(_updateCheckedAt)
            ?? string.Empty);
        SetTile("startup-prompt", _localization.GetString("Settings.StartupGuide.ShowNow"), string.Empty);
        SetTile("startup-conflicts", _localization.GetString("Settings.CheckStartupConflicts.Now"), string.Empty);
        SetTile("export-config", _localization.GetString("Command.Export"), string.Empty);
        SetTile("import-config", _localization.GetString("Command.Import"), string.Empty);
        SetTile("app-name", ApplicationDisplayName, _localization.GetString("About.App.Description"));
        SetTile("app-version", string.Format(CultureInfo.CurrentCulture, _localization.GetString("About.Version.Value.Format"), ApplicationVersionText), string.Empty);
        SetTile("app-runtime", _localization.GetString("About.Runtime.Value"), string.Empty);
        SetTile("current-mode", GetModeTitle(SelectedMode), BasicStatusText,
            description: GetModeDescription(SelectedMode));
        SetTile("current-node", CurrentNodeText, LatencySummaryText);
        SetTile("notification-enabled", FormatSwitch(_settings.NotificationEnabled), GetNotificationLevelText(_settings.NotificationLevel), _settings.NotificationEnabled);
        SetTile("notification-level", GetNotificationLevelText(_settings.NotificationLevel), FormatSwitch(_settings.NotificationEnabled));
        SetTile("triggers-enabled", FormatSwitch(_settings.TriggersEnabled), string.Empty, _settings.TriggersEnabled);
        SetTile("trigger-notifications", FormatSwitch(_settings.TriggerNotificationsEnabled), string.Empty, _settings.TriggerNotificationsEnabled);
        SetTile("tray-visible-features", FormatTrayVisibleFeatureCount(_settings.TrayVisibleFeatureIds), string.Empty);
        SetTile("tray-monochrome-icon", FormatSwitch(_settings.TrayUseMonochromeInactiveIcon), string.Empty, _settings.TrayUseMonochromeInactiveIcon);
        SetTile("close-behavior", GetCloseBehaviorText(_settings.CloseBehaviorMode), string.Empty);
        SetTile("startup-behavior", GetStartupBehaviorText(_settings.StartupBehaviorMode), string.Empty);
        SetTile("app-theme", GetAppThemeText(_settings.AppThemeMode), string.Empty);
        SetTile("display-language", GetDisplayLanguageText(_settings.DisplayLanguage), string.Empty);
        SetTile(
            "sampling-interval",
            string.Format(CultureInfo.CurrentCulture, _localization.GetString("Master.Status.Seconds.Format"), _settings.ConnectionSamplingIntervalSeconds),
            FormatSwitch(_settings.ConnectionSamplingEnabled));
        SetTile("app-accent", GetAppAccentColorText(_settings.AppAccentColorMode), _settings.AppAccentColorValue);
        SetTile("restore-proxy-on-exit", FormatSwitch(_settings.RestoreProxyOnExit), string.Empty, _settings.RestoreProxyOnExit);
        SetTile("stale-proxy-check", FormatSwitch(_settings.CheckStaleProxyOnStartup), string.Empty, _settings.CheckStaleProxyOnStartup);
        SetTile("startup-conflict-check", FormatSwitch(_settings.StartupConflictCheckEnabled), string.Empty, _settings.StartupConflictCheckEnabled);
        SetTile("startup-guide", FormatSwitch(_settings.ShowStartupGuideOnStartup), string.Empty, _settings.ShowStartupGuideOnStartup);
        SetTile("mainland-feature-mode", GetMainlandChinaFeatureText(_settings.MainlandChinaFeatureMode), string.Empty);
        SetTile("startup-restore-fallback", GetStartupRestoreFallbackStatusText(),
            _runtimeSnapshot.IsAvailable ? CompactPath(_runtimeSnapshot.StartupRestoreFallback.CommandLine) : string.Empty);
        SetTile("mihomo-service", GetMihomoServiceStatusText(), string.Empty);
        SetTile("core-config-file", GetCoreConfigurationStatusText(),
            _runtimeSnapshot.IsAvailable ? CompactPath(_runtimeSnapshot.CoreConfiguration.ConfigPath) : string.Empty);
        SetTile("upload-rate", FormatBytesPerSecond(RuntimeTraffic.UploadBytesPerSecond), _localization.GetString("Master.Tile.Detail.TrafficTrend"));
        SetTile("download-rate", FormatBytesPerSecond(RuntimeTraffic.DownloadBytesPerSecond), _localization.GetString("Master.Tile.Detail.TrafficTrend"));
        if (recordTrafficHistory) { RefreshTrafficHistory(); }
        SetTile("active-connections", FormatNumber(RuntimeTraffic.ActiveConnectionCount), _localization.GetString("Master.Tile.Detail.Realtime"));
        SetTile(
            "session-traffic",
            FormatBytes((decimal)RuntimeTraffic.SessionUploadBytes + RuntimeTraffic.SessionDownloadBytes),
            string.Format(
                CultureInfo.CurrentCulture,
                _localization.GetString("Statistics.TotalTraffic.Format"),
                FormatBytes(RuntimeTraffic.SessionUploadBytes),
                FormatBytes(RuntimeTraffic.SessionDownloadBytes)));
        RefreshRuntimeSummaryTiles();
        RefreshDnsTiles();
        RefreshHeroStatusValues();
    }

    private void RefreshRuntimeSummaryTiles()
    {
        if (!_runtimeSnapshot.IsAvailable)
        {
            string unavailable = _localization.GetString("Master.Status.Unavailable");
            foreach (string id in RuntimeSummaryTileIds) { SetTile(id, unavailable, string.Empty); }
            return;
        }

        SetTile("memory-usage", FormatBytes(_runtimeSnapshot.AppWorkingSetBytes), _localization.GetString("Master.Tile.Detail.AppProcess"));
        SetTile("profile-count", FormatNumber(_runtimeSnapshot.ProfileCount), GetActiveProfileDisplayName());
        SetTile("subscription-count", FormatNumber(_runtimeSnapshot.SubscriptionCount), string.Empty);
        bool currentProfile = !string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId);
        SetTile("proxy-node-count", currentProfile ? FormatNumber(_runtimeSnapshot.ProxyNodeCount)
            : _localization.GetString("Master.Status.Unavailable"), string.Empty);
        SetTile("rule-count", currentProfile ? FormatNumber(_runtimeSnapshot.RuleCount)
            : _localization.GetString("Master.Status.Unavailable"), string.Empty);
        SetTile("trigger-count", FormatEnabledCount(_runtimeSnapshot.EnabledTriggerTaskCount, _runtimeSnapshot.TriggerTaskCount), FormatSwitch(_settings.TriggersEnabled));
        string logDatabaseSize = string.Format(CultureInfo.CurrentCulture,
            _localization.GetString("Master.Tile.Detail.SharedLogDatabase.Format"),
            FormatBytes(_runtimeSnapshot.LogStorage.DatabaseSizeBytes));
        SetTile("system-log-count", FormatNumber(_runtimeSnapshot.LogStorage.LogCount), logDatabaseSize);
        SetTile("connection-records", FormatNumber(_runtimeSnapshot.LogStorage.ConnectionCount), logDatabaseSize);
        SetTile(
            "traffic-total",
            FormatBytes((decimal)_runtimeSnapshot.Traffic.TotalUploadBytes + _runtimeSnapshot.Traffic.TotalDownloadBytes),
            string.Format(
                CultureInfo.CurrentCulture,
                _localization.GetString("Statistics.TotalTraffic.Format"),
                FormatBytes(_runtimeSnapshot.Traffic.TotalUploadBytes),
                FormatBytes(_runtimeSnapshot.Traffic.TotalDownloadBytes)));
        SetTile("traffic-snapshots", FormatNumber(_runtimeSnapshot.Traffic.SnapshotCount), string.Empty);
        SetTile("node-health-records", FormatNumber(_runtimeSnapshot.Traffic.NodeHealthCount),
            string.Format(CultureInfo.CurrentCulture,
                _localization.GetString("Master.Tile.Detail.NodeTrafficRecords.Format"),
                FormatNumber(_runtimeSnapshot.Traffic.NodeCount)));
    }

    private void RefreshSubscriptionTiles()
    {
        bool current = !string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId);
        if (!_runtimeSnapshot.IsAvailable || !current)
        {
            string unavailable = _localization.GetString("Master.Status.Unavailable");
            SetTile("subscription-usage", unavailable, string.Empty);
            SetTile("subscription-expiry", unavailable, string.Empty);
            SetTile("profile-updated", unavailable, string.Empty);
            return;
        }

        ProfileSubscriptionLink? subscription = _runtimeSnapshot.ActiveSubscription;
        string missing = _localization.GetString(subscription is null ? "Master.Subscription.Local" : "Links.Metadata.NotProvided");
        SubscriptionUsage? usage = subscription?.Usage;
        string used = usage is { UploadBytes: >= 0, DownloadBytes: >= 0 }
            ? FormatBytes((decimal)usage.UploadBytes.Value + usage.DownloadBytes.Value) : missing;
        string quota = usage?.TotalBytes is >= 0 ? FormatBytes(usage.TotalBytes.Value) : missing;
        string expiry = usage?.ExpireUnixSeconds switch
        {
            0 => _localization.GetString("Links.Metadata.NoExpiry"),
            > 0 and <= 253402300799 => _localization.Formatter.Timestamp(DateTimeOffset.FromUnixTimeSeconds(usage.ExpireUnixSeconds.Value), includeSeconds: false),
            _ => missing,
        };
        string usageDetail = subscription?.Name ?? GetActiveProfileDisplayName();
        string expiryDetail = usageDetail;
        if (subscription is ProfileSubscriptionLink activeSubscription)
        {
            string transfer = string.Format(CultureInfo.CurrentCulture,
                _localization.GetString("Statistics.TotalTraffic.Format"),
                usage?.UploadBytes is >= 0 ? FormatBytes(usage.UploadBytes.Value) : missing,
                usage?.DownloadBytes is >= 0 ? FormatBytes(usage.DownloadBytes.Value) : missing);
            usageDetail = $"{transfer}\n{activeSubscription.Name}";
            if (usage is { UploadBytes: >= 0, DownloadBytes: >= 0, TotalBytes: >= 0 })
            {
                decimal remaining = (decimal)usage.TotalBytes.Value - usage.UploadBytes.Value - usage.DownloadBytes.Value;
                string balance = string.Format(CultureInfo.CurrentCulture,
                    _localization.GetString(remaining < 0 ? "Master.Subscription.Exceeded.Format" : "Master.Subscription.Remaining.Format"),
                    FormatBytes(Math.Abs(remaining)));
                usageDetail = $"{balance}\n{usageDetail}";
            }
            if (usage?.ExpireUnixSeconds is > 0 and <= 253402300799)
            {
                TimeSpan remaining = DateTimeOffset.FromUnixTimeSeconds(usage.ExpireUnixSeconds.Value) - _getNow();
                string status = remaining <= TimeSpan.Zero
                    ? _localization.GetString("Master.Subscription.Expired")
                    : string.Format(CultureInfo.CurrentCulture, _localization.GetString("Master.Subscription.DaysRemaining.Format"),
                        Math.Ceiling(remaining.TotalDays));
                expiryDetail = $"{status}\n{activeSubscription.Name}";
            }
        }
        SetTile("subscription-usage", subscription is null ? missing : $"{used} / {quota}", usageDetail);
        SetTile("subscription-expiry", expiry, expiryDetail);
        string updated = _runtimeSnapshot.ActiveProfileUpdatedAt is DateTimeOffset date && date > DateTimeOffset.UnixEpoch
            ? _localization.Formatter.Timestamp(date, includeSeconds: false) : _localization.GetString("Links.Metadata.NotProvided");
        string schedule = subscription is ProfileSubscriptionLink link
            ? link.IsEnabled
                ? string.Format(CultureInfo.CurrentCulture, _localization.GetString("Links.Schedule.Automatic.Format"), link.UpdateIntervalHours)
                : _localization.GetString("Links.Schedule.Manual")
            : GetActiveProfileDisplayName();
        SetTile("profile-updated", updated, schedule);
    }

    private void RefreshTrafficHistory()
    {
        DateTimeOffset now = _getNow();
        if (_lastHistoryAt is DateTimeOffset last && now - last < TimeSpan.FromSeconds(1) && now >= last) { return; }
        if (_lastHistoryAt is DateTimeOffset previous && (now < previous || now - previous > TimeSpan.FromSeconds(5)))
        {
            _uploadHistory.Clear();
            _downloadHistory.Clear();
        }
        _lastHistoryAt = now;
        _uploadHistory.Enqueue(Math.Max(0, RuntimeTraffic.UploadBytesPerSecond));
        _downloadHistory.Enqueue(Math.Max(0, RuntimeTraffic.DownloadBytesPerSecond));
        while (_uploadHistory.Count > 60) { _uploadHistory.Dequeue(); }
        while (_downloadHistory.Count > 60) { _downloadHistory.Dequeue(); }
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            if (tile.Id == "upload-rate") { tile.History = _uploadHistory.ToArray(); }
            else if (tile.Id == "download-rate") { tile.History = _downloadHistory.ToArray(); }
        }
    }

    private void RefreshHeroStatusValues()
    {
        foreach (MasterHeroStatusItemViewModel item in _heroStatusItems)
        {
            item.Title = GetHeroStatusTitle(item.Kind);
            item.Value = GetHeroStatusValue(item.Kind);
        }
    }

    private IReadOnlyList<MasterHeroStatusOptionViewModel> BuildHeroStatusOptions()
    {
        return _heroStatusLayout
            .GetCandidates()
            .Select(kind => new MasterHeroStatusOptionViewModel(kind, GetHeroStatusTitle(kind)))
            .ToArray();
    }

    private string GetHeroStatusSlotTitle(int slotIndex)
    {
        return slotIndex switch
        {
            0 => _localization.GetString("Master.Hero.Slot.Row1Left"),
            1 => _localization.GetString("Master.Hero.Slot.Row1Right"),
            2 => _localization.GetString("Master.Hero.Slot.Row2Left"),
            3 => _localization.GetString("Master.Hero.Slot.Row2Right"),
            4 => _localization.GetString("Master.Hero.Slot.Row3Left"),
            5 => _localization.GetString("Master.Hero.Slot.Row3Right"),
            6 => _localization.GetString("Master.Hero.Slot.Row4Left"),
            7 => _localization.GetString("Master.Hero.Slot.Row4Right"),
            _ => string.Empty,
        };
    }

    private string GetHeroStatusTitle(MasterHeroStatusItemKind kind)
    {
        return _localization.GetString($"Master.Hero.Item.{kind}");
    }

    private string GetHeroStatusValue(MasterHeroStatusItemKind kind)
    {
        return kind switch
        {
            MasterHeroStatusItemKind.CoreStatus => GetCoreTileStatusText(),
            MasterHeroStatusItemKind.SystemProxy => SystemProxyStatusText,
            MasterHeroStatusItemKind.TransparentProxy => TransparentProxyStatusText,
            MasterHeroStatusItemKind.CurrentNode => CurrentNodeText,
            MasterHeroStatusItemKind.Latency => LatencySummaryText,
            MasterHeroStatusItemKind.UploadRate => FormatBytesPerSecond(RuntimeTraffic.UploadBytesPerSecond),
            MasterHeroStatusItemKind.DownloadRate => FormatBytesPerSecond(RuntimeTraffic.DownloadBytesPerSecond),
            MasterHeroStatusItemKind.TotalTraffic => _runtimeSnapshot.IsAvailable
                ? FormatBytes((decimal)_runtimeSnapshot.Traffic.TotalUploadBytes + _runtimeSnapshot.Traffic.TotalDownloadBytes)
                : _localization.GetString("Master.Status.Unavailable"),
            MasterHeroStatusItemKind.ActiveConnections => FormatNumber(RuntimeTraffic.ActiveConnectionCount),
            MasterHeroStatusItemKind.CurrentMode => GetModeTitle(SelectedMode),
            MasterHeroStatusItemKind.ActiveProfile => GetActiveProfileDisplayName(),
            MasterHeroStatusItemKind.MihomoService => GetMihomoServiceStatusText(),
            MasterHeroStatusItemKind.StartupLaunch => _settings.LaunchAtStartupEnabled
                ? _localization.GetString("Master.Status.StartupLaunchOn")
                : _localization.GetString("Master.Status.StartupLaunchOff"),
            MasterHeroStatusItemKind.Availability => BasicStatusText,
            _ => string.Empty,
        };
    }

    private string GetActiveProfileDisplayName()
    {
        if (StringComparer.Ordinal.Equals(_runtimeSnapshot.ActiveProfileId, ProfileIdentifiers.BuiltInDirect))
        { return _localization.GetString("ProfileCatalog.BuiltInDirect.Name"); }
        return !string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId)
            && !string.IsNullOrWhiteSpace(_runtimeSnapshot.ActiveProfileName)
            ? _runtimeSnapshot.ActiveProfileName
            : string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId) ? _localization.GetString("Master.Status.Unavailable") : _runtimeSnapshot.ActiveProfileId;
    }

    private string TileDescription(string key)
    {
        return _localization.GetString($"Master.Tile.Description.{key}");
    }

    private void SetTile(string id, string value, string detail, bool? toggleOn = null, string? description = null)
    {
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            if (!StringComparer.Ordinal.Equals(tile.Id, id))
            {
                continue;
            }

            tile.Value = value;
            tile.Detail = detail;
            if (description is not null)
            {
                tile.Description = description;
            }
            if (toggleOn is bool isToggleOn)
            {
                tile.IsToggleOn = isToggleOn;
            }

            return;
        }
    }
}
