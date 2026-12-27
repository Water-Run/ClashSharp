using System.Text.RegularExpressions;

namespace ClashSharp.Tests.Architecture;

/// <summary>
/// Keeps raw exception text, including provider addresses and local paths, out of presentation and diagnostic logs.
/// </summary>
public sealed partial class PresentationExceptionTextArchitectureTests
{
    /// <summary>Presentation source folders scanned in addition to the main window code.</summary>
    private static readonly string[] PresentationFolders = ["View", "ViewModel", "Components", "Presentation"];

    /// <summary>Verify scanner coverage independently from the number of forbidden reads.</summary>
    [Fact]
    public void PresentationCode_DoesNotReadRawExceptionTextEvenForLogs()
    {
        string root = Path.Combine(FindRepositoryRoot(), "ClashSharp", "ClashSharp");
        List<string> sources = [.. Directory.EnumerateFiles(root, "MainWindow*.cs", SearchOption.TopDirectoryOnly)];
        Assert.NotEmpty(sources);
        foreach (string folder in PresentationFolders)
        {
            string[] files = Directory.GetFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories);
            Assert.NotEmpty(files);
            sources.AddRange(files);
        }
        Assert.True(sources.Count >= 200, $"Only {sources.Count} presentation files were scanned.");
        List<string> violations = [];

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

                    violations.Add($"{Path.GetRelativePath(root, file)}:{index + 1}: {line.Trim()}");
                }
            }
        }

        Assert.Empty(violations);
    }

    /// <summary>Verifies the scan recognizes reads, interpolation and string forms, but not InfoBar message writes.</summary>
    [Theory]
    [InlineData("Status = exception.Message;", true)]
    [InlineData("Text = $\"Failed: {failure.Message}\";", true)]
    [InlineData("Detail = ex.ToString();", true)]
    [InlineData("log.Append(level, source, userText, exception.Message);", true)]
    [InlineData("ApplyUnavailableStatus(failure?.Message);", true)]
    [InlineData("log.Append(level, source, userText, exception.GetType().Name);", false)]
    [InlineData("error.Message = _getString(key);", false)]
    [InlineData("string text = record.Message;", false)]
    public void ExceptionTextScan_RecognizesExceptionReadsOnly(string line, bool isRead)
    {
        bool matched = ExceptionTextRead().Matches(line).Any(match => !match.Groups["write"].Success);

        Assert.Equal(isRead, matched);
    }

    [GeneratedRegex(@"\b(?:exception|ex|failure|error|inner|cause)\??\.(?:Message|ToString\(\))(?<write>\s*=(?!=))?")]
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
