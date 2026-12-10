namespace ClashSharp.Tests.Architecture;

/// <summary>Reads every source file of a partial type so text contracts survive splitting it by responsibility.</summary>
internal static class PartialTypeSource
{
    /// <summary>Concatenates <c>Name.cs</c> and every <c>Name.*.cs</c> beside it, main file first, then by file name.</summary>
    /// <param name="applicationRoot">Root of the application project.</param>
    /// <param name="relativeStem">Path of the main file without its extension, using forward slashes.</param>
    /// <returns>The combined source text of the partial type.</returns>
    internal static string Read(string applicationRoot, string relativeStem)
    {
        return ReadFile(Path.Combine(applicationRoot, relativeStem.Replace('/', Path.DirectorySeparatorChar) + ".cs"));
    }

    /// <summary>Concatenates a type's main <c>Name.cs</c> file and every <c>Name.*.cs</c> partial beside it.</summary>
    /// <param name="mainPath">Full path of the type's main source file.</param>
    /// <returns>The combined source text of the partial type, main file first, then by file name.</returns>
    internal static string ReadFile(string mainPath)
    {
        Assert.True(File.Exists(mainPath), $"Missing application source: {mainPath}");
        string directory = Path.GetDirectoryName(mainPath)!;
        string name = Path.GetFileNameWithoutExtension(mainPath);
        IEnumerable<string> parts = Directory.EnumerateFiles(directory, name + ".*.cs")
            .Order(StringComparer.Ordinal);
        return string.Join(Environment.NewLine, new[] { mainPath }.Concat(parts).Select(File.ReadAllText));
    }
}
