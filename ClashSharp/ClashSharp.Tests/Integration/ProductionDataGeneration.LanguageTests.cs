extern alias ClashSharpUi;
using System.Globalization;
using System.Xml.Linq;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using ClashSharp.Settings;
using UiAdapter = ClashSharpUi::ClashSharp.Presentation.Adapters;
using UiComposition = ClashSharpUi::ClashSharp.Presentation.Composition;
using UiData = ClashSharpUi::ClashSharp.Hosting.Data;
using UiService = ClashSharpUi::ClashSharp.Service;
using UiView = ClashSharpUi::ClashSharp.ViewModel;

namespace ClashSharp.Tests.Integration;

public sealed partial class ProductionDataGenerationTests
{
    [Fact]
    public async Task PageImportAndReset_PublishShellAndActiveSettingsTextInTheSameLanguageEvent()
    {
        await using DataGenerationTestDirectory directory = new();
        await using Fixture fixture = new(directory);
        UiService.LocalizationService localization = new();
        string nativeTag = UiService.LocalizationService.ResolveResourceLanguageTag(AppLanguage.AutoDetect, CultureInfo.CurrentUICulture);
        UiService.LanguageResourceCoordinator resources = new(localization, () => nativeTag, value => nativeTag = value);
        var settings = await StartReplacementFixtureAsync(fixture, new NetworkSurface(), new AppearanceSurface(resources.Apply));
        UiService.RestartRequiredStateService restart = new();
        UiData.GenerationSettingsDataReplacement replacement = new(fixture.CreateReplacementCoordinator(), restart.RequireRestart,
            _ => throw new InvalidOperationException("Unexpected recovery restart."));
        UiComposition.SettingsPageOperations operations = new(new UiData.GenerationLogStorage(fixture.Manager),
            new UiData.GenerationDataPackageExporter(fixture.Manager, fixture.Admission, directory.RootPath), replacement,
            new ReplacementPageErrorSink(), new SettingsExportCoordinator(fixture.Admission));
        UiView.SettingsViewModel page = new(new UiAdapter.AppSettingsStore(settings),
            _ => throw new InvalidOperationException("Unexpected second language write."),
            _ => throw new InvalidOperationException("Unexpected second theme write."), localization.GetString,
            () => new("config.yaml", true, "mihomo.exe"), new ReplacementPageErrorSink(), () => { }, () => { },
            _ => Task.FromResult(false), _ => Task.CompletedTask, _ => Task.CompletedTask, (_, _) => Task.FromResult(204),
            applyLaunchAtStartupAsync: (_, _) => throw new InvalidOperationException("Unexpected startup change."),
            applyConnectionSamplingAsync: (_, _, _) => throw new InvalidOperationException("Unexpected sampling change."),
            applyNetworkSettingsAsync: (_, _, _) => throw new InvalidOperationException("Unexpected network change."),
            replaceAllSettingsAsync: replacement.ResetAllSettingsAsync, runtimeGroupReset: fixture.Authority,
            supportedLanguages: UiService.LocalizationService.GetSupportedLanguages().ToArray(),
            isDisplayLanguageRestartPending: language => language != localization.CurrentLanguage);
        page.Load();
        using var binding = UiComposition.MainWindowComposition.CreateStartupShell(settings, localization, static () => throw new InvalidOperationException())
            .BindCurrentPageLocalization(() => page);
        using UiView.MainWindowViewModel shell = new(new UiAdapter.ShellLocalizationAdapter(localization));
        string navigation = shell.SettingsText;
        string title = page.PageTitleText;
        string languageLabel = page.LanguageTitleText;
        var choices = page.DisplayLanguageOptions;
        shell.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(shell.SettingsText)) { navigation = shell.SettingsText; }
        };
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.PageTitleText)) { title = page.PageTitleText; }
            if (args.PropertyName == nameof(page.LanguageTitleText)) { languageLabel = page.LanguageTitleText; }
        };
        // Observe after both production subscribers but before a post-commit reload can mask a missed notification.
        List<(AppLanguage Language, string Navigation, string Title, string Label, string Auto)> frames = [];
        localization.LanguageChanged += (_, _) => frames.Add((resources.CaptureLanguage(), navigation, title, languageLabel, choices[0]));
        AppLanguage target = UiService.LocalizationService.IsRightToLeft(AppLanguage.AutoDetect, CultureInfo.CurrentUICulture)
            ? AppLanguage.German : AppLanguage.Persian;
        XDocument package = EmptyPackage();
        package.Root!.Element("Settings")!.Add(new XElement("Setting",
            new XAttribute("Name", SettingsRegistry.Keys.DisplayLanguage.Value), new XAttribute("Value", target.ToString())));
        string input = Path.Combine(directory.RootPath, "language.xml");
        await File.WriteAllTextAsync(input, package.ToString());
        using var import = await operations.PrepareDataImportAsync(input, CancellationToken.None);
        Assert.NotNull(import);
        Assert.Empty(frames);

        var result = await operations.ImportDataPackageAsync(import, CancellationToken.None);
        Assert.Empty(result.Warnings);
        page.ReloadAfterDataImport(result);
        AssertFrame(target, 1);

        await page.ResetAllSettingsAsync(CancellationToken.None);
        AssertFrame(AppLanguage.AutoDetect, 2);

        void AssertFrame(AppLanguage expected, int count)
        {
            Assert.Equal(count, frames.Count);
            string expectedTitle = localization.GetString("Nav.Settings");
            Assert.Equal((expected, expectedTitle, expectedTitle, localization.GetString("Settings.Language.Title"),
                localization.GetString("Settings.Language.AutoDetect")), frames[^1]);
            Assert.Equal(expected, settings.DisplayLanguage);
            Assert.Equal(expected, page.DisplayLanguage);
            Assert.Equal(expected == AppLanguage.AutoDetect ? 0 : (int)expected + 1, page.DisplayLanguageIndex);
            Assert.Same(choices, page.DisplayLanguageOptions);
            Assert.False(page.HasRestartRequiredSettings);
            Assert.False(restart.IsRestartPending);
            Assert.Equal(expectedTitle, navigation);
            Assert.Equal(expectedTitle, title);
        }
    }
}
