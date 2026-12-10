using System.Text.RegularExpressions;

namespace ClashSharp.Tests.Architecture;

/// <summary>
/// Guards the coding-style rule that presentation code receives application services by constructor
/// injection instead of reaching for static <c>.Instance</c> accessors.
/// </summary>
public sealed partial class PresentationServiceLocatorArchitectureTests
{
    /// <summary>Presentation source folders scanned in addition to the main window code.</summary>
    private static readonly string[] PresentationFolders = ["View", "ViewModel", "Components", "Presentation"];

    /// <summary>
    /// Verifies every static <c>.Instance</c> reference in presentation code names a stateless null object used as a
    /// constructor default (Unavailable…, No…, Empty…, AlwaysAvailable…), never a shared application service.
    /// </summary>
    [Fact]
    public void PresentationCode_UsesStaticInstancesOnlyForNullObjectDefaults()
    {
        string root = Path.Combine(FindRepositoryRoot(), "ClashSharp", "ClashSharp");
        IEnumerable<string> sources = PresentationFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(root, "MainWindow*.cs", SearchOption.TopDirectoryOnly));
        List<string> violations = [];
        int nullObjects = 0;

        foreach (string file in sources)
        {
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                foreach (Match access in StaticInstanceAccess().Matches(lines[index]))
                {
                    if (NullObjectType().IsMatch(access.Groups["type"].Value))
                    {
                        nullObjects++;
                        continue;
                    }

                    violations.Add($"{Path.GetRelativePath(root, file)}:{index + 1}: {access.Value}");
                }
            }
        }

        Assert.True(nullObjects >= 1, "No null-object defaults were found; the scan may have stopped matching.");
        Assert.Empty(violations);
    }

    /// <summary>Verifies the scan separates null-object defaults from service-locator access.</summary>
    [Theory]
    [InlineData("_runtime = runtime ?? UnavailableMasterControlRuntime.Instance;", false)]
    [InlineData("string text = LocalizationService.Instance.GetString(key);", true)]
    [InlineData("var settings = AppSettingsService.Instance;", true)]
    [InlineData("BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;", true)]
    public void StaticInstanceScan_FlagsServiceLocatorsOnly(string line, bool flagged)
    {
        bool violation = StaticInstanceAccess().Matches(line).Any(match => !NullObjectType().IsMatch(match.Groups["type"].Value));

        Assert.Equal(flagged, violation);
    }

    [GeneratedRegex(@"\b(?<type>[A-Z][A-Za-z0-9_]*)\.Instance\b")]
    private static partial Regex StaticInstanceAccess();

    [GeneratedRegex(@"^(?:Unavailable|No|Empty|AlwaysAvailable)[A-Z][A-Za-z0-9_]*$")]
    private static partial Regex NullObjectType();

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
