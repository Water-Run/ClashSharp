using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using ClashSharp.Installer.Contracts;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Resources;

/// <summary>Tests source placement for resources that must be available when the application XAML loads.</summary>
public sealed class AppResourcePackagingTests
{
    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese, "README-zh.md")]
    [InlineData(AppLanguage.TraditionalChinese, "README-zh-Hant.md")]
    [InlineData(AppLanguage.English, "README.md")]
    [InlineData(AppLanguage.Korean, "README-ko.md")]
    [InlineData(AppLanguage.Russian, "README-ru.md")]
    [InlineData(AppLanguage.Persian, "README-fa.md")]
    [InlineData(AppLanguage.French, null)]
    [InlineData(AppLanguage.German, null)]
    public void ProductTagline_MatchesTheAppInstallerAndAvailableReadmes(AppLanguage language, string? readme)
    {
        string root = Directory.GetParent(Path.GetDirectoryName(FindSourceFile("ClashSharp", "ClashSharp.slnx"))!)!.FullName;
        string tagline = ClashSharp.Strings.LocalizationResources.Translations[language]["About.App.Description"];
        Assert.Contains("Mihomo", tagline, StringComparison.Ordinal);
        if (language == AppLanguage.SimplifiedChinese)
        {
            Assert.Equal("Windows 原生Mihomo代理客户端", tagline);
        }
        string installer = File.ReadAllText(Path.Combine(root, "ClashSharp", "ClashSharp.Installer", "MainWindow.xaml"));
        Assert.Contains("{l:T 'Windows 原生Mihomo代理客户端'}", installer, StringComparison.Ordinal);
        if (readme is null) { return; }
        Assert.Equal($"**{tagline}**", File.ReadLines(Path.Combine(root, readme))
            .First(line => line.StartsWith("**", StringComparison.Ordinal)));
        Assert.Contains($"**{tagline}**", File.ReadLines(Path.Combine(root, "ClashSharp", "Installer", "ReleaseREADME.md")));
    }

    [Fact]
    public void SettingsEditors_ExposeLocalizedControlNamesToWindowsAutomation()
    {
        XDocument settings = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml"));
        XElement[] editors = settings.Descendants()
            .Where(element => element.Name.LocalName is "NumberBox" or "ToggleSwitch" or "ComboBox"
                || element.Name.LocalName == "Button" && element.Descendants().Any(child => child.Name.LocalName == "TextBlock"))
            .ToArray();
        Assert.NotEmpty(editors);
        Assert.All(editors, editor => Assert.StartsWith("{Binding ", editor.Attribute("AutomationProperties.Name")?.Value, StringComparison.Ordinal));
    }

    /// <summary>Verifies every icon-only trigger action exposes localized UI Automation and tooltip text.</summary>
    [Fact]
    public void TriggersXaml_GlyphOnlyButtonsExposeAccessibleNamesAndTooltips()
    {
        string triggersXamlPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "View",
            "Triggers.xaml");
        XDocument document = XDocument.Load(triggersXamlPath, LoadOptions.SetLineInfo);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XElement[] glyphOnlyButtons = document
            .Descendants(presentation + "Button")
            .Where(button => button.Elements().Any(element =>
                element.Name == presentation + "FontIcon"
                || element.Name == presentation + "SymbolIcon"))
            .ToArray();

        Assert.Equal(11, glyphOnlyButtons.Length);
        foreach (XElement button in glyphOnlyButtons)
        {
            Assert.False(
                string.IsNullOrWhiteSpace((string?)button.Attribute("AutomationProperties.Name")),
                $"Glyph-only button at {((IXmlLineInfo)button).LineNumber} has no accessible name.");
            Assert.False(
                string.IsNullOrWhiteSpace((string?)button.Attribute("ToolTipService.ToolTip")),
                $"Glyph-only button at {((IXmlLineInfo)button).LineNumber} has no tooltip.");
        }
    }

    /// <summary>
    /// Verifies every glyph-only button in every product XAML file exposes a bound (localizable) UI
    /// Automation name and tooltip, so a new icon action on any page cannot ship unnamed.
    /// </summary>
    [Fact]
    public void AllProductXaml_GlyphOnlyButtonsExposeLocalizedAccessibleNamesAndTooltips()
    {
        string productRoot = Path.GetDirectoryName(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml"))!;
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        string[] buttonTypes = ["Button", "ToggleButton", "RepeatButton", "HyperlinkButton", "DropDownButton", "SplitButton"];
        string[] iconTypes = ["FontIcon", "SymbolIcon", "PathIcon", "BitmapIcon", "ImageIcon", "AnimatedIcon"];
        static bool IsPrivateUseGlyph(string text) => text.Length > 0 && text.All(character => character is >= '' and <= '');
        static bool IsBound(string? value) => value is not null && value.TrimStart().StartsWith('{');
        List<string> failures = [];
        int inspected = 0;

        foreach (string file in Directory.EnumerateFiles(productRoot, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj")))
        {
            XDocument document = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (XElement button in document.Descendants().Where(element =>
                element.Name.Namespace == presentation && buttonTypes.Contains(element.Name.LocalName)))
            {
                string? content = (string?)button.Attribute("Content");
                bool iconChild = button.Descendants().Any(element =>
                    element.Name.Namespace == presentation && iconTypes.Contains(element.Name.LocalName));
                bool textChild = button.Descendants(presentation + "TextBlock").Any();
                bool glyphOnly = (iconChild && !textChild && (content is null || IsPrivateUseGlyph(content)))
                    || (content is not null && IsPrivateUseGlyph(content));
                if (!glyphOnly)
                {
                    continue;
                }

                inspected++;
                string location = $"{Path.GetRelativePath(productRoot, file)}:{((IXmlLineInfo)button).LineNumber}";
                if (!IsBound((string?)button.Attribute("AutomationProperties.Name")))
                {
                    failures.Add(location + " has no bound AutomationProperties.Name.");
                }

                bool tooltip = IsBound((string?)button.Attribute("ToolTipService.ToolTip"))
                    || button.Elements(presentation + "ToolTipService.ToolTip").Any();
                if (!tooltip)
                {
                    failures.Add(location + " has no bound tooltip.");
                }
            }
        }

        Assert.True(inspected >= 15, $"Only {inspected} glyph-only buttons were found; the scan may have stopped matching.");
        Assert.Empty(failures);
    }

    /// <summary>
    /// Verifies the product version has one source: the MSIX identity version, assembly version and file version
    /// all equal the repository VersionPrefix with a zero revision, so a version change cannot ship half-applied.
    /// </summary>
    [Fact]
    public void ProductVersion_MsixIdentityAndAssemblyVersionsFollowTheRepositoryVersionPrefix()
    {
        string root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml"))))!;
        XDocument props = XDocument.Load(Path.Combine(root, "Directory.Build.props"));
        string Property(string name) => props.Descendants(name).Single().Value.Trim();
        string versionPrefix = Property("VersionPrefix");
        Assert.Matches(@"^\d+\.\d+\.\d+$", versionPrefix);
        string fourPart = versionPrefix + ".0";

        XDocument manifest = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "Package.appxmanifest"));
        string identityVersion = (string)manifest.Descendants().Single(element => element.Name.LocalName == "Identity").Attribute("Version")!;

        Assert.Equal(fourPart, identityVersion);
        Assert.Equal(fourPart, Property("AssemblyVersion"));
        Assert.Equal(fourPart, Property("FileVersion"));
    }

    [Fact]
    public void Connections_TrafficUsesDistinctReadableThemeColorsAndSystemContrastForegrounds()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XDocument application = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml"));
        XDocument page = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "View", "Connections.xaml"));
        foreach (string palette in new[] { "Light", "Default", "HighContrast" })
        {
            XElement dictionary = application.Descendants().Single(item => (string?)item.Attribute(x + "Key") == palette);
            string Color(string direction) => dictionary.Elements()
                .Single(item => (string?)item.Attribute(x + "Key") == $"Clash{direction}Foreground").Attribute("Color")!.Value;
            if (palette == "HighContrast")
            {
                Assert.Equal("{ThemeResource SystemColorWindowTextColor}", Color("Upload"));
                Assert.Equal(Color("Upload"), Color("Download"));
                continue;
            }
            Assert.NotEqual(Color("Upload"), Color("Download"));
            foreach (string direction in new[] { "Upload", "Download" })
            {
                double background = RelativeLuminance(palette == "Light" ? "#F3F3F3" : "#282828");
                double text = RelativeLuminance(Color(direction));
                Assert.True((Math.Max(text, background) + 0.05) / (Math.Min(text, background) + 0.05) >= 4.5);
                XElement[] pair = [.. page.Descendants().Where(item =>
                    (string?)item.Attribute("Foreground") == "{ThemeResource Clash" + direction + "Foreground}")];
                Assert.Equal(["FontIcon", "TextBlock"], pair.Select(e => e.Name.LocalName));
                Assert.Equal("{Binding " + direction + "AccessibleText}", pair[1].Attribute("AutomationProperties.Name")!.Value);
            }
        }

        static double RelativeLuminance(string color)
        {
            double Channel(int start)
            {
                double s = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        }
    }

    /// <summary>Verifies shared app resources are declared directly in App.xaml instead of an unprocessed loose dictionary.</summary>
    [Fact]
    public void AppXaml_ContainsRuntimeCriticalResources()
    {
        string appXamlPath = Path.Combine(AppContext.BaseDirectory, "App.xaml");

        string appXaml = File.ReadAllText(appXamlPath);

        Assert.Contains("XamlControlsResources", appXaml, StringComparison.Ordinal);
        Assert.Contains("ClashPagePadding", appXaml, StringComparison.Ordinal);
        Assert.Contains("ClashCardGridStyle", appXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the app shell uses the system-theme-aware Mica backdrop.</summary>
    [Fact]
    public void MainWindowXaml_UsesSystemThemeAwareBackdrop()
    {
        string mainWindowXamlPath = Path.Combine(AppContext.BaseDirectory, "MainWindow.xaml");

        string mainWindowXaml = File.ReadAllText(mainWindowXamlPath);

        Assert.Contains("<MicaBackdrop />", mainWindowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("DesktopAcrylicBackdrop", mainWindowXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the shell uses the WinUI TitleBar control above NavigationView instead of fixed caption margins.</summary>
    [Fact]
    public void MainWindowXaml_UsesTitleBarAboveNavigationView()
    {
        string mainWindowXamlPath = Path.Combine(AppContext.BaseDirectory, "MainWindow.xaml");

        string mainWindowXaml = File.ReadAllText(mainWindowXamlPath);

        Assert.Contains("<TitleBar", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AppTitleBar\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("ms-appx:///Assets/Square44x44Logo.scale-200.png", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("ShowAsMonochrome=\"False\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("PaneToggleRequested=\"AppTitleBar_PaneToggleRequested\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("Grid.Row=\"1\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("IsPaneToggleButtonVisible=\"False\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("CompactModeThresholdWidth=\"641\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("ExpandedModeThresholdWidth=\"1008\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("CompactPaneLength=\"48\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("OpenPaneLength=\"260\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<NavigationView.PaneHeader>", mainWindowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Margin=\"304,0,138,0\"", mainWindowXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies optional native shell features are capability-gated after cleanup registration.</summary>
    [Fact]
    public void MainWindowCode_GatesOptionalNativeFeaturesAndRegistersCleanupFirst()
    {
        string mainWindowCodePath = FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs");

        string mainWindowCode = File.ReadAllText(mainWindowCodePath);
        int applyLanguageIndex = mainWindowCode.IndexOf(
            "StartupShellSetupPolicy.TryRun(_composition.ApplyStartupLanguage);",
            StringComparison.Ordinal);
        int applyAccentIndex = mainWindowCode.IndexOf(
            "StartupShellSetupPolicy.TryRun(_composition.ApplyStartupAccentColor);",
            StringComparison.Ordinal);
        int initializeIndex = mainWindowCode.IndexOf("InitializeComponent();", StringComparison.Ordinal);
        int cleanupRegistrationIndex = mainWindowCode.IndexOf(
            "Closed += OnWindowClosed;",
            StringComparison.Ordinal);
        int nativeSetupIndex = mainWindowCode.IndexOf(
            "InitializeWindowNativeCapabilities();",
            StringComparison.Ordinal);
        int nativeHandleIndex = mainWindowCode.IndexOf(
            "_nativeCapabilities.TryAcquireWindowHandle",
            StringComparison.Ordinal);
        int windowMessageHookIndex = mainWindowCode.IndexOf(
            "_nativeCapabilities.TryInstallWindowMessageHook",
            StringComparison.Ordinal);
        int titleBarGateIndex = mainWindowCode.IndexOf(
            "_nativeCapabilities.TryRunWindowHandleFeature(InitializeTitleBar);",
            StringComparison.Ordinal);
        int trayGateIndex = mainWindowCode.IndexOf(
            "_nativeCapabilities.TryCreateWindowMessageFeature(",
            StringComparison.Ordinal);

        Assert.True(applyAccentIndex >= 0, "Contained accent color application is missing.");
        Assert.True(applyLanguageIndex >= 0 && applyLanguageIndex < initializeIndex,
            "Native language resources must be synchronized before framework controls are created.");
        Assert.True(initializeIndex >= 0, "InitializeComponent call is missing.");
        Assert.True(
            applyAccentIndex < initializeIndex,
            "Accent color resources should still be attempted before WinUI controls are created.");
        Assert.True(
            cleanupRegistrationIndex > initializeIndex,
            "Closed cleanup must be registered after the non-degradable XAML initialization.");
        Assert.True(
            nativeSetupIndex > cleanupRegistrationIndex,
            "Native capability setup must run after Closed cleanup is registered.");
        Assert.True(
            windowMessageHookIndex > nativeHandleIndex,
            "Window-procedure subclassing must require a successfully acquired window handle.");
        Assert.True(
            titleBarGateIndex > nativeSetupIndex,
            "Custom title-bar setup must be gated by the native handle capability.");
        Assert.True(
            trayGateIndex > titleBarGateIndex,
            "Tray creation must be deferred until runtime startup and gated by the window-message capability.");
        Assert.Contains(
            "closeBehavior is CloseBehaviorMode.MinimizeToTray && IsTrayAvailableForHide()",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "WindowCloseBehaviorPolicy.Resolve(closeBehavior, isTrayAvailable)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains("_trayService?.TryEnsureAvailable() == true", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains(
            "_nativeCapabilities.TryReleaseWindowMessageHook(",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "StartupShellSetupPolicy.TryRun(trayService.Dispose)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "StartupShellSetupPolicy.TryRun(runtime.Dispose)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "StartupShellSetupPolicy.TryRun(_windowLifetime.Cancel)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "StartupShellSetupPolicy.TryRun(_windowLifetime.Dispose)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "NativeWindowProcedureRoot.Retain(_wndProcDelegate);",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains("previousWindowProcedure != 0", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("DefWindowProc(", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains(
            "RegisterWindowMessage(TaskbarCreatedMessageName)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "uMsg == _taskbarCreatedMessage",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "SystemTrayAvailabilityPolicy.TryRefreshAndPreserveReachability(",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.Contains("sender.Hide();", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("_hiddenToTray = true;", mainWindowCode, StringComparison.Ordinal);
    }

    /// <summary>Guards the tray readiness monitor's cadence, cancellation, and recoverable retry boundary.</summary>
    [Fact]
    public void MainWindowCode_ContinuouslyMonitorsTrayStatusWithoutBlockingUiDiagnostics()
    {
        string mainWindowCode = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs"));
        const string methodMarker =
            "private async Task MonitorMihomoServiceStatusForTrayAsync(";
        int methodStart = mainWindowCode.IndexOf(methodMarker, StringComparison.Ordinal);
        int methodEnd = mainWindowCode.IndexOf(
            "\n    /// <summary>Runs post-startup work",
            methodStart + methodMarker.Length,
            StringComparison.Ordinal);

        Assert.True(methodStart >= 0, "The tray status monitor boundary is missing.");
        Assert.True(methodEnd > methodStart, "The tray status monitor boundary could not be isolated.");
        string monitorBoundary = mainWindowCode[methodStart..methodEnd];

        Assert.Contains("TimeSpan.FromSeconds(5)", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("while (true)", monitorBoundary, StringComparison.Ordinal);
        int probeIndex = monitorBoundary.IndexOf(
            "await Runtime.RefreshTrayRuntimeStatusAsync(cancellationToken)",
            StringComparison.Ordinal);
        int waitIndex = monitorBoundary.IndexOf(
            "await _trayStatusProbeWake.WaitAsync(MihomoServiceStatusProbeInterval, cancellationToken)",
            StringComparison.Ordinal);
        Assert.True(probeIndex >= 0, "The service status probe is missing.");
        Assert.True(waitIndex > probeIndex, "The first service probe must run before the periodic wait.");
        Assert.Contains(
            "StartupCompletionFailurePolicy.IsRecoverable(exception)",
            monitorBoundary,
            StringComparison.Ordinal);
        int recoverableCatchStart = monitorBoundary.IndexOf(
            "catch (Exception exception) when (",
            StringComparison.Ordinal);
        int postCatchCancellationCheck = monitorBoundary.IndexOf(
            "if (cancellationToken.IsCancellationRequested)",
            recoverableCatchStart,
            StringComparison.Ordinal);
        Assert.True(recoverableCatchStart >= 0, "The recoverable probe-failure boundary is missing.");
        Assert.True(
            postCatchCancellationCheck > recoverableCatchStart,
            "The monitor must continue after a recoverable probe failure.");
        Assert.DoesNotContain(
            "return;",
            monitorBoundary[recoverableCatchStart..postCatchCancellationCheck],
            StringComparison.Ordinal);
        Assert.Contains(
            "catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)",
            monitorBoundary,
            StringComparison.Ordinal);
        Assert.Contains("RefreshTrayMenuPreservingReachability();", monitorBoundary, StringComparison.Ordinal);
        Assert.DoesNotContain("exception.Message", monitorBoundary, StringComparison.Ordinal);
        Assert.DoesNotContain("LogStorageService", monitorBoundary, StringComparison.Ordinal);

        int closeStart = mainWindowCode.IndexOf(
            "private async void OnWindowClosed(",
            StringComparison.Ordinal);
        Assert.True(closeStart >= 0, "The window-close boundary is missing.");
        string closeBoundary = mainWindowCode[closeStart..methodStart];
        int cancelIndex = closeBoundary.IndexOf(
            "StartupShellSetupPolicy.TryRun(_windowLifetime.Cancel)",
            StringComparison.Ordinal);
        int awaitMonitorIndex = closeBoundary.IndexOf(
            "await statusMonitorTask",
            StringComparison.Ordinal);
        Assert.True(cancelIndex >= 0, "Window close must cancel the status monitor.");
        Assert.True(
            awaitMonitorIndex > cancelIndex,
            "Window close must await monitor exit after issuing cancellation.");
    }

    /// <summary>Verifies logs are only reachable from statistics and not duplicated in the footer navigation.</summary>
    [Fact]
    public void MainWindowXaml_DoesNotExposeLogsAsFooterNavigation()
    {
        string mainWindowXamlPath = Path.Combine(AppContext.BaseDirectory, "MainWindow.xaml");

        string mainWindowXaml = File.ReadAllText(mainWindowXamlPath);
        int aboutIndex = mainWindowXaml.IndexOf("x:Name=\"NavAboutItem\"", StringComparison.Ordinal);
        int settingsIndex = mainWindowXaml.IndexOf("x:Name=\"NavSettingsItem\"", StringComparison.Ordinal);

        Assert.DoesNotContain("x:Name=\"NavLogsItem\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Tag=\"Logs\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.True(aboutIndex >= 0, "About footer item is missing.");
        Assert.True(settingsIndex > aboutIndex, "Settings footer item must be after About.");
    }

    /// <summary>Verifies immutable core configuration details are not shown on the master control page.</summary>
    [Fact]
    public void MasterControlXaml_DoesNotShowCoreConfigurationDetails()
    {
        string masterControlXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "MasterControl.xaml");

        string masterControlXaml = File.ReadAllText(masterControlXamlPath);

        Assert.DoesNotContain("CoreConfigurationTitleText", masterControlXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("CoreConfigurationText", masterControlXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies immutable proxy and core paths moved from settings to an about-page dialog entry.</summary>
    [Fact]
    public void ProxyInformation_IsOpenedFromAboutPage()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string aboutXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "About.xaml");
        string aboutCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "About.xaml.cs");
        string compositionPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Composition",
            "AboutPageComposition.cs");
        string pageFactoryPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Navigation",
            "ApplicationPageFactory.cs");
        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string aboutXaml = File.ReadAllText(aboutXamlPath);
        string aboutCode = File.ReadAllText(aboutCodePath);
        string composition = File.ReadAllText(compositionPath);
        string pageFactory = File.ReadAllText(pageFactoryPath);

        Assert.DoesNotContain("x:Name=\"ProxyInformationTitleText\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ProxyInformationButton\"", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("OpenProxyInformationButton_Click", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("internal About(AboutPageComposition.Dependencies dependencies)", aboutCode, StringComparison.Ordinal);
        Assert.DoesNotContain("public About()", aboutCode, StringComparison.Ordinal);
        Assert.Contains("ShellRoute.About => new View.About(", pageFactory, StringComparison.Ordinal);
        Assert.Contains("_readProxyInformation()", aboutCode, StringComparison.Ordinal);
        Assert.Contains("ReadProxyInformation", composition, StringComparison.Ordinal);
        Assert.Contains("new ProxyInformation(", composition, StringComparison.Ordinal);
        Assert.DoesNotContain(".Instance", aboutCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies About follows the Windows Settings About layout: identity header, then a specification card.</summary>
    [Fact]
    public void AboutXaml_SeparatesIdentityHeaderFromSpecificationCard()
    {
        string aboutXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "About.xaml");

        string aboutXaml = File.ReadAllText(aboutXamlPath);

        int appNameIndex = aboutXaml.IndexOf("Text=\"{Binding AppNameText}\"", StringComparison.Ordinal);
        int versionIndex = aboutXaml.IndexOf("Text=\"{Binding VersionSummaryText}\"", StringComparison.Ordinal);
        int runtimeIndex = aboutXaml.IndexOf("Text=\"{Binding RuntimeValueText}\"", StringComparison.Ordinal);
        int descriptionIndex = aboutXaml.IndexOf("Text=\"{Binding AppDescriptionText}\"", StringComparison.Ordinal);

        Assert.True(appNameIndex >= 0, "App name text is missing.");
        Assert.True(versionIndex > appNameIndex, "Version summary must be below the app name.");
        Assert.True(descriptionIndex > versionIndex, "App description must follow the version.");
        Assert.True(runtimeIndex > descriptionIndex, "Secondary runtime metadata must follow the compact identity section.");
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XDocument document = XDocument.Parse(aboutXaml);
        XElement identity = document.Descendants(presentation + "Grid")
            .Single(element => (string?)element.Attribute(xaml + "Name") == "AboutBrand");
        XElement specifications = document.Descendants(presentation + "Grid")
            .Single(element => (string?)element.Attribute(xaml + "Name") == "AboutInformationCard");
        Assert.Equal("{StaticResource ClashSurfaceCardStyle}", (string?)identity.Attribute("Style"));
        Assert.Contains(identity.Descendants(presentation + "TextBlock"), element =>
            (string?)element.Attribute("Text") == "{Binding AppDescriptionText}");
        Assert.Contains(specifications.Descendants(presentation + "TextBlock"), element =>
            (string?)element.Attribute("Text") == "{Binding RuntimeValueText}");
        Assert.Contains(specifications.Descendants(presentation + "TextBlock"), element =>
            (string?)element.Attribute("Text") == "{Binding CoreValueText}");
        Assert.Contains(specifications.Descendants(presentation + "Button"), element =>
            (string?)element.Attribute("Click") == "CopyInformationButton_Click");
        Assert.Contains(specifications.Descendants(presentation + "TextBlock"), element =>
            (string?)element.Attribute("Text") == "{Binding BuildTimeValueText}");
        Assert.Contains(specifications.Descendants(presentation + "TextBlock"), element =>
            (string?)element.Attribute("Text") == "{Binding VersionDetailText}");
        Assert.Empty(document.Descendants(presentation + "Expander"));
        Assert.DoesNotContain("x:Name=\"VersionLabelText\"", aboutXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"RuntimeTitleText\"", aboutXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies in-page cards use Windows 11 geometry while Master Control keeps its square Metro surfaces.</summary>
    [Fact]
    public void AppXaml_SeparatesFluentCardGeometryFromMetroSurfaces()
    {
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XDocument app = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml"));
        string Setter(string styleKey, string property) => (string)app.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == styleKey)
            .Elements(presentation + "Setter")
            .Single(setter => (string?)setter.Attribute("Property") == property)
            .Attribute("Value")!;

        Assert.Equal("{ThemeResource ControlCornerRadius}", Setter("ClashSettingsCardStyle", "CornerRadius"));
        Assert.Equal("{ThemeResource OverlayCornerRadius}", Setter("ClashSurfaceCardStyle", "CornerRadius"));
        Assert.Equal("0", Setter("ClashCardGridStyle", "CornerRadius"));
        Assert.Contains(app.Descendants(xaml + "Double"), element =>
            (string?)element.Attribute(xaml + "Key") == "ClashSettingsCardSpacing" && element.Value == "4");

        string settingRow = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Components", "SettingRow.xaml"));
        Assert.Contains("Style=\"{StaticResource ClashSettingsCardStyle}\"", settingRow, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"HeaderIcon\"", settingRow, StringComparison.Ordinal);
        Assert.DoesNotContain("ClashCardGridStyle", settingRow, StringComparison.Ordinal);
        foreach (string metroSurface in new[] { "MasterInfoTile.xaml", "MasterModeButton.xaml" })
        {
            string component = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Components", metroSurface));
            Assert.Contains("Style=\"{StaticResource ClashCardGridStyle}\"", component, StringComparison.Ordinal);
        }
    }

    /// <summary>Verifies every settings card carries a Fluent glyph and the page stacks cards with Windows spacing.</summary>
    [Fact]
    public void SettingsXaml_GivesEveryCardAnIconAndCompactSpacing()
    {
        string settingsXaml = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml"));
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace components = "using:ClashSharp.Components";
        XElement[] rows = XDocument.Parse(settingsXaml).Descendants(components + "SettingRow").ToArray();

        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.False(
            string.IsNullOrWhiteSpace((string?)row.Attribute("Icon")),
            $"Settings row {(string?)row.Attribute("Title")} has no icon."));
        Assert.Contains("x:Name=\"SettingsContentPanel\" Spacing=\"{StaticResource ClashSettingsCardSpacing}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("SubtitleTextBlockStyle", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ClashCardGridStyle", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"McpShowConfigurationButton\" Content=\"{Binding ShowText}\" Click=\"McpShow_Click\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"McpApplyButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"NotificationContentExpander\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("IsEnabled=\"{Binding CanRegisterStartupRestoreFallback}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("IsEnabled=\"{Binding CanRemoveStartupRestoreFallbackRegistration}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("{Binding HasStartupRestoreFallbackCheckResult", settingsXaml, StringComparison.Ordinal);
        Assert.Contains(XDocument.Parse(settingsXaml).Descendants(presentation + "TextBlock"), element =>
            (string?)element.Attribute("Style") == "{StaticResource ClashSectionHeaderTextBlockStyle}");
    }

    /// <summary>Verifies Statistics draws headline tiles, a single-series daily chart and native share bars.</summary>
    [Fact]
    public void StatisticsXaml_UsesStatTilesChartAndShareBars()
    {
        string statistics = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "View", "Statistics.xaml"));

        Assert.Contains("ItemsSource=\"{Binding DailyChartBars}\"", statistics, StringComparison.Ordinal);
        Assert.Contains("Converter={StaticResource FractionToLengthConverter}", statistics, StringComparison.Ordinal);
        Assert.Contains("Background=\"{ThemeResource AccentFillColorDefaultBrush}\" CornerRadius=\"4,4,0,0\"", statistics, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.ToolTip=\"{Binding AccessibleText}\"", statistics, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"{Binding AccessibleText}\"", statistics, StringComparison.Ordinal);
        Assert.Contains("Value=\"{Binding SharePercent}\"", statistics, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SummaryCards\"", statistics, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource ClashStatValueTextBlockStyle}\"", statistics, StringComparison.Ordinal);
        Assert.DoesNotContain("<ListView", statistics, StringComparison.Ordinal);
        Assert.DoesNotContain("ClashCardGridStyle", statistics, StringComparison.Ordinal);
    }

    /// <summary>Verifies the add-subscription dialog uses localization keys instead of hard-coded Chinese labels.</summary>
    [Fact]
    public void LinksCodeBehind_UsesLocalizedAddDialogText()
    {
        string linksCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Links.xaml.cs");

        string linksCode = File.ReadAllText(linksCodePath);

        Assert.DoesNotContain("\"名称\"", linksCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"新订阅\"", linksCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"订阅链接\"", linksCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"添加订阅链接\"", linksCode, StringComparison.Ordinal);
        Assert.Contains("Links.Dialog.Name", linksCode, StringComparison.Ordinal);
        Assert.Contains("Links.Dialog.DefaultName", linksCode, StringComparison.Ordinal);
        Assert.Contains("Links.Dialog.Uri", linksCode, StringComparison.Ordinal);
        Assert.Contains("Links.Dialog.AddTitle", linksCode, StringComparison.Ordinal);
        Assert.Contains("Command.Add", linksCode, StringComparison.Ordinal);
        Assert.Contains("Command.Cancel", linksCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies network takeover result messages are localized instead of hard-coded English text.</summary>
    [Fact]
    public void NetworkTakeoverService_UsesLocalizedResultMessages()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "NetworkTakeoverService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("Full takeover is active through Windows system proxy.", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Rule takeover is active through Windows system proxy.", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Full takeover is active through TUN transparent proxy.", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Rule takeover is active through TUN transparent proxy.", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Mihomo service is not deployed; full takeover is active through Windows system proxy.", serviceCode, StringComparison.Ordinal);
        Assert.Contains("NetworkTakeover.SystemProxy.Full", serviceCode, StringComparison.Ordinal);
        Assert.Contains("NetworkTakeover.TransparentProxy.Rule", serviceCode, StringComparison.Ordinal);
        Assert.Contains("NetworkTakeover.TransparentProxyServiceMissing.Full", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies network takeover mode application is testable through injected dependencies.</summary>
    [Fact]
    public void NetworkTakeoverService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "NetworkTakeoverService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        foreach (string singletonAccess in new[]
        {
            "AppSettingsService.Instance",
            "CoreConfigurationService.Instance",
            "LocalizationService.Instance.GetString",
            "MihomoCoreService.Instance",
            "MihomoServiceManager.Instance",
            "ProxyRecoveryService.Instance",
            "WindowsProxyService.Instance",
        })
        {
            Assert.DoesNotContain(singletonAccess, serviceCode, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("INetworkTakeoverSettings", serviceCode, StringComparison.Ordinal);
        Assert.Contains("INetworkTakeoverCoreConfiguration", serviceCode, StringComparison.Ordinal);
        Assert.Contains("INetworkTakeoverWindowsProxy", serviceCode, StringComparison.Ordinal);
        Assert.Contains("bool transparentProxyEnabled", serviceCode, StringComparison.Ordinal);
        Assert.Contains("int mixedPort", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies provider updates retain the view model command and page cancellation without disabling focus.</summary>
    [Fact]
    public void ProxiesXaml_DelegatesProviderUpdateToPageOwnedCommand()
    {
        string proxiesXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Proxies.xaml");
        string proxiesCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Proxies.xaml.cs");

        string proxiesXaml = File.ReadAllText(proxiesXamlPath);
        string proxiesCode = File.ReadAllText(proxiesCodePath);

        Assert.Contains("Click=\"UpdateProvider_Click\"", proxiesXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Command=\"{Binding DataContext.UpdateProviderCommand", proxiesXaml, StringComparison.Ordinal);
        Assert.Contains("_viewModel.UpdateProviderCommand.ExecuteAsync(provider, token)", proxiesCode, StringComparison.Ordinal);
        Assert.Contains("_selectionSession.Cancel()", proxiesCode, StringComparison.Ordinal);
        Assert.DoesNotContain("_runtimeController", proxiesCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies transparent proxy cannot be toggled before the service is available.</summary>
    [Fact]
    public void TransparentProxyPreference_DisabledWhenServiceUnavailable()
    {
        string settingsXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml");
        string takeoverServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "NetworkTakeoverService.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string takeoverServiceCode = File.ReadAllText(takeoverServicePath);

        Assert.Contains("IsEnabled=\"{Binding CanToggleTransparentProxy}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSettingsService.Instance.TransparentProxyEnabled = false", takeoverServiceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies core configuration status messages use localization keys.</summary>
    [Fact]
    public void CoreConfigurationService_UsesLocalizedResultMessages()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "CoreConfigurationService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("\"配置已下载、校验并导入。\"", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"配置校验通过。\"", serviceCode, StringComparison.Ordinal);
        Assert.Contains("CoreConfiguration.Imported", serviceCode, StringComparison.Ordinal);
        Assert.Contains("CoreConfiguration.Validated", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies core configuration service receives settings, metrics, validation, and localization through injected boundaries.</summary>
    [Fact]
    public void CoreConfigurationService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "CoreConfigurationService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MihomoProfileParserService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MihomoCoreService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("new Process", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ICoreConfigurationSettings", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ICoreConfigurationProfileMetrics", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ICoreConfigurationValidator", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies profile catalog row statuses use localization keys.</summary>
    [Fact]
    public void ProfileCatalogService_UsesLocalizedStatusMessages()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProfileCatalogService.cs");

        string serviceCode = ClashSharp.Tests.Architecture.PartialTypeSource.Read(Path.GetDirectoryName(servicePath)!, "ProfileCatalogService");
        string subscriptionStatuses = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "SubscriptionStatusText.cs"));

        foreach (string literal in new[]
        {
            "\"已添加\"",
            "\"检查失败\"",
            "\"正在下载\"",
            "\"已更新\"",
            "\"已取消\"",
            "\"更新失败\"",
            "\"内置直连配置可用。\"",
            "\"可用\"",
            "\"校验通过\"",
            "\"校验失败\"",
            "\"本机直连默认配置\"",
        })
        {
            Assert.DoesNotContain(literal, serviceCode + subscriptionStatuses, StringComparison.Ordinal);
        }

        Assert.Contains("ProfileCatalog.Status.Added", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ProfileCatalog.Subscription.CheckSucceeded.Format", subscriptionStatuses, StringComparison.Ordinal);
        Assert.Contains("ProfileCatalog.BuiltInDirect.Name", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies profile catalog service receives settings, core configuration, logging, and localization through injected boundaries.</summary>
    [Fact]
    public void ProfileCatalogService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProfileCatalogService.cs");

        string serviceCode = ClashSharp.Tests.Architecture.PartialTypeSource.Read(Path.GetDirectoryName(servicePath)!, "ProfileCatalogService");

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("CoreConfigurationService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LogStorageService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProfileCatalogSettings", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProfileCatalogCoreConfiguration", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProfileCatalogLog", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies profile and rule preview fallback names use localization keys.</summary>
    [Fact]
    public void ProfileAndRulePreviewFallbackNames_UseLocalizationKeys()
    {
        string previewParserPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "MihomoProfilePreviewParser.cs");
        string ruleCatalogPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "RuleCatalogService.cs");

        string previewParserCode = File.ReadAllText(previewParserPath);
        string ruleCatalogCode = File.ReadAllText(ruleCatalogPath);

        Assert.DoesNotContain("\"当前配置\"", previewParserCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"内置直连\"", ruleCatalogCode, StringComparison.Ordinal);
        Assert.Contains("ProfilePreview.CurrentConfiguration", previewParserCode, StringComparison.Ordinal);
        Assert.Contains("RuleCatalog.BuiltInDirect.Name", ruleCatalogCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the profile preview parser remains pure and receives localization from callers.</summary>
    [Fact]
    public void MihomoProfilePreviewParser_UsesInjectedLocalization()
    {
        string previewParserPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "MihomoProfilePreviewParser.cs");

        string previewParserCode = File.ReadAllText(previewParserPath);

        Assert.DoesNotContain("LocalizationService.Instance.GetString", previewParserCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", previewParserCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies profile parser service receives file, display, and localization dependencies from production composition.</summary>
    [Fact]
    public void MihomoProfileParserService_UsesInjectedDisplayDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "MihomoProfileParserService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("CoreConfigurationService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("File.ReadAllText", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("RegionDisplayService.Instance.Resolve", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IMihomoProfileTextSource", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, RegionMetadata>", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the rule catalog service composes data through injected dependencies.</summary>
    [Fact]
    public void RuleCatalogService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "RuleCatalogService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("MihomoProfileParserService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LogStorageService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IRuleCatalogProfileRules", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IRuleCatalogHitStorage", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the proxy node catalog service receives active-profile and region dependencies from composition.</summary>
    [Fact]
    public void ProxyNodeCatalogService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProxyNodeCatalogService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("MihomoProfileParserService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("RegionDisplayService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProxyNodeCatalogProfileNodes", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, RegionMetadata>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the main window binds reading direction from localization instead of a hardcoded layout.</summary>
    [Fact]
    public void MainWindow_BindsLayoutDirectionFromLocalization()
    {
        string windowPath = FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs");
        string compositionPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Composition",
            "MainWindowComposition.cs");

        string windowCode = File.ReadAllText(windowPath);
        string compositionCode = File.ReadAllText(compositionPath);

        Assert.Contains("BindLayoutDirection((FrameworkElement)Content)", windowCode, StringComparison.Ordinal);
        Assert.Contains("FlowDirection.RightToLeft", compositionCode, StringComparison.Ordinal);
        Assert.Contains("LocalizationService.IsRightToLeft", compositionCode, StringComparison.Ordinal);
        Assert.Contains("root.Language = LocalizationService.ResolveResourceLanguageTag", compositionCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings language options are sourced from the centralized language catalog.</summary>
    [Fact]
    public void SettingsViewModel_UsesCentralizedSupportedLanguageList()
    {
        string viewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "SettingsViewModel.cs");
        string compositionPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Composition",
            "SettingsPageComposition.cs");

        string viewModelCode = File.ReadAllText(viewModelPath);
        string compositionCode = File.ReadAllText(compositionPath);

        Assert.Contains(
            "_supportedLanguages = Array.AsReadOnly(supportedLanguages.ToArray())",
            viewModelCode,
            StringComparison.Ordinal);
        Assert.DoesNotContain("using ClashSharp.Service", viewModelCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.", viewModelCode, StringComparison.Ordinal);
        Assert.Contains(
            "supportedLanguages: LocalizationService.GetSupportedLanguages().ToArray()",
            compositionCode,
            StringComparison.Ordinal);
    }

    /// <summary>Verifies settings view model helpers do not access the global localization singleton directly.</summary>
    [Fact]
    public void SettingsViewModel_DoesNotAccessLocalizationSingleton()
    {
        string viewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "SettingsViewModel.cs");

        string viewModelCode = File.ReadAllText(viewModelPath);

        Assert.DoesNotContain("LocalizationService.Instance.GetString", viewModelCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", viewModelCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies tray menu state construction receives localization from callers.</summary>
    [Fact]
    public void TrayMenuStateBuilder_UsesInjectedLocalizationOnly()
    {
        string builderPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "TrayMenuStateBuilder.cs");

        string builderCode = File.ReadAllText(builderPath);

        Assert.DoesNotContain("LocalizationService.Instance.GetString", builderCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", builderCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies custom accent colors update WinUI brush resources used by controls such as buttons.</summary>
    [Fact]
    public void AppThemeService_OverridesAccentBrushResources()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppThemeService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        foreach (string resourceKey in new[]
        {
            "AccentFillColorDefaultBrush",
            "AccentFillColorSecondaryBrush",
            "AccentFillColorTertiaryBrush",
            "AccentFillColorDisabledBrush",
            "AccentTextFillColorPrimaryBrush",
            "AccentTextFillColorSecondaryBrush",
            "AccentTextFillColorTertiaryBrush",
            "AccentTextFillColorDisabledBrush",
            "AccentButtonBackground",
            "AccentButtonBorderBrush",
            "AccentButtonBackgroundPointerOver",
            "AccentButtonBackgroundPressed",
            "AccentButtonForeground",
            "ToggleSwitchFillOn",
            "ToggleSwitchStrokeOn",
            "ToggleButtonBackgroundChecked",
            "SystemControlHighlightAccentBrush",
        })
        {
            Assert.Contains(resourceKey, serviceCode, StringComparison.Ordinal);
        }

        string resourceAdapter = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "WinUiAccentResourceStore.cs"));
        Assert.Contains("AccentRuntime.Apply", serviceCode, StringComparison.Ordinal);
        Assert.Contains("new SolidColorBrush", resourceAdapter, StringComparison.Ordinal);
    }

    /// <summary>Verifies region display names are resolved through localization keys.</summary>
    [Fact]
    public void RegionDisplayService_UsesLocalizedRegionNames()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "RegionDisplayService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        foreach (string literal in new[]
        {
            "\"中国大陆\"",
            "\"香港\"",
            "\"澳门\"",
            "\"台湾\"",
            "\"日本\"",
            "\"韩国\"",
            "\"新加坡\"",
            "\"美国\"",
            "\"英国\"",
            "\"德国\"",
            "\"法国\"",
            "\"中国香港\"",
            "\"中国澳门\"",
            "\"中国台湾\"",
        })
        {
            Assert.DoesNotContain(literal, serviceCode, StringComparison.Ordinal);
        }

        Assert.Contains("Region.US", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Region.MainlandChina.TW", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSettingsService.Instance.MainlandChinaFeatureMode", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies mainland China display filtering is not coupled directly to global settings.</summary>
    [Fact]
    public void MainlandChinaTextDisplayService_UsesInjectedSettings()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "MainlandChinaTextDisplayService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<MainlandChinaFeatureMode>", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<bool>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies active connection data stays independent from UI display services.</summary>
    [Fact]
    public void ActiveConnectionModel_DoesNotAccessDisplayServices()
    {
        string modelPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp.Core",
            "Domain",
            "Connections",
            "ActiveConnection.cs");

        string modelCode = File.ReadAllText(modelPath);

        Assert.DoesNotContain("ClashSharp.Service", modelCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MainlandChinaTextDisplayService", modelCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup conflict detection resolves user-facing text through an injected localizer.</summary>
    [Fact]
    public void StartupConflictDetectionService_UsesInjectedLocalization()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "StartupConflictDetectionService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowsProxyService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.GetProcessesByName", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("TcpListener", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("DefaultStartupConflictEnvironment", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IStartupConflictEnvironment", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings code-behind delegates connection testing to the view model.</summary>
    [Fact]
    public void SettingsCodeBehind_DoesNotOwnConnectionTestHttpRequest()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);
        string resultPanel = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Layout", "ConnectionTestResultsPanel.cs"));

        Assert.DoesNotContain("new HttpClient", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("HttpResponseMessage", settingsCode, StringComparison.Ordinal);
        Assert.Contains("RunConnectionTestAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("ConnectionTestResults.Children.Add(ConnectionTestResultsPanel.Build(", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_connectionTestDisplay = new(report, _getString)", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_connectionTestOperations.RunAsync", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowConnectionTestResultAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("GetConnectionTestSummaryStyle(report.SummaryState)", resultPanel, StringComparison.Ordinal);
        Assert.Contains("ConnectionTestSummaryState.AllPassed", resultPanel, StringComparison.Ordinal);
        Assert.Contains("ClashSuccessTextBlockStyle", resultPanel, StringComparison.Ordinal);
        Assert.Contains("ConnectionTestSummaryState.PartialFailed", resultPanel, StringComparison.Ordinal);
        Assert.Contains("ClashCautionTextBlockStyle", resultPanel, StringComparison.Ordinal);
        Assert.Contains("ConnectionTestSummaryState.AllFailed", resultPanel, StringComparison.Ordinal);
        Assert.Contains("ClashCriticalTextBlockStyle", resultPanel, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings code-behind delegates data-maintenance actions to the view model.</summary>
    [Fact]
    public void SettingsCodeBehind_DoesNotOwnDataMaintenanceActions()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);

        Assert.DoesNotContain("AppDataMaintenanceService.ResetAllSettings()", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("AppDataMaintenanceService.ClearAllData()", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSettingsService.Instance.DisplayLanguage", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_viewModel.ResetAllSettingsAsync(", settingsCode, StringComparison.Ordinal);
        Assert.Contains("await _viewModel.ClearAllDataAsync(cancellationToken)", settingsCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings code-behind delegates startup conflict detection to the view model.</summary>
    [Fact]
    public void SettingsCodeBehind_DoesNotOwnStartupConflictDetection()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);

        Assert.DoesNotContain("StartupConflictDetectionService.Instance.CheckConflicts(_viewModel.MixedPort)", settingsCode, StringComparison.Ordinal);
        Assert.Contains(
            "await _viewModel.CheckStartupConflictsAsync(cancellationToken)",
            settingsCode,
            StringComparison.Ordinal);
    }

    /// <summary>Verifies Windows diagnostic result messages use localization keys.</summary>
    [Fact]
    public void WindowsNetworkDiagnosticService_UsesLocalizedResultMessages()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "WindowsNetworkDiagnosticService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        foreach (string literal in new[]
        {
            "\"WSL 代理桥接已配置。\"",
            "\"WSL 已配置桥接，但用户代理环境变量未指向 Clash#。\"",
            "\"WSL 可用，但未配置代理桥接。\"",
            "\"WSL 不可用或未安装。\"",
            "\"终端代理环境变量已配置。\"",
            "\"终端代理环境变量未指向 Clash#。\"",
            "\"终端\"",
            "\"Microsoft Store 已允许访问本机代理。\"",
            "\"Microsoft Store 未配置本机代理访问豁免。\"",
        })
        {
            Assert.DoesNotContain(literal, serviceCode, StringComparison.Ordinal);
        }

        Assert.Contains("WindowsDiagnostic.Wsl.Ready", serviceCode, StringComparison.Ordinal);
        Assert.Contains("WindowsDiagnostic.Terminal.ProxyEnvironmentMissing", serviceCode, StringComparison.Ordinal);
        Assert.Contains("WindowsDiagnostic.MicrosoftStore.LoopbackMissing", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies Windows diagnostics use injected settings, environment, process, and localization dependencies.</summary>
    [Fact]
    public void WindowsNetworkDiagnosticService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "WindowsNetworkDiagnosticService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Environment.GetEnvironmentVariable", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Environment.SetEnvironmentVariable", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IWindowsDiagnosticSettings", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IWindowsDiagnosticEnvironment", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IWindowsDiagnosticProcessRunner", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the mihomo service manager uses the shared typed process boundary.</summary>
    [Fact]
    public void MihomoServiceManager_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "MihomoServiceManager.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("LocalizationService.Instance.GetString", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("CoreConfigurationService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MihomoCoreService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("new Process", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("IMihomoServiceCommandRunner", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ProcessStartInfo", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("WaitForExit", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProcessRunner", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ProcessRunOutcome", serviceCode, StringComparison.Ordinal);
        Assert.Contains("RunScQueryAsync", serviceCode, StringComparison.Ordinal);
        Assert.Contains("RunScStopElevatedAsync", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("IMihomoServiceDeploymentContext", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MihomoServiceBinaryTrustValidator", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the shared Windows runner uses argument lists, parallel drains, and tree termination.</summary>
    [Fact]
    public void WindowsProcessRunner_UsesSafeBoundedExecutionPrimitives()
    {
        string runnerPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp.Infrastructure",
            "Processes",
            "WindowsProcessRunner.cs");

        string runnerCode = File.ReadAllText(runnerPath);

        Assert.Contains("ArgumentList.Add", runnerCode, StringComparison.Ordinal);
        Assert.Contains("StandardOutput.ReadToEndAsync", runnerCode, StringComparison.Ordinal);
        Assert.Contains("StandardError.ReadToEndAsync", runnerCode, StringComparison.Ordinal);
        Assert.Contains("Task.WhenAny", runnerCode, StringComparison.Ordinal);
        Assert.Contains("Kill(entireProcessTree: true)", runnerCode, StringComparison.Ordinal);
        Assert.Contains("WaitForExitAsync", runnerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("string.Join", runnerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("startInfo.Arguments", runnerCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies mihomo startup diagnostics use the bounded concurrent buffer and final stream drain.</summary>
    [Fact]
    public void MihomoCoreStartup_UsesBoundedCompletedDiagnosticSnapshot()
    {
        string servicePath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Service",
            "MihomoCoreService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.Contains("ConcurrentBoundedTextBuffer", serviceCode, StringComparison.Ordinal);
        Assert.Contains("startupOutput.Complete()", serviceCode, StringComparison.Ordinal);
        Assert.Contains("startupOutput.Snapshot()", serviceCode, StringComparison.Ordinal);
        Assert.Contains("process.WaitForExit();", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("StringBuilder", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("AppendStartupLine", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the Windows service host registers with the SCM service name, not the display name.</summary>
    [Fact]
    public void MihomoServiceHost_UsesScmServiceName()
    {
        string hostPath = FindSourceFile("ClashSharp", "ClashSharp.MihomoService", "Program.cs");

        string hostCode = File.ReadAllText(hostPath);

        Assert.Contains("ServiceName = \"ClashSharpMihomo\"", hostCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ServiceName = \"Clash# Mihomo Service\"", hostCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup recovery failure reporting uses a localization key.</summary>
    [Fact]
    public void ProxyRecoveryStartupStep_UsesLocalizedFailureMessage()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProxyRecoveryService.cs");
        string recoveryStepPath = FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Startup", "ProxyRecoveryStartupStep.cs");

        string serviceCode = File.ReadAllText(servicePath);
        string recoveryStepCode = File.ReadAllText(recoveryStepPath);

        foreach (string literal in new[]
        {
            "\"Startup stale-proxy check is disabled.\"",
            "\"No stale Clash# proxy state was detected.\"",
            "\"Windows proxy was disabled because stale Clash# proxy state was detected.\"",
            "\"Stale Clash# proxy state was detected, but recovery policy is set to do nothing.\"",
            "\"Startup proxy recovery failed.\"",
        })
        {
            Assert.DoesNotContain(literal, serviceCode, StringComparison.Ordinal);
            Assert.DoesNotContain(literal, recoveryStepCode, StringComparison.Ordinal);
        }

        Assert.Contains("ProxyRecovery.StartupFailed", recoveryStepCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies stale proxy inspection remains read-only outside the mutation coordinator.</summary>
    [Fact]
    public void ProxyRecoveryService_IsReadOnlyProbe()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProxyRecoveryService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowsProxyService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("NetworkTakeoverService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyStartupRecoveryIfNeeded", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("DisableProxy", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IsStaleClashProxy", serviceCode, StringComparison.Ordinal);
        Assert.Contains("BuildLoopbackProxyServer", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies every primary network entry point delegates to the durable network coordinator.</summary>
    [Fact]
    public void PrimaryNetworkEntryPoints_UseDurableCoordinator()
    {
        string mainWindow = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs"));
        string proxyRecoveryStep = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Startup", "ProxyRecoveryStartupStep.cs"));
        string fallbackStep = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Startup", "StartupRestoreFallbackStep.cs"));
        string startupBehaviorStep = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Startup", "StartupNetworkBehaviorStep.cs"));
        string startupConflictStep = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Startup", "StartupConflictProbeStep.cs"));
        string applicationActions = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "ApplicationActionService.cs"));
        string masterControl = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs"));
        string trayFactory = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "TrayCommandServiceFactory.cs"));
        string startupConflictFactory = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "StartupConflictDetectionServiceFactory.cs"));

        foreach (string source in new[]
        {
            mainWindow,
            proxyRecoveryStep,
            fallbackStep,
            applicationActions,
            masterControl,
            trayFactory,
            startupConflictFactory,
        })
        {
            Assert.DoesNotContain("NetworkTakeoverService.Instance", source, StringComparison.Ordinal);
            Assert.DoesNotContain("ProxyRecoveryService.Instance", source, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Task.Run", proxyRecoveryStep, StringComparison.Ordinal);
        Assert.Contains("NetworkMaintenanceCoordinator", proxyRecoveryStep, StringComparison.Ordinal);
        Assert.Contains("NetworkMaintenanceCoordinator", fallbackStep, StringComparison.Ordinal);
        Assert.Contains("NetworkMaintenanceCoordinator", applicationActions, StringComparison.Ordinal);
        string maintenance = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp.Application", "Network", "NetworkMaintenanceCoordinator.cs"));
        Assert.Contains("admission.CloseAndDrainAsync", maintenance, StringComparison.Ordinal);
        Assert.Contains("network.ApplyAdmittedAsync", maintenance, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowsProxyService.Instance.DisableProxy", startupConflictFactory, StringComparison.Ordinal);
        Assert.Contains("DisableWindowsProxyAsync", applicationActions, StringComparison.Ordinal);
        Assert.Contains("NetworkTransitionFailedException", startupBehaviorStep, StringComparison.Ordinal);
        Assert.Contains("HasBlockingConflicts", startupBehaviorStep, StringComparison.Ordinal);
        Assert.Contains("Capture", startupConflictStep, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupConflictDetectionService.Instance.CheckConflicts", mainWindow, StringComparison.Ordinal);
        Assert.Contains("MutationOutcome.RecoveryRequired", startupBehaviorStep, StringComparison.Ordinal);
        Assert.Contains("StartupStepResult.Fatal", startupBehaviorStep, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupNetworkBehavior_PreservesStableCodeForNonRecoveryFailure()
    {
        string source = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "AppHost",
            "Startup",
            "StartupNetworkBehaviorStep.cs"));
        int typedCatchStart = source.IndexOf(
            "catch (NetworkTransitionFailedException exception)",
            StringComparison.Ordinal);
        Assert.True(typedCatchStart >= 0);
        int genericCatchStart = source.IndexOf(
            "catch (Exception exception)",
            typedCatchStart,
            StringComparison.Ordinal);
        Assert.True(genericCatchStart > typedCatchStart);
        string typedFailurePolicy = source[typedCatchStart..genericCatchStart];

        Assert.Contains("exception.ErrorCode", typedFailurePolicy, StringComparison.Ordinal);
        Assert.Contains("StartupStepResult.Fatal", typedFailurePolicy, StringComparison.Ordinal);
        Assert.Contains("StartupStepResult.Warning", typedFailurePolicy, StringComparison.Ordinal);
    }

    /// <summary>Verifies process shutdown is owned by the awaited lifecycle and outer request channel.</summary>
    [Fact]
    public void RuntimeShutdown_UsesAwaitedCoordinatorWithoutWindowOrServiceBypasses()
    {
        string application = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));
        string mainWindow = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs"));
        string lifecycle = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp.Application",
            "Lifecycle",
            "RuntimeLifecycleCoordinator.cs"));
        string hostFactory = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "AppHost",
            "ClashSharpAppHostFactory.cs"));
        string applicationActions = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Service",
            "ApplicationActionService.cs"));

        Assert.Contains("ApplicationLifetimeRequestChannel", application, StringComparison.Ordinal);
        Assert.Contains("ProcessLifetimeRunner", application, StringComparison.Ordinal);
        Assert.Contains("RuntimeLifecycleCoordinator", lifecycle, StringComparison.Ordinal);
        Assert.Contains("PreparedForHostDisposal", lifecycle, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Delete", lifecycle, StringComparison.Ordinal);
        Assert.DoesNotContain("ResetAll", lifecycle, StringComparison.Ordinal);
        Assert.DoesNotContain("RuntimeShutdownService", application, StringComparison.Ordinal);
        Assert.DoesNotContain("RuntimeShutdownService", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\bEnvironment\s*\.\s*Exit\s*\(", application);
        Assert.DoesNotContain("Close();", mainWindow, StringComparison.Ordinal);
        Assert.Contains("_applicationLifecycle.RequestExit", mainWindow, StringComparison.Ordinal);
        Assert.Contains("IApplicationShutdownCoordinator", hostFactory, StringComparison.Ordinal);
        Assert.Contains("RuntimeLifecycleCoordinator", hostFactory, StringComparison.Ordinal);
        Assert.DoesNotContain("App.MainWindow?.Close", hostFactory, StringComparison.Ordinal);
        Assert.Contains("_lifecycle.RequestExit", applicationActions, StringComparison.Ordinal);
    }

    /// <summary>Guards the WinUI handoff that makes a failed shutdown request retryable.</summary>
    [Fact]
    public void FailedRuntimeShutdown_ReleasesAppAndWindowRequestStateForRetry()
    {
        string application = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));
        string mainWindow = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs"));

        Assert.Contains("RetryFailedRequestAsync", application, StringComparison.Ordinal);
        Assert.Contains("NotifyExitRequestFailed", application, StringComparison.Ordinal);
        Assert.Contains("ReleaseShutdownAttempt", application, StringComparison.Ordinal);
        Assert.Contains(
            "catch (ApplicationHostDisposalException exception)",
            application,
            StringComparison.Ordinal);
        Assert.Contains("TryLogTerminalHostDisposalFailure", application, StringComparison.Ordinal);
        Assert.Contains("TryResumePendingMainWindowStartup", application, StringComparison.Ordinal);
        Assert.Contains("_lifetimeRunner.CanResumeAttachedHost", application, StringComparison.Ordinal);
        Assert.Contains(
            "CompleteLifetimeRequestWithoutDispatcherAsync",
            application,
            StringComparison.Ordinal);
        Assert.Contains(
            "StopHostWithoutDispatcherAsync",
            application,
            StringComparison.Ordinal);
        Assert.Contains(
            "await ForceExitStoppedHostOnDispatcherAsync(dispatcherQueue, request)",
            application,
            StringComparison.Ordinal);
        Assert.Contains(
            "() => ForceExitAfterShutdownFailureAsync(request)",
            application,
            StringComparison.Ordinal);
        Assert.Contains(
            "StartupCompletionFailurePolicy.IsRecoverable(exception)",
            application,
            StringComparison.Ordinal);
        Assert.Contains(
            "ShowStartupFailure(\"startup-deferred-completion-failed\")",
            application,
            StringComparison.Ordinal);
        Assert.Contains("_startupCompletion.Abandon()", application, StringComparison.Ordinal);
        Assert.Contains("NotifyExitRequestFailed", mainWindow, StringComparison.Ordinal);
        Assert.Contains("_exitRequested = false", mainWindow, StringComparison.Ordinal);
        Assert.Contains("_applicationLifecycle.RequestExit(source)", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotContain("NotifyExitRequestFailed(exception.Message)", application, StringComparison.Ordinal);
    }

    /// <summary>Guards dispatcher rejection against invoking WinUI objects from the consumer thread.</summary>
    [Fact]
    public void DispatcherRejectedTerminalExit_UsesNonUiAwaitedFallback()
    {
        string application = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));
        const string methodMarker =
            "private async Task ReleaseStoppedHostWithoutDispatcherAsync(";
        int methodStart = application.IndexOf(methodMarker, StringComparison.Ordinal);

        Assert.True(methodStart >= 0, "The non-UI dispatcher fallback must remain explicit.");
        int methodEnd = application.IndexOf(
            "\n    private ",
            methodStart + methodMarker.Length,
            StringComparison.Ordinal);
        Assert.True(methodEnd > methodStart, "The non-UI dispatcher fallback body was not found.");
        string fallback = application[methodStart..methodEnd];

        Assert.Contains(
            "() => ReleaseStoppedHostWithoutDispatcherAsync(request)",
            application,
            StringComparison.Ordinal);
        Assert.Contains(
            "await CompleteStartupDiagnosticsAsync().ConfigureAwait(false)",
            fallback,
            StringComparison.Ordinal);
        Assert.Contains("ReleasePrimaryInstanceOwnership", fallback, StringComparison.Ordinal);
        Assert.Contains(
            "TryLogDispatcherUnavailableShutdown",
            fallback,
            StringComparison.Ordinal);
        Assert.DoesNotContain("TryLogForcedShutdown", fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("_mainWindow", fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("ApproveWindowCloseForApplicationExit", fallback, StringComparison.Ordinal);
        Assert.DoesNotContain("Exit()", fallback, StringComparison.Ordinal);
    }

    /// <summary>Guards the long-lived lifetime consumer against unobserved task faults.</summary>
    [Fact]
    public void LifetimeRequestConsumer_IsAwaitedByLaunchBoundary()
    {
        string application = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));
        const string methodMarker =
            "private async Task AwaitLifetimeRequestConsumerAsync(";
        int methodStart = application.IndexOf(methodMarker, StringComparison.Ordinal);

        Assert.True(methodStart >= 0, "The owned consumer await boundary must remain explicit.");
        int methodEnd = application.IndexOf(
            "\n    private ",
            methodStart + methodMarker.Length,
            StringComparison.Ordinal);
        Assert.True(methodEnd > methodStart, "The owned consumer await boundary was not found.");
        string observer = application[methodStart..methodEnd];

        Assert.True(
            CountOccurrences(application, "await AwaitLifetimeRequestConsumerAsync(") >= 2,
            "Every launch path that owns the consumer must await it.");
        Assert.Contains(
            "await consumer.ConfigureAwait(false)",
            observer,
            StringComparison.Ordinal);
        Assert.Contains("finally", observer, StringComparison.Ordinal);
        Assert.Contains("_lifetimeRequestConsumer = null", observer, StringComparison.Ordinal);
    }

    /// <summary>Guards startup-close and headless-fatal paths against leaving a windowless primary process.</summary>
    [Fact]
    public void HeadlessStartupOutcomes_ExitWithoutRecreatingAWindowOverUserIntent()
    {
        string application = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));
        string mainWindow = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "MainWindow.xaml.cs"));

        Assert.Contains(
            "result.Disposition == ApplicationLaunchDisposition.Fatal && _startupShellSuppressed",
            application,
            StringComparison.Ordinal);
        Assert.Contains("StopAndExitHeadlessAsync", application, StringComparison.Ordinal);
        Assert.Contains("ForceExitAfterShutdownFailure", application, StringComparison.Ordinal);
        Assert.Contains("_lifetimeRequests.HasAcceptedRequest", application, StringComparison.Ordinal);
        Assert.Contains("AwaitLifetimeRequestConsumerAsync", application, StringComparison.Ordinal);
        Assert.Contains(
            "StartupExceptionDiagnostics.FormatDebugMessage(exception)",
            application,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "$\"ClashSharp startup failed: {exception}\"",
            application,
            StringComparison.Ordinal);
        Assert.Contains("_startupLifetimeRequests.TryRequest(", mainWindow, StringComparison.Ordinal);
        Assert.Contains(
            "ApplicationLifetimeRequest.Exit(\"startup-shell\")",
            mainWindow,
            StringComparison.Ordinal);
        Assert.Contains("args.Cancel = true", mainWindow, StringComparison.Ordinal);
        Assert.Contains("ApproveApplicationExit", mainWindow, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "string.IsNullOrWhiteSpace(exception.Message)",
            application,
            StringComparison.Ordinal);
    }

    /// <summary>Guards the restore helper's preservation of the completed recovery result.</summary>
    [Fact]
    public void StartupRestoreFallback_UsesDedicatedFinalShutdownPolicy()
    {
        string app = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));
        string hostFactory = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "AppHost",
            "ClashSharpAppHostFactory.cs"));

        Assert.Contains("ClashSharpAppHostFactory.Build(launchRequest", app, StringComparison.Ordinal);
        Assert.Contains("StartupRestoreFallbackService.HelperArgument", hostFactory, StringComparison.Ordinal);
        Assert.Contains("RuntimeShutdownNetworkPolicy.PreserveCurrentState", hostFactory, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup launch synchronization composes Windows startup task and logging through injected boundaries.</summary>
    [Fact]
    public void StartupLaunchService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "StartupLaunchService.cs");
        string factoryPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Service",
            "StartupLaunchServiceFactory.cs");

        string serviceCode = File.ReadAllText(servicePath);
        string factoryCode = File.ReadAllText(factoryPath);

        Assert.DoesNotContain("Windows.ApplicationModel", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupTask.GetAsync", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LogStorageService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Failed to update launch-at-startup setting.\"", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IStartupLaunchTaskProvider", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IStartupLaunchTask", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IStartupLaunchLog", serviceCode, StringComparison.Ordinal);
        Assert.Contains("StartupLaunch.UpdateFailed", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
        Assert.Contains(
            "Task<StartupLaunchTaskState> RequestEnableAsync()",
            serviceCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "StartupTaskState state = await task.RequestEnableAsync();",
            factoryCode,
            StringComparison.Ordinal);
        Assert.Contains("return NormalizeState(state);", factoryCode, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupLaunchService Instance", factoryCode, StringComparison.Ordinal);
    }

    /// <summary>Guards startup actions as authority-owned commands that report applied only after platform verification.</summary>
    [Fact]
    public void StartupLaunchUpdates_VerifyPlatformBeforeReportingApplied()
    {
        string serviceCode = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "Service", "StartupLaunchService.cs"));
        string actionService = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "Service", "ApplicationActionService.cs"));
        string triggerAdapter = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "Service", "TriggerActionRuntimeAdapter.cs"));
        string hostFactory = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "ClashSharpAppHostFactory.cs"));

        Assert.Contains(
            "SetEnabledAsync(bool isEnabled, CancellationToken cancellationToken)",
            serviceCode,
            StringComparison.Ordinal);
        Assert.Contains("StartupLaunchUpdateException", serviceCode, StringComparison.Ordinal);
        Assert.Contains("StartupLaunchUpdateFailure.EnableDenied", serviceCode, StringComparison.Ordinal);
        Assert.Contains("StartupLaunchUpdateFailure.UnsupportedState", serviceCode, StringComparison.Ordinal);
        Assert.Contains("StartupLaunchUpdateFailure.VerificationFailed", serviceCode, StringComparison.Ordinal);
        Assert.Contains(
            "verifiedTask.State != StartupLaunchTaskState.Enabled",
            serviceCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "verifiedTask.State != StartupLaunchTaskState.Disabled",
            serviceCode,
            StringComparison.Ordinal);

        string participant = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Settings", "StartupTaskSettingsParticipant.cs"));
        string session = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp.Application", "Settings", "SettingsAuthoritySession.Application.cs"));
        Assert.Contains("_settings.ApplyRuntimeChangesAsync", actionService, StringComparison.Ordinal);
        Assert.Contains("_startup.TryGetStateAsync", participant, StringComparison.Ordinal);
        Assert.Contains("_startup.SetEnabledAsync", participant, StringComparison.Ordinal);
        int platformUpdate = session.IndexOf("await participant.ApplyAsync", StringComparison.Ordinal);
        int platformVerification = session.IndexOf("await TryProbeAsync", platformUpdate, StringComparison.Ordinal);
        Assert.True(platformUpdate >= 0 && platformVerification > platformUpdate);
        Assert.True(session.IndexOf("_batches.CompleteAttempt", platformVerification, StringComparison.Ordinal) > platformVerification);
        Assert.DoesNotMatch(@"_settings\.LaunchAtStartupEnabled\s*=(?!=)", actionService);
        Assert.Contains("StartupLaunchService startupLaunch", actionService, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupLaunchService.Instance", actionService, StringComparison.Ordinal);

        Assert.Contains(
            "_settings.ApplyRuntimeChangesAdmittedAsync",
            triggerAdapter,
            StringComparison.Ordinal);
        Assert.DoesNotMatch(@"_settings\.LaunchAtStartupEnabled\s*=(?!=)", triggerAdapter);
        Assert.Contains("AddSingleton<IRuntimeSettingsAuthority>", hostFactory, StringComparison.Ordinal);

        Assert.Contains(
            "StartupLaunchServiceFactory.CreateDefault()",
            hostFactory,
            StringComparison.Ordinal);
        Assert.Contains(
            "provider.GetRequiredService<StartupLaunchService>()",
            hostFactory,
            StringComparison.Ordinal);
    }

    /// <summary>Verifies proxy latency orchestration receives storage and TCP probing through injected boundaries.</summary>
    [Fact]
    public void ProxyLatencyService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProxyLatencyService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("LogStorageService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("new TcpClient", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Stopwatch.StartNew", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProxyLatencyStorage", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IProxyLatencyProbe", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies destructive data maintenance composes storage, runtime, and file cleanup through injected boundaries.</summary>
    [Fact]
    public void AppDataMaintenanceService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppDataMaintenanceService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("RuntimeShutdownService.Shutdown", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LogStorageService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ProfileCatalogService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("AppDataPathService.ResolveLocalDataDirectory", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Log storage could not be cleared before data deletion.\"", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IAppDataMaintenanceSettings", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IAppDataMaintenanceRuntime", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IAppDataMaintenanceLogStorage", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IAppDataMaintenanceLocalDataStore", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IAppDataMaintenanceProfileCatalog", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Maintenance.LogClearFailed", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies connection sampling composes settings, mihomo reads, storage, and localized logs through injected boundaries.</summary>
    [Fact]
    public void ConnectionSamplingService_UsesInjectedDependencies()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ConnectionSamplingService.cs");

        string serviceCode = File.ReadAllText(servicePath);

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MihomoConnectionService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("LogStorageService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Task.Run", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("RestartWhenStopped", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("_samplingTask", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Background connection sampling recovered.\"", serviceCode, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Background connection sampling failed.\"", serviceCode, StringComparison.Ordinal);
        Assert.Contains(": IRuntimeParticipant", serviceCode, StringComparison.Ordinal);
        Assert.Contains("SupervisedLoop", serviceCode, StringComparison.Ordinal);
        Assert.Contains("RestartFromSettingsAsync", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IConnectionSamplingSettings", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IConnectionSamplingSource", serviceCode, StringComparison.Ordinal);
        Assert.Contains("IConnectionSamplingStorage", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ConnectionSampling.Failed", serviceCode, StringComparison.Ordinal);
        Assert.Contains("ConnectionSampling.Recovered", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies log storage receives active profile context through an injected function.</summary>
    [Fact]
    public void LogStorageService_UsesInjectedActiveProfile()
    {
        string servicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "LogStorageService.cs");

        string serviceCode = ClashSharp.Tests.Architecture.PartialTypeSource.Read(Path.GetDirectoryName(servicePath)!, "LogStorageService");

        Assert.DoesNotContain("AppSettingsService.Instance", serviceCode, StringComparison.Ordinal);
        Assert.Contains("Func<string>", serviceCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies mainland China feature settings split display level from URL blocking.</summary>
    [Fact]
    public void SettingsXaml_UsesMainlandChinaFeatureModeSelector()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.Contains("x:Name=\"MainlandChinaFeatureModeBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding MainlandChinaFeatureModeOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"{Binding MainlandChinaDisabledText}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"MainlandChinaAllItem\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"MainlandChinaUrlBlockingToggle\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ShowMainlandChinaUnfriendlyListButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("MainlandChinaDisplayToggle", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the mainland China URL blocking row no longer exposes a blocked-URL viewer.</summary>
    [Fact]
    public void SettingsCodeBehind_DoesNotShowMainlandChinaBlockedUrlViewer()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);

        Assert.DoesNotContain("ShowMainlandChinaUnfriendlyListButton_Click", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MainlandChinaTextDisplayService.GetUnfriendlyDisplayList()", settingsCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies language and recovery combo boxes use bindable option lists instead of empty ComboBoxItem bindings.</summary>
    [Fact]
    public void SettingsXaml_UsesOptionListsForComboBoxes()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.Contains("x:Name=\"LanguageBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding DisplayLanguageOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AppThemeModeBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding AppThemeModeOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AppAccentColorRow\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AppAccentColorModeBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding AppAccentColorModeOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AppAccentColorSwatchButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Click=\"AppAccentColorSwatchButton_Click\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Converter={StaticResource HexColorBrushConverter}", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("BooleanToVisibilityConverter", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Visibility=\"{Binding IsCustomAccentColorSelected, Converter={StaticResource BooleanToVisibilityConverter}}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"AppAccentColorPickerButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<FontIcon Glyph=\"&#xE790;\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"{Binding AppAccentColorPickText}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding StartupBehaviorModeOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ItemsSource=\"{Binding ProxyRecoveryModeOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ProxyRecoveryModeBox", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"{Binding ProxyRecoveryIgnoreText}\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies theme color settings stay with display settings before startup settings begin.</summary>
    [Fact]
    public void SettingsXaml_PlacesAccentColorWithDisplaySettings()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        int appThemeIndex = settingsXaml.IndexOf("x:Name=\"AppThemeModeRow\"", StringComparison.Ordinal);
        int accentColorIndex = settingsXaml.IndexOf("x:Name=\"AppAccentColorRow\"", StringComparison.Ordinal);
        int startupSectionIndex = settingsXaml.IndexOf("x:Name=\"StartupSectionTitleText\"", StringComparison.Ordinal);

        Assert.True(appThemeIndex >= 0, "Display style row is missing.");
        Assert.True(accentColorIndex > appThemeIndex, "Accent color row must follow display style.");
        Assert.True(startupSectionIndex > accentColorIndex, "Startup section must follow display settings.");
    }

    /// <summary>Verifies settings groups follow the operational workflow and keep data maintenance last.</summary>
    [Fact]
    public void SettingsXaml_OrdersGroupsByOperationalFlowAndKeepsDataLast()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        string[] sectionNames =
        [
            "LanguageSectionTitleText",
            "StartupSectionTitleText",
            "ProxySectionTitleText",
            "WindowsNativeSectionTitleText",
            "NotificationSectionTitleText",
            "TriggerSectionTitleText",
            "TraySectionTitleText",
            "MainlandChinaSectionTitleText",
            "DataSectionTitleText",
        ];

        int previousIndex = -1;
        foreach (string sectionName in sectionNames)
        {
            int sectionIndex = settingsXaml.IndexOf($"x:Name=\"{sectionName}\"", StringComparison.Ordinal);
            Assert.True(sectionIndex >= 0, $"{sectionName} is missing.");
            Assert.True(sectionIndex > previousIndex, $"{sectionName} is out of order.");
            previousIndex = sectionIndex;
        }
    }

    /// <summary>Verifies the accent color picker is centered without a redundant restart dialog after saving.</summary>
    [Fact]
    public void SettingsCodeBehind_CentersAccentColorPickerWithoutRedundantRestartDialog()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);
        string editors = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "SettingsPreferenceEditors.cs"));

        Assert.Contains("_preferenceEditors.EditAccentAsync(GetDialogXamlRoot(), token)", settingsCode, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Center", editors, StringComparison.Ordinal);
        Assert.Contains("VerticalAlignment = VerticalAlignment.Center", editors, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowRestartRequiredDialogAsync", editors, StringComparison.Ordinal);
        Assert.Contains("VerticalScrollMode = ScrollMode.Enabled", editors, StringComparison.Ordinal);
        Assert.Contains("AccentColorScrollViewer", editors, StringComparison.Ordinal);
        Assert.Contains("xamlRoot.Changed -= UpdatePickerViewport", editors, StringComparison.Ordinal);
        Assert.DoesNotContain("MaxHeight = 180", editors, StringComparison.Ordinal);
    }

    /// <summary>Verifies each settings group exposes a compact right-aligned reset-to-defaults text action.</summary>
    [Fact]
    public void SettingsXaml_UsesCompactGroupResetLinks()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        string[] resetLinkNames =
        [
            "ResetBasicSettingsLink",
            "ResetUnitsSettingsLink",
            "ResetStartupSettingsLink",
            "ResetNotificationSettingsLink",
            "ResetTriggerSettingsLink",
            "ResetTraySettingsLink",
            "ResetProxySettingsLink",
            "ResetWindowsNativeSettingsLink",
            "ResetMainlandChinaSettingsLink",
        ];

        foreach (string resetLinkName in resetLinkNames)
        {
            Assert.Contains($"x:Name=\"{resetLinkName}\"", settingsXaml, StringComparison.Ordinal);
        }

        Assert.Equal(resetLinkNames.Length, CountOccurrences(settingsXaml, "Content=\"{Binding ResetGroupToDefaultsText}\""));
        Assert.Contains("HorizontalAlignment=\"Right\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ResetGroupSettingsRow\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies group reset actions share one confirmation dialog path before applying defaults.</summary>
    [Fact]
    public void SettingsCodeBehind_UsesSharedGroupResetConfirmation()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);
        string confirmation = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "SettingsConfirmationDialog.cs"));

        Assert.Contains("ResetSettingsGroupAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("ResetGroupConfirmTitleText", confirmation, StringComparison.Ordinal);
        Assert.Contains("ResetGroupConfirmMessageText", confirmation, StringComparison.Ordinal);
        Assert.Contains("ResetGroupServiceDeploymentNoteText", confirmation, StringComparison.Ordinal);
        Assert.Contains("ResetBasicSettingsButton_Click", settingsCode, StringComparison.Ordinal);
        Assert.Contains("ResetProxySettingsButton_Click", settingsCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies trigger behavior is controlled from settings while the trigger page stays task-focused.</summary>
    [Fact]
    public void SettingsXaml_UsesTriggerSettingsGroup()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "SettingsViewModel.cs");
        string appSettingsPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppSettingsService.cs");
        string triggerViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "TriggersViewModel.cs");
        string triggerFactoryPath = FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Composition", "TriggerPresentationFactory.cs");
        string triggerViewPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml");
        string triggerCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsViewModel = File.ReadAllText(settingsViewModelPath);
        string appSettings = File.ReadAllText(appSettingsPath);
        string triggerViewModel = File.ReadAllText(triggerViewModelPath);
        string triggerFactory = File.ReadAllText(triggerFactoryPath);
        string triggerView = File.ReadAllText(triggerViewPath);
        string triggerCode = File.ReadAllText(triggerCodePath);

        Assert.Contains("TriggerSectionTitleText", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("TriggersEnabledRow", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("TriggerNotificationsEnabledRow", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ResetTriggerSettingsLink", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("TriggerNotificationsEnabled", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("TriggerNotificationsEnabled", appSettings, StringComparison.Ordinal);
        Assert.Contains("TriggersEnabled", appSettings, StringComparison.Ordinal);
        Assert.Contains("ITriggerPresentationSettings", triggerViewModel, StringComparison.Ordinal);
        Assert.Contains("SetAllTasksEnabledAsync", triggerViewModel, StringComparison.Ordinal);
        Assert.Contains("AppSettingsService", triggerFactory, StringComparison.Ordinal);
        Assert.Contains("_settings.TriggersEnabled", triggerFactory, StringComparison.Ordinal);
        Assert.Contains("ITriggerDefinitionStore", triggerFactory, StringComparison.Ordinal);
        Assert.Contains("CanEditTriggers", triggerView, StringComparison.Ordinal);
        Assert.DoesNotContain("TriggersEnabledSwitch", triggerView, StringComparison.Ordinal);
        Assert.Contains("TriggerListHost", triggerView, StringComparison.Ordinal);
        Assert.Contains("TriggerEditorHost", triggerView, StringComparison.Ordinal);
        Assert.Contains("ChooseTriggerConditionButton", triggerView, StringComparison.Ordinal);
        Assert.Contains("ChooseTriggerActionButton", triggerView, StringComparison.Ordinal);
        Assert.Contains("_viewModel.BeginCreate()", triggerCode, StringComparison.Ordinal);
        Assert.Contains("editor.SaveAsync", triggerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("new TriggerTaskDefinition", triggerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowTriggerNameStepAsync", triggerCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies taskbar tray behavior is configured through its own settings group.</summary>
    [Fact]
    public void SettingsXaml_UsesTaskbarTraySettingsGroup()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");
        string settingsViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "SettingsViewModel.cs");
        string appSettingsPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppSettingsService.cs");
        string systemTrayPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "SystemTrayService.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsCode = File.ReadAllText(settingsCodePath);
        string editors = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "SettingsPreferenceEditors.cs"));
        string settingsViewModel = File.ReadAllText(settingsViewModelPath);
        string appSettings = File.ReadAllText(appSettingsPath);
        string systemTray = File.ReadAllText(systemTrayPath);

        Assert.Contains("TraySectionTitleText", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("TrayFadeInactiveIconRow", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("TrayFadeInactiveIconToggle", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("TrayUseMonochromeInactiveIconRow", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("TrayVisibleFeaturesRow", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("EditTrayVisibleFeaturesButton_Click", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ResetTraySettingsLink", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("SearchableOptionList", editors, StringComparison.Ordinal);
        Assert.Contains("await viewModel.ApplyTrayVisibleFeatureIdsAsync", editors, StringComparison.Ordinal);
        Assert.Contains("CloseBehaviorModeOptions", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("TrayVisibleFeatureSummaryText", settingsViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("TrayFadeInactiveIconTitleText", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("TrayVisibleFeatureIds", appSettings, StringComparison.Ordinal);
        Assert.Contains("CloseBehaviorMode", appSettings, StringComparison.Ordinal);
        Assert.DoesNotContain("fade: AppSettingsService.Instance.TrayFadeInactiveIcon", systemTray, StringComparison.Ordinal);
        Assert.DoesNotContain("color.A * 0.55d", systemTray, StringComparison.Ordinal);
        Assert.Contains("TrayIconVisualStateResolver.Resolve", systemTray, StringComparison.Ordinal);
        Assert.Contains("Logo.Inactive.ico", systemTray, StringComparison.Ordinal);
        Assert.Contains("Logo.SystemProxy.ico", systemTray, StringComparison.Ordinal);
        Assert.Contains("Logo.Tun.ico", systemTray, StringComparison.Ordinal);
        Assert.Contains("TryReplaceTrayIcon(NimModify)", systemTray, StringComparison.Ordinal);
        Assert.Contains("TryReplaceTrayIcon(NimAdd)", systemTray, StringComparison.Ordinal);
        Assert.Contains("TryAddCurrentTrayIcon", systemTray, StringComparison.Ordinal);
        Assert.Contains("ResolveCurrentVisualState()", systemTray, StringComparison.Ordinal);
        Assert.Contains("TryDisposeIcon(nextIcon)", systemTray, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateInactiveBitmap", systemTray, StringComparison.Ordinal);
        Assert.Contains("Toggled=\"PreferenceToggle_Toggled\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("\"TriggersEnabledToggle\" => (SettingsRegistry.Keys.TriggersEnabled", settingsCode, StringComparison.Ordinal);
        Assert.Contains("\"TrayUseMonochromeInactiveIconToggle\" => (SettingsRegistry.Keys.TrayUseMonochromeInactiveIcon", settingsCode, StringComparison.Ordinal);
        Assert.Contains("Mode=OneWay", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ConfirmRestartRequiredSettingChangeAsync", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Settings.RestartSettingConfirm.Title", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("IsTrayIconRestartPending", settingsViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "$\"{_getString(\"Settings.Tray.MonochromeInactiveIcon.Title\")}*\"",
            settingsViewModel,
            StringComparison.Ordinal);

        int traySectionIndex = settingsXaml.IndexOf("x:Name=\"TraySectionTitleText\"", StringComparison.Ordinal);
        int closeBehaviorIndex = settingsXaml.IndexOf("x:Name=\"CloseBehaviorModeRow\"", StringComparison.Ordinal);
        Assert.True(closeBehaviorIndex >= 0, "Close behavior row is missing.");
        Assert.True(closeBehaviorIndex < traySectionIndex, "Close behavior is a basic window behavior and must not live in the tray group.");
        Assert.DoesNotContain("CloseBehaviorDefaultMinimizeToTray", settingsViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("DefaultMinimizeToTray", appSettings, StringComparison.Ordinal);
    }

    /// <summary>Verifies proxy startup controls include conflict checks, startup behavior, and no TUN fallback switch.</summary>
    [Fact]
    public void SettingsXaml_UsesStartupControlsAndRemovesTunFallback()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        int startupSectionIndex = settingsXaml.IndexOf("x:Name=\"StartupSectionTitleText\"", StringComparison.Ordinal);
        int launchIndex = settingsXaml.IndexOf("x:Name=\"LaunchAtStartupRow\"", StringComparison.Ordinal);
        int manualConflictIndex = settingsXaml.IndexOf("x:Name=\"CheckStartupConflictsRow\"", StringComparison.Ordinal);
        int autoConflictIndex = settingsXaml.IndexOf("x:Name=\"StartupConflictCheckRow\"", StringComparison.Ordinal);
        int guideIndex = settingsXaml.IndexOf("x:Name=\"ShowStartupGuideRow\"", StringComparison.Ordinal);
        int behaviorIndex = settingsXaml.IndexOf("x:Name=\"StartupBehaviorModeRow\"", StringComparison.Ordinal);
        int proxySectionIndex = settingsXaml.IndexOf("x:Name=\"ProxySectionTitleText\"", StringComparison.Ordinal);
        int transparentProxyIndex = settingsXaml.IndexOf("x:Name=\"TransparentProxyRow\"", StringComparison.Ordinal);
        int startupRestoreIndex = settingsXaml.IndexOf("x:Name=\"StartupRestoreFallbackRow\"", StringComparison.Ordinal);

        Assert.True(startupSectionIndex >= 0, "Startup settings section is missing.");
        Assert.True(launchIndex > startupSectionIndex, "Launch-at-startup row must be under the startup section.");
        Assert.Equal(-1, manualConflictIndex);
        Assert.True(autoConflictIndex > launchIndex, "Startup conflict check row must follow launch-at-startup.");
        Assert.True(guideIndex > autoConflictIndex, "Startup guide setting must follow conflict check settings.");
        Assert.True(behaviorIndex > guideIndex, "Startup behavior mode must stay with startup settings.");
        Assert.True(proxySectionIndex > behaviorIndex, "Proxy settings must follow the startup section.");
        Assert.True(transparentProxyIndex > proxySectionIndex, "Transparent proxy rows must be integrated into the proxy section.");
        Assert.True(startupRestoreIndex > proxySectionIndex, "Startup restore fallback must not remain in the startup section.");
        Assert.DoesNotContain("x:Name=\"TransparentProxySectionTitleText\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"StartupConflictCheckToggle\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"CheckStartupConflictsButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding CheckStartupConflictsNowText}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ShowStartupGuideToggle\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ShowStartupPromptButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"StartupBehaviorModeBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"LaunchAtStartupToggle\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("TunFallbackRow", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("FallbackToSystemProxyWhenTunFails", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup restore fallback is grouped under Windows-native repair settings.</summary>
    [Fact]
    public void SettingsXaml_PlacesStartupRestoreFallbackUnderWindowsNative()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        int windowsNativeIndex = settingsXaml.IndexOf("x:Name=\"WindowsNativeSectionTitleText\"", StringComparison.Ordinal);
        int restoreFallbackIndex = settingsXaml.IndexOf("x:Name=\"StartupRestoreFallbackRow\"", StringComparison.Ordinal);
        int networkRepairIndex = settingsXaml.IndexOf("x:Name=\"WindowsNativeRepairCard\"", StringComparison.Ordinal);
        int checkStaleProxyIndex = settingsXaml.IndexOf("x:Name=\"CheckStaleProxyRow\"", StringComparison.Ordinal);
        int resetWindowsNativeIndex = settingsXaml.IndexOf("x:Name=\"ResetWindowsNativeSettingsLink\"", StringComparison.Ordinal);

        Assert.True(windowsNativeIndex >= 0, "Windows-native section is missing.");
        Assert.True(restoreFallbackIndex > windowsNativeIndex, "Startup restore fallback must be in the Windows-native section.");
        Assert.True(networkRepairIndex > restoreFallbackIndex, "Network repair card should follow startup restore fallback.");
        Assert.True(checkStaleProxyIndex > networkRepairIndex, "Stale proxy checks should remain in the Windows-native section.");
        Assert.True(resetWindowsNativeIndex > checkStaleProxyIndex, "Windows-native reset link should cover startup restore fallback.");
    }

    /// <summary>Verifies the startup guide component renders only pre-collected display state.</summary>
    [Fact]
    public void StartupGuideDialog_ComponentExists()
    {
        string dialogXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "StartupGuideDialog.xaml");
        string dialogCodePath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "StartupGuideDialog.xaml.cs");

        string dialogXaml = File.ReadAllText(dialogXamlPath);
        string dialogCode = File.ReadAllText(dialogCodePath);

        Assert.Contains("x:Class=\"ClashSharp.Components.StartupGuideDialog\"", dialogXaml, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class StartupGuideDialog : ContentDialog", dialogCode, StringComparison.Ordinal);
        Assert.Contains("IReadOnlyList<StartupCheckItem> checks", dialogCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string> getString", dialogCode, StringComparison.Ordinal);
        Assert.DoesNotContain("StartupCheckService", dialogCode, StringComparison.Ordinal);
        Assert.DoesNotContain("using ClashSharp.Service;", dialogCode, StringComparison.Ordinal);
        Assert.DoesNotContain(".Instance", dialogCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowCenteredAsync", dialogCode, StringComparison.Ordinal);
        Assert.DoesNotContain("CenteredDialogOverlay", dialogCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Width=\"520\"", dialogXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("MaxWidth=\"520\"", dialogXaml, StringComparison.Ordinal);
        Assert.Contains("MinWidth=\"0\"", dialogXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"GuideContent\"", dialogXaml, StringComparison.Ordinal);
        Assert.Contains("ContentDialogMinWidth", dialogXaml, StringComparison.Ordinal);
        Assert.Contains("ContentDialogMaxWidth", dialogXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ChecksScroll\"", dialogXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the bundled mihomo binary is accompanied by redistributable license and source metadata.</summary>
    [Fact]
    public void MihomoBinary_IncludesLicenseAndSourceNotice()
    {
        string binaryDirectory = FindSourceDirectory("ClashSharp", "ClashSharp", "Binaries");
        string licensePath = Path.Combine(binaryDirectory, "mihomo-LICENSE.txt");
        string noticePath = Path.Combine(binaryDirectory, "mihomo-NOTICE.txt");
        string manifestPath = Path.Combine(binaryDirectory, "mihomo-manifest.json");
        string binaryPath = Path.Combine(binaryDirectory, "mihomo.exe");
        string projectPath = FindSourceFile("ClashSharp", "ClashSharp", "ClashSharp.csproj");

        Assert.True(File.Exists(binaryPath), "Bundled mihomo.exe is missing.");
        Assert.True(File.Exists(licensePath), "Bundled mihomo license file is missing.");
        Assert.True(File.Exists(noticePath), "Bundled mihomo notice file is missing.");
        Assert.True(File.Exists(manifestPath), "Pinned mihomo release manifest is missing.");

        string licenseText = File.ReadAllText(licensePath);
        string noticeText = File.ReadAllText(noticePath);
        string projectXml = File.ReadAllText(projectPath);

        Assert.Contains("GNU GENERAL PUBLIC LICENSE", licenseText, StringComparison.Ordinal);
        Assert.Contains("MetaCubeX/mihomo", noticeText, StringComparison.Ordinal);
        Assert.Contains("Binaries\\mihomo-LICENSE.txt", projectXml, StringComparison.Ordinal);
        Assert.Contains("Binaries\\mihomo-NOTICE.txt", projectXml, StringComparison.Ordinal);
        Assert.Contains("Binaries\\mihomo-manifest.json", projectXml, StringComparison.Ordinal);

        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        JsonElement root = manifest.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        string version = Assert.IsType<string>(root.GetProperty("version").GetString());
        Assert.Matches(@"^v[0-9]+\.[0-9]+\.[0-9]+$", version);
        string releaseUrl = $"https://github.com/MetaCubeX/mihomo/releases/tag/{version}";
        Assert.Equal(releaseUrl, root.GetProperty("sourceReleaseUrl").GetString());
        Assert.Contains($"Upstream release: {releaseUrl}", noticeText, StringComparison.Ordinal);
        Assert.Equal(new FileInfo(binaryPath).Length, root.GetProperty("length").GetInt64());
        using FileStream binary = File.OpenRead(binaryPath);
        string actualHash = Convert.ToHexString(SHA256.HashData(binary)).ToLowerInvariant();
        Assert.Equal(root.GetProperty("sha256").GetString(), actualHash);
        Assert.Contains($"Bundled binary SHA256: {actualHash}", noticeText, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings retain compact rows beneath the shared page heading and gutters.</summary>
    [Fact]
    public void SettingsXaml_UsesCompactScrollLayout()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.Contains("Padding=\"{StaticResource ClashPagePadding}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource ClashReadingPagePanelStyle}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PageTitleText\" Text=\"{Binding PageTitleText}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"DescriptionText\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Padding=\"32,32,20,32\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("StackPanel Spacing=\"18\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings rows are hosted by a stretching grid so row action controls remain visible.</summary>
    [Fact]
    public void SettingsXaml_UsesStretchingContentHostForRows()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.Contains("HorizontalContentAlignment=\"Stretch\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource ClashReadingPagePanelStyle}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Width=\"{Binding ViewportWidth, ElementName=SettingsScrollViewer}\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Margin=\"0,0,360,0\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies reusable settings rows keep compact right-aligned actions without depending on page clipping.</summary>
    [Fact]
    public void SettingRowXaml_UsesCompactRightAlignedActionColumn()
    {
        string settingRowXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "SettingRow.xaml");

        string settingRowXaml = File.ReadAllText(settingRowXamlPath);

        Assert.Contains("<ColumnDefinition Width=\"*\" />", settingRowXaml, StringComparison.Ordinal);
        Assert.Contains("<ColumnDefinition Width=\"Auto\" />", settingRowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ActionContentPresenter\"", settingRowXaml, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment=\"Right\"", settingRowXaml, StringComparison.Ordinal);
        Assert.Contains("Grid.Column=\"1\"", settingRowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<StackPanel Spacing=\"10\">", settingRowXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the master control page keeps the brand mark without the old page title block.</summary>
    [Fact]
    public void MasterControlXaml_UsesCenteredLogoWithoutPageIntro()
    {
        string masterControlXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "MasterControl.xaml");
        string projectPath = FindSourceFile("ClashSharp", "ClashSharp", "ClashSharp.csproj");

        string masterControlXaml = File.ReadAllText(masterControlXamlPath);
        string projectXml = File.ReadAllText(projectPath);

        Assert.Contains("x:Name=\"HeaderLogo\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"ms-appx:///Assets/Square150x150Logo.scale-200.png\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Content Remove=\"Assets\\Logo.png\"", projectXml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content Include=\"Assets\\Logo.png\"", projectXml, StringComparison.Ordinal);
        Assert.Contains("Content Include=\"Assets\\Logo.svg\" CopyToOutputDirectory=\"PreserveNewest\"", projectXml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"PageTitleText\"", masterControlXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"DescriptionText\"", masterControlXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies tray icons are checked-in multi-resolution ICOs derived from color-specific SVG sources.</summary>
    [Fact]
    public void TrayIconAssets_UseSvgSourcesAndMultiResolutionIcoDerivatives()
    {
        (string Name, string ExpectedColor)[] variants =
        [
            ("Logo.Inactive", "#626262"),
            ("Logo.SystemProxy", "#08723B"),
            ("Logo.Tun", "#512BD4"),
        ];

        foreach ((string name, string expectedColor) in variants)
        {
            string svgPath = FindSourceFile("ClashSharp", "ClashSharp", "Assets", "Tray", $"{name}.svg");
            string icoPath = FindSourceFile("ClashSharp", "ClashSharp", "Assets", "Tray", $"{name}.ico");
            string svg = File.ReadAllText(svgPath);
            byte[] ico = File.ReadAllBytes(icoPath);

            Assert.Contains("viewBox=\"0 0 1024 1024\"", svg, StringComparison.Ordinal);
            Assert.Contains(expectedColor, svg, StringComparison.Ordinal);
            Assert.True(ico.Length >= 6, $"{name}.ico does not contain a complete ICO header.");
            Assert.Equal(new byte[] { 0, 0, 1, 0 }, ico[..4]);

            int entryCount = ico[4] | (ico[5] << 8);
            Assert.Equal(8, entryCount);
            Assert.True(
                ico.Length >= 6 + (entryCount * 16),
                $"{name}.ico does not contain all declared directory entries.");

            int[] expectedDimensions = [256, 128, 64, 48, 32, 24, 20, 16];
            int[] actualDimensions = Enumerable.Range(0, entryCount)
                .Select(index =>
                {
                    int entryOffset = 6 + (index * 16);
                    int width = ico[entryOffset] == 0 ? 256 : ico[entryOffset];
                    int height = ico[entryOffset + 1] == 0 ? 256 : ico[entryOffset + 1];
                    Assert.Equal(width, height);
                    return width;
                })
                .ToArray();

            Assert.Equal(expectedDimensions, actualDimensions);
        }
    }

    /// <summary>Verifies the shell icon is the hinted brand mark, not a tray-state icon.</summary>
    [Fact]
    public void ApplicationIcon_MatchesInstallerBrandMark()
    {
        string projectPath = FindSourceFile("ClashSharp", "ClashSharp", "ClashSharp.csproj");
        string setupPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp.Installer.Windows",
            "Execution",
            "WindowsInstallerUserSetup.cs");
        string windowPath = FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs");
        string scriptPath = FindSourceFile("eng", "Generate-InstallerIcon.ps1");
        string appIconPath = FindSourceFile("ClashSharp", "ClashSharp", "Assets", "Logo.ico");
        string installerIconPath = FindSourceFile("ClashSharp", "Installer", "LogoInstaller.ico");

        string project = File.ReadAllText(projectPath);
        string setup = File.ReadAllText(setupPath);
        string window = File.ReadAllText(windowPath);
        string script = File.ReadAllText(scriptPath);
        byte[] appIcon = File.ReadAllBytes(appIconPath);
        byte[] installerIcon = File.ReadAllBytes(installerIconPath);

        Assert.Contains("<ApplicationIcon>Assets\\Logo.ico</ApplicationIcon>", project, StringComparison.Ordinal);
        Assert.Contains(
            "Content Include=\"Assets\\Logo.ico\" CopyToOutputDirectory=\"PreserveNewest\"",
            project,
            StringComparison.Ordinal);
        Assert.Contains("Path.Combine(roots[0], \"Assets\", \"Logo.ico\")", setup, StringComparison.Ordinal);
        Assert.DoesNotContain("Logo.SystemProxy.ico", setup, StringComparison.Ordinal);
        Assert.Contains("Path.Combine(AppContext.BaseDirectory, \"Assets\", \"Logo.ico\")", window, StringComparison.Ordinal);
        Assert.Contains("_appWindow.SetIcon(iconPath)", window, StringComparison.Ordinal);
        Assert.Contains("ClashSharp/ClashSharp/Assets/Logo.ico", script, StringComparison.Ordinal);
        Assert.Equal(installerIcon, appIcon);
        Assert.Equal(new byte[] { 0, 0, 1, 0 }, appIcon[..4]);

        int entryCount = appIcon[4] | (appIcon[5] << 8);
        Assert.Equal(9, entryCount);
        int[] expectedDimensions = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        int[] actualDimensions = Enumerable.Range(0, entryCount)
            .Select(index =>
            {
                int width = appIcon[6 + (index * 16)];
                return width == 0 ? 256 : width;
            })
            .ToArray();
        Assert.Equal(expectedDimensions, actualDimensions);
    }

    /// <summary>Verifies master control page uses extracted reusable mode-button and info-tile components.</summary>
    [Fact]
    public void MasterControlXaml_UsesModeButtonAndTileComponents()
    {
        string masterControlXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "MasterControl.xaml");
        string masterControlCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs");
        string modeButtonXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "MasterModeButton.xaml");
        string infoTileXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "MasterInfoTile.xaml");

        string masterControlXaml = File.ReadAllText(masterControlXamlPath);
        string masterControlCode = File.ReadAllText(masterControlCodePath);
        string editorCode = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "MasterInfoTileEditorPresenter.cs"));
        string heroCode = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "MasterHeroStatusEditorPresenter.cs"));
        string diagnosticsCode = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "MasterControlDiagnosticsPresenter.cs"));
        string pointerCode = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Layout", "MasterInfoTilePointerReorder.cs"));
        string modeButtonXaml = File.ReadAllText(modeButtonXamlPath);
        string infoTileXaml = File.ReadAllText(infoTileXamlPath);

        Assert.Contains("xmlns:components=\"using:ClashSharp.Components\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Equal(4, CountOccurrences(masterControlXaml, "components:MasterModeButton"));
        Assert.Contains("x:Name=\"InfoTileGrid\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("CanReorderItems=\"False\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("CanDragItems=\"False\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("IsSwipeEnabled=\"True\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("ItemClick=\"InfoTileGrid_ItemClick\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("InfoTileGrid_PointerPressed", pointerCode, StringComparison.Ordinal);
        Assert.Contains("InfoTileGrid_PointerReleased", pointerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("EnterInfoTileEditing(", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("_fallbackHoldTimer", pointerCode, StringComparison.Ordinal);
        Assert.Contains("ContextFlyout = CreateInfoTileContextMenu", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("BeginReorderPointer(", pointerCode, StringComparison.Ordinal);
        Assert.Contains("AnimateInfoTileReflow", pointerCode, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"HeroStatusItemGrid\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding HeroStatusItems}\"", masterControlXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"SetHeroStatusDisplayButton\"", masterControlXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Content=\"{Binding SetHeroStatusDisplayText}\"", masterControlXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Click=\"SetHeroStatusDisplayButton_Click\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"MasterHeroStatusOptionTemplate\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Title}\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("ThemedContentDialog dialog = new()", heroCode, StringComparison.Ordinal);
        Assert.Contains("BuildHeroStatusEditorContent", heroCode, StringComparison.Ordinal);
        Assert.Contains("foreach (MasterHeroStatusSlotViewModel slot in _viewModel.HeroStatusSlots)", heroCode, StringComparison.Ordinal);
        Assert.Contains("ItemTemplate = optionTemplate", heroCode, StringComparison.Ordinal);
        Assert.Contains("comboBox.SetBinding(Selector.SelectedIndexProperty", heroCode, StringComparison.Ordinal);
        Assert.Contains("nameof(MasterHeroStatusSlotViewModel.SelectedOptionIndex)", heroCode, StringComparison.Ordinal);
        Assert.Contains("Mode = BindingMode.OneWay", heroCode, StringComparison.Ordinal);
        Assert.Contains("CalculateHeroStatusEditorListHeight", heroCode, StringComparison.Ordinal);
        Assert.Contains("VerticalScrollBarVisibility = ScrollBarVisibility.Auto", heroCode, StringComparison.Ordinal);
        Assert.Contains("comboBox.SelectionChanged += async (sender, _) => await ApplyHeroStatusSelectionAsync(sender, lifetime)", heroCode, StringComparison.Ordinal);
        Assert.Contains("_heroStatusSelection.TryApplySelectionAsync(", heroCode, StringComparison.Ordinal);
        Assert.Contains("_heroStatusSelection.RunProgrammaticUpdate(() =>", heroCode, StringComparison.Ordinal);
        Assert.Contains("_tileActions.RunAsync(_viewModel.ResetHeroStatusLayoutAsync, lifetime)", heroCode, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"EditInfoTilesLink\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"{Binding EditInfoTilesText}\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Click=\"EditInfoTilesButton_Click\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("ProgressBar", diagnosticsCode, StringComparison.Ordinal);
        Assert.Contains("DispatcherTimer", diagnosticsCode, StringComparison.Ordinal);
        Assert.Contains("x:Class=\"ClashSharp.Components.MasterModeButton\"", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("x:Class=\"ClashSharp.Components.MasterInfoTile\"", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("<Button", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SelectedOverlay\"", modeButtonXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<RadioButton", modeButtonXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("GroupName=\"MasterControlMode\"", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource ClashCardGridStyle}\"", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("SelectedOn", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("SelectedOff", modeButtonXaml, StringComparison.Ordinal);
        Assert.Contains("DoubleAnimation", modeButtonXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<ToggleButton", modeButtonXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<Button", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"UseSystemFocusVisuals\" Value=\"True\" />", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("SetBinding(AutomationProperties.NameProperty", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("<ToolTipService.ToolTip>", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{x:Bind GetTooltipText(Value, Detail, Description, ReorderHint), Mode=OneWay}\"", infoTileXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Tapped=\"TileRoot_Tapped\"", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SelectedOverlay\"", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("TileOn", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("TileOff", infoTileXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleThumb", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("ReorderHint", infoTileXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#xE784;", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("<PlaneProjection", infoTileXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("InfoTileDropOutline", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("DoubleAnimation", infoTileXaml, StringComparison.Ordinal);
        Assert.Contains("TextWrapping=\"NoWrap\"", infoTileXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleSwitch", infoTileXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Id == \"edit-tiles\"", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SearchableOptionList", editorCode, StringComparison.Ordinal);
        Assert.Contains("SearchPlaceholder = _viewModel.SearchInfoTilesPlaceholderText", editorCode, StringComparison.Ordinal);
        Assert.Contains("MaxListHeight = CalculateInfoTilesEditorListHeight(dialogRoot, panel, optionList)", editorCode, StringComparison.Ordinal);
        Assert.Contains("body.MaxHeight = MasterControlTileSizingPolicy.ResolveEditorBodyHeight", editorCode, StringComparison.Ordinal);
        Assert.Contains("Grid.SetColumn(restoreTemplates, 1)", editorCode, StringComparison.Ordinal);
        Assert.DoesNotContain("StackPanel restoreLinks", editorCode, StringComparison.Ordinal);
        Assert.Contains("SearchableOptionItem", editorCode, StringComparison.Ordinal);
        Assert.Contains("tile.IsVisible)));", editorCode, StringComparison.Ordinal);
        Assert.Contains("Text = _viewModel.InfoTileSelectionDescriptionText", editorCode, StringComparison.Ordinal);
        Assert.Contains("_tileEditor.ShowAsync(GetDialogXamlRoot(), cancellationToken)", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SettleInfoTilePreviewAsync()", pointerCode, StringComparison.Ordinal);
        Assert.Contains("_tileReorder.Attach();", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("viewModel.RestoreCommittedInfoTileOrder();", pointerCode, StringComparison.Ordinal);
        Assert.Contains("MasterControlTileAction.ShowStartupPrompt", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("MasterControlTileAction.CheckStartupConflicts", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("MasterControlTileAction.RunLatencyTest", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("<Setter Property=\"Width\" Value=\"260\" />", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("SizeChanged=\"InfoTileGrid_SizeChanged\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("ContainerContentChanging=\"InfoTileGrid_ContainerContentChanging\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("MasterControlTileSizingPolicy.ResolveInfoTileItemWidth(availableWidth)", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("UpdateInfoTileWidths", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("MaxInfoTileColumns", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("double editorWidth = CalculateInfoTilesEditorWidth(dialogRoot)", editorCode, StringComparison.Ordinal);
        Assert.Contains("Width = editorWidth", editorCode, StringComparison.Ordinal);
        Assert.DoesNotContain("<Setter Property=\"Width\" Value=\"250\" />", masterControlXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the master header stays horizontal with dense mode controls and a compact narrow fallback.</summary>
    [Fact]
    public void MasterControlXaml_UsesHorizontalHeroAndResponsiveModeGrid()
    {
        string masterControlXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "MasterControl.xaml");
        string masterControlCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs");

        string masterControlXaml = File.ReadAllText(masterControlXamlPath);
        string masterControlCode = File.ReadAllText(masterControlCodePath);
        XDocument document = XDocument.Parse(masterControlXaml);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement NamedElement(string name) => document
            .Descendants()
            .Single(element => string.Equals(
                (string?)element.Attribute(xaml + "Name"),
                name,
                StringComparison.Ordinal));

        XElement rootScrollViewer = NamedElement("RootScrollViewer");
        XElement heroAndModeGrid = NamedElement("HeroAndModeGrid");
        XElement heroStatusCard = NamedElement("HeroStatusCard");
        XElement modeButtonGrid = NamedElement("ModeButtonGrid");
        XElement modeColumn = NamedElement("ModeColumn");
        XElement heroStatusItemGrid = NamedElement("HeroStatusItemGrid");
        XElement heroItemsPanel = heroStatusItemGrid
            .Descendants(presentation + "ItemsWrapGrid")
            .Single();

        Assert.Equal("Stretch", (string?)rootScrollViewer.Attribute("HorizontalContentAlignment"));
        Assert.Equal("360", (string?)modeColumn.Attribute("Width"));
        Assert.Equal("Stretch", (string?)modeButtonGrid.Attribute("VerticalAlignment"));
        Assert.Same(heroAndModeGrid, heroStatusCard.Parent);
        Assert.Same(heroAndModeGrid, modeButtonGrid.Parent);
        XElement[] modeRows = modeButtonGrid
            .Element(presentation + "Grid.RowDefinitions")!
            .Elements(presentation + "RowDefinition")
            .ToArray();
        Assert.Equal(4, modeRows.Length);
        Assert.All(modeRows, static row => Assert.Equal("*", (string?)row.Attribute("Height")));
        Assert.Equal("Horizontal", (string?)heroItemsPanel.Attribute("Orientation"));
        Assert.Equal("2", (string?)heroItemsPanel.Attribute("MaximumRowsOrColumns"));
        Assert.Contains("x:Name=\"StandbyModeButton\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Grid.Row=\"2\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("Grid.Row=\"3\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Equal(4, CountOccurrences(masterControlXaml, "Grid.ColumnSpan=\"2\""));
        Assert.Contains("ArrangeModeButtons(layout.IsSideBySide)", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("ModeButtonGrid.RowSpacing = isSideBySide ? 10 : 0", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SetModeButtonLayout(StandbyModeButton, row: 0, column: 1, columnSpan: 1)", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SetModeButtonLayout(RuleTakeoverModeButton, row: 1, column: 0, columnSpan: 1)", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SetModeButtonLayout(FullTakeoverModeButton, row: 1, column: 1, columnSpan: 1)", masterControlCode, StringComparison.Ordinal);
        Assert.Equal("RootScrollViewer_SizeChanged", (string?)rootScrollViewer.Attribute("SizeChanged"));
        Assert.Null(NamedElement("ContentHost").Attribute("SizeChanged"));
        Assert.Contains("e.NewSize.Width - RootScrollViewer.Padding.Left - RootScrollViewer.Padding.Right", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("ContentHost.Width = contentWidth", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("UpdateMasterLayout(contentWidth)", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SizeChanged=\"HeroStatusItemGrid_SizeChanged\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("ContainerContentChanging=\"HeroStatusItemGrid_ContainerContentChanging\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"HeroStatusItemContent\"", masterControlXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"HeroStatusItemContent\" Spacing=\"4\" MinWidth=\"220\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("UpdateHeroStatusItemWidths", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("MasterControlTileSizingPolicy.ResolveHeroStatusItemWidth(availableWidth)", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("<Setter Property=\"Width\" Value=\"260\" />", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("SizeChanged=\"InfoTileGrid_SizeChanged\"", masterControlXaml, StringComparison.Ordinal);
        Assert.Contains("UpdateInfoTileWidths", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("MasterControlTileSizingPolicy.ResolveInfoTileItemWidth", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("RootScrollBarGutter", masterControlCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings page exposes a restart-required notice and keeps reset links away from the edge.</summary>
    [Fact]
    public void SettingsXaml_ShowsRestartNoticeAndIndentsResetLinks()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.Contains("x:Name=\"SettingsRestartRequiredNoticeText\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Title=\"{Binding RestartRequiredTitleText}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Message=\"{Binding RestartRequiredNoticeText}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Severity=\"Warning\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("IsClosable=\"False\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("IsOpen=\"{Binding HasRestartRequiredSettings, Mode=OneWay}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Visibility=\"{Binding HasRestartRequiredSettings, Converter={StaticResource BooleanToVisibilityConverter}}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("<InfoBar.ActionButton>", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ApplyRestartRequiredButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Command=\"{Binding RestartApplicationCommand}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ResetBasicSettingsLink\" Content=\"{Binding ResetGroupToDefaultsText}\" HorizontalAlignment=\"Right\" Margin=\"0,0,8,0\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ResetStartupSettingsLink\" Content=\"{Binding ResetGroupToDefaultsText}\" HorizontalAlignment=\"Right\" Margin=\"0,0,8,0\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ResetProxySettingsLink\" Content=\"{Binding ResetGroupToDefaultsText}\" HorizontalAlignment=\"Right\" Margin=\"0,0,8,0\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies the about page keeps complete app identity within a bounded reading width.</summary>
    [Fact]
    public void AboutXaml_UsesBoundedCompleteIdentityLayout()
    {
        string aboutXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "About.xaml");

        string aboutXaml = File.ReadAllText(aboutXamlPath);

        Assert.Contains("HorizontalContentAlignment=\"Stretch\"", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource ClashReadingPagePanelStyle}\"", aboutXaml, StringComparison.Ordinal);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement panelStyle = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "App.xaml"))
            .Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == "ClashReadingPagePanelStyle");
        Assert.Contains(panelStyle.Elements(presentation + "Setter"), setter =>
            (string?)setter.Attribute("Property") == "MaxWidth"
            && double.TryParse((string?)setter.Attribute("Value"), out double width)
            && width is >= 800 and <= 1200);
        Assert.Contains(panelStyle.Elements(presentation + "Setter"), setter =>
            (string?)setter.Attribute("Property") == "HorizontalAlignment"
            && (string?)setter.Attribute("Value") == "Stretch");
        Assert.Contains("Text=\"{Binding VersionSummaryText}\"", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding RuntimeValueText}\"", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding VersionSummaryText}\"", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding AppDescriptionText}\"", aboutXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"VersionLabelText\"", aboutXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"RuntimeTitleText\"", aboutXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"LicenseTitleText\"", aboutXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings action controls use bounded widths rather than unbounded minimum widths.</summary>
    [Fact]
    public void SettingsXaml_BoundsActionControlWidths()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.DoesNotContain("ConnectionTestUrlBox", settingsXaml, StringComparison.Ordinal);
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement featureMode = Assert.Single(XDocument.Parse(settingsXaml).Descendants(),
            element => (string?)element.Attribute(xaml + "Name") == "MainlandChinaFeatureModeBox");
        Assert.Equal("ComboBox", featureMode.Name.LocalName);
        Assert.Null(featureMode.Attribute("MinWidth"));
        Assert.Equal("280", (string?)featureMode.Attribute("Width"));
        Assert.Contains("x:Name=\"EditConnectionTestUrlsButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ConnectionTestButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"MihomoServiceStatusText\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"StartupRestoreFallbackStatusText\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("MaxWidth=\"160\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("TextTrimming=\"CharacterEllipsis\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("TextWrapping=\"NoWrap\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies connection test URLs are edited through a child dialog with restore-defaults support.</summary>
    [Fact]
    public void SettingsXaml_UsesConnectionTestUrlEditorDialog()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsCode = File.ReadAllText(settingsCodePath);
        string editor = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "SettingsConnectionTestUrlEditor.cs"));

        Assert.Contains("x:Name=\"EditConnectionTestUrlsButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("Click=\"EditConnectionTestUrlsButton_Click\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ConnectionTestUrlBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("SettingsConnectionTestUrlEditor editor = new(GetDialogXamlRoot()", settingsCode, StringComparison.Ordinal);
        Assert.Contains("RestoreConnectionTestUrlsButton", editor, StringComparison.Ordinal);
        Assert.Contains("editor.ShowAsync(_viewModel.ApplyConnectionTestUrlsAsync, token)", settingsCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings opens backup/restore export scope selection in a dialog instead of pinning a scope dropdown on the page.</summary>
    [Fact]
    public void SettingsXaml_ExposesDataPackageImportExportBackup()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");
        string settingsCompositionPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Composition",
            "SettingsPageComposition.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsCode = File.ReadAllText(settingsCodePath);
        string settingsComposition = File.ReadAllText(settingsCompositionPath);

        string packagePresenter = File.ReadAllText(FindSourceFile(
            "ClashSharp", "ClashSharp", "Presentation", "Dialogs", "DataPackageDialogPresenter.cs"));
        Assert.Contains("x:Name=\"DataPackageRow\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"DataPackageScopeBox\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ItemsSource=\"{Binding DataPackageScopeOptions}\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("BackupRestoreTitleText", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("BackupRestoreDescriptionText", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ExportDataPackageButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ImportDataPackageButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"BackupDataPackageButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("ExportDataPackageButton_Click", settingsCode, StringComparison.Ordinal);
        Assert.Contains("SelectDataPackageExportScopeAsync", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("Settings.DataExport.Title", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("Settings.DataExport.Description", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("ImportDataPackageButton_Click", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("BackupDataPackageButton_Click", settingsCode, StringComparison.Ordinal);
        Assert.Contains("Settings.DataImport.Warning.Title", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("Settings.DataImport.SecondConfirm.Title", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("PrepareDataImportAsync", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("FormatDataImportWarning", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("Settings.DataImport.Warning.ReplaceProfiles", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("scope == ClashDataPackageScope.SettingsAndProxyConfiguration", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("FormatImportScope(scope)", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("_operations.ImportDataPackageAsync", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("_operations.ExportDataAsync", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("_dataPackages.ImportAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_dataPackages.ExportAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("dialog.ShowManagedAsync(cancellationToken)", packagePresenter, StringComparison.Ordinal);
        Assert.DoesNotContain(".Instance", settingsCode, StringComparison.Ordinal);
        Assert.Contains("ISettingsPageOperations", settingsComposition, StringComparison.Ordinal);
    }

    /// <summary>Verifies user-triggered settings operations surface expected failures instead of letting async event handlers throw.</summary>
    [Fact]
    public void SettingsCode_HandlesUserOperationFailures()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);

        string operationSession = File.ReadAllText(FindSourceFile(
            "ClashSharp", "ClashSharp", "Presentation", "Lifecycle", "PageOperationSession.cs"));
        Assert.Contains("PageOperationSession(_errorSink", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_pageOperations.RunAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_errorSink.ReportAsync(", operationSession, StringComparison.Ordinal);
        Assert.DoesNotContain("exception.Message", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_pageOperations.Cancel()", settingsCode, StringComparison.Ordinal);
        Assert.Contains("await Task.WhenAll(_pageOperations.DrainAsync(), _connectionTestOperations.DrainAsync())", settingsCode, StringComparison.Ordinal);
        Assert.Contains("_connectionTestOperations.Cancel()", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ResetAllSettingsAsync(CancellationToken.None)", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("dialog.ShowManagedAsync()", settingsCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies helper-process races and Mihomo Job ownership cleanup use their distinct safety contracts.</summary>
    [Fact]
    public void ProcessTerminationHelpers_HandleExpectedRaceAndAccessFailures()
    {
        string[] helperSourcePaths =
        [
            FindSourceFile("ClashSharp", "ClashSharp", "Service", "CoreConfigurationServiceFactory.cs"),
            FindSourceFile("ClashSharp", "ClashSharp", "Service", "WindowsNetworkDiagnosticServiceFactory.cs"),
        ];

        foreach (string sourcePath in helperSourcePaths)
        {
            string source = File.ReadAllText(sourcePath);
            Assert.Contains("IsExpectedProcessTerminationException", source, StringComparison.Ordinal);
            Assert.Contains("InvalidOperationException", source, StringComparison.Ordinal);
            Assert.Contains("Win32Exception", source, StringComparison.Ordinal);
            Assert.Contains("UnauthorizedAccessException", source, StringComparison.Ordinal);
        }

        string conflictRepair = File.ReadAllText(FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Service",
            "StartupConflictDetectionServiceFactory.cs"));
        Assert.Contains("MatchesProcessIdentity", conflictRepair, StringComparison.Ordinal);
        Assert.Contains("StartTimeUtcTicks", conflictRepair, StringComparison.Ordinal);
        Assert.Contains("WaitForExitAsync", conflictRepair, StringComparison.Ordinal);
        Assert.DoesNotContain("IsExpectedProcessTerminationException", conflictRepair, StringComparison.Ordinal);

        string appOwner = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "Service", "MihomoCoreService.cs"));
        string serviceWorker = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp.MihomoService", "MihomoWorker.cs"));
        string serviceSupervisor = ClashSharp.Tests.Architecture.PartialTypeSource.ReadFile(
            FindSourceFile("ClashSharp", "ClashSharp.MihomoService", "MihomoChildSupervisor.cs"));
        string serviceProcess = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp.MihomoService", "MihomoChildProcess.cs"));
        string jobLauncher = File.ReadAllText(
            FindSourceFile(
                "ClashSharp",
                "ClashSharp.Infrastructure",
                "Processes",
                "WindowsJobProcessLauncher.cs"));

        Assert.Contains("IWindowsProcessJob? _processJob", appOwner, StringComparison.Ordinal);
        Assert.Contains("private static void TerminateGenerationAndWait(", appOwner, StringComparison.Ordinal);
        Assert.Contains("IWindowsProcessJob job,", appOwner, StringComparison.Ordinal);
        Assert.Contains("TerminateJobAndWaitForEmpty(job);", appOwner, StringComparison.Ordinal);
        Assert.Contains("_processOwnershipFault", appOwner, StringComparison.Ordinal);
        Assert.DoesNotContain("process.Kill(entireProcessTree: true)", appOwner, StringComparison.Ordinal);

        int assignToJob = jobLauncher.IndexOf("job.AssignProcess(processHandle);", StringComparison.Ordinal);
        int resumeProcess = jobLauncher.IndexOf("NativeMethods.ResumeThread(threadHandle);", StringComparison.Ordinal);
        Assert.Contains("uint creationFlags = CreateSuspended | CreateNoWindow;", jobLauncher, StringComparison.Ordinal);
        Assert.True(assignToJob >= 0, "The suspended Mihomo child must be assigned to its Job.");
        Assert.True(
            resumeProcess > assignToJob,
            "The Mihomo child must not execute before Job ownership is committed.");
        Assert.Contains("TerminateAndWaitForEmptyAsync", jobLauncher, StringComparison.Ordinal);
        Assert.Contains("GetActiveProcessCount() != 0", jobLauncher, StringComparison.Ordinal);
        Assert.Contains("WindowsJobProcessCleanupException", jobLauncher, StringComparison.Ordinal);

        Assert.Contains("WindowsKillOnCloseJob.Create()", serviceProcess, StringComparison.Ordinal);
        Assert.Contains(
            "await _job.TerminateAndWaitForEmptyAsync(timeout, cancellationToken)",
            serviceProcess,
            StringComparison.Ordinal);
        int supervisorStopTree = serviceSupervisor.IndexOf(
            "await process.StopTreeAsync(_stopTimeout, CancellationToken.None)",
            StringComparison.Ordinal);
        int supervisorDispose = serviceSupervisor.IndexOf(
            "process.Dispose();",
            supervisorStopTree,
            StringComparison.Ordinal);
        Assert.True(supervisorStopTree >= 0, "The service supervisor must stop the complete Mihomo Job tree.");
        Assert.True(
            supervisorDispose > supervisorStopTree,
            "The service supervisor must confirm Job termination before releasing ownership.");
        Assert.Contains("ownership retained", serviceSupervisor, StringComparison.Ordinal);
        Assert.Contains("_activeProcess = process;", serviceSupervisor, StringComparison.Ordinal);
        Assert.Contains("finally", serviceWorker, StringComparison.Ordinal);
        Assert.Contains("await _supervisor.ShutdownAsync()", serviceWorker, StringComparison.Ordinal);
    }

    /// <summary>Verifies subscription import uses a bounded streaming HTTP read instead of unbounded string download.</summary>
    [Fact]
    public void ProfileCatalogService_BoundsSubscriptionDownloads()
    {
        string sourcePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ProfileCatalogService.cs");

        string source = ClashSharp.Tests.Architecture.PartialTypeSource.Read(Path.GetDirectoryName(sourcePath)!, "ProfileCatalogService");

        Assert.Contains("MaxSubscriptionDownloadBytes", source, StringComparison.Ordinal);
        Assert.Contains("ReadSubscriptionConfigurationAsync", source, StringComparison.Ordinal);
        string transport = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "SubscriptionHttpTransport.cs"));
        Assert.Contains("HttpCompletionOption.ResponseHeadersRead", transport, StringComparison.Ordinal);
        Assert.DoesNotContain("HttpClient.GetStringAsync(new Uri(link.Uri)", source, StringComparison.Ordinal);
    }

    /// <summary>Verifies installer actions are guarded so repeated clicks cannot launch overlapping package operations.</summary>
    [Fact]
    public void InstallerMain_GuardsConcurrentActions()
    {
        string sourcePath = FindSourceFile(
            "ClashSharp",
            "ClashSharp.Installer.Presentation",
            "Presentation",
            "AsyncDelegateCommand.cs");

        string source = File.ReadAllText(sourcePath);

        Assert.Contains("Interlocked.CompareExchange(ref _executing, 1, 0)", source, StringComparison.Ordinal);
        Assert.Contains("Interlocked.Exchange(ref _executing, 0)", source, StringComparison.Ordinal);
        Assert.Contains("finally", source, StringComparison.Ordinal);
        Assert.Contains("NotifyCanExecuteChanged", source, StringComparison.Ordinal);
    }

    /// <summary>Verifies the data section is backup/restore oriented and does not duplicate export with a backup button.</summary>
    [Fact]
    public void SettingsXaml_UsesBackupRestoreWithoutBackupButton()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");
        string settingsCompositionPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Composition",
            "SettingsPageComposition.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsCode = File.ReadAllText(settingsCodePath);
        string settingsComposition = File.ReadAllText(settingsCompositionPath);

        Assert.Contains("BackupRestoreTitleText", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("BackupRestoreDescriptionText", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("BackupDataPackageButton", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("BackupDataPackageButton_Click", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("DataPackageExportScope.SystemLogs", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ExportLogsXmlAsync", settingsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ExportLogsAsync", settingsCode, StringComparison.Ordinal);
        string packagePresenter = File.ReadAllText(FindSourceFile(
            "ClashSharp", "ClashSharp", "Presentation", "Dialogs", "DataPackageDialogPresenter.cs"));
        Assert.Contains("DataPackageExportScope.SystemLogSqlite", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("DataPackageExportScope.SystemLogSqlite => ExportLogDatabaseAsync", settingsComposition, StringComparison.Ordinal);
        Assert.Contains("IsImportableDataPackageScope", packagePresenter, StringComparison.Ordinal);
    }

    /// <summary>Verifies trigger navigation sits above statistics and resolves to the triggers page.</summary>
    [Fact]
    public void MainWindowXaml_ExposesTriggersAboveStatistics()
    {
        string mainWindowXamlPath = Path.Combine(AppContext.BaseDirectory, "MainWindow.xaml");
        string pageFactoryPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Navigation",
            "ApplicationPageFactory.cs");
        string mainWindowViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "MainWindowViewModel.cs");

        string mainWindowXaml = File.ReadAllText(mainWindowXamlPath);
        string pageFactory = File.ReadAllText(pageFactoryPath);
        string mainWindowViewModel = File.ReadAllText(mainWindowViewModelPath);

        int triggersIndex = mainWindowXaml.IndexOf("x:Name=\"NavTriggersItem\"", StringComparison.Ordinal);
        int statisticsIndex = mainWindowXaml.IndexOf("x:Name=\"NavStatisticsItem\"", StringComparison.Ordinal);
        Assert.True(triggersIndex >= 0, "Triggers navigation item is missing.");
        Assert.True(statisticsIndex > triggersIndex, "Triggers must appear above statistics.");
        Assert.Contains("Content=\"{Binding TriggersText}\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("ShellRoute.Triggers => new View.Triggers(", pageFactory, StringComparison.Ordinal);
        Assert.Contains("public string TriggersText", mainWindowViewModel, StringComparison.Ordinal);
    }

    /// <summary>Verifies triggers use immutable domain definitions, async persistence, and searchable add dialogs.</summary>
    [Fact]
    public void TriggerFeature_UsesDedicatedArchitectureAndSearchableOptionList()
    {
        string triggerModelPath = FindSourceFile("ClashSharp", "ClashSharp.Core", "Domain", "Triggers", "TriggerEventKind.cs");
        string triggerDefinitionPath = FindSourceFile("ClashSharp", "ClashSharp.Core", "Domain", "Triggers", "TriggerTaskDefinition.cs");
        string triggerStorePath = FindSourceFile("ClashSharp", "ClashSharp.Application", "Triggers", "TriggerDefinitionStore.cs");
        string triggerViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "TriggersViewModel.cs");
        string triggerViewPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml");
        string triggerCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml.cs");
        string settingsViewPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string searchableComponentPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "SearchableOptionList.xaml");

        string triggerModel = File.ReadAllText(triggerModelPath);
        string triggerDefinition = File.ReadAllText(triggerDefinitionPath);
        string triggerStore = File.ReadAllText(triggerStorePath);
        string triggerViewModel = File.ReadAllText(triggerViewModelPath);
        string triggerView = File.ReadAllText(triggerViewPath);
        string triggerCode = File.ReadAllText(triggerCodePath);
        string settingsView = File.ReadAllText(settingsViewPath);
        string searchableComponent = File.ReadAllText(searchableComponentPath);

        foreach (string expected in new[]
        {
            "AppEntered",
            "ProxyStarted",
            "NotificationRaised",
            "Traffic",
            "RollingWindow",
            "Runtime",
            "SystemTime",
            "CloseConnections",
            "SetTransparentProxy",
            "SwitchProxyMode",
            "ExitApplication",
            "SendNotification",
        })
        {
            Assert.Contains(expected, triggerModel, StringComparison.Ordinal);
        }

        Assert.Contains("TriggerTaskDefinition", triggerDefinition, StringComparison.Ordinal);
        Assert.Contains("ITriggerRepository", triggerStore, StringComparison.Ordinal);
        Assert.Contains("ReplaceAsync", triggerStore, StringComparison.Ordinal);
        Assert.Contains("DialogOptionRow", searchableComponent, StringComparison.Ordinal);
        Assert.Contains("SearchBox", searchableComponent, StringComparison.Ordinal);
        Assert.Contains("Padding=\"0,0,14,0\"", searchableComponent, StringComparison.Ordinal);
        Assert.Contains("ScrollViewer.VerticalScrollBarVisibility=\"Visible\"", searchableComponent, StringComparison.Ordinal);
        Assert.Contains("SearchableOptionList", triggerCode, StringComparison.Ordinal);
        Assert.Contains("ChooseTriggerConditionButton_Click", triggerCode, StringComparison.Ordinal);
        Assert.Contains("ChooseTriggerActionButton_Click", triggerCode, StringComparison.Ordinal);
        Assert.Contains("MoveTaskAsync", triggerViewModel, StringComparison.Ordinal);
        Assert.Contains("SetTaskEnabledAsync", triggerViewModel, StringComparison.Ordinal);
        Assert.Contains("CanEditTriggers", triggerView, StringComparison.Ordinal);
        Assert.Contains("TriggersEnabledRow", settingsView, StringComparison.Ordinal);
    }

    /// <summary>Verifies trigger creation is a complete multi-row in-page editor.</summary>
    [Fact]
    public void TriggerFeature_UsesFullAddEditorSubpage()
    {
        string triggerViewPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml");
        string triggerCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml.cs");

        string triggerView = File.ReadAllText(triggerViewPath);
        string triggerCode = File.ReadAllText(triggerCodePath);

        Assert.Contains("x:Name=\"TriggerListHost\"", triggerView, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TriggerEditorHost\"", triggerView, StringComparison.Ordinal);
        Assert.Contains("Visibility=\"{Binding IsListing", triggerView, StringComparison.Ordinal);
        Assert.Contains("Visibility=\"{Binding IsEditing", triggerView, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding CurrentEditor.Conditions}\"", triggerView, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding CurrentEditor.Actions}\"", triggerView, StringComparison.Ordinal);
        Assert.Contains("SelectedCondition", triggerView, StringComparison.Ordinal);
        Assert.Contains("SelectedAction", triggerView, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding ConditionDescriptionText}\"", triggerView, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding ActionDescriptionText}\"", triggerView, StringComparison.Ordinal);
        Assert.Contains("SaveTriggerButton_Click", triggerView, StringComparison.Ordinal);
        Assert.Contains("_viewModel.BeginCreate()", triggerCode, StringComparison.Ordinal);
        Assert.Contains("_viewModel.CancelEdit()", triggerCode, StringComparison.Ordinal);
        Assert.Contains("editor.SaveAsync", triggerCode, StringComparison.Ordinal);
        Assert.Contains("BackToTriggerListButton_Click", triggerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowTriggerNameStepAsync", triggerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowTriggerConditionStepAsync", triggerCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowTriggerActionStepAsync", triggerCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies notification settings and a notification service are present.</summary>
    [Fact]
    public void Notifications_AreConfiguredThroughSettingsAndService()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "SettingsViewModel.cs");
        string notificationServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "NotificationService.cs");
        string appSettingsPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppSettingsService.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsViewModel = File.ReadAllText(settingsViewModelPath);
        string notificationService = File.ReadAllText(notificationServicePath);
        string appSettings = File.ReadAllText(appSettingsPath);

        Assert.Contains("NotificationSectionTitleText", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("NotificationEnabledRow", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("NotificationEnabledToggle", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("NotificationLevelRow", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("NotificationEnabled", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("NotificationLevelBox", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("NotificationLevelOptions", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("NotificationEnabled", appSettings, StringComparison.Ordinal);
        Assert.Contains("NotificationLevel", appSettings, StringComparison.Ordinal);
        Assert.Contains("Microsoft.Windows.AppNotifications", notificationService, StringComparison.Ordinal);
        Assert.Contains("NotifyProxyModeChanged", notificationService, StringComparison.Ordinal);
        Assert.Contains("DeliverTriggerFiredNotificationAsync", notificationService, StringComparison.Ordinal);
        Assert.Contains("NotifyConnectionTestTimeout", notificationService, StringComparison.Ordinal);
        Assert.Contains("GetString(\"Notification.ProxyMode.Title\")", notificationService, StringComparison.Ordinal);
        Assert.Contains("AppendNotificationLog", notificationService, StringComparison.Ordinal);
        Assert.Contains("BuildNotificationDetail", notificationService, StringComparison.Ordinal);
        Assert.Contains("_appendLog(level, \"Notification\", message, BuildNotificationDetail(title, detail, error))", notificationService, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Clash# proxy mode\"", notificationService, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Clash# trigger fired\"", notificationService, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Clash# URL validation timed out\"", notificationService, StringComparison.Ordinal);
    }

    /// <summary>Verifies triggers and notifications communicate through runtime events rather than concrete singletons.</summary>
    [Fact]
    public void TriggerNotificationArchitecture_UsesRuntimeEventsAndInjectedBoundaries()
    {
        string triggerExecutorPath = FindSourceFile("ClashSharp", "ClashSharp.Application", "Triggers", "TriggerActionExecutor.cs");
        string triggerRuntimeAdapterPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "TriggerActionRuntimeAdapter.cs");
        string schedulerAdapterPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "TriggerSchedulerAdapters.cs");
        string schedulerPath = FindSourceFile("ClashSharp", "ClashSharp.Application", "Triggers", "TriggerScheduler.cs");
        string notificationServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "NotificationService.cs");
        string firedNotificationAdapterPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "TriggerFiredNotificationAdapter.cs");
        string applicationActionServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ApplicationActionService.cs");
        string appHostFactoryPath = FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "ClashSharpAppHostFactory.cs");
        string masterControlCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs");
        string triggerRuntimeEventsPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "TriggerRuntimeEvents.cs");
        string appCodePath = FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs");

        string triggerExecutor = File.ReadAllText(triggerExecutorPath);
        string triggerRuntimeAdapter = File.ReadAllText(triggerRuntimeAdapterPath);
        string schedulerAdapter = File.ReadAllText(schedulerAdapterPath);
        string scheduler = File.ReadAllText(schedulerPath);
        string notificationService = File.ReadAllText(notificationServicePath);
        string firedNotificationAdapter = File.ReadAllText(firedNotificationAdapterPath);
        string applicationActionService = File.ReadAllText(applicationActionServicePath);
        string appHostFactory = File.ReadAllText(appHostFactoryPath);
        string masterControlCode = File.ReadAllText(masterControlCodePath);
        string triggerRuntimeEvents = File.ReadAllText(triggerRuntimeEventsPath);
        string appCode = File.ReadAllText(appCodePath);

        Assert.Contains("ITriggerRuntimeEventSource", triggerRuntimeEvents, StringComparison.Ordinal);
        Assert.Contains("ITriggerRuntimeEventPublisher", triggerRuntimeEvents, StringComparison.Ordinal);
        Assert.Contains("TriggerRuntimeEventHub", triggerRuntimeEvents, StringComparison.Ordinal);
        Assert.Contains("ITriggerActionRuntime", triggerExecutor, StringComparison.Ordinal);
        Assert.Contains("ITriggerFiredNotificationSink", triggerExecutor, StringComparison.Ordinal);
        Assert.DoesNotContain("ITriggerRuntimeEventSource", triggerExecutor, StringComparison.Ordinal);
        Assert.DoesNotContain("RuntimeEventRaised +=", triggerExecutor, StringComparison.Ordinal);
        Assert.Contains("ITriggerRuntimeEventSource", schedulerAdapter, StringComparison.Ordinal);
        Assert.Contains("_source.RuntimeEventRaised += OnRuntimeEventRaised", schedulerAdapter, StringComparison.Ordinal);
        Assert.Contains("ITriggerSchedulerEventSource", scheduler, StringComparison.Ordinal);
        Assert.Contains("_eventSource.EventRaised += OnEventRaised", scheduler, StringComparison.Ordinal);
        Assert.Contains("IIdempotentTriggerNotificationSink", triggerRuntimeAdapter, StringComparison.Ordinal);
        Assert.Contains("ITriggerFiredNotificationSink", firedNotificationAdapter, StringComparison.Ordinal);
        string generationComposer = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Data", "AppDataGenerationRuntimeComposer.cs"));
        string generationRuntime = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Data", "AppDataGenerationRuntime.cs"));
        Assert.Contains("TriggerFiredNotificationAdapter fired = new(() => triggerState.NotificationsEnabled", generationComposer, StringComparison.Ordinal);
        Assert.Contains("new TriggerSchedulerEventSourceAdapter(events)", generationComposer, StringComparison.Ordinal);
        int catalogLoadIndex = generationRuntime.IndexOf(
            "TriggerPersistenceResult<TriggerDefinitionCatalog> catalog",
            StringComparison.Ordinal);
        int reconciliationIndex = generationRuntime.IndexOf(
            "outbox.ReconcileAdmittedAsync",
            StringComparison.Ordinal);
        Assert.True(catalogLoadIndex >= 0, "Trigger definition cache load is missing.");
        Assert.True(reconciliationIndex > catalogLoadIndex, "Definition cache must load before outbox reconciliation.");
        Assert.DoesNotContain("private readonly NotificationService", triggerExecutor, StringComparison.Ordinal);
        Assert.DoesNotContain("NotificationRaisedEventArgs", triggerExecutor, StringComparison.Ordinal);
        Assert.Contains("ITriggerRuntimeEventPublisher", notificationService, StringComparison.Ordinal);
        Assert.Contains("_triggerEvents.Publish(new TriggerRuntimeEvent", notificationService, StringComparison.Ordinal);
        Assert.DoesNotContain("public event EventHandler<NotificationRaisedEventArgs>? NotificationRaised", notificationService, StringComparison.Ordinal);
        Assert.Contains("ITriggerRuntimeEventPublisher", applicationActionService, StringComparison.Ordinal);
        Assert.Contains("_triggerEvents.Publish(new TriggerRuntimeEvent", applicationActionService, StringComparison.Ordinal);
        Assert.DoesNotContain("TriggerService.Instance", applicationActionService, StringComparison.Ordinal);
        Assert.DoesNotContain("NotificationService.Instance.NotifyProxyModeChanged", appCode, StringComparison.Ordinal);
        Assert.DoesNotContain("NotificationService.Instance.NotifyProxyModeChanged", File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain("TriggerEvaluationContextFactory.Create(TriggerEventKind.ProxyStarted)", File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain("TriggerService.Instance", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("NotificationService.Instance.NotifyProxyModeChanged", masterControlCode, StringComparison.Ordinal);
        Assert.DoesNotContain("TriggerService.Instance.Start()", appCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies settings changes are exposed as auditable log records through a startup subscriber.</summary>
    [Fact]
    public void SettingsChanges_AreAuditedThroughSettingsChangeEvents()
    {
        string appSettingsPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppSettingsService.cs");
        string auditServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppSettingsAuditLogService.cs");
        string auditStartupStepPath = FindSourceFile("ClashSharp", "ClashSharp", "AppHost", "Startup", "AppSettingsAuditStartupStep.cs");

        string appSettings = File.ReadAllText(appSettingsPath);
        string appSettingsMutations = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Service", "AppSettingsService.Mutations.cs"));
        string auditService = File.ReadAllText(auditServicePath);
        string auditStartupStep = File.ReadAllText(auditStartupStepPath);

        Assert.Contains("event EventHandler<AppSettingChangedEventArgs>? SettingChanged", appSettings, StringComparison.Ordinal);
        Assert.Contains("NotifySettingChanges", appSettingsMutations, StringComparison.Ordinal);
        Assert.Contains("handlers.GetInvocationList()", appSettingsMutations, StringComparison.Ordinal);
        Assert.Contains("AppSettingChangedEventArgs", appSettings, StringComparison.Ordinal);
        Assert.Contains("AppSettingsAuditLogService auditLog", auditStartupStep, StringComparison.Ordinal);
        Assert.Contains("auditLog.Start()", auditStartupStep, StringComparison.Ordinal);
        Assert.DoesNotContain("AppSettingsAuditLogService.Instance", auditStartupStep, StringComparison.Ordinal);
        Assert.Contains("\"Settings\"", auditService, StringComparison.Ordinal);
        Assert.Contains("AppendLog(\"Info\", \"Settings\"", auditService, StringComparison.Ordinal);
    }

    /// <summary>Verifies the tray menu exposes a page-navigation submenu backed by localized labels.</summary>
    [Fact]
    public void TrayMenu_ExposesPageNavigationSubmenu()
    {
        string trayServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "SystemTrayService.cs");
        string trayBuilderPath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "TrayMenuStateBuilder.cs");
        string mainWindowCodePath = FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs");

        string trayService = File.ReadAllText(trayServicePath);
        string trayBuilder = File.ReadAllText(trayBuilderPath);
        string mainWindowCode = File.ReadAllText(mainWindowCodePath);

        Assert.Contains("TrayPageMenuItem", trayBuilder, StringComparison.Ordinal);
        Assert.Contains("PagesMenuLabel", trayBuilder, StringComparison.Ordinal);
        Assert.Contains("PageItems", trayBuilder, StringComparison.Ordinal);
        Assert.Contains("Tray.Menu.Pages", trayBuilder, StringComparison.Ordinal);
        Assert.Contains("VisibleFeatureIds", trayBuilder, StringComparison.Ordinal);
        Assert.Contains("AttachSubmenu(menu, state.PagesMenuLabel)", trayService, StringComparison.Ordinal);
        Assert.Contains("AppendItem(pageMenu", trayService, StringComparison.Ordinal);
        Assert.Contains("if (!AppendMenu(menu, flags, id, label))", trayService, StringComparison.Ordinal);
        Assert.Contains("DestroyMenu(submenu)", trayService, StringComparison.Ordinal);
        Assert.Contains("DestroyMenu(menu)", trayService, StringComparison.Ordinal);
        Assert.Contains("if (IsAvailable && commandId != 0)", trayService, StringComparison.Ordinal);
        Assert.Contains("MapPageCommand", trayService, StringComparison.Ordinal);
        Assert.Contains("Action<string> openPage", trayService, StringComparison.Ordinal);
        Assert.Contains("RefreshTrayIcon", trayService, StringComparison.Ordinal);
        Assert.Contains("NavigateFromTray(tag", mainWindowCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the old abnormal-exit recovery policy is no longer exposed beside startup restore fallback.</summary>
    [Fact]
    public void Settings_DoNotExposeAbnormalExitRecoveryPolicy()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");
        string settingsViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "SettingsViewModel.cs");
        string dataPackagePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ClashDataPackageService.cs");

        string settingsXaml = File.ReadAllText(settingsXamlPath);
        string settingsViewModel = File.ReadAllText(settingsViewModelPath);
        string dataPackage = File.ReadAllText(dataPackagePath);

        Assert.DoesNotContain("ProxyRecoveryModeRow", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ProxyRecoveryModeOptions", settingsViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("IClashDataPackageSettings.ProxyRecoveryMode", dataPackage, StringComparison.Ordinal);
    }

    /// <summary>Verifies master tiles are catalog-driven and expose action tiles beyond passive information.</summary>
    [Fact]
    public void MasterControl_UsesTileCatalogWithSharedActions()
    {
        string masterViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "MasterControlViewModel.cs");
        string actionServicePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "ApplicationActionService.cs");
        string actionAdapterPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Adapters",
            "MasterControlActionsAdapter.cs");

        string masterViewModel = ClashSharp.Tests.Architecture.PartialTypeSource.Read(Path.GetDirectoryName(masterViewModelPath)!, "MasterControlViewModel");
        string actionService = File.ReadAllText(actionServicePath);
        string actionAdapter = File.ReadAllText(actionAdapterPath);

        Assert.Contains("MasterTileCatalog", masterViewModel, StringComparison.Ordinal);
        Assert.Contains("IMasterControlActions", masterViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("IApplicationActionDispatcher", masterViewModel, StringComparison.Ordinal);
        Assert.Contains("IApplicationActionDispatcher", actionAdapter, StringComparison.Ordinal);
        foreach (string expectedTile in new[]
        {
            "export-config",
            "import-config",
            "mihomo-version",
            "port",
            "blocked-url",
            "startup-launch",
            "transparent-proxy",
            "connection-sampling",
            "app-name",
            "app-version",
            "app-runtime",
            "notification-level",
            "triggers-enabled",
            "tray-visible-features",
            "close-behavior",
            "startup-behavior",
            "app-theme",
            "display-language",
            "sampling-interval",
            "app-accent",
            "restore-proxy-on-exit",
            "stale-proxy-check",
            "startup-conflict-check",
            "startup-guide",
            "mainland-feature-mode",
            "startup-restore-fallback",
            "mihomo-service",
            "core-config-file",
            "profile-count",
            "subscription-count",
            "proxy-node-count",
            "rule-count",
            "trigger-count",
            "system-log-count",
            "connection-records",
            "traffic-total",
            "traffic-snapshots",
            "node-health-records",
        })
        {
            Assert.Contains(expectedTile, masterViewModel, StringComparison.Ordinal);
        }

        Assert.Contains("ExportConfiguration", actionService, StringComparison.Ordinal);
        Assert.Contains("ImportConfiguration", actionService, StringComparison.Ordinal);
        Assert.Contains("SetLaunchAtStartup", actionService, StringComparison.Ordinal);
        Assert.Contains("SetTransparentProxy", actionService, StringComparison.Ordinal);
        Assert.Contains("ApplicationAction.UiPickerRequired.Format", actionService, StringComparison.Ordinal);
        Assert.DoesNotContain("requires a UI picker", actionService, StringComparison.Ordinal);
    }

    /// <summary>Verifies multi-select dialogs share option rows and export uses native single selection.</summary>
    [Fact]
    public void DialogOptionRowComponent_IsUsedBySettingsAndSearchableDialogs()
    {
        string componentXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "DialogOptionRow.xaml");
        string searchableComponentXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "SearchableOptionList.xaml");
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");
        string masterControlCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs");

        string componentXaml = File.ReadAllText(componentXamlPath);
        string searchableComponentXaml = File.ReadAllText(searchableComponentXamlPath);
        string settingsCode = File.ReadAllText(settingsCodePath);
        string masterControlCode = File.ReadAllText(masterControlCodePath);

        Assert.Contains("x:Class=\"ClashSharp.Components.DialogOptionRow\"", componentXaml, StringComparison.Ordinal);
        Assert.Contains("Title", componentXaml, StringComparison.Ordinal);
        Assert.Contains("Description", componentXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<ToggleButton", componentXaml, StringComparison.Ordinal);
        Assert.Contains("SelectionMode=\"Multiple\"", searchableComponentXaml, StringComparison.Ordinal);
        Assert.Contains("<RadioButtons", searchableComponentXaml, StringComparison.Ordinal);
        Assert.Contains("MinWidth=\"0\"", componentXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("IsHitTestVisible=\"False\"", componentXaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name", searchableComponentXaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.HelpText", searchableComponentXaml, StringComparison.Ordinal);
        Assert.Contains("Grid.Column=\"1\"", componentXaml, StringComparison.Ordinal);
        Assert.Contains("HorizontalContentAlignment=\"Stretch\"", componentXaml, StringComparison.Ordinal);
        Assert.Contains("<ColumnDefinition Width=\"*\" />", componentXaml, StringComparison.Ordinal);
        Assert.Contains("Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", componentXaml, StringComparison.Ordinal);
        Assert.Contains("Foreground=\"{ThemeResource TextFillColorSecondaryBrush}\"", componentXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"SelectedGlyph\"", componentXaml, StringComparison.Ordinal);
        Assert.Contains("<ListView", searchableComponentXaml, StringComparison.Ordinal);
        Assert.Contains("Property=\"HorizontalContentAlignment\" Value=\"Stretch\"", searchableComponentXaml, StringComparison.Ordinal);
        string packagePresenter = File.ReadAllText(FindSourceFile(
            "ClashSharp", "ClashSharp", "Presentation", "Dialogs", "DataPackageDialogPresenter.cs"));
        Assert.Contains("_dataPackages.ExportAsync", settingsCode, StringComparison.Ordinal);
        Assert.Contains("RadioButtons scopeSelector", packagePresenter, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogOptionRow", packagePresenter, StringComparison.Ordinal);
        Assert.Contains("DialogOptionRow", searchableComponentXaml, StringComparison.Ordinal);
        Assert.Contains("_tileEditor.ShowAsync(GetDialogXamlRoot(), cancellationToken)", masterControlCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies reusable cards and dense card rows pin text to theme-aware foreground brushes.</summary>
    [Fact]
    public void CardText_UsesThemeForegroundBrushesForReadableStates()
    {
        string settingRowPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "SettingRow.xaml");
        string masterInfoTilePath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "MasterInfoTile.xaml");
        string masterControlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml");
        string statisticsPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Statistics.xaml");
        string triggersPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Triggers.xaml");
        string logsPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Logs.xaml");
        string profilesPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Profiles.xaml");

        string settingRow = File.ReadAllText(settingRowPath);
        string masterInfoTile = File.ReadAllText(masterInfoTilePath);
        string masterControl = File.ReadAllText(masterControlPath);
        string statistics = File.ReadAllText(statisticsPath);
        string triggers = File.ReadAllText(triggersPath);
        string logs = File.ReadAllText(logsPath);
        string profiles = File.ReadAllText(profilesPath);

        Assert.Contains("Text=\"{Binding Title, ElementName=Root}\" Style=\"{ThemeResource BodyTextBlockStyle}\" Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", settingRow, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Value, ElementName=Root}\"", masterInfoTile, StringComparison.Ordinal);
        Assert.Contains("Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", masterInfoTile, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Value}\" Style=\"{ThemeResource BodyStrongTextBlockStyle}\" Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", masterControl, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TotalTrafficText\" Text=\"{Binding TotalTrafficText}\" Style=\"{ThemeResource CaptionTextBlockStyle}\" Foreground=\"{ThemeResource TextFillColorSecondaryBrush}\"", statistics, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TotalTransferValueText\" Text=\"{Binding TotalTransferValueText}\" Style=\"{StaticResource ClashStatValueTextBlockStyle}\"", statistics, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding ConditionsSummary}\" Style=\"{ThemeResource BodyTextBlockStyle}\" Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", triggers, StringComparison.Ordinal);
        Assert.Contains("Grid.Column=\"1\" Text=\"{Binding LevelDisplay}\" Style=\"{ThemeResource CaptionTextBlockStyle}\" Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", logs, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ActiveProfileText\" Text=\"{Binding ActiveProfileText}\" Style=\"{ThemeResource BodyTextBlockStyle}\" Foreground=\"{ThemeResource TextFillColorPrimaryBrush}\"", profiles, StringComparison.Ordinal);
    }

    /// <summary>Verifies conflict dialogs use general conflict wording and place actions below status text.</summary>
    [Fact]
    public void StartupConflictDialogPresenter_UsesGeneralConflictCopyAndStackedActions()
    {
        string presenterPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Dialogs",
            "StartupConflictDialogPresenter.cs");
        string presenterCode = File.ReadAllText(presenterPath);

        Assert.Contains("StartupConflict.Dialog.Introduction", presenterCode, StringComparison.Ordinal);
        Assert.Contains("Orientation = Orientation.Vertical", presenterCode, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Right", presenterCode, StringComparison.Ordinal);
        Assert.Contains("BindText(statusText, display, nameof(StartupConflictDisplay.StatusText))", presenterCode, StringComparison.Ordinal);
        Assert.Contains("display.CompleteRepair(result)", presenterCode, StringComparison.Ordinal);
        Assert.Contains("repairButton.IsEnabled = display.CanRepair", presenterCode, StringComparison.Ordinal);
        Assert.Contains("private const double DialogWidth = 560", presenterCode, StringComparison.Ordinal);
        Assert.Contains("Func<string, string> getString", presenterCode, StringComparison.Ordinal);
        Assert.Contains("IApplicationErrorSink errorSink", presenterCode, StringComparison.Ordinal);
        Assert.Contains(
            "ReportUnexpectedAsync(errorSink, exception, cancellationToken)",
            presenterCode,
            StringComparison.Ordinal);
        Assert.DoesNotContain("LocalizationService.Instance", presenterCode, StringComparison.Ordinal);
        Assert.DoesNotContain("exception.Message", presenterCode, StringComparison.Ordinal);
        Assert.Contains("CenteredDialogOverlay.ShowAsync", presenterCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ContentDialogMinWidth", presenterCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ContentDialogMaxWidth", presenterCode, StringComparison.Ordinal);
        Assert.Contains("MinWidth = 420", presenterCode, StringComparison.Ordinal);
        Assert.Contains("MaxWidth = 500", presenterCode, StringComparison.Ordinal);
        Assert.Contains("Math.Min(420", presenterCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup dialogs use the window root and bounded content to remain centered and visible.</summary>
    [Fact]
    public void StartupDialogs_UseWindowRootAndBoundedContent()
    {
        string masterControlCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs");
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");
        string guideXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "StartupGuideDialog.xaml");
        string guideCodePath = FindSourceFile("ClashSharp", "ClashSharp", "Components", "StartupGuideDialog.xaml.cs");
        string presenterPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Dialogs",
            "StartupConflictDialogPresenter.cs");
        string guidePresenterPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Dialogs",
            "StartupGuidePresenter.cs");
        string overlayPath = FindSourceFile(
            "ClashSharp",
            "ClashSharp",
            "Presentation",
            "Dialogs",
            "CenteredDialogOverlay.cs");

        string masterControlCode = File.ReadAllText(masterControlCodePath);
        string settingsCode = File.ReadAllText(settingsCodePath);
        string mainWindowCode = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs"));
        string guideXaml = File.ReadAllText(guideXamlPath);
        string guideCode = File.ReadAllText(guideCodePath);
        string presenterCode = File.ReadAllText(presenterPath);
        string guidePresenterCode = File.ReadAllText(guidePresenterPath);
        string overlayCode = File.ReadAllText(overlayPath);

        Assert.Contains("GetDialogXamlRoot()", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("App.MainWindow?.Content is FrameworkElement root", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("_diagnostics.ShowLatencyDialogAsync(GetDialogXamlRoot()", masterControlCode, StringComparison.Ordinal);
        Assert.Contains("SettingsConfirmationDialog.ForClearData(GetDialogXamlRoot()", settingsCode, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment=\"Center\"", guideXaml, StringComparison.Ordinal);
        Assert.Contains("VerticalAlignment=\"Center\"", guideXaml, StringComparison.Ordinal);
        Assert.Contains("DialogViewport.GetAvailableSize(root)", guideCode, StringComparison.Ordinal);
        Assert.DoesNotContain("root.Size.Width", guideCode, StringComparison.Ordinal);
        // Let native measurement reserve the actual scaled header/title/footer, rather than
        // estimating their height from the window. The remaining row must constrain scrolling.
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement guide = XDocument.Parse(guideXaml).Descendants(presentation + "Grid")
            .Single(element => (string?)element.Attribute(xaml + "Name") == "GuideContent");
        Assert.Collection(guide.Element(presentation + "Grid.RowDefinitions")!.Elements(),
            row => Assert.Equal("Auto", (string?)row.Attribute("Height")),
            row => Assert.Equal("*", (string?)row.Attribute("Height")));
        XElement checks = Assert.Single(guide.Elements(presentation + "ScrollViewer"));
        Assert.Equal("1", (string?)checks.Attribute("Grid.Row"));
        Assert.Equal("Auto", (string?)checks.Attribute("VerticalScrollBarVisibility"));
        Assert.Contains("_layoutRoot.Changed += OnRootChanged", guideCode, StringComparison.Ordinal);
        Assert.Contains("_layoutRoot.Changed -= OnRootChanged", guideCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Width=\"520\"", guideXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("MaxWidth=\"520\"", guideXaml, StringComparison.Ordinal);
        Assert.Contains("<x:Double x:Key=\"ContentDialogMaxWidth\">688</x:Double>", guideXaml, StringComparison.Ordinal);
        Assert.Contains(
            "await _startupGuide.ShowAsync(GetDialogXamlRoot(), cancellationToken)",
            masterControlCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "await _startupGuide.ShowAsync(GetDialogXamlRoot(), cancellationToken)",
            settingsCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "await Runtime.ShowStartupGuideAsync(xamlRoot, _windowLifetime.Token)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.DoesNotContain("CenteredDialogOverlay", guideCode, StringComparison.Ordinal);
        Assert.Contains(
            "WindowDialogCoordinator.ShowAsync(dialog, xamlRoot, cancellationToken)",
            guidePresenterCode,
            StringComparison.Ordinal);
        Assert.Contains(
            "_checks.GetChecksAsync(cancellationToken)",
            guidePresenterCode,
            StringComparison.Ordinal);
        Assert.Contains("private const double DialogWidth = 560", presenterCode, StringComparison.Ordinal);
        Assert.Contains("CenteredDialogOverlay.ShowAsync", presenterCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ContentDialog dialog = new()", presenterCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Popup", overlayCode, StringComparison.Ordinal);
        Assert.Contains("ThemedContentDialog dialog = new()", overlayCode, StringComparison.Ordinal);
        Assert.Contains("XamlRoot = xamlRoot", overlayCode, StringComparison.Ordinal);
        Assert.Contains("ContentDialogMaxWidth", overlayCode, StringComparison.Ordinal);
        Assert.Contains("DialogViewport.GetAvailableSize(xamlRoot)", overlayCode, StringComparison.Ordinal);
        Assert.DoesNotContain("xamlRoot.Size.Height", overlayCode, StringComparison.Ordinal);
        Assert.Contains("await dialog.ShowManagedAsync(cancellationToken)", overlayCode, StringComparison.Ordinal);
        Assert.Contains("MaxHeight = Math.Min(420", presenterCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies maintenance actions are right-aligned links instead of full-height row buttons.</summary>
    [Fact]
    public void SettingsXaml_UsesRightAlignedMaintenanceLinks()
    {
        string settingsXamlPath = Path.Combine(AppContext.BaseDirectory, "View", "Settings.xaml");

        string settingsXaml = File.ReadAllText(settingsXamlPath);

        Assert.Contains("x:Name=\"ResetAllSettingsLink\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ClearAllDataLink\"", settingsXaml, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment=\"Right\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ResetAllSettingsButton\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"ClearAllDataButton\"", settingsXaml, StringComparison.Ordinal);
    }

    /// <summary>Verifies network repair dialog content is scroll-constrained and row buttons stay centered.</summary>
    [Fact]
    public void SettingsCodeBehind_ConstrainsNetworkRepairDialog()
    {
        string settingsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Settings.xaml.cs");

        string settingsCode = File.ReadAllText(settingsCodePath);
        string repair = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "Presentation", "Dialogs", "SettingsNetworkRepairPresenter.cs"));

        Assert.Contains("_networkRepair.ShowAsync(GetDialogXamlRoot(), token)", settingsCode, StringComparison.Ordinal);
        Assert.Contains("new ScrollViewer", repair, StringComparison.Ordinal);
        Assert.Contains("MaxHeight =", repair, StringComparison.Ordinal);
        Assert.Contains("VerticalScrollBarVisibility = ScrollBarVisibility.Auto", repair, StringComparison.Ordinal);
        Assert.Contains("VerticalAlignment = VerticalAlignment.Center", repair, StringComparison.Ordinal);
        Assert.Contains("MaxWidth = 640", repair, StringComparison.Ordinal);
    }

    /// <summary>Verifies the logs page exposes an explicit back button.</summary>
    [Fact]
    public void LogsXaml_ContainsBackButton()
    {
        string logsXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Logs.xaml");
        string logsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Logs.xaml.cs");

        string logsXaml = File.ReadAllText(logsXamlPath);
        string logsCode = File.ReadAllText(logsCodePath);

        Assert.Contains("x:Name=\"BackButton\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("BackButton_Click", logsXaml, StringComparison.Ordinal);
        Assert.Contains("_navigateBack();", logsCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Frame.", logsCode, StringComparison.Ordinal);
    }

    /// <summary>Verifies the logs page exposes search, filters, and complete visible log columns.</summary>
    [Fact]
    public void LogsXaml_ExposesSearchFiltersAndCompleteColumns()
    {
        string logsXamlPath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Logs.xaml");
        string logsCodePath = FindSourceFile("ClashSharp", "ClashSharp", "View", "Logs.xaml.cs");
        string logsViewModelPath = FindSourceFile("ClashSharp", "ClashSharp", "ViewModel", "LogsViewModel.cs");
        string logStoragePath = FindSourceFile("ClashSharp", "ClashSharp", "Service", "LogStorageService.cs");

        string logsXaml = File.ReadAllText(logsXamlPath);
        string logsCode = File.ReadAllText(logsCodePath);
        string logsViewModel = File.ReadAllText(logsViewModelPath);
        string logStorage = ClashSharp.Tests.Architecture.PartialTypeSource.Read(Path.GetDirectoryName(logStoragePath)!, "LogStorageService");

        Assert.Contains("x:Name=\"LogSearchBox\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"LevelFilterBox\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"CategoryFilterBox\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding SearchText, Mode=OneWay}\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding LevelFilterOptions}\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("ItemsSource=\"{Binding CategoryFilterOptions}\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding CreatedAtDisplay}\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding LevelDisplay}\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding SourceDisplay}\"", logsXaml, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Message}\"", logsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("SummaryDisplay", logsXaml, StringComparison.Ordinal);
        Assert.Contains("LogSearchBox_TextChanged", logsCode, StringComparison.Ordinal);
        Assert.Contains("ApplySearchText", logsViewModel, StringComparison.Ordinal);
        Assert.Contains("SelectedLevelFilter", logsViewModel, StringComparison.Ordinal);
        Assert.Contains("SelectedCategoryFilter", logsViewModel, StringComparison.Ordinal);
        Assert.Contains("_logStorage.GetLogs(", logsViewModel, StringComparison.Ordinal);
        Assert.Contains("VisibleLogLimit,", logsViewModel, StringComparison.Ordinal);
        Assert.Contains("GetLogSources", logStorage, StringComparison.Ordinal);
    }

    /// <summary>Verifies startup dialogs are explicitly scheduled after runtime readiness.</summary>
    [Fact]
    public void MainWindowCodeBehind_RunsStartupFlowAfterRuntimeReadiness()
    {
        string mainWindowCodePath = FindSourceFile("ClashSharp", "ClashSharp", "MainWindow.xaml.cs");

        string mainWindowCode = File.ReadAllText(mainWindowCodePath);
        int runtimeReadyIndex = mainWindowCode.IndexOf(
            "_runtimeReady = true;",
            StringComparison.Ordinal);
        int scheduleIndex = mainWindowCode.IndexOf(
            "_startupFlow.TrySchedule(",
            StringComparison.Ordinal);

        Assert.True(runtimeReadyIndex >= 0, "Runtime readiness transition is missing.");
        Assert.True(
            scheduleIndex > runtimeReadyIndex,
            "Startup flow must be scheduled only after runtime dependencies are ready.");
        Assert.Contains(
            "DispatcherQueue.TryEnqueue(RunStartupFlowOnDispatcher)",
            mainWindowCode,
            StringComparison.Ordinal);
        Assert.DoesNotContain("ContentFrame.Loaded", mainWindowCode, StringComparison.Ordinal);
        Assert.DoesNotContain("OnContentFrameLoaded", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("xamlRoot is null", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("GetDialogXamlRoot()", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("Content is FrameworkElement root", mainWindowCode, StringComparison.Ordinal);
        Assert.DoesNotContain("XamlRoot = ContentFrame.XamlRoot", mainWindowCode, StringComparison.Ordinal);
        Assert.DoesNotContain("XamlRoot? xamlRoot = ContentFrame.XamlRoot", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("SkipStartupDialogsArgument", mainWindowCode, StringComparison.Ordinal);
        Assert.Contains("ShouldSkipStartupDialogs()", mainWindowCode, StringComparison.Ordinal);
        Assert.DoesNotContain("SingleInstanceService", mainWindowCode, StringComparison.Ordinal);
        Assert.DoesNotContain("ResolveSingleInstanceConflictAsync", mainWindowCode, StringComparison.Ordinal);
        Assert.DoesNotContain("Activated += OnWindowActivated", mainWindowCode, StringComparison.Ordinal);
    }

    /// <summary>Guards primary host construction behind an actual completed compositor frame.</summary>
    [Fact]
    public void AppStartup_WaitsForRenderedStartupShellBeforeBuildingHost()
    {
        string application = File.ReadAllText(
            FindSourceFile("ClashSharp", "ClashSharp", "App.xaml.cs"));

        Assert.Contains("CompositionTarget.Rendered += OnRendered", application, StringComparison.Ordinal);
        Assert.Contains("firstFrame.WaitAsync(", application, StringComparison.Ordinal);
        Assert.Contains("CompositionTarget.Rendered -= OnRendered", application, StringComparison.Ordinal);
        Assert.Contains("_startupDiagnostics.Start();", application, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(application, "_startupDiagnostics.Start();"));
        Assert.DoesNotContain(
            "window.Activate();\n        await Task.Yield();",
            application,
            StringComparison.Ordinal);
    }

    /// <summary>Verifies startup does not require unused Windows App SDK main/singleton deployment initialization.</summary>
    [Fact]
    public void AppProject_ConfiguresDirectExeWindowsAppSdkStartup()
    {
        string projectPath = FindSourceFile("ClashSharp", "ClashSharp", "ClashSharp.csproj");

        string projectXml = File.ReadAllText(projectPath);

        Assert.Contains("<WindowsAppSdkDeploymentManagerInitialize>false</WindowsAppSdkDeploymentManagerInitialize>", projectXml, StringComparison.Ordinal);
        Assert.Contains("<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>", projectXml, StringComparison.Ordinal);
    }

    /// <summary>Every authored catalog must be available to native framework resource language resolution.</summary>
    [Fact]
    public void PackageManifest_DeclaresAllSupportedNativeResourceLanguages()
    {
        XDocument manifest = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "Package.appxmanifest"));
        XNamespace package = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        string[] declared = manifest.Root!.Element(package + "Resources")!.Elements(package + "Resource")
            .Select(element => (string)element.Attribute("Language")!).ToArray();
        AppLanguage[] languages = LocalizationService.GetSupportedLanguages().Select(item => item.Language)
            .Where(language => language != AppLanguage.AutoDetect).ToArray();
        string[] expected = languages.Select(language =>
            LocalizationService.ResolveResourceLanguageTag(language, CultureInfo.InvariantCulture)).ToArray();

        Assert.Equal(languages.Length, declared.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), declared.Order(StringComparer.OrdinalIgnoreCase));
        foreach (AppLanguage language in languages)
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(LocalizationService.ResolveResourceLanguageTag(language, CultureInfo.InvariantCulture));
            Assert.Equal(language, LocalizationService.ResolveEffectiveLanguage(AppLanguage.AutoDetect, culture));
        }
    }

    /// <summary>Verifies the single application has separate normal-launch and proxy-restore startup tasks.</summary>
    [Fact]
    public void PackageManifest_DeclaresOneProductApplicationAndIndependentStartupTasks()
    {
        string manifestPath = FindSourceFile("ClashSharp", "ClashSharp", "Package.appxmanifest");

        string manifestXml = File.ReadAllText(manifestPath);
        XDocument manifest = XDocument.Parse(manifestXml);
        XElement application = Assert.Single(
            manifest.Descendants(),
            static element => element.Name.LocalName == "Application");

        Assert.Equal("App", (string?)application.Attribute("Id"));
        Assert.Contains("xmlns:uap5=\"http://schemas.microsoft.com/appx/manifest/uap/windows10/5\"", manifestXml, StringComparison.Ordinal);
        Assert.Contains("Category=\"windows.startupTask\"", manifestXml, StringComparison.Ordinal);
        Assert.Contains("TaskId=\"ClashSharpStartup\"", manifestXml, StringComparison.Ordinal);
        Assert.Contains("EntryPoint=\"Windows.FullTrustApplication\"", manifestXml, StringComparison.Ordinal);
        Assert.DoesNotContain("updater", manifestXml, StringComparison.OrdinalIgnoreCase);

        XNamespace uap5 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/5";
        XNamespace uap10 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/10";
        XElement[] tasks = application.Descendants(uap5 + "StartupTask").ToArray();
        Assert.Equal(2, tasks.Length);
        XElement normal = Assert.Single(tasks, task => (string?)task.Attribute("TaskId") == "ClashSharpStartup");
        XElement restore = Assert.Single(tasks, task => (string?)task.Attribute("TaskId") == "ClashSharpProxyRestoreFallback");
        Assert.Equal("false", (string?)restore.Attribute("Enabled"));
        Assert.Equal("false", (string?)normal.Attribute("Enabled"));
        Assert.Null(normal.Parent!.Attribute(uap10 + "Parameters"));
        Assert.Equal("--restore-proxy-on-startup", (string?)restore.Parent!.Attribute(uap10 + "Parameters"));
        Assert.Equal("ClashSharp.exe", (string?)restore.Parent.Attribute("Executable"));
    }

    /// <summary>Keeps the lifetime lock visible to the Installer without disabling all AppData virtualization.</summary>
    [Fact]
    public void PackageManifest_ExcludesOnlyTheSharedProductDirectoryFromFileVirtualization()
    {
        XDocument manifest = XDocument.Load(FindSourceFile("ClashSharp", "ClashSharp", "Package.appxmanifest"));
        XNamespace package = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        XNamespace virtualization = "http://schemas.microsoft.com/appx/manifest/virtualization/windows10";
        XNamespace restricted = "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities";
        XElement properties = Assert.Single(manifest.Root!.Elements(package + "Properties"));
        XElement declaration = Assert.Single(properties.Elements(virtualization + "FileSystemWriteVirtualization"));
        XElement exclusions = Assert.Single(declaration.Elements(virtualization + "ExcludedDirectories"));
        XElement exclusion = Assert.Single(exclusions.Elements(virtualization + "ExcludedDirectory"));

        Assert.Equal("$(KnownFolder:LocalAppData)\\" + InstallerStateLayout.ProductDirectoryName, exclusion.Value);
        Assert.Single(
            manifest.Descendants(restricted + "Capability"),
            element => (string?)element.Attribute("Name") == "unvirtualizedResources");
        Assert.DoesNotContain(
            properties.Elements(),
            element => element.Name.LocalName == "FileSystemWriteVirtualization" && element.Name != declaration.Name);
        XElement registryDeclaration = Assert.Single(properties.Elements(virtualization + "RegistryWriteVirtualization"));
        XElement registryExclusions = Assert.Single(registryDeclaration.Elements(virtualization + "ExcludedKeys"));
        Assert.Equal(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings",
            Assert.Single(registryExclusions.Elements(virtualization + "ExcludedKey")).Value);
        Assert.DoesNotContain(
            properties.Elements(),
            element => element.Name.LocalName == "RegistryWriteVirtualization" && element.Name != registryDeclaration.Name);
    }

    /// <summary>Counts non-overlapping occurrences of a string fragment.</summary>
    private static int CountOccurrences(string value, string fragment)
    {
        int count = 0;
        int index = 0;
        while ((index = value.IndexOf(fragment, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += fragment.Length;
        }

        return count;
    }

    /// <summary>Finds a source file by walking upward from the test output directory.</summary>
    /// <param name="segments">Path segments relative to a repository root candidate.</param>
    /// <returns>Existing source file path.</returns>
    private static string FindSourceFile(params string[] segments)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine([directory.FullName, .. segments]);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Source file was not found.", Path.Combine(segments));
    }

    /// <summary>Finds a source directory by walking upward from the test output directory.</summary>
    /// <param name="segments">Path segments relative to a repository root candidate.</param>
    /// <returns>Existing source directory path.</returns>
    private static string FindSourceDirectory(params string[] segments)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine([directory.FullName, .. segments]);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(Path.Combine(segments));
    }

    /// <summary>Verifies long content pages opt into vertical scrolling without horizontal overflow bars.</summary>
    [Theory]
    [InlineData("View", "MasterControl.xaml")]
    [InlineData("View", "Settings.xaml")]
    [InlineData("View", "Statistics.xaml")]
    public void ScrollViewerPages_UseVerticalAutoScrolling(string directory, string fileName)
    {
        string xamlPath = Path.Combine(AppContext.BaseDirectory, directory, fileName);

        string xaml = File.ReadAllText(xamlPath);

        Assert.Contains("VerticalScrollBarVisibility=\"Auto\"", xaml, StringComparison.Ordinal);
        Assert.Contains("HorizontalScrollBarVisibility=\"Disabled\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Padding=\"{StaticResource ClashPagePadding}\"", xaml, StringComparison.Ordinal);
    }
}
