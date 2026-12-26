using System.ComponentModel;
using System.Runtime.InteropServices;
using ClashSharp.ApplicationModel.Data;
using Microsoft.Win32.SafeHandles;

namespace ClashSharp.Infrastructure.Data;

internal static class ReparseSafeFile
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint CreateNew = 1;
    private const uint OpenExisting = 3;
    private const uint OpenAlways = 4;
    // SECURITY_ANONYMOUS is zero. Explicit SQOS prevents a named endpoint impersonating this caller.
    private const uint SecuritySqosPresent = 0x00100000;
    private const uint FileAttributeNormal = 0x00000080;
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileFlagRandomAccess = 0x10000000;
    private const uint FileFlagOverlapped = 0x40000000;
    private const uint FileFlagWriteThrough = 0x80000000;

    public static SafeFileHandle OpenRead(
        string path,
        FileShare share,
        bool asynchronous = false) =>
        Open(
            path,
            FileMode.Open,
            FileAccess.Read,
            share,
            FileOptions.RandomAccess
                | (asynchronous
                    ? FileOptions.Asynchronous
                    : FileOptions.None),
            requireExactPath: false);

    internal static SafeFileHandle OpenDirectoryReadLock(string path) => OpenCheckedDirectory(path, GenericRead);

    // The rename must open the parent to add its sibling entry. Allow that write,
    // while still denying replacement or removal of the pinned parent itself.
    internal static SafeFileHandle OpenRenameParent(string path) =>
        OpenCheckedDirectory(path, GenericRead, FileShare.ReadWrite);

    private static SafeFileHandle OpenCheckedDirectory(string path, uint access, FileShare share = FileShare.Read)
    {
        if (!OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("Pinned directory cleanup requires Windows."); }
        SafeFileHandle handle = CreateFile(path, access, (uint)share, 0, OpenExisting,
            FileFlagBackupSemantics | FileFlagOpenReparsePoint | SecuritySqosPresent, 0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new IOException("The data-generation directory could not be pinned.", new Win32Exception(error));
        }
        try
        {
            ValidateOpenedHandle(handle, path, requireExactPath: true);
            if ((File.GetAttributes(handle) & FileAttributes.Directory) == 0)
            {
                throw CreateUnsafePathException("Directory cleanup requires an ordinary directory handle.");
            }
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Identifies one directory object across restart and path reuse.</summary>
    internal static string GetDirectoryIdentity(SafeFileHandle directory)
    {
        if (!GetFileInformationByHandle(directory, out ByHandleFileInformation info))
        {
            throw new IOException("The directory identity could not be read.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{info.VolumeSerialNumber:X8}{info.FileIndexHigh:X8}{info.FileIndexLow:X8}{info.CreationTime.HighDateTime:X8}{info.CreationTime.LowDateTime:X8}");
    }

    /// <summary>Renames the exact confirmed directory to an unused sibling using the same handle that verified it.</summary>
    internal static bool TryRenameConfirmedDirectory(string source, string destination, string expectedIdentity)
    {
        const uint deleteAccess = 0x00010000;
        const int fileRenameInfo = 3;
        if (!Path.IsPathFullyQualified(source) || !Path.IsPathFullyQualified(destination)
            || !StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(source), Path.GetDirectoryName(destination)))
        {
            throw new ArgumentException("A data backup must be a sibling of the current directory.", nameof(destination));
        }
        using SafeFileHandle directory = OpenCheckedDirectory(source, GenericRead | deleteAccess);
        if (!StringComparer.Ordinal.Equals(GetDirectoryIdentity(directory), expectedIdentity)) { return false; }

        // FILE_RENAME_INFO has a zeroed flags union (never replace), an aligned NULL
        // root handle, a DWORD byte count and the full destination name in UTF-16.
        int lengthOffset = 2 * IntPtr.Size;
        int nameOffset = lengthOffset + sizeof(uint);
        int nameBytes = checked(destination.Length * sizeof(char));
        byte[] data = new byte[checked(nameOffset + nameBytes + sizeof(char))];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(lengthOffset), nameBytes);
        System.Text.Encoding.Unicode.GetBytes(destination, data.AsSpan(nameOffset));
        if (!SetFileInformationByHandle(directory, fileRenameInfo, data, (uint)data.Length))
        {
            throw new IOException("The confirmed data directory could not be moved aside.",
                new Win32Exception(Marshal.GetLastPInvokeError()));
        }
        return true;
    }

    /// <summary>Returns the path Windows resolved for an open handle, without the device prefix.</summary>
    /// <param name="handle">Open handle to a file or directory.</param>
    /// <returns>The normalized full path of the object the handle refers to.</returns>
    internal static string GetFinalPathOf(SafeFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return GetFinalPath(handle);
    }

    /// <summary>Opens a directory itself, never a link target, and keeps it from being renamed or deleted while open.</summary>
    /// <param name="path">Directory to pin.</param>
    /// <returns>A read-shared handle. The caller validates and disposes it.</returns>
    internal static SafeFileHandle OpenDirectoryPinned(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        SafeFileHandle handle = CreateFile(path, GenericRead, (uint)FileShare.Read, 0, OpenExisting,
            FileFlagBackupSemantics | FileFlagOpenReparsePoint | SecuritySqosPresent, 0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new IOException("The directory could not be pinned.", new Win32Exception(error));
        }

        return handle;
    }

    /// <summary>Expands short (8.3) components of an existing path without resolving links.</summary>
    /// <param name="path">Existing full path.</param>
    /// <returns>The path with every component in its long form, normalized like a final handle path.</returns>
    internal static string GetLongPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        char[] buffer = new char[512];
        while (true)
        {
            uint length = GetLongPathName(path, buffer, (uint)buffer.Length);
            if (length == 0)
            {
                throw new IOException("The long form of the path could not be read.",
                    new Win32Exception(Marshal.GetLastPInvokeError()));
            }

            if (length < buffer.Length)
            {
                return NormalizeWindowsDevicePath(new string(buffer, 0, checked((int)length)));
            }

            Array.Resize(ref buffer, checked((int)length + 1));
        }
    }

    /// <summary>Returns the number of hard links to the file an open handle refers to.</summary>
    /// <param name="handle">Open handle to a file.</param>
    /// <returns>The link count reported by the file system.</returns>
    internal static uint GetLinkCount(SafeFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!GetFileInformationByHandle(handle, out ByHandleFileInformation information))
        {
            throw new IOException("The file link count could not be read.",
                new Win32Exception(Marshal.GetLastPInvokeError()));
        }

        return information.NumberOfLinks;
    }

    public static SafeFileHandle OpenWriteLock(string path) =>
        Open(
            path,
            FileMode.Open,
            FileAccess.Write,
            FileShare.Read,
            FileOptions.RandomAccess,
            requireExactPath: true);

    public static SafeFileHandle CreateWrite(
        string path,
        bool asynchronous = false) =>
        Open(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            FileOptions.WriteThrough
                | (asynchronous
                    ? FileOptions.Asynchronous
                    : FileOptions.None),
            requireExactPath: true);

    public static SafeFileHandle OpenReadWrite(
        string path,
        FileShare share) =>
        Open(
            path,
            FileMode.Open,
            FileAccess.ReadWrite,
            share,
            FileOptions.WriteThrough | FileOptions.RandomAccess,
            requireExactPath: true);

    private static SafeFileHandle Open(
        string path,
        FileMode mode,
        FileAccess access,
        FileShare share,
        FileOptions options,
        bool requireExactPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!OperatingSystem.IsWindows())
        {
            SafeFileHandle portableHandle = File.OpenHandle(
                path,
                mode,
                access,
                share,
                options);
            ValidateOpenedHandle(portableHandle, path, requireExactPath);
            return portableHandle;
        }

        uint creationDisposition = mode switch
        {
            FileMode.CreateNew => CreateNew,
            FileMode.Open => OpenExisting,
            FileMode.OpenOrCreate => OpenAlways,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
        uint desiredAccess = access switch
        {
            FileAccess.Read => GenericRead,
            FileAccess.Write => GenericWrite,
            FileAccess.ReadWrite => GenericRead | GenericWrite,
            _ => throw new ArgumentOutOfRangeException(nameof(access), access, null),
        };
        uint flags = FileAttributeNormal | FileFlagOpenReparsePoint | SecuritySqosPresent;
        if ((options & FileOptions.RandomAccess) != 0)
        {
            flags |= FileFlagRandomAccess;
        }

        if ((options & FileOptions.Asynchronous) != 0)
        {
            flags |= FileFlagOverlapped;
        }

        if ((options & FileOptions.WriteThrough) != 0)
        {
            flags |= FileFlagWriteThrough;
        }

        SafeFileHandle handle = CreateFile(
            path,
            desiredAccess,
            (uint)share,
            0,
            creationDisposition,
            flags,
            0);
        if (handle.IsInvalid)
        {
            int nativeError = Marshal.GetLastPInvokeError();
            handle.Dispose();
            Win32Exception nativeException = new(nativeError);
            if (nativeError is 2 or 3)
            {
                throw new FileNotFoundException(
                    $"The data-generation file '{path}' disappeared while it was opened.",
                    path,
                    nativeException);
            }

            throw new IOException(
                $"The data-generation file '{path}' could not be opened safely.",
                nativeException);
        }

        try
        {
            ValidateOpenedHandle(handle, path, requireExactPath);
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public static bool IsTransientOpenFailure(Exception exception)
    {
        if (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }

        return exception is IOException
            && exception.InnerException is Win32Exception nativeException
            && nativeException.NativeErrorCode is 2 or 3 or 32 or 33;
    }

    private static void ValidateOpenedHandle(
        SafeFileHandle handle,
        string expectedPath,
        bool requireExactPath)
    {
        if ((File.GetAttributes(handle) & FileAttributes.ReparsePoint) != 0)
        {
            throw CreateUnsafePathException(
                $"Data-generation file '{expectedPath}' is a reparse point.");
        }

        if (!OperatingSystem.IsWindows() || !requireExactPath)
        {
            return;
        }

        string actualPath = GetFinalPath(handle);
        string normalizedExpected = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(expectedPath));
        if (!string.Equals(
                actualPath,
                normalizedExpected,
                StringComparison.OrdinalIgnoreCase))
        {
            throw CreateUnsafePathException(
                $"Data-generation file '{expectedPath}' resolved outside its expected path.");
        }
    }

    private static string GetFinalPath(SafeFileHandle handle)
    {
        char[] buffer = new char[512];
        while (true)
        {
            uint length = GetFinalPathNameByHandle(
                handle,
                buffer,
                (uint)buffer.Length,
                fileNameNormalized: 0);
            if (length == 0)
            {
                throw new IOException(
                    "The opened data-generation file path could not be resolved.",
                    new Win32Exception(Marshal.GetLastPInvokeError()));
            }

            if (length < buffer.Length)
            {
                return NormalizeWindowsDevicePath(
                    new string(buffer, startIndex: 0, checked((int)length)));
            }

            Array.Resize(ref buffer, checked((int)length + 1));
        }
    }

    private static string NormalizeWindowsDevicePath(string path)
    {
        const string deviceUncPrefix = @"\\?\UNC\";
        const string devicePrefix = @"\\?\";
        string normalized = path.StartsWith(
            deviceUncPrefix,
            StringComparison.OrdinalIgnoreCase)
            ? @"\\" + path[deviceUncPrefix.Length..]
            : path.StartsWith(
                devicePrefix,
                StringComparison.OrdinalIgnoreCase)
                ? path[devicePrefix.Length..]
                : path;
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(normalized));
    }

    private static DataGenerationStoreException CreateUnsafePathException(
        string message) =>
        new(DataGenerationStoreError.UnsafePath, message);

