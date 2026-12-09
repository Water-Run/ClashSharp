using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ClashSharp.MihomoService;

/// <summary>Identifies the process at the client end of a connected service pipe.</summary>
internal interface IMihomoServicePipeClientIdentity
{
    /// <summary>Reads the package family of the connected client process.</summary>
    /// <param name="pipe">A connected server pipe.</param>
    /// <returns>The client's package family name, or null when it runs without package identity or cannot be inspected.</returns>
    /// <exception cref="IOException">The client process identifier could not be read from the pipe.</exception>
    string? ReadPackageFamilyName(NamedPipeServerStream pipe);
}

/// <summary>Rejects a pipe client that is not a process of the installed Clash# package.</summary>
internal sealed class MihomoServicePipeClientRejectedException : UnauthorizedAccessException
{
    internal MihomoServicePipeClientRejectedException()
        : base("The pipe client is not a process of the installed Clash# package.")
    {
    }
}

/// <summary>Reads a pipe client's package family through the Windows process and AppModel APIs.</summary>
/// <remarks>
/// The client process is opened only with limited query rights. A process that exits or cannot be opened
/// yields no family, so the caller rejects it; the identity is never inferred from anything the client sends.
/// </remarks>
internal sealed class WindowsMihomoServicePipeClientIdentity : IMihomoServicePipeClientIdentity
{
    private const uint ProcessQueryLimitedInformation = 0x00001000;
    private const int ErrorSuccess = 0;
    private const int ErrorInsufficientBuffer = 122;
    private const int AppModelErrorNoPackage = 15700;

    internal static WindowsMihomoServicePipeClientIdentity Instance { get; } = new();

    private WindowsMihomoServicePipeClientIdentity()
    {
    }

    /// <inheritdoc />
    public string? ReadPackageFamilyName(NamedPipeServerStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (!GetNamedPipeClientProcessIdNative(pipe.SafePipeHandle, out uint processId) || processId == 0)
        {
            throw new IOException(
                "The service pipe client process could not be identified.",
                new Win32Exception(Marshal.GetLastWin32Error()));
        }

        using SafeProcessHandle process = OpenProcessNative(ProcessQueryLimitedInformation, false, processId);
        if (process.IsInvalid)
        {
            return null;
        }

        uint length = 0;
        int result = GetPackageFamilyNameNative(process, ref length, null);
        if (result == AppModelErrorNoPackage || result != ErrorInsufficientBuffer || length is 0 or > 256)
        {
            return null;
        }

        char[] buffer = new char[length];
        result = GetPackageFamilyNameNative(process, ref length, buffer);
        return result == ErrorSuccess && length > 0 ? new string(buffer, 0, (int)length - 1) : null;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetNamedPipeClientProcessId", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessIdNative(SafePipeHandle pipe, out uint clientProcessId);

    [DllImport("kernel32.dll", EntryPoint = "OpenProcess", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeProcessHandle OpenProcessNative(
        uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        uint processId);

    [DllImport("kernel32.dll", EntryPoint = "GetPackageFamilyName", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetPackageFamilyNameNative(
        SafeProcessHandle process,
        ref uint packageFamilyNameLength,
        [Out] char[]? packageFamilyName);
}
