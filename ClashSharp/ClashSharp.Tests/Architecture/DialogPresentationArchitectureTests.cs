using System.Xml.Linq;

namespace ClashSharp.Tests.Architecture;

/// <summary>Guards the one-modal-surface-per-window presentation contract.</summary>
public sealed class DialogPresentationArchitectureTests
{
    [Fact]
    public void StartupGuide_DeclaresItsConverterInThePopupResourceScope()
    {
        XDocument dialog = XDocument.Load(Path.Combine(ApplicationRoot, "Components", "StartupGuideDialog.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement resources = Assert.Single(dialog.Root!.Elements(), element => element.Name.LocalName == "ContentDialog.Resources");
        XElement converter = Assert.Single(resources.Elements(), element => element.Attribute(xaml + "Key")?.Value == "BooleanToVisibilityConverter");
        Assert.Equal("BooleanToVisibilityConverter", converter.Name.LocalName);
        Assert.Equal("using:ClashSharp.Converters", converter.Name.NamespaceName);
    }

    private static readonly string RepositoryRoot = FindRepositoryRoot();
    private static readonly string ApplicationRoot = Path.Combine(
        RepositoryRoot,
        "ClashSharp",
        "ClashSharp");

    [Fact]
    public void ModalDialogsUseOwnedNativeWindowsAndMonitorWorkAreas()
    {
        string host = ReadApplicationSource("Presentation", "Dialogs", "OwnedDialogHost.cs");
        string coordinator = ReadApplicationSource("Presentation", "Dialogs", "WindowDialogCoordinator.cs");
        string viewport = ReadApplicationSource("Presentation", "Dialogs", "DialogViewport.cs");
        Assert.Contains("AppWindow.Create(presenter, ownerId)", host, StringComparison.Ordinal);
        Assert.Contains("presenter.IsModal = true", host, StringComparison.Ordinal);
        Assert.Contains("_source.Initialize(_window.Id)", host, StringComparison.Ordinal);
        Assert.Contains("_source?.Dispose()", host, StringComparison.Ordinal);
        Assert.Contains("_root.Children.Add(_dialog)", host, StringComparison.Ordinal);
        Assert.DoesNotContain("_dialog.XamlRoot =", host, StringComparison.Ordinal);
        Assert.DoesNotContain("SetWindowLong", host, StringComparison.Ordinal);
        Assert.Contains("OwnedDialogHost.Create(dialog, xamlRoot)", coordinator, StringComparison.Ordinal);
        Assert.Contains("ContentDialogPlacement.InPlace", coordinator, StringComparison.Ordinal);
        Assert.Contains("Gates.Add(hostedRoot, gate)", coordinator, StringComparison.Ordinal);
        Assert.Contains("Gates.Remove(hostedRoot)", coordinator, StringComparison.Ordinal);
        Assert.Contains("host.DismissForOwnerClose()", coordinator, StringComparison.Ordinal);
        Assert.Contains(".WorkArea", viewport, StringComparison.Ordinal);
        Assert.Contains("root.RasterizationScale", viewport, StringComparison.Ordinal);
        Assert.DoesNotContain("root.Size", viewport, StringComparison.Ordinal);
    }

    /// <summary>Verifies application call sites cannot bypass the window dialog coordinator.</summary>
    [Fact]
    public void ContentDialogCallSites_UseManagedPresentation()
    {
        string coordinatorPath = Path.Combine(
            ApplicationRoot,
            "Presentation",
            "Dialogs",
            "WindowDialogCoordinator.cs");
        string[] bypasses = Directory
            .EnumerateFiles(ApplicationRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !string.Equals(path, coordinatorPath, StringComparison.OrdinalIgnoreCase))
            .Where(path => !IsBuildOutput(path))
            .Where(path => File.ReadAllText(path).Contains(".ShowAsync()", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(ApplicationRoot, path))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(bypasses);
    }

    /// <summary>Verifies diagnostic dialogs use native modal presentation through the shared gate.</summary>
    [Fact]
    public void CenteredOverlay_UsesWindowDialogCoordinator()
    {
        string overlayPath = Path.Combine(
            ApplicationRoot,
            "Presentation",
            "Dialogs",
            "CenteredDialogOverlay.cs");
        string source = File.ReadAllText(overlayPath);

        Assert.Contains("ThemedContentDialog dialog = new()", source, StringComparison.Ordinal);
        Assert.Contains("await dialog.ShowManagedAsync(cancellationToken)", source, StringComparison.Ordinal);
        Assert.Contains("xamlRoot.Changed += UpdateBounds", source, StringComparison.Ordinal);
        Assert.Contains("finally", source, StringComparison.Ordinal);
        Assert.Contains("xamlRoot.Changed -= UpdateBounds", source, StringComparison.Ordinal);
        Assert.DoesNotContain("rootPanel.Children", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Application.Current.Resources", source, StringComparison.Ordinal);
    }

    /// <summary>Verifies conflict detection, presentation, and repair share the owning visual lifetime.</summary>
    [Fact]
    public void StartupConflictFlow_IsAsyncAndCancellableFromEveryOwner()
    {
        string presenter = ReadApplicationSource(
            "Presentation",
            "Dialogs",
            "StartupConflictDialogPresenter.cs");
        string overlay = ReadApplicationSource(
            "Presentation",
            "Dialogs",
            "CenteredDialogOverlay.cs");
        string coordinator = ReadApplicationSource(
            "Presentation",
            "Dialogs",
            "WindowDialogCoordinator.cs");
        string masterComposition = ReadApplicationSource(
            "Presentation",
            "Composition",
            "MasterControlPageComposition.cs");
        string masterPage = ReadApplicationSource("View", "MasterControl.xaml.cs");
        string settingsComposition = ReadApplicationSource(
            "Presentation",
            "Composition",
            "SettingsPageComposition.cs");
        string settingsPage = ReadApplicationSource("View", "Settings.xaml.cs");
        string settingsViewModel = ReadApplicationSource("ViewModel", "SettingsViewModel.cs");
        string mainWindow = ReadApplicationSource("MainWindow.xaml.cs");

        Assert.Contains("CancellationToken cancellationToken", presenter, StringComparison.Ordinal);
        Assert.Contains("issue.RepairAsync(cancellationToken)", presenter, StringComparison.Ordinal);
        Assert.Contains("cancellationToken.ThrowIfCancellationRequested()", presenter, StringComparison.Ordinal);
        Assert.Contains("dialogLifetime.Cancel()", presenter, StringComparison.Ordinal);
        Assert.DoesNotContain("CancellationToken.None", presenter, StringComparison.Ordinal);

        Assert.Contains("CancellationToken cancellationToken", overlay, StringComparison.Ordinal);
        Assert.Contains("await dialog.ShowManagedAsync(cancellationToken)", overlay, StringComparison.Ordinal);
        Assert.Contains("ShowWithCancellationAsync(dialog, host, gate, cancellationToken)", coordinator, StringComparison.Ordinal);
        Assert.Contains("dialog.Hide()", coordinator, StringComparison.Ordinal);
        Assert.Contains("gate.TryDismiss(() => dialog.Hide())", coordinator, StringComparison.Ordinal);
        Assert.Contains("WindowDialogCoordinator.MarkWindowClosing(GetDialogXamlRoot())", mainWindow, StringComparison.Ordinal);

        Assert.Contains(
            "Func<Microsoft.UI.Xaml.XamlRoot, CancellationToken, Task> ShowStartupConflicts",
            masterComposition,
            StringComparison.Ordinal);
        Assert.Contains(".CheckConflictsAsync(settings.MixedPort, cancellationToken)", masterComposition, StringComparison.Ordinal);
        Assert.DoesNotContain(".CheckConflicts(settings.MixedPort)", masterComposition, StringComparison.Ordinal);
        Assert.Contains("_showStartupConflicts(GetDialogXamlRoot(), cancellationToken)", masterPage, StringComparison.Ordinal);
        Assert.Contains("_tileActions.Activate(PresentTileActionAsync, () => _dataReady && !_dataChanges.IsInvalidated)", masterPage, StringComparison.Ordinal);
        Assert.Contains("_tileActions.Deactivate()", masterPage, StringComparison.Ordinal);
        Assert.Contains("_tileActions.DrainAsync()", masterPage, StringComparison.Ordinal);

        Assert.Contains(
            "checkStartupConflictsAsync: context.StartupConflicts.CheckConflictsAsync",
            settingsComposition,
            StringComparison.Ordinal);
        Assert.Contains(
            "Task<IReadOnlyList<StartupConflictIssue>> CheckStartupConflictsAsync(",
            settingsViewModel,
            StringComparison.Ordinal);
        Assert.Contains(
            "await _viewModel.CheckStartupConflictsAsync(cancellationToken)",
            settingsPage,
            StringComparison.Ordinal);
        Assert.DoesNotContain("_viewModel.CheckStartupConflicts()", settingsPage, StringComparison.Ordinal);
        Assert.Contains("_windowLifetime.Token", mainWindow, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup guidance has one cancellable ContentDialog presentation owner.</summary>
    [Fact]
    public void StartupGuide_UsesPreCollectedChecksAndManagedContentDialog()
    {
        string component = File.ReadAllText(Path.Combine(
            ApplicationRoot,
            "Components",
            "StartupGuideDialog.xaml.cs"));
        string presenter = File.ReadAllText(Path.Combine(
            ApplicationRoot,
            "Presentation",
            "Dialogs",
            "StartupGuidePresenter.cs"));
        string service = File.ReadAllText(Path.Combine(
            ApplicationRoot,
            "Service",
            "StartupCheckService.cs"));
        string coordinator = File.ReadAllText(Path.Combine(
            ApplicationRoot,
            "Presentation",
            "Dialogs",
            "WindowDialogCoordinator.cs"));
        string mainWindow = File.ReadAllText(Path.Combine(ApplicationRoot, "MainWindow.xaml.cs"));
        string masterControl = File.ReadAllText(Path.Combine(
            ApplicationRoot,
            "View",
            "MasterControl.xaml.cs"));
        string settings = File.ReadAllText(Path.Combine(
            ApplicationRoot,
            "View",
            "Settings.xaml.cs"));

        Assert.Contains("IReadOnlyList<StartupCheckItem> checks", component, StringComparison.Ordinal);
        Assert.Contains("Func<string, string> getString", component, StringComparison.Ordinal);
        Assert.DoesNotContain(".Instance", component, StringComparison.Ordinal);
        Assert.DoesNotContain("using ClashSharp.Service;", component, StringComparison.Ordinal);
        Assert.DoesNotContain("GetChecks", component, StringComparison.Ordinal);
        Assert.DoesNotContain("CenteredDialogOverlay", component, StringComparison.Ordinal);

        Assert.Contains("_checks.GetChecksAsync(cancellationToken)", presenter, StringComparison.Ordinal);
        Assert.Contains(
            "WindowDialogCoordinator.ShowAsync(dialog, xamlRoot, cancellationToken)",
            presenter,
            StringComparison.Ordinal);
        Assert.DoesNotContain("CenteredDialogOverlay", presenter, StringComparison.Ordinal);

        Assert.Contains("Task.Run(", service, StringComparison.Ordinal);
        Assert.DoesNotContain("exception.Message", service, StringComparison.Ordinal);
        Assert.DoesNotContain("static StartupCheckService Instance", service, StringComparison.Ordinal);
        Assert.Contains("dialog.Hide()", coordinator, StringComparison.Ordinal);
        Assert.Contains(
            "throw new OperationCanceledException(cancellationToken)",
            coordinator,
            StringComparison.Ordinal);
        Assert.DoesNotContain("StartupGuideDialog", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupGuideDialog", masterControl, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupGuideDialog", settings, StringComparison.Ordinal);
        Assert.Contains("_windowLifetime.Token", mainWindow, StringComparison.Ordinal);
        Assert.Contains("_startupGuide.ShowAsync(GetDialogXamlRoot(), cancellationToken)", masterControl, StringComparison.Ordinal);
        Assert.Contains("_tileActions.Deactivate()", masterControl, StringComparison.Ordinal);
        Assert.Contains("_tileActions.DrainAsync()", masterControl, StringComparison.Ordinal);
        Assert.Contains("_startupGuide.ShowAsync(GetDialogXamlRoot(), cancellationToken)", settings, StringComparison.Ordinal);
        Assert.Contains("RunPageOperationAsync", settings, StringComparison.Ordinal);
        Assert.Contains("_pageOperations.Cancel()", settings, StringComparison.Ordinal);
        Assert.Contains("_pageOperations.DrainAsync()", settings, StringComparison.Ordinal);
    }

    [Fact]
    public void HeroStatusEditor_UsesTheManagedModalLifetimeAndKeepsItsSelectors()
    {
        string page = ReadApplicationSource("View", "MasterControl.xaml.cs");
        string editor = ReadApplicationSource("Presentation", "Dialogs", "MasterHeroStatusEditorPresenter.cs");
        Assert.Contains("_heroEditor.ShowAsync(GetDialogXamlRoot(), (DataTemplate)Resources[\"MasterHeroStatusOptionTemplate\"], lifetime)", page, StringComparison.Ordinal);
        Assert.Contains("BuildHeroStatusEditorContent", editor, StringComparison.Ordinal);
        Assert.Contains("await dialog.ShowManagedAsync(lifetime)", editor, StringComparison.Ordinal);
        Assert.Contains("visualRoot.Changed += UpdateBounds", editor, StringComparison.Ordinal);
        Assert.Contains("finally { visualRoot.Changed -= UpdateBounds; }", editor, StringComparison.Ordinal);
        Assert.Contains("BindHeroStatusRow(editors[index].Title, editors[index].Selector", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("flyout.ShowAt(anchor)", page, StringComparison.Ordinal);
    }

    private static bool IsBuildOutput(string path)
    {
        string relativePath = Path.GetRelativePath(ApplicationRoot, path);
        string[] segments = relativePath.Split(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        return segments.Contains("bin", StringComparer.OrdinalIgnoreCase)
            || segments.Contains("obj", StringComparer.OrdinalIgnoreCase);
    }

    private static string ReadApplicationSource(params string[] pathSegments)
    {
        string[] fullPathSegments = [ApplicationRoot, .. pathSegments];
        return File.ReadAllText(Path.Combine(fullPathSegments));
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

        throw new DirectoryNotFoundException("Could not locate the ClashSharp repository root.");
    }
}