#pragma warning disable SYSLIB1054 // SafeFileHandle source generation would require project-wide unsafe blocks.
    [DllImport(
        "kernel32.dll",
        EntryPoint = "CreateFileW",
        SetLastError = true,
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        nint securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        nint templateFile);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "GetFinalPathNameByHandleW",
        SetLastError = true,
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetFinalPathNameByHandle(
        SafeFileHandle file,
        [Out] char[] filePath,
        uint filePathLength,
        uint fileNameNormalized);

    [DllImport(
        "kernel32.dll",
        EntryPoint = "GetLongPathNameW",
        SetLastError = true,
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetLongPathName(
        string shortPath,
        [Out] char[] longPath,
        uint longPathLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle file,
        out ByHandleFileInformation information);
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int informationClass, byte[] data, uint length);
#pragma warning restore SYSLIB1054

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        internal uint FileAttributes;
        internal FileTime CreationTime;
        internal FileTime LastAccessTime;
        internal FileTime LastWriteTime;
        internal uint VolumeSerialNumber;
        internal uint FileSizeHigh;
        internal uint FileSizeLow;
        internal uint NumberOfLinks;
        internal uint FileIndexHigh;
        internal uint FileIndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        internal uint LowDateTime;
        internal uint HighDateTime;
    }
}
