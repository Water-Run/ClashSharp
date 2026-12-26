using System;

namespace ClashSharp.Model;

/// <summary>Shared bounds for each explicit local profile selection, including the main file.</summary>
internal static class LocalProfileFiles
{
    internal const int MaximumCount = 64;

    internal static bool AcceptsExtension(string extension) =>
        extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".yml", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".txt", StringComparison.OrdinalIgnoreCase);
}
