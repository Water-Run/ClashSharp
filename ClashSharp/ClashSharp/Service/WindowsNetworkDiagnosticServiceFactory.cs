using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.Model;
using ClashSharp.Settings;
using Microsoft.Win32;

namespace ClashSharp.Service;

public sealed partial class WindowsNetworkDiagnosticService
{
    /// <summary>Shared singleton instance created once at type initialization.</summary>
    /// <value>A non-null <see cref="WindowsNetworkDiagnosticService"/> instance.</value>
    public static WindowsNetworkDiagnosticService Instance { get; } = WindowsNetworkDiagnosticServiceFactory.CreateDefault();
}

/// <summary>Creates Windows network diagnostic service instances with production dependencies.</summary>
internal static class WindowsNetworkDiagnosticServiceFactory
{
    /// <summary>Creates the default Windows network diagnostic service.</summary>
    /// <returns>A service wired to persistent settings, user environment variables, process execution, and localization resources.</returns>
    public static WindowsNetworkDiagnosticService CreateDefault(INetworkStateObserver? network = null, MutationAdmissionBarrier? admission = null)
    {
        return new WindowsNetworkDiagnosticService(
            new WindowsDiagnosticSettingsAdapter(network),
            new WindowsDiagnosticEnvironmentAdapter(),
            new WindowsDiagnosticProcessRunner(),
            new WindowsDiagnosticMutationJournalFileStore(
                Path.Combine(AppDataPathService.ResolveLocalDataDirectory(), InstallationSetupProtocol.NetworkJournalFileName)),
            LocalizationService.Instance.GetString, admission,
            // Windows uninstalls the Store package without invoking our rollback coordinator.
            allowPersistentRepairs: !Distribution.AppDistribution.IsStore);
    }
}

internal sealed class WindowsDiagnosticSettingsAdapter(INetworkStateObserver? network) : IWindowsDiagnosticSettings
{
    public bool IsPackageRegistered(string packageFamilyName)
    {
        try
        {
            return new Windows.Management.Deployment.PackageManager()
                .FindPackagesForUser(string.Empty, packageFamilyName).Any();
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            throw new InvalidOperationException("The current user's package registration could not be verified.", failure);
        }
    }

    public async Task<NetworkStateSnapshot> ReadNetworkAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { if (network is not null) { return await network.ObserveAsync(cancellationToken).ConfigureAwait(false); } }
        catch (Exception failure) when ((failure is InvalidOperationException or IOException or UnauthorizedAccessException
            or System.Net.Http.HttpRequestException or TimeoutException)
            && !ExceptionGraphClassifier.IsProcessFatal(failure)
            && !ExceptionGraphClassifier.IsCallerCancellation(failure, cancellationToken))
        { }
        return new(ClashSharpMode.Faulted, false, false, false, 0, "unknown", IsKnown: false);
    }

    public bool IsDefaultWslVersionOne
    {
        get
        {
            try
            {
                using RegistryKey? distributions = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
                if (distributions?.GetValue("DefaultDistribution") is not string name || !Guid.TryParse(name, out Guid identity)) { return false; }
                using RegistryKey? distro = distributions.OpenSubKey(identity.ToString("B"));
                return distro?.GetValue("Version") is int version && version == 1;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
        }
    }
}

internal sealed class WindowsDiagnosticEnvironmentAdapter : IWindowsDiagnosticEnvironment
{
    public WindowsDiagnosticEnvironmentValue GetUserEnvironmentVariable(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey("Environment");
        object? raw = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw is null) { return default; }
        if (raw is not string text) { throw new InvalidDataException("Expected a string environment value."); }
        return key!.GetValueKind(name) switch
        {
            RegistryValueKind.String => new(text),
            RegistryValueKind.ExpandString => new(text, Expandable: true),
            _ => throw new InvalidDataException("Unexpected environment value type."),
        };
    }

    public void SetUserEnvironmentVariable(string name, WindowsDiagnosticEnvironmentValue value)
    {
        if (!value.Expandable)
        {
            Environment.SetEnvironmentVariable(name, value.Text, EnvironmentVariableTarget.User);
            return;
        }

        // Environment.SetEnvironmentVariable always writes REG_SZ. Restore the literal
        // REG_EXPAND_SZ template and send the same settings notification to the shell.
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Environment"))
        {
            key.SetValue(name, value.Text ?? throw new InvalidDataException("Missing environment template."),
                RegistryValueKind.ExpandString);
        }
        _ = SendMessageTimeoutW(0xffff, 0x001A, 0, "Environment", 0x0002, 1000, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nuint parameter,
        string section, uint flags, uint timeout, out nuint result);
}

internal sealed class WindowsDiagnosticProcessRunner : IWindowsDiagnosticProcessRunner
{
    public async Task<WindowsDiagnosticProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        ProcessStartInfo startInfo = new()
        {
            FileName = fileName is "wsl.exe" or "CheckNetIsolation.exe"
                ? Path.Combine(Environment.SystemDirectory, fileName)
                : throw new ArgumentOutOfRangeException(nameof(fileName)),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = new()
        {
            StartInfo = startInfo,
        };

        try
        {
            if (!process.Start())
            {
                return new WindowsDiagnosticProcessResult(-1, string.Empty, "Process could not be started.");
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new WindowsDiagnosticProcessResult(-1, string.Empty, exception.Message);
        }

        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync(timeoutSource.Token);
            Task<string> errorTask = process.StandardError.ReadToEndAsync(timeoutSource.Token);
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);

            return new WindowsDiagnosticProcessResult(
                process.ExitCode,
                await outputTask.ConfigureAwait(false),
                await errorTask.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            TryKillProcess(process);
            throw;
        }
    }

    /// <summary>Attempts to terminate <paramref name="process"/> after timeout or cancellation.</summary>
    /// <param name="process">Process to terminate. Must not be null.</param>
    private static void TryKillProcess(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (IsExpectedProcessTerminationException(exception))
        {
        }
    }

    private static bool IsExpectedProcessTerminationException(Exception exception)
    {
        return exception is InvalidOperationException or Win32Exception or UnauthorizedAccessException;
    }
}
