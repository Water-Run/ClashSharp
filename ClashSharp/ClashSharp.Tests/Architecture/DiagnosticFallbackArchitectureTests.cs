namespace ClashSharp.Tests.Architecture;

/// <summary>Keeps diagnostics that have their own fallback on the log append that reports storage failures.</summary>
/// <remarks>
/// Ordinary log appends drop an entry when log storage fails, so that logging never breaks its caller. The
/// startup diagnostic sink writes its text file only when the append throws, so it must use the strict append;
/// with the ordinary one a damaged log database would silently lose startup and crash records.
/// </remarks>
public sealed class DiagnosticFallbackArchitectureTests
{
    private static readonly string ApplicationRoot = Path.Combine(FindRepositoryRoot(), "ClashSharp", "ClashSharp");

    [Fact]
    public void StartupDiagnosticSink_UsesTheAppendThatReportsStorageFailures()
    {
        string sink = PartialTypeSource.Read(ApplicationRoot, "AppHost/Startup/PersistentStartupDiagnosticSink");

        Assert.Contains("RuntimeDataServices.Logs.AppendLogOrThrow(", sink, StringComparison.Ordinal);
        Assert.DoesNotContain("RuntimeDataServices.Logs.AppendLog(", sink, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AppHost/Data/GenerationLogStorage")]
    [InlineData("Service/RuntimeDataServices")]
    [InlineData("Service/LogStorageService")]
    public void EveryProductionLogStore_ImplementsTheStrictAppend(string relativeStem)
    {
        string source = PartialTypeSource.Read(ApplicationRoot, relativeStem);

        Assert.Contains("public void AppendLogOrThrow(", source, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ClashSharp", "ClashSharp.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Repository root was not found.");
    }
}
