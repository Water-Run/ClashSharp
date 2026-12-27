using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ViewModel;

namespace ClashSharp.Service;

/// <summary>Chooses the update source before creating any HTTP client.</summary>
internal static class ApplicationUpdateCheckerFactory
{
    private static readonly Lazy<HttpClient> ReleaseClient = new(GitHubReleaseUpdateChecker.CreateHttpClient);

    internal static IApplicationUpdateChecker Create(string version) =>
        Distribution.AppDistribution.IsStore
            ? new StoreManagedUpdateChecker(version)
            : new GitHubReleaseUpdateChecker(ReleaseClient.Value, version);
}

/// <summary>Reports the servicing authority without claiming the installed package is up to date.</summary>
internal sealed class StoreManagedUpdateChecker(string version) : IApplicationUpdateChecker
{
    public string CurrentVersion => version;

    public Task<ApplicationUpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new ApplicationUpdateCheckResult(ApplicationUpdateAvailability.StoreManaged, null));
    }
}
