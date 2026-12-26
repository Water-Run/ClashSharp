using ClashSharp.Infrastructure.Data;
using Microsoft.Win32.SafeHandles;

namespace ClashSharp.MihomoService;

/// <summary>Resolves configuration and provider inputs from the same opaque data-generation identity.</summary>
internal static class MihomoServiceSourcePaths
{
    internal static string ResolveConfiguration(string installedConfigurationPath, Guid? dataGenerationId)
    {
        if (dataGenerationId == Guid.Empty) { throw new InvalidDataException("An empty data generation cannot own service inputs."); }
        string source = installedConfigurationPath;
        if (dataGenerationId is Guid identity)
        {
            string? mihomoDirectory = Path.GetDirectoryName(installedConfigurationPath);
            if (!string.Equals(Path.GetFileName(installedConfigurationPath), "config.yaml", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetFileName(mihomoDirectory), "mihomo", StringComparison.OrdinalIgnoreCase)
                || Path.GetDirectoryName(mihomoDirectory) is not string applicationRoot)
            {
                throw new InvalidDataException("The installed service configuration has no canonical application data root.");
            }
            source = Path.Combine(applicationRoot, "Data", "v1", "generations", identity.ToString("N"), "mihomo", "config.yaml");
        }
        // Never query a descendant by name until every ancestor is pinned. The reader reopens
        // through the same checks because a path returned here is not itself proof of identity.
        using IDisposable pins = PinDirectory(Path.GetDirectoryName(source)!);
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("A service configuration source is a reparse point.");
        }
        return source;
    }

    /// <summary>Holds the path from the local volume down, checking each hop before opening the next one.</summary>
    internal static IDisposable PinDirectory(string directory)
    {
        string fullPath = Path.GetFullPath(directory);
        string root = Path.GetPathRoot(fullPath)!;
        if (root.Length != 3 || !Path.IsPathFullyQualified(directory) || root[1] != ':'
            || new DriveInfo(root).DriveType != DriveType.Fixed)
        {
            throw new InvalidDataException("A service input must reside on a local fixed volume.");
        }

        DirectoryPins pins = new();
        try
        {
            string current = root;
            foreach (string component in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, component);
                SafeFileHandle handle = ReparseSafeFile.OpenDirectoryPinned(current);
                pins.Add(handle);
                if ((File.GetAttributes(handle) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory
                    || !MatchesPath(handle, current))
                {
                    throw new InvalidDataException("A service input must have an ordinary directory chain.");
                }
            }
            return pins;
        }
        catch
        {
            pins.Dispose();
            throw;
        }
    }

    /// <summary>Returns the checked file itself, opened without write/delete sharing or reparse traversal.</summary>
    internal static SafeFileHandle OpenSourceFile(string path, long maximumBytes)
    {
        using IDisposable pins = PinDirectory(Path.GetDirectoryName(path)!);
        SafeFileHandle file = ReparseSafeFile.OpenRead(path, FileShare.Read, asynchronous: true);
        try
        {
            if ((File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0
                || !MatchesPath(file, path) || ReparseSafeFile.GetLinkCount(file) != 1)
            {
                throw new InvalidDataException("A service input must be a single ordinary file at its expected path.");
            }

            long length = RandomAccess.GetLength(file);
            if (length < 1 || length > maximumBytes)
            {
                throw new MihomoServiceConfigurationTrustException("A service input has an invalid length.");
            }
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static bool MatchesPath(SafeFileHandle handle, string path) =>
        string.Equals(ReparseSafeFile.GetFinalPathOf(handle), ReparseSafeFile.GetLongPath(path), StringComparison.OrdinalIgnoreCase);

    private sealed class DirectoryPins : IDisposable
    {
        private readonly Stack<SafeFileHandle> _handles = new();

        internal void Add(SafeFileHandle handle) => _handles.Push(handle);

        public void Dispose()
        {
            while (_handles.TryPop(out SafeFileHandle? handle)) { handle.Dispose(); }
        }
    }
}
