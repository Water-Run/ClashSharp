using System;
using System.Globalization;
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

internal sealed partial class LinksViewModel
{
    private bool _isImporting;
    private string _progressKey = "Profiles.Import.Progress";
    private SubscriptionImportWorkflow? _retryImport;

    /// <summary>Gets whether downloading, validation and catalog refresh still own the import.</summary>
    public bool IsImporting
    {
        get => _isImporting;
        private set
        {
            if (SetProperty(ref _isImporting, value))
            {
                OnPropertyChanged(nameof(CanAddLink));
                OnPropertyChanged(nameof(CanRetryImport));
            }
        }
    }

    public string ImportProgressText => _getString(_progressKey);
    public string RetryImportText => _getString("Subscription.Import.Retry");
    public bool CanAddLink => !IsImporting;
    public bool CanRetryImport => !IsImporting && _retryImport is not null;
    public string ImportNameDraft { get; private set; } = string.Empty;
    public string ImportUriDraft { get; private set; } = string.Empty;

    private void SetRetryImport(SubscriptionImportWorkflow? retry)
    {
        _retryImport = retry;
        OnPropertyChanged(nameof(CanRetryImport));
    }

    private void BeginImport(string progressKey = "Profiles.Import.Progress")
    {
        _progressKey = progressKey;
        OnPropertyChanged(nameof(ImportProgressText));
        IsImporting = true;
        ClearImportFeedback();
    }

    private void ClearImportFeedback()
    {
        SetRetryImport(null);
        _statusTextFactory = null;
        StatusText = string.Empty;
        StatusSeverity = PageStatusSeverity.Informational;
    }

    private void ShowImportSuccess(ProfileImportResult result)
    {
        SetRetryImport(null);
        StatusSeverity = PageStatusSeverity.Success;
        _statusTextFactory = () => string.Format(CultureInfo.CurrentCulture,
            _getString("Links.Import.Success.Format"), result.ProfileName, result.NodeCount, result.RuleCount);
        StatusText = _statusTextFactory();
    }

    private void SetImportFailure(Exception exception, SubscriptionImportWorkflow? retry = null)
    {
        StatusSeverity = PageStatusSeverity.Error;
        _statusTextFactory = SubscriptionFailureText.Create(exception, _getString, "Subscription.Error.Import");
        StatusText = _statusTextFactory();
        SetRetryImport(retry);
    }

    private async Task ImportLinkAsync(SubscriptionImportWorkflow import, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BeginImport();
        try
        {
            var (link, result) = await import.ImportAsync(_profiles, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Info", "Links", "Subscription profile imported.", link.Id);
            await LoadAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            SelectedLink = SubscriptionLinks.FirstOrDefault(row => row.Model.Id == link.Id);
            ShowImportSuccess(result);
            if (ProfileSubscriptionLink.HasSameUri(ImportUriDraft, link.Uri))
            {
                ImportNameDraft = string.Empty;
                ImportUriDraft = string.Empty;
            }
        }
        catch (Exception exception) when (
            exception is ArgumentException or HttpRequestException or IOException or InvalidDataException
                or UnauthorizedAccessException or SecurityException or InvalidOperationException or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.Append("Warning", "Links", import.SavedLink is null ? "Subscription link could not be added."
                : "Subscription profile import failed.", exception.GetType().Name);
            bool refreshed = await TryLoadLinksAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (import.SavedLink is { } link)
            {
                SelectedLink = SubscriptionLinks.FirstOrDefault(row => row.Model.Id == link.Id);
                if (!refreshed || SelectedLink?.Model.HasSameDefinition(link) == true)
                {
                    SetImportFailure(exception, import);
                }
                else
                {
                    SetStatus("Subscription.Error.Changed", PageStatusSeverity.Error);
                }
            }
            else if (Uri.TryCreate(ImportUriDraft, UriKind.Absolute, out Uri? parsed) && parsed.Scheme is "http" or "https")
            {
                SetImportFailure(exception, import);
            }
            else
            {
                SetStatus("Links.Status.AddFailed", PageStatusSeverity.Error);
            }
        }
        finally
        {
            IsImporting = false;
        }
    }

    /// <summary>Retries retained input using the current page operation's cancellation token.</summary>
    public Task RetryImportAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return CanRetryImport ? ImportLinkAsync(_retryImport!, cancellationToken) : Task.CompletedTask;
    }
}
