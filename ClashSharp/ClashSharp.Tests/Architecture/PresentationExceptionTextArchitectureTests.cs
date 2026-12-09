using System.Text.RegularExpressions;

namespace ClashSharp.Tests.Architecture;

/// <summary>
/// Guards the presentation contract that raw exception text reaches only diagnostic logs, never
/// visible UI text, notifications or bound properties (audit item P2-I18N-04).
/// </summary>
public sealed partial class PresentationExceptionTextArchitectureTests
{
    /// <summary>Presentation source folders scanned in addition to the main window code.</summary>
    private static readonly string[] PresentationFolders = ["View", "ViewModel", "Components", "Presentation"];

    /// <summary>
    /// Private helpers that receive raw exception text as a log-only detail. Each was reviewed to pass
    /// that argument solely to the persistent log while publishing a localized status instead.
    /// </summary>
    private static readonly string[] LogOnlyDetailCalls =
    [
        "ApplyReadFailureAsync(",
        "ApplyUnavailableStatus(",
    ];

    /// <summary>
    /// Verifies every read of an exception's message or string form in presentation code is a log
    /// detail argument. Writes to an InfoBar's own Message property are not exception reads.
    /// </summary>
    [Fact]
    public void ExceptionText_InPresentationCode_IsOnlyALogDetail()
    {
        string root = Path.Combine(FindRepositoryRoot(), "ClashSharp", "ClashSharp");
        IEnumerable<string> sources = PresentationFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(root, "MainWindow*.cs", SearchOption.TopDirectoryOnly));
        List<string> violations = [];
        int inspected = 0;

        foreach (string file in sources)
        {
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index];
                foreach (Match read in ExceptionTextRead().Matches(line))
                {
                    if (read.Groups["write"].Success)
                    {
                        continue;
                    }

                    inspected++;
                    bool logged = line.Contains(".Append(", StringComparison.Ordinal)
                        || line.Contains("AppendLog(", StringComparison.Ordinal)
                        || LogOnlyDetailCalls.Any(call => line.Contains(call, StringComparison.Ordinal));
                    if (!logged)
                    {
                        violations.Add($"{Path.GetRelativePath(root, file)}:{index + 1}: {line.Trim()}");
                    }
                }
            }
        }

        Assert.True(inspected >= 10, $"Only {inspected} exception text reads were found; the scan may have stopped matching.");
        Assert.Empty(violations);
    }

    /// <summary>Verifies the scan recognizes reads, interpolation and string forms, but not InfoBar message writes.</summary>
    [Theory]
    [InlineData("Status = exception.Message;", true)]
    [InlineData("Text = $\"Failed: {failure.Message}\";", true)]
    [InlineData("Detail = ex.ToString();", true)]
    [InlineData("error.Message = _getString(key);", false)]
    [InlineData("string text = record.Message;", false)]
    public void ExceptionTextScan_RecognizesExceptionReadsOnly(string line, bool isRead)
    {
        bool matched = ExceptionTextRead().Matches(line).Any(match => !match.Groups["write"].Success);

        Assert.Equal(isRead, matched);
    }

    [GeneratedRegex(@"\b(?:exception|ex|failure|error|inner|cause)\.(?:Message|ToString\(\))(?<write>\s*=(?!=))?")]
    private static partial Regex ExceptionTextRead();

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ClashSharp", "ClashSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the ClashSharp repository root.");
    }
}
