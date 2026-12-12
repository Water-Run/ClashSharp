namespace ClashSharp.Tests.Architecture;

/// <summary>Keeps periodic page work from running while the window sits hidden in the tray.</summary>
/// <remarks>
/// Closing the main window to the tray hides it and keeps the current page loaded. The master page refresh
/// aggregates the log database every few seconds, and that database grows for as long as sampling runs, so an
/// unguarded refresh turns into a steadily growing background cost on a tray app that runs for weeks.
/// </remarks>
public sealed class IdleWorkArchitectureTests
{
    private static readonly string ApplicationRoot = Path.Combine(FindRepositoryRoot(), "ClashSharp", "ClashSharp");

    [Fact]
    public void MasterPageRefresh_WaitsWhileTheHostWindowIsHiddenOrMinimized()
    {
        string page = PartialTypeSource.Read(ApplicationRoot, "View/MasterControl.xaml");

        Assert.Contains("if (_hostWindowShowsPage)", page, StringComparison.Ordinal);
        Assert.Contains("_hostWindowShowsPage = ShowsPage(sender);", page, StringComparison.Ordinal);
        Assert.Contains(
            "window.IsVisible && window.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized }",
            page,
            StringComparison.Ordinal);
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
