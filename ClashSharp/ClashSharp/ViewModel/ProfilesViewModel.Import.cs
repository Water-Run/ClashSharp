using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class ProfilesViewModel
{
    private ISubscriptionLinkCatalog? _subscriptions;
    private string _subscriptionUri = string.Empty;
    private string _subscriptionName = string.Empty;
    private bool _isImporting;
    private bool _importingLocalFiles;
    private string[]? _pendingLocalFiles;
    private SubscriptionImportWorkflow? _retrySubscriptionImport;
    private Func<string>? _installLinkReview;
    private string? _lastImportedProfileId;

    /// <summary>Gets the command for downloading and importing a subscription in one operation.</summary>
    public AsyncRelayCommand ImportSubscriptionCommand { get; private set; } = null!;
    /// <summary>Gets or sets the subscription URL draft, retained when importing fails.</summary>
    public string SubscriptionUri
    {
        get => _subscriptionUri;
        set
        {
            if (!SetProperty(ref _subscriptionUri, value)) { return; }
            SetSubscriptionRetry(null);
            if (_installLinkReview is not null && ReferenceEquals(_installLinkReview, _statusTextFactory)) { ClearStatus(); }
            _installLinkReview = null;
        }
    }
    /// <summary>Gets or sets the optional display name draft.</summary>
    public string SubscriptionName
    {
        get => _subscriptionName;
        set { if (SetProperty(ref _subscriptionName, value)) { SetSubscriptionRetry(null); } }
    }
    /// <summary>Gets whether a file or subscription import owns the current operation.</summary>
    public bool IsImporting { get => _isImporting; private set { if (SetProperty(ref _isImporting, value)) { OnPropertyChanged(nameof(CanImport)); } } }
    /// <summary>Gets whether another import may start.</summary>
    public bool CanImport => !IsImporting;
    /// <summary>Gets whether the imported, currently selected profile can be explicitly activated.</summary>
    public bool CanUseImportedProfile => StatusSeverity == PageStatusSeverity.Success && CanActivateSelectedProfile && _lastImportedProfileId is not null
        && SelectedProfile?.Model.Id == _lastImportedProfileId && _getActiveProfileId() != _lastImportedProfileId;
    /// <summary>Gets the subscription input title.</summary>
    public string ImportSubscriptionText => _getString("Profiles.Import.Subscription");
    /// <summary>Gets the optional name input title.</summary>
    public string ImportNameText => _getString("Profiles.Import.Name");
    /// <summary>Gets the URL placeholder.</summary>
    public string ImportUrlPlaceholderText => _getString("Profiles.Import.Placeholder");
    /// <summary>Gets the import action label.</summary>
    public string ImportActionText => _getString("Command.Import");
    /// <summary>Gets the in-progress import label.</summary>
    public string ImportProgressText => _getString(_importingLocalFiles ? "Profiles.Import.LocalProgress" : "Profiles.Import.Progress");
    public string AddProfileFilesText => _getString("Profiles.Dependency.ChooseMore");
    public bool CanAddProfileFiles => _pendingLocalFiles is not null;

    /// <summary>Forgets the explicit selection when leaving the page or retiring the underlying data.</summary>
    public void CancelPendingLocalImport()
    {
        if (CanAddProfileFiles) { ClearStatus(); }
    }

    /// <summary>Combines only picker results, then validates the entire selection again before any commit.</summary>
    public Task AddProfileFilesAsync(IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsImporting || _pendingLocalFiles is not { } selected || files.Count == 0) { return Task.CompletedTask; }
        string[] combined = [.. selected.Concat(files).Distinct(StringComparer.OrdinalIgnoreCase).Take(LocalProfileFiles.MaximumCount + 1)];
        if (combined.Length == selected.Length) { return Task.CompletedTask; }
        return ImportFilesAsync(combined[0], combined, cancellationToken);
    }

    private void RequestLocalFiles(string filePath, IReadOnlyList<string>? bundle)
    {
        _pendingLocalFiles = bundle is null ? [filePath] : [.. bundle];
        int count = _pendingLocalFiles.Length;
        OnPropertyChanged(nameof(CanAddProfileFiles));
        StatusSeverity = PageStatusSeverity.Informational;
        _statusTextFactory = () => string.Format(CultureInfo.CurrentCulture, _getString("Profiles.Dependency.Continue.Format"), count);
        StatusText = _statusTextFactory();
    }

    public string RetryImportText => _getString("Subscription.Import.Retry");
    public bool CanRetrySubscriptionImport => _retrySubscriptionImport is not null;

    private void SetSubscriptionRetry(SubscriptionImportWorkflow? retry)
    {
        SetProperty(ref _retrySubscriptionImport, retry, nameof(CanRetrySubscriptionImport));
    }

    private void InitializeImport(ISubscriptionLinkCatalog? subscriptions)
    {
        _subscriptions = subscriptions;
        ImportSubscriptionCommand = new AsyncRelayCommand(ImportSubscriptionAsync, _errorSink, operationName: "profiles-subscription-import");
    }

    /// <summary>Imports the entered URL without changing the active profile or proxy mode.</summary>
    /// <param name="cancellationToken">Cancels downloading, validation and page refresh.</param>
    public Task ImportSubscriptionAsync(CancellationToken cancellationToken) =>
        RunSubscriptionImportAsync(new SubscriptionImportWorkflow(SubscriptionName, SubscriptionUri), cancellationToken);

    /// <summary>Retries the failed draft or saved link while it still belongs to this page.</summary>
    public Task RetrySubscriptionImportAsync(CancellationToken cancellationToken) => _retrySubscriptionImport is { } retry
        ? RunSubscriptionImportAsync(retry, cancellationToken) : Task.CompletedTask;

    private async Task RunSubscriptionImportAsync(SubscriptionImportWorkflow import, CancellationToken cancellationToken)
    {
        if (IsImporting || _subscriptions is null) { return; }
        cancellationToken.ThrowIfCancellationRequested();
        ClearStatus();
        if (SubscriptionInstallLink.TryDecode(SubscriptionUri, out var install))
        {
            SubscriptionUri = install.Address;
            if (string.IsNullOrWhiteSpace(SubscriptionName) && install.SuggestedName is { } name) { SubscriptionName = name; }
            StatusSeverity = PageStatusSeverity.Informational;
            _installLinkReview = install.CreateReviewText(_getString);
            _statusTextFactory = _installLinkReview;
            StatusText = _statusTextFactory();
            return;
        }
        if (!Uri.TryCreate(SubscriptionUri.Trim(), UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
        {
            SetStatus("Profiles.Import.InvalidUrl", PageStatusSeverity.Error);
            return;
        }
        IsImporting = true;
        try
        {
            if (import.SavedLink is { } saved && !_subscriptions.GetSubscriptionLinks().Any(saved.HasSameDefinition))
            {
                SetStatus("Subscription.Error.Changed", PageStatusSeverity.Error);
                return;
            }
            var imported = await import.ImportAsync(_subscriptions, cancellationToken);
            await LoadAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ShowImportResult(imported.Profile);
            SubscriptionUri = string.Empty;
            SubscriptionName = string.Empty;
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Profiles", "Subscription import failed.", exception.GetType().Name);
            StatusSeverity = PageStatusSeverity.Error;
            _statusTextFactory = SubscriptionFailureText.Create(exception, _getString, "Subscription.Error.Import");
            StatusText = _statusTextFactory();
            SetSubscriptionRetry(import);
        }
        finally { IsImporting = false; }
    }

    private void ShowImportResult(ProfileImportResult result)
    {
        _lastImportedProfileId = result.ProfileId;
        SelectedProfile = Profiles.FirstOrDefault(row => row.Model.Id == result.ProfileId);
        StatusSeverity = PageStatusSeverity.Success;
        _statusTextFactory = () => string.Format(CultureInfo.CurrentCulture,
            _getString(_getActiveProfileId() == result.ProfileId ? "Profiles.Import.ActiveSuccess.Format" : "Profiles.Import.Success.Format"),
            result.ProfileName, result.NodeCount, result.RuleCount);
        StatusText = _statusTextFactory();
        OnPropertyChanged(nameof(CanUseImportedProfile));
    }

    private void RefreshImportLocalization()
    {
        foreach (string name in new[] { nameof(ImportSubscriptionText), nameof(ImportNameText), nameof(ImportUrlPlaceholderText),
            nameof(ImportActionText), nameof(ImportProgressText), nameof(AddProfileFilesText), nameof(RetryImportText) }) { OnPropertyChanged(name); }
    }

    /// <summary>Explains a rejected file drop without opening or modifying the dropped content.</summary>
    public void ReportInvalidDroppedFile()
    {
        ClearStatus();
        SetStatus("Profiles.Import.DropInvalid", PageStatusSeverity.Error);
    }
}
