using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ClashSharp.Service;

public sealed partial class CoreConfigurationService
{
    /// <summary>Shared singleton instance created once at type initialization.</summary>
    /// <value>A non-null <see cref="CoreConfigurationService"/> instance.</value>
    public static CoreConfigurationService Instance { get; } = CoreConfigurationServiceFactory.CreateDefault();
}

/// <summary>Creates core configuration services with production dependencies.</summary>
internal static class CoreConfigurationServiceFactory
{
    /// <summary>Creates the default service used by runtime and profile catalog flows.</summary>
    public static CoreConfigurationService CreateDefault()
    {
        return new CoreConfigurationService(
            Path.Combine(AppDataPathService.ResolveLocalDataDirectory(), "mihomo"),
            new CoreConfigurationSettingsAdapter(AppSettingsService.Instance),
            MihomoControllerCredentials.Instance,
            new CoreConfigurationProfileMetricsAdapter(),
            new CoreConfigurationValidator(),
            LocalizationService.Instance.GetString);
    }
}

internal sealed class CoreConfigurationSettingsAdapter(AppSettingsService settings) : ICoreConfigurationSettings
{
    public bool TransparentProxyEnabled => settings.TransparentProxyEnabled;

    public int MixedPort => settings.MixedPort;

    public string ActiveProfileId => settings.ActiveProfileId;
}

internal sealed class CoreConfigurationProfileMetricsAdapter : ICoreConfigurationProfileMetrics
{
    public int CountNodes(string configurationText)
    {
        return MihomoProfileParserService.Instance.ParseNodes(configurationText).Count;
    }

    public int CountRules(string configurationText)
    {
        return MihomoProfileParserService.Instance.ParseRules(configurationText).Count;
    }
}

internal sealed class CoreConfigurationValidator : ICoreConfigurationValidator
{
    private readonly string _binaryPath;
    private readonly string _geoDataDirectory;

    internal CoreConfigurationValidator()
        : this(MihomoCoreService.Instance.BinaryPath, Path.Combine(AppContext.BaseDirectory, "Binaries", "GeoData"))
    {
    }

    /// <summary>Uses fixed core and bundled asset roots without reading configuration during construction.</summary>
    internal CoreConfigurationValidator(string binaryPath, string geoDataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(binaryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(geoDataDirectory);
        _binaryPath = Path.GetFullPath(binaryPath);
        _geoDataDirectory = Path.GetFullPath(geoDataDirectory);
    }

    public Task ValidateRuntimeAsync(string workingDirectory, string configurationPath, CancellationToken cancellationToken) =>
        ValidateCoreAsync(workingDirectory, configurationPath, retainRuntimeAssets: true, cancellationToken);

    public Task ValidateAsync(string workingDirectory, string configurationPath, CancellationToken cancellationToken) =>
        ValidateCoreAsync(workingDirectory, configurationPath, retainRuntimeAssets: false, cancellationToken);

    private async Task ValidateCoreAsync(string workingDirectory, string configurationPath, bool retainRuntimeAssets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(configurationPath);

        if (!File.Exists(_binaryPath))
        {
            throw new InvalidOperationException("Bundled mihomo is unavailable for configuration validation.");
        }

        using CoreConfigurationGeoDataLease assets = await CoreConfigurationGeoDataLease.AcquireAsync(
            _geoDataDirectory, workingDirectory, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        ProcessStartInfo startInfo = new()
        {
            FileName = _binaryPath,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("-t");
        startInfo.ArgumentList.Add("-d");
        startInfo.ArgumentList.Add(workingDirectory);
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add(configurationPath);

        using Process process = new()
        {
            StartInfo = startInfo,
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("Unable to start bundled mihomo for configuration validation.");
        }

        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(TimeSpan.FromSeconds(15));

        // Native errors can echo whole subscription lines, including credentials. Drain the
        // two pipes concurrently without accumulating untrusted output in memory or logs.
        Task drains = Task.WhenAll(
            process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeoutSource.Token),
            process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeoutSource.Token));
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
            await drains.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException("Mihomo rejected the imported configuration.");
            }
            if (retainRuntimeAssets) { assets.RetainForRuntime(); }
        }
        catch (OperationCanceledException)
        {
            TryKillProcess(process);
            try { await drains.ConfigureAwait(false); }
            catch (Exception failure) when (failure is OperationCanceledException or IOException)
            {
                // Terminating the owned process cancels or closes its redirected pipes.
            }
            throw;
        }
    }

    private static void TryKillProcess(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            if (!process.WaitForExit(5000))
            {
                throw new InvalidOperationException("Native configuration validation did not terminate.");
            }
        }
        catch (Exception exception) when (IsExpectedProcessTerminationException(exception) && process.HasExited)
        {
        }
    }

    private static bool IsExpectedProcessTerminationException(Exception exception)
    {
        return exception is InvalidOperationException or Win32Exception or UnauthorizedAccessException;
    }
}
