using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class LinksViewModel
{
    private bool _isImporting;
    private string _progressKey = "Profiles.Import.Progress";
    private Func<CancellationToken, Task>? _retryImport;

    /// <summary>Gets whether downloading, validation and catalog refresh still own the import.</summary>
    public bool IsImporting
    {
        get => _isImporting;
        private set
        {
            if (SetProperty(ref _isImporting, value)) { OnPropertyChanged(nameof(CanRetryImport)); }
        }
    }

    public string ImportProgressText => _getString(_progressKey);
    public string RetryImportText => _getString("Subscription.Import.Retry");
    public bool CanRetryImport => !IsImporting && _retryImport is not null;
    public string ImportNameDraft { get; private set; } = string.Empty;
    public string ImportUriDraft { get; private set; } = string.Empty;

    private void SetRetryImport(Func<CancellationToken, Task>? retry)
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

    private void SetImportFailure(Exception exception, Func<CancellationToken, Task>? retry = null)
    {
        StatusSeverity = PageStatusSeverity.Error;
        _statusTextFactory = SubscriptionFailureText.Create(exception, _getString, "Subscription.Error.Import");
        StatusText = _statusTextFactory();
        SetRetryImport(retry);
    }

    /// <summary>Retries retained input using the current page operation's cancellation token.</summary>
    public Task RetryImportAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return CanRetryImport ? _retryImport!(cancellationToken) : Task.CompletedTask;
    }
}
