extern alias ClashSharpUi;

using SessionEndProxyRestoration = ClashSharpUi::ClashSharp.Service.SessionEndProxyRestoration;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies the proxy restore that runs while Windows ends the session.</summary>
/// <remarks>
/// It runs in the window procedure, so it must never throw, and it must restore unless the user chose to keep
/// the proxy on exit: after the session ends, the App-owned core is gone and launch at sign-in is off by default.
/// </remarks>
public sealed class SessionEndProxyRestorationTests
{
    [Fact]
    public void RestoresWhenThePreferenceAsksForIt()
    {
        int restores = 0;

        bool restored = SessionEndProxyRestoration.Run(() => true, () => restores++, _ => Assert.Fail("No failure expected."));

        Assert.True(restored);
        Assert.Equal(1, restores);
    }

    [Fact]
    public void KeepsTheProxyWhenTheUserChoseToKeepItOnExit()
    {
        bool restored = SessionEndProxyRestoration.Run(() => false, () => Assert.Fail("Must not restore."), _ => Assert.Fail("No failure expected."));

        Assert.False(restored);
    }

    [Fact]
    public void RestoresWhenThePreferenceCannotBeRead()
    {
        int restores = 0;

        bool restored = SessionEndProxyRestoration.Run(
            () => throw new ObjectDisposedException("settings"), () => restores++, _ => Assert.Fail("No failure expected."));

        Assert.True(restored);
        Assert.Equal(1, restores);
    }

    [Fact]
    public void ReportsAFailedRestoreAndNeverThrows_EvenWhenReportingFails()
    {
        List<Exception> reported = [];

        bool restored = SessionEndProxyRestoration.Run(
            () => true, () => throw new UnauthorizedAccessException("registry"), reported.Add);
        bool restoredWithFailingReport = SessionEndProxyRestoration.Run(
            () => true, () => throw new IOException("registry"), _ => throw new InvalidOperationException("log"));

        Assert.False(restored);
        Assert.False(restoredWithFailingReport);
        Assert.IsType<UnauthorizedAccessException>(Assert.Single(reported));
    }
}
