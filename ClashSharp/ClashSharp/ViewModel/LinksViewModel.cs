using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable view model for subscription link management.</summary>
/// <remarks>
/// Invariants: Link rows are non-null after construction.
/// Thread safety: Not thread-safe; intended for UI-thread binding and command execution.
/// Side effects: Commands can add, check, import subscription links, and write logs.
/// </remarks>
internal sealed partial class LinksViewModel : ObservableObject, ILocalizedPresentation
{
    /// <summary>Refreshes current page text without reloading data or changing user choices.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PageTitleText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(AddLinkText));
        OnPropertyChanged(nameof(CheckLinksText));
        OnPropertyChanged(nameof(UpdateLinksText));
        OnPropertyChanged(nameof(EditLinkText));
        OnPropertyChanged(nameof(DeleteLinkText));
        OnPropertyChanged(nameof(EmptyStateText));
        OnPropertyChanged(nameof(EmptyStateTitleText));
        OnPropertyChanged(nameof(ImportProgressText));
        OnPropertyChanged(nameof(RetryImportText));
        if (_statusTextFactory is not null) { StatusText = _statusTextFactory(); }
        foreach (ProfileSubscriptionLinkDisplay row in SubscriptionLinks) { row.RefreshLocalization(_getString); }
    }

    private Func<string>? _statusTextFactory;

    /// <summary>Localization resolver used by visible labels.</summary>
    private readonly Func<string, string> _getString;

    /// <summary>Subscription catalog boundary used by link operations.</summary>
    private readonly ISubscriptionLinkCatalog _profiles;

    /// <summary>Presentation log boundary used by link operations.</summary>
    private readonly IPageLog _log;

    /// <summary>Reports unexpected asynchronous presentation failures.</summary>
    private readonly IApplicationErrorSink _errorSink;

    /// <summary>Maps persisted link models to UI-only display rows.</summary>
    private readonly IModelDisplayMapper _displayMapper;

    /// <summary>Backing field for <see cref="SubscriptionLinks"/>.</summary>
    private IReadOnlyList<ProfileSubscriptionLinkDisplay> _subscriptionLinks = [];

    /// <summary>Backing field for <see cref="SelectedLink"/>.</summary>
    private ProfileSubscriptionLinkDisplay? _selectedLink;

    private string _statusText = string.Empty;
    private PageStatusSeverity _statusSeverity;
    private int _dataRevision;

    /// <summary>Initializes a links view model.</summary>
    /// <param name="getString">Localization resolver. Must not be null.</param>
    /// <param name="profiles">Profile catalog service. Must not be null.</param>
    /// <param name="log">Log service. Must not be null.</param>
    /// <param name="errorSink">Unexpected error sink. Must not be null.</param>
    /// <param name="displayMapper">UI display row mapper. Must not be null.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public LinksViewModel(
        Func<string, string> getString,
        ISubscriptionLinkCatalog profiles,
        IPageLog log,
        IApplicationErrorSink errorSink,
        IModelDisplayMapper displayMapper)
    {
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _errorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
        _displayMapper = displayMapper ?? throw new ArgumentNullException(nameof(displayMapper));
        AddLinkCommand = new AsyncRelayCommand(
            AddSubscriptionLinkFromCommandAsync,
            _errorSink,
            operationName: "links-add");
        CheckLinkCommand = new AsyncRelayCommand(
            CheckSelectedLinkAsync,
            _errorSink,
            operationName: "links-check");
        UpdateLinkCommand = new AsyncRelayCommand(
            UpdateSelectedLinkAsync,
            _errorSink,
            operationName: "links-update");
        EditLinkCommand = new AsyncRelayCommand(
            EditSubscriptionLinkFromCommandAsync,
            _errorSink,
            operationName: "links-edit");
        DeleteLinkCommand = new AsyncRelayCommand(
            DeleteSelectedLinkAsync,
            _errorSink,
            operationName: "links-delete");
    }

    /// <summary>Gets the page title text.</summary>
    /// <value>Localized page title.</value>
    public string PageTitleText => _getString("Nav.Links");

    /// <summary>Gets the page description text.</summary>
    /// <value>Localized page description.</value>
    public string DescriptionText => _getString("Page.Links.Description");

    /// <summary>Gets the add command label.</summary>
    /// <value>Localized command label.</value>
    public string AddLinkText => _getString("Command.Add");

    /// <summary>Gets the check command label.</summary>
    /// <value>Localized command label.</value>
    public string CheckLinksText => _getString("Command.Check");

    /// <summary>Gets the update command label.</summary>
    /// <value>Localized command label.</value>
    public string UpdateLinksText => _getString("Command.Update");

    public string EditLinkText => _getString("Command.Edit");

    public string DeleteLinkText => _getString("Command.Delete");

    public string EmptyStateText => _getString("Links.Empty");

    public string EmptyStateTitleText => _getString("Links.EmptyState.Title");

    public bool HasNoLinks => SubscriptionLinks.Count == 0;

    /// <summary>Gets whether the subscription list has rows to display.</summary>
    public bool HasLinks => !HasNoLinks;

    public bool HasStatusText => StatusText.Length > 0;

    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (SetProperty(ref _statusText, value)) { OnPropertyChanged(nameof(HasStatusText)); }
        }
    }

    /// <summary>Gets the semantic severity used by the native page feedback control.</summary>
    public PageStatusSeverity StatusSeverity
    {
        get => _statusSeverity;
        private set => SetProperty(ref _statusSeverity, value);
    }

    private void SetStatus(string key, PageStatusSeverity severity)
    {
        SetRetryImport(null);
        StatusSeverity = severity;
        _statusTextFactory = () => _getString(key);
        StatusText = _statusTextFactory();
    }

    /// <summary>Validates editor input without closing the dialog or contacting a subscription.</summary>
    public static string? ValidateInput(string name, string uri, double updateIntervalHours)
    {
        if (string.IsNullOrWhiteSpace(name)) { return "Links.Validation.Name"; }
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed)
            || parsed.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(parsed.Host))
        {
            return "Links.Validation.Uri";
        }
        if (!double.IsFinite(updateIntervalHours) || updateIntervalHours is < 1 or > 8760
            || updateIntervalHours != Math.Truncate(updateIntervalHours))
        {
            return "Links.Validation.Interval";
        }
        return null;
    }

    /// <summary>Gets subscription link rows.</summary>
    /// <value>Subscription link rows; never null.</value>
    public IReadOnlyList<ProfileSubscriptionLinkDisplay> SubscriptionLinks
    {
        get => _subscriptionLinks;
        private set
        {
            if (SetProperty(ref _subscriptionLinks, value))
            {
                OnPropertyChanged(nameof(HasNoLinks));
                OnPropertyChanged(nameof(HasLinks));
            }
        }
    }

    /// <summary>Gets or sets the selected subscription link.</summary>
    /// <value>Selected link, or null when none is selected.</value>
    public ProfileSubscriptionLinkDisplay? SelectedLink
    {
        get => _selectedLink;
        set
        {
            if (!ReferenceEquals(_selectedLink, value))
            {
                _selectedLink = value;
                OnPropertyChanged(nameof(SelectedLink));
                OnPropertyChanged(nameof(HasSelectedLink));
            }
        }
    }

    /// <summary>Gets whether subscription actions have a selected target.</summary>
    public bool HasSelectedLink => SelectedLink is { } link && IsCurrentLink(link);

    /// <summary>Gets the command that adds link input accepted by the page.</summary>
    /// <value>Asynchronous add command.</value>
    public AsyncRelayCommand AddLinkCommand { get; }

    /// <summary>Gets the command that checks the selected link.</summary>
    /// <value>Asynchronous check command.</value>
    public AsyncRelayCommand CheckLinkCommand { get; }

    /// <summary>Gets the command that imports the selected link.</summary>
    /// <value>Asynchronous update command.</value>
    public AsyncRelayCommand UpdateLinkCommand { get; }

    public AsyncRelayCommand EditLinkCommand { get; }

    public AsyncRelayCommand DeleteLinkCommand { get; }

    /// <summary>Loads subscription links without blocking the UI thread.</summary>
    /// <param name="cancellationToken">Cancels this page-load attempt.</param>
    /// <returns>A task that completes after the snapshot is applied or the failure is reported.</returns>
    public Task LoadAsync(CancellationToken cancellationToken)
    {
        int revision = _dataRevision;
        return ViewModelLoadExecutor.ExecuteAsync(
            _profiles.GetSubscriptionLinks,
            ApplyLinks,
            _errorSink,
            "links-load",
            cancellationToken, () => revision == _dataRevision);
    }

    /// <summary>Discards rows, selection, and feedback belonging to the previous data directory.</summary>
    public Task ReloadForDataChangeAsync(CancellationToken cancellationToken)
    {
        ++_dataRevision;
        SelectedLink = null;
        SubscriptionLinks = [];
        _statusTextFactory = null;
        StatusText = string.Empty;
        StatusSeverity = PageStatusSeverity.Informational;
        SetRetryImport(null);
        ImportNameDraft = string.Empty;
        ImportUriDraft = string.Empty;
        return LoadAsync(cancellationToken);
    }

    public bool IsCurrentLink(ProfileSubscriptionLinkDisplay link) => SubscriptionLinks.Any(row => ReferenceEquals(row, link));

    /// <summary>Adds a subscription link and refreshes visible rows.</summary>
    /// <param name="name">Link name. Must not be null.</param>
    /// <param name="uri">Subscription URI. Must not be null.</param>
    /// <param name="cancellationToken">Cancels persistence and the following reload.</param>
    /// <returns>A task that completes after add handling finishes.</returns>
    public async Task AddSubscriptionLinkAsync(
        string name,
        string uri,
        CancellationToken cancellationToken)
    {
        if (IsImporting) { return; }
        ImportNameDraft = name;
        ImportUriDraft = uri;
        BeginImport();
        try
        {
            var imported = await SubscriptionImportWorkflow.ImportAsync(_profiles, name, uri, cancellationToken);
            ProfileSubscriptionLink link = imported.Link;
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Info", "Links", $"Subscription link added: {link.Name}.", link.Uri);
            await LoadAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            SelectedLink = SubscriptionLinks.FirstOrDefault(row => row.Model.Id == link.Id);
            ShowImportSuccess(imported.Profile);
            ImportNameDraft = string.Empty;
            ImportUriDraft = string.Empty;
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or HttpRequestException
                or IOException
                or UnauthorizedAccessException
                or SecurityException
                or InvalidOperationException
                or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Links", "Subscription link could not be added.", exception.Message);
            await LoadAsync(cancellationToken);
            if (Uri.TryCreate(uri.Trim(), UriKind.Absolute, out Uri? parsed) && parsed.Scheme is "http" or "https")
            {
                SelectedLink = SubscriptionLinks.FirstOrDefault(row => ProfileSubscriptionLink.HasSameUri(row.Model.Uri, parsed.AbsoluteUri));
                SetImportFailure(exception, token => AddSubscriptionLinkAsync(name, uri, token));
            }
            else { SetStatus("Links.Status.AddFailed", PageStatusSeverity.Error); }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ClearImportFeedback();
            throw;
        }
        finally { IsImporting = false; }
    }

    /// <summary>Checks the selected subscription link.</summary>
    /// <param name="cancellationToken">Cancels the check when requested.</param>
    /// <returns>A task that completes after check handling finishes.</returns>
    /// <remarks>
    /// Cancellation semantics: Passed through to the profile catalog service.
    /// Thread / reentrancy: UI callers should use <see cref="CheckLinkCommand"/>.
    /// </remarks>
    public async Task CheckSelectedLinkAsync(CancellationToken cancellationToken)
    {
        if (IsImporting) { return; }
        if (SelectedLink is not ProfileSubscriptionLinkDisplay selectedLink || !IsCurrentLink(selectedLink))
        {
            _log.Append("Info", "Links", "No subscription link selected.", null);
            return;
        }

        ProfileSubscriptionLink link = selectedLink.Model;
        BeginImport("Subscription.Check.Progress");
        try
        {
            string status = await _profiles.CheckSubscriptionLinkAsync(link, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Info", "Links", $"Subscription link check completed: {status}.", link.Name);
            await LoadAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            StatusSeverity = PageStatusSeverity.Success;
            // Provider replies remain verbatim; only application-owned resource messages are retranslated.
            _statusTextFactory = null;
            StatusText = _displayMapper.MapText(status);
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or HttpRequestException
                or IOException
                or UnauthorizedAccessException
                or SecurityException
                or OperationCanceledException
                or InvalidOperationException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Links", "Subscription link check failed.", exception.Message);
            await LoadAsync(cancellationToken);
            SetImportFailure(exception);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ClearImportFeedback();
            throw;
        }
        finally { IsImporting = false; }
    }

    /// <summary>Imports the selected subscription link as a profile.</summary>
    /// <param name="cancellationToken">Cancels the import when requested.</param>
    /// <returns>A task that completes after import handling finishes.</returns>
    /// <remarks>
    /// Cancellation semantics: Passed through to the profile catalog service.
    /// Thread / reentrancy: UI callers should use <see cref="UpdateLinkCommand"/>.
    /// </remarks>
    public async Task UpdateSelectedLinkAsync(CancellationToken cancellationToken)
    {
        if (IsImporting) { return; }
        if (SelectedLink is not ProfileSubscriptionLinkDisplay selectedLink || !IsCurrentLink(selectedLink))
        {
            _log.Append("Info", "Links", "No subscription link selected.", null);
            return;
        }

        ProfileSubscriptionLink link = selectedLink.Model;
        BeginImport();
        try
        {
            ProfileImportResult result = await _profiles.ImportSubscriptionLinkAsync(link, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Info", "Links", $"Subscription profile imported: {result.ProfileName}.", result.ConfigPath);
            await LoadAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ShowImportSuccess(result);
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or HttpRequestException
                or OperationCanceledException
                or InvalidOperationException
                or IOException
                or UnauthorizedAccessException
                or SecurityException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Links", "Subscription profile import failed.", exception.Message);
            await LoadAsync(cancellationToken);
            SetImportFailure(exception, token => AddSubscriptionLinkAsync(link.Name, link.Uri, token));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ClearImportFeedback();
            throw;
        }
        finally { IsImporting = false; }
    }

    /// <summary>Edits one subscription link and refreshes visible rows.</summary>
    public async Task EditSubscriptionLinkAsync(
        SubscriptionLinkEditRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            bool updated = await _profiles.TryUpdateSubscriptionLinkAsync(request, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (updated)
            {
                _log.Append("Info", "Links", "Subscription link updated.", request.LinkId);
                await LoadAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                SetStatus("Links.Status.Saved", PageStatusSeverity.Success);
            }
            else { SetStatus("Links.Status.EditFailed", PageStatusSeverity.Error); }
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or SecurityException
                or InvalidOperationException
                or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Links", "Subscription link could not be edited.", exception.Message);
            SetStatus("Links.Status.EditFailed", PageStatusSeverity.Error);
        }
    }

    /// <summary>Deletes the selected subscription link and refreshes visible rows.</summary>
    public Task DeleteSelectedLinkAsync(CancellationToken cancellationToken) => SelectedLink is { } selectedLink
        ? DeleteLinkAsync(selectedLink, cancellationToken)
        : Task.CompletedTask;

    /// <summary>Deletes only the row the user confirmed, while it still belongs to the displayed snapshot.</summary>
    public async Task DeleteLinkAsync(ProfileSubscriptionLinkDisplay selectedLink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selectedLink);
        if (!IsCurrentLink(selectedLink))
        {
            _log.Append("Info", "Links", "No subscription link selected.", null);
            return;
        }

        try
        {
            bool deleted = await _profiles.TryDeleteSubscriptionLinkAsync(
                selectedLink.Model.Id,
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (deleted)
            {
                SelectedLink = null;
                _log.Append("Info", "Links", "Subscription link deleted.", selectedLink.Model.Id);
                await LoadAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                SetStatus("Links.Status.Deleted", PageStatusSeverity.Success);
            }
            else { SetStatus("Links.Status.DeleteFailed", PageStatusSeverity.Error); }
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or SecurityException
                or InvalidOperationException
                or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Links", "Subscription link could not be deleted.", exception.Message);
            SetStatus("Links.Status.DeleteFailed", PageStatusSeverity.Error);
        }
    }

    private Task AddSubscriptionLinkFromCommandAsync(
        object? parameter,
        CancellationToken cancellationToken)
    {
        if (parameter is not ValueTuple<string, string> linkInput)
        {
            throw new ArgumentException(
                "The add-link command requires a name and URI.",
                nameof(parameter));
        }

        return AddSubscriptionLinkAsync(
            linkInput.Item1,
            linkInput.Item2,
            cancellationToken);
    }

    private Task EditSubscriptionLinkFromCommandAsync(
        object? parameter,
        CancellationToken cancellationToken)
    {
        if (parameter is not SubscriptionLinkEditRequest request)
        {
            throw new ArgumentException(
                "The edit-link command requires subscription link input.",
                nameof(parameter));
        }

        return EditSubscriptionLinkAsync(request, cancellationToken);
    }

    private void ApplyLinks(IReadOnlyList<ProfileSubscriptionLink> links)
    {
        List<ProfileSubscriptionLinkDisplay> rows = new(links.Count);
        foreach (ProfileSubscriptionLink link in links)
        {
            rows.Add(_displayMapper.Map(link).WithDetails(_getString));
        }

        string? selectedLinkId = SelectedLink?.Model.Id;
        SubscriptionLinks = rows;
        SelectedLink = rows.Find(row => string.Equals(
            row.Model.Id,
            selectedLinkId,
            StringComparison.Ordinal));
    }
}
