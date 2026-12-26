using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Startup;
using ClashSharp.Service;
using ClashSharp.Infrastructure.Data;

namespace ClashSharp.Hosting.Startup;

/// <summary>Lets the user keep unreadable application data aside and start again with a fresh data generation.</summary>
/// <remarks>
/// A published repository that cannot be read stops startup with <c>data-generation.recovery_required</c>, because
/// silently replacing user data with defaults would lose it. Before this there was no way out but editing files by
/// hand or uninstalling, which deletes everything. The user can now ask, from the failed-startup window, for the
/// whole <c>Data\v1</c> tree to be renamed, untouched, to a dated sibling. The rename happens at the next start,
/// before any startup step opens that tree, and the first-run bootstrap then creates a new generation. Nothing is
/// deleted, so the kept tree can still be inspected or copied back.
/// </remarks>
internal static class DataGenerationSetAside
{
    internal const string RecoveryRequiredDiagnosticCode = "data-generation.recovery_required";
    internal const string RequestFileName = "DataGenerationSetAsideRequest.json";
    internal const string SetAsidePrefix = "v1-set-aside-";
    private const int MoveAttempts = 5;
    private static readonly TimeSpan MoveRetryDelay = TimeSpan.FromMilliseconds(200);

    private static string RequestContent(string identity) => $"{{\"schema\":2,\"directory\":\"{identity}\"}}";

    internal static string? Observe(string localDataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localDataRoot);
        string source = Path.Combine(localDataRoot, "Data", "v1");
        if (!Directory.Exists(source)) { return null; }
        using var directory = ReparseSafeFile.OpenDirectoryReadLock(source);
        return ReparseSafeFile.GetDirectoryIdentity(directory);
    }

    /// <summary>Records only the directory whose identity was captured before confirmation.</summary>
    internal static void Request(string localDataRoot, string? expectedIdentity)
    {
        string? current = Observe(localDataRoot);
        if (current != expectedIdentity) { throw new IOException("The data directory changed during confirmation."); }
        if (current is null) { return; }
        DurableAtomicFile.WriteText(Path.Combine(localDataRoot, RequestFileName), RequestContent(current));
    }

    internal static void Request(string localDataRoot) => Request(localDataRoot, Observe(localDataRoot));

    /// <summary>Renames the data tree aside when the user asked for it, and removes the request either way.</summary>
    /// <param name="localDataRoot">Application data root that holds <c>Data\v1</c>.</param>
    /// <param name="now">Time used to name the kept tree.</param>
    /// <param name="cancellationToken">Cancels the wait between attempts to move a briefly held tree.</param>
    /// <returns>The path the tree was moved to, or null when nothing was requested or there was nothing to move.</returns>
    /// <exception cref="IOException">The tree could not be moved; it is left where it was.</exception>
    internal static async Task<string?> ApplyAsync(string localDataRoot, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localDataRoot);
        string request = Path.Combine(localDataRoot, RequestFileName);
        cancellationToken.ThrowIfCancellationRequested();
        string? content;
        try { content = DurableAtomicFile.ReadRecoveryText(request, maximumBytes: 128); }
        catch (InvalidDataException)
        {
            // An unreadable or redirected record is never evidence of user consent.
            return null;
        }
        if (content is null) { return null; }

        // A request is acted on once: a tree that cannot be moved must not make every later start retry it.
        File.Delete(request);
        string source = Path.Combine(localDataRoot, "Data", "v1");
        DirectoryInfo tree = new(source);
        if (!tree.Exists)
        {
            return null;
        }

        if ((tree.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("The application data tree is a reparse point and is not moved.");
        }

        using var parent = ReparseSafeFile.OpenRenameParent(tree.Parent!.FullName);
        string identity;
        using (var current = ReparseSafeFile.OpenDirectoryReadLock(source))
        {
            identity = ReparseSafeFile.GetDirectoryIdentity(current);
        }
        if (!StringComparer.Ordinal.Equals(content, RequestContent(identity) + "\n")) { return null; }

        string target = Path.Combine(
            localDataRoot,
            "Data",
            SetAsidePrefix + now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
        if (Directory.Exists(target) || File.Exists(target))
        {
            target += "-" + Guid.NewGuid().ToString("N")[..8];
        }

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ReparseSafeFile.TryRenameConfirmedDirectory(source, target, identity) ? target : null;
            }
            catch (IOException) when (attempt < MoveAttempts)
            {
                // A scanner or an Explorer window can hold the tree briefly.
                await Task.Delay(MoveRetryDelay, cancellationToken).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException exception)
            {
                throw new IOException("The application data tree could not be moved aside.", exception);
            }
        }
    }
}

/// <summary>Acts on a pending set-aside request before any step opens the data tree.</summary>
internal sealed class DataGenerationSetAsideStartupStep : IStartupStep
{
    internal const string FailedDiagnosticCode = "data-generation.set_aside_failed";

    public string Name => "data-generation-set-aside";

    public int Order => 130;

    public async Task<StartupStepResult> ExecuteAsync(
        AppLaunchRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            _ = await DataGenerationSetAside
                .ApplyAsync(AppDataPathService.ResolveLocalDataDirectory(), DateTimeOffset.Now, cancellationToken)
                .ConfigureAwait(false);
            return StartupStepResult.Succeeded();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return StartupStepResult.Fatal(FailedDiagnosticCode);
        }
    }
}
