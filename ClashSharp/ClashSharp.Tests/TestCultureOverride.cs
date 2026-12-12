using System.Globalization;
using System.Runtime.CompilerServices;

namespace ClashSharp.Tests;

/// <summary>Runs the suite under another formatting culture when <c>CLASHSHARP_TEST_CULTURE</c> names one.</summary>
/// <remarks>
/// Users format numbers and compare text under their own culture: Persian writes the decimal point as U+066B,
/// German as a comma, and Turkish lowercases "I" to a dotless "ı". Persisted and protocol text must not change
/// with it. Setting the variable, for example to <c>fa-IR</c> or <c>tr-TR</c>, exposes code that formats or
/// compares such text with the current culture. Only the formatting culture changes; the UI culture stays, so
/// resource lookups are unaffected. Without the variable nothing changes.
/// </remarks>
internal static class TestCultureOverride
{
    internal const string VariableName = "CLASHSHARP_TEST_CULTURE";

    [ModuleInitializer]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Usage",
        "CA2255:The 'ModuleInitializer' attribute should not be used in libraries",
        Justification = "The test assembly must switch culture before any test, and only when the variable asks for it.")]
    internal static void Apply()
    {
        string? name = Environment.GetEnvironmentVariable(VariableName);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        CultureInfo culture = CultureInfo.GetCultureInfo(name.Trim());
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentCulture = culture;
    }
}
