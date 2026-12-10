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
        string mainPath = Path.Combine(applicationRoot, relativeStem.Replace('/', Path.DirectorySeparatorChar) + ".cs");
        Assert.True(File.Exists(mainPath), $"Missing application source: {relativeStem}.cs");
        string directory = Path.GetDirectoryName(mainPath)!;
        string name = Path.GetFileNameWithoutExtension(mainPath);
        IEnumerable<string> parts = Directory.EnumerateFiles(directory, name + ".*.cs")
            .Order(StringComparer.Ordinal);
        return string.Join(Environment.NewLine, new[] { mainPath }.Concat(parts).Select(File.ReadAllText));
    }
}
