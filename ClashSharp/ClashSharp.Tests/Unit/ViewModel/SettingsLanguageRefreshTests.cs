using System.Globalization;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Settings;
using ClashSharp.Strings;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class SettingsViewModelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LanguageChange_RelocalizesOutstandingErrorWithoutReapplyingTheRejectedPort(bool hasDiagnostic)
    {
        LocalizationService language = new() { CurrentLanguage = AppLanguage.English };
        int attempts = 0;
        SettingsViewModel page = CreateRuntimeMutationViewModel(new FakeSettingsStore { MixedPort = 10000 },
            getString: language.GetString,
            applyNetworkSettingsAsync: (_, _, _) =>
            {
                attempts++;
                return Task.FromException(hasDiagnostic
                    ? new StableRuntimeDiagnosticException("geo.assets_missing", "private detail")
                    : new IOException("private detail"));
            });
        page.MixedPortValue = 12000;
        await page.ApplyNetworkSettingsCommand.ExecutionTask!;
        string displayedError = page.OperationErrorText;
        string original = displayedError;
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.OperationErrorText)) { displayedError = page.OperationErrorText; }
        };

        language.CurrentLanguage = AppLanguage.Persian;
        page.RefreshLocalization();

        Assert.NotEqual(original, displayedError);
        Assert.Equal(hasDiagnostic ? language.GetString("RuntimeFailure.GeoData") + " [geo.assets_missing]"
            : language.GetString("Application.UnexpectedError"), displayedError);
        Assert.True(page.HasOperationError);
        Assert.Equal(10000, page.MixedPort);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task LanguageChange_RefreshesResetWarningAndRetryWithoutRepeatingTheReset()
    {
        LocalizationService language = new() { CurrentLanguage = AppLanguage.English };
        int replacements = 0;
        SettingsViewModel page = CreateTestPage(new FakeSettingsStore(), getString: language.GetString,
            replaceAllSettingsAsync: _ =>
            {
                replacements++;
                return Task.FromResult(new SettingsDataReplacementResult(false, ["warning"]));
            });
        page.Load();
        await page.ResetAllSettingsAsync(CancellationToken.None);
        string warning = page.DataReplacementWarningText;
        string retry = page.RetrySettingsResetText;
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.DataReplacementWarningText)) { warning = page.DataReplacementWarningText; }
            if (args.PropertyName == nameof(page.RetrySettingsResetText)) { retry = page.RetrySettingsResetText; }
        };

        language.CurrentLanguage = AppLanguage.SimplifiedChinese;
        page.RefreshLocalization();

        Assert.Equal(language.GetString("Settings.DataReplacement.Warning.Description"), warning);
        Assert.Equal(language.GetString("Settings.Reset.Retry"), retry);
        Assert.True(page.HasDataReplacementWarning);
        Assert.False(page.CanRetrySettingsReset);
        Assert.Equal(1, replacements);
    }

    [Fact]
    public void LanguageChange_RendersTheObservedProxyPathsAndServiceDiagnosticWithoutAnotherProbe()
    {
        LocalizationService language = new() { CurrentLanguage = AppLanguage.English };
        int reads = 0;
        const string statusKey = "MihomoService.Status.NotDeployed";
        FakeMihomoServiceController service = new(new(false, false, language.GetString(statusKey))
        {
            MessageResourceKey = statusKey,
            ProvisioningFailureCode = "service.provisioning.association_invalid",
        });
        SettingsViewModel page = CreateTestPage(new FakeSettingsStore { MixedPort = 12345 }, getString: language.GetString,
            mihomoServiceController: service,
            getProxyInformation: () => { reads++; return new("test.yaml", false, "absent.exe"); });
        page.Load();
        string status = page.MihomoServiceStatusText;
        string diagnostic = page.MihomoServiceDiagnosticText;
        string entry = page.ProxyLocalEntryText;
        string config = page.ProxyCoreConfigurationText;
        string binary = page.ProxyCoreBinaryText;
        page.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(page.MihomoServiceStatusText): status = page.MihomoServiceStatusText; break;
                case nameof(page.MihomoServiceDiagnosticText): diagnostic = page.MihomoServiceDiagnosticText; break;
                case nameof(page.ProxyLocalEntryText): entry = page.ProxyLocalEntryText; break;
                case nameof(page.ProxyCoreConfigurationText): config = page.ProxyCoreConfigurationText; break;
                case nameof(page.ProxyCoreBinaryText): binary = page.ProxyCoreBinaryText; break;
            }
        };

        language.CurrentLanguage = AppLanguage.German;
        page.RefreshLocalization();

        Assert.Equal(language.GetString(statusKey), status);
        Assert.Equal(language.GetString("RuntimeFailure.Service") + " [service.provisioning.association_invalid]", diagnostic);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, language.GetString("Settings.ProxyInformation.LocalEntry.Format"), 12345), entry);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, language.GetString("Settings.ProxyInformation.CoreConfig.Format"), "test.yaml"), config);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, language.GetString("Settings.ProxyInformation.CoreBinary.Format"),
            language.GetString("Settings.ProxyInformation.CoreBinary.Missing")), binary);
        Assert.Equal(1, reads);
    }

    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese)]
    [InlineData(AppLanguage.TraditionalChinese)]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.Russian)]
    [InlineData(AppLanguage.French)]
    [InlineData(AppLanguage.German)]
    [InlineData(AppLanguage.Persian)]
    [InlineData(AppLanguage.Korean)]
    public async Task ExternalLanguageCommit_RefreshesVisibleTextAndCommittedPreferences(AppLanguage language)
    {
        AppLanguage initial = language == AppLanguage.English ? AppLanguage.SimplifiedChinese : AppLanguage.English;
        AppLanguage applied = initial;
        int writes = 0;
        FakeSettingsStore store = new() { DisplayLanguage = initial };
        store.BeforePreferenceApply = (_, _) => { writes++; return Task.CompletedTask; };
        SettingsViewModel page = CreateTestPage(
            store,
            getString: key => LocalizationResources.Translations[applied].GetValueOrDefault(key, key));
        page.Load();
        await page.SetAppAccentColorModeIndexAsync((int)AppAccentColorMode.Custom);
        Assert.True(page.IsAppAccentColorRestartPending);
        int priorWrites = writes;
        IReadOnlyList<string> languageOptions = page.DisplayLanguageOptions;
        string displayedTitle = page.PageTitleText;
        string displayedLanguage = page.LanguageTitleText;
        string[] displayedRates = page.RateUnitOptions.ToArray();
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.PageTitleText)) { displayedTitle = page.PageTitleText; }
            if (args.PropertyName == nameof(page.LanguageTitleText)) { displayedLanguage = page.LanguageTitleText; }
            if (args.PropertyName == nameof(page.RateUnitOptions)) { displayedRates = page.RateUnitOptions.ToArray(); }
        };
        store.DisplayLanguage = language;
        store.RateUnit = RateUnit.Bits;
        applied = language;

        page.RefreshCommittedRuntimeSettings();

        Assert.Equal(LocalizationResources.Translations[language]["Nav.Settings"], displayedTitle);
        Assert.Equal(LocalizationResources.Translations[language]["Settings.Language.Title"], displayedLanguage);
        Assert.Equal<string>([LocalizationResources.Translations[language]["Settings.RateUnit.Bytes"],
            LocalizationResources.Translations[language]["Settings.RateUnit.Bits"]], displayedRates);
        Assert.Equal(language, page.DisplayLanguage);
        Assert.Equal(RateUnit.Bits, page.RateUnit);
        Assert.Same(languageOptions, page.DisplayLanguageOptions);
        Assert.True(page.IsAppAccentColorRestartPending);
        Assert.Equal(priorWrites, writes);
    }

    [Fact]
    public void ExternalLanguageRetry_RefreshesTextWhenDesiredLanguageDidNotChange()
    {
        AppLanguage applied = AppLanguage.English;
        FakeSettingsStore store = new() { DisplayLanguage = AppLanguage.German };
        SettingsViewModel page = CreateTestPage(
            store,
            getString: key => LocalizationResources.Translations[applied].GetValueOrDefault(key, key));
        page.Load();
        string displayedTitle = page.PageTitleText;
        page.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(page.PageTitleText)) { displayedTitle = page.PageTitleText; } };
        applied = AppLanguage.German;

        page.RefreshCommittedRuntimeSettings();

        Assert.Equal(LocalizationResources.Translations[AppLanguage.German]["Nav.Settings"], displayedTitle);
        Assert.Equal(AppLanguage.German, page.DisplayLanguage);
    }

    [Fact]
    public async Task ExternalPreferenceRefresh_WaitsForTheCurrentPageCommand()
    {
        AppLanguage applied = AppLanguage.English;
        FakeSettingsStore store = new() { DisplayLanguage = applied };
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        store.BeforePreferenceApply = (_, _) => release.Task;
        SettingsViewModel page = CreateTestPage(
            store,
            getString: key => LocalizationResources.Translations[applied].GetValueOrDefault(key, key));
        page.Load();
        Task command = page.ApplyPreferenceAsync(SettingsRegistry.Keys.RateUnit, RateUnit.Bits, CancellationToken.None);
        store.DisplayLanguage = applied = AppLanguage.German;

        page.RefreshCommittedRuntimeSettings();
        Assert.Equal(AppLanguage.English, page.DisplayLanguage);
        Assert.Equal(RateUnit.Bytes, page.RateUnit);
        release.SetResult();
        await command;

        Assert.Equal(AppLanguage.German, page.DisplayLanguage);
        Assert.Equal(RateUnit.Bits, page.RateUnit);
        Assert.True(page.IsPreferenceInputEnabled);
    }

    [Fact]
    public void ExternalThemeCommit_UpdatesTheControlWithoutRepeatingNativeEffects()
    {
        int themeApplications = 0;
        FakeSettingsStore store = new();
        SettingsViewModel page = CreateTestPage(store, applyTheme: _ => themeApplications++);
        page.Load();
        store.AppThemeMode = AppThemeMode.Dark;

        page.RefreshCommittedRuntimeSettings();

        Assert.Equal(AppThemeMode.Dark, page.AppThemeMode);
        Assert.Equal(0, themeApplications);
    }

    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese)]
    [InlineData(AppLanguage.TraditionalChinese)]
    [InlineData(AppLanguage.English)]
    [InlineData(AppLanguage.Russian)]
    [InlineData(AppLanguage.French)]
    [InlineData(AppLanguage.German)]
    [InlineData(AppLanguage.Persian)]
    [InlineData(AppLanguage.Korean)]
    public async Task LanguageCommit_RefreshesVisibleTextAndOptionsWithoutRebasingOtherSettings(AppLanguage language)
    {
        AppLanguage initial = language == AppLanguage.English ? AppLanguage.SimplifiedChinese : AppLanguage.English;
        AppLanguage applied = initial;
        FakeSettingsStore store = new() { DisplayLanguage = initial };
        store.AfterPreferenceCommit = () => { applied = store.DisplayLanguage; return Task.CompletedTask; };
        SettingsViewModel page = CreateTestPage(
            store,
            getString: key => LocalizationResources.Translations[applied].GetValueOrDefault(key, key));
        page.Load();
        await page.SetAppAccentColorModeIndexAsync((int)AppAccentColorMode.Custom);
        await page.ApplyPreferenceAsync(SettingsRegistry.Keys.RateUnit, RateUnit.Bits, CancellationToken.None);
        Assert.True(page.IsAppAccentColorRestartPending);
        string displayedTitle = page.PageTitleText;
        string displayedLanguage = page.LanguageTitleText;
        string[] displayedRates = page.RateUnitOptions.ToArray();
        IReadOnlyList<string> languageOptions = page.DisplayLanguageOptions;
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.PageTitleText)) { displayedTitle = page.PageTitleText; }
            if (args.PropertyName == nameof(page.LanguageTitleText)) { displayedLanguage = page.LanguageTitleText; }
            if (args.PropertyName == nameof(page.RateUnitOptions)) { displayedRates = page.RateUnitOptions.ToArray(); }
        };

        await page.SetDisplayLanguageIndexAsync((int)language + 1);

        Assert.Equal(LocalizationResources.Translations[language]["Nav.Settings"], displayedTitle);
        Assert.Equal(LocalizationResources.Translations[language]["Settings.Language.Title"], displayedLanguage);
        Assert.Equal<string>([
            LocalizationResources.Translations[language]["Settings.RateUnit.Bytes"],
            LocalizationResources.Translations[language]["Settings.RateUnit.Bits"],
        ], displayedRates);
        Assert.NotEqual(LocalizationResources.Translations[initial]["Settings.Language.Title"], displayedLanguage);
        Assert.Equal(RateUnit.Bits, page.RateUnit);
        Assert.Equal(1, page.RateUnitIndex);
        Assert.Same(languageOptions, page.DisplayLanguageOptions);
        Assert.Equal((int)language + 1, page.DisplayLanguageIndex);
        Assert.True(page.IsAppAccentColorRestartPending);
        Assert.True(page.IsPreferenceInputEnabled);
    }

    [Fact]
    public async Task LanguagePostCommitFailure_RefreshesAppliedTextAndPreservesTheError()
    {
        AppLanguage applied = AppLanguage.English;
        IOException failure = new("notification failed after language application");
        FakeSettingsStore store = new() { DisplayLanguage = applied };
        store.AfterPreferenceCommit = () => { applied = store.DisplayLanguage; return Task.FromException(failure); };
        SettingsViewModel page = CreateTestPage(
            store,
            getString: key => LocalizationResources.Translations[applied].GetValueOrDefault(key, key));
        page.Load();
        string displayedTitle = page.PageTitleText;
        page.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(page.PageTitleText)) { displayedTitle = page.PageTitleText; }
        };

        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => page.SetDisplayLanguageIndexAsync((int)AppLanguage.German + 1)));

        Assert.Equal(LocalizationResources.Translations[AppLanguage.German]["Nav.Settings"], displayedTitle);
        Assert.Equal(AppLanguage.German, page.DisplayLanguage);
        Assert.NotEmpty(page.OperationErrorText);
        Assert.DoesNotContain(failure.Message, page.OperationErrorText, StringComparison.Ordinal);
        Assert.True(page.IsPreferenceInputEnabled);
    }
}
