using System.Globalization;
using System.Text.RegularExpressions;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Presentation;

/// <summary>
/// Guards the maintainer's decision (2026-12-09, audit item P2-I18N-02) that numbers, data units and dates
/// follow the Windows regional format, as Windows itself does, while the interface language only selects text.
/// </summary>
public sealed partial class RegionalFormatPolicyTests
{
    /// <summary>Verifies switching to every interface language leaves the process formatting cultures untouched.</summary>
    [Fact]
    public void SwitchingTheInterfaceLanguage_DoesNotChangeTheFormattingCulture()
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        CultureInfo uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            LocalizationService localization = new();
            foreach (AppLanguage language in Enum.GetValues<AppLanguage>())
            {
                localization.CurrentLanguage = language;

                Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);
                Assert.Equal("de-DE", CultureInfo.CurrentUICulture.Name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    /// <summary>Verifies the shared formatter renders values in the Windows regional format, not the interface language.</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    [InlineData("fa-IR")]
    public void DisplayFormatter_FollowsTheRegionalFormat(string region)
    {
        CultureInfo regional = CultureInfo.GetCultureInfo(region);
        DateTimeOffset moment = new(2030, 1, 15, 12, 0, 0, TimeSpan.Zero);
        string decimalFragment = "1" + regional.NumberFormat.NumberDecimalSeparator + "5";
        string yearFragment = regional.DateTimeFormat.Calendar.GetYear(moment.LocalDateTime).ToString(regional);
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = regional;
            DisplayFormatter formatter = new();
            LocalizationService localization = new() { CurrentLanguage = AppLanguage.SimplifiedChinese };
            string bytes = formatter.Bytes(1536);
            string timestamp = formatter.Timestamp(moment);

            localization.CurrentLanguage = AppLanguage.Russian;

            Assert.Contains(decimalFragment, bytes, StringComparison.Ordinal);
            Assert.Contains(yearFragment, timestamp, StringComparison.Ordinal);
            Assert.Equal(bytes, new DisplayFormatter().Bytes(1536));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Verifies no production source assigns process or thread formatting cultures.</summary>
    [Fact]
    public void ProductionSources_NeverAssignFormattingCultures()
    {
        string root = FindRepositoryRoot();
        string[] projects = ["ClashSharp", "ClashSharp.Application", "ClashSharp.Core", "ClashSharp.Infrastructure", "ClashSharp.Infrastructure.Mcp"];
        List<string> violations = [];
        foreach (string project in projects)
        {
            string directory = Path.Combine(root, "ClashSharp", project);
            foreach (string file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj")))
            {
                string[] lines = File.ReadAllLines(file);
                for (int index = 0; index < lines.Length; index++)
                {
                    if (CultureAssignment().IsMatch(lines[index]))
                    {
                        violations.Add($"{Path.GetRelativePath(root, file)}:{index + 1}");
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    [GeneratedRegex(@"\b(?:CurrentCulture|CurrentUICulture|DefaultThreadCurrentCulture|DefaultThreadCurrentUICulture)\s*=(?!=)")]
    private static partial Regex CultureAssignment();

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
