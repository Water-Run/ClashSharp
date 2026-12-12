using System.Globalization;

namespace ClashSharp.Tests;

/// <summary>Pins the formatting culture for one test whose expectations are written for a specific regional format.</summary>
/// <remarks>
/// Display text follows the user's regional format by design, so a test that spells out "3.0 B" holds only
/// under a culture that writes a period. Pinning keeps such tests meaningful when the suite runs under
/// <see cref="TestCultureOverride"/>. The culture flows with the test's asynchronous continuations.
/// </remarks>
internal sealed class TestCultureScope : IDisposable
{
    private readonly CultureInfo _previous;

    private TestCultureScope(CultureInfo culture)
    {
        _previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
    }

    /// <summary>Pins the US English formatting culture until disposed.</summary>
    internal static TestCultureScope UsEnglish() => new(CultureInfo.GetCultureInfo("en-US"));

    public void Dispose() => CultureInfo.CurrentCulture = _previous;
}
