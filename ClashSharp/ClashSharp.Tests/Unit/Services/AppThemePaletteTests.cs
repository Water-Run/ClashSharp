extern alias ClashSharpUi;

using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using AccentControlResourceAliases = ClashSharpUi::ClashSharp.Service.AccentControlResourceAliases;
using AppThemeService = ClashSharpUi::ClashSharp.Service.AppThemeService;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Exercises the main assembly's real palette composition through its resource dictionary boundary.</summary>
public sealed class AppThemePaletteTests
{
    [Theory]
    [InlineData("#FFFFFFFF")]
    [InlineData("#FFFFFF00")]
    [InlineData("#FF00FFFF")]
    [InlineData("#FF808080")]
    [InlineData("#FF0078D4")]
    [InlineData("#FF000000")]
    [InlineData("#FFEF5350")]
    public void EnabledAccentContentRemainsReadableAcrossInteractionStates(string color)
    {
        ResourceStore resources = new();
        AppThemeService.CreateAccentRuntime(resources).Apply(new(AppAccentColorMode.Custom, color));
        (string Foreground, string Background)[] pairs =
        [
            ("AccentButtonForeground", "AccentButtonBackground"),
            ("AccentButtonForegroundPointerOver", "AccentButtonBackgroundPointerOver"),
            ("AccentButtonForegroundPressed", "AccentButtonBackgroundPressed"),
            ("ToggleButtonForegroundChecked", "ToggleButtonBackgroundChecked"),
            ("ToggleButtonForegroundCheckedPointerOver", "ToggleButtonBackgroundCheckedPointerOver"),
            ("ToggleButtonForegroundCheckedPressed", "ToggleButtonBackgroundCheckedPressed"),
            ("TextOnAccentFillColorPrimaryBrush", "AccentFillColorDefaultBrush"),
            ("TextOnAccentFillColorPrimaryBrush", "AccentFillColorSecondaryBrush"),
            ("TextOnAccentFillColorPrimaryBrush", "AccentFillColorTertiaryBrush"),
            ("ToggleSwitchKnobFillOn", "ToggleSwitchFillOn"),
            ("ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchFillOnPointerOver"),
            ("ToggleSwitchKnobFillOnPressed", "ToggleSwitchFillOnPressed"),
        ];
        foreach ((string foreground, string background) in pairs)
        {
            foreach (bool light in new[] { false, true })
            {
                double ratio = Contrast(ForTheme(resources.Local[foreground], light), ForTheme(resources.Local[background], light));
                Assert.True(ratio >= 4.5, $"{color} {foreground} (light={light}) has contrast {ratio:F3}.");
            }
        }
    }

    [Theory]
    [InlineData("#FFFFFFFF")]
    [InlineData("#FFFFFF00")]
    [InlineData("#FF00FFFF")]
    [InlineData("#FF808080")]
    [InlineData("#FF0078D4")]
    [InlineData("#FF000000")]
    [InlineData("#FFEF5350")]
    [InlineData("#804477AA")]
    public void AccentTextRemainsReadableOnNormalThemeContentSurfaces(string color)
    {
        ResourceStore resources = new();
        AppThemeService.CreateAccentRuntime(resources).Apply(new(AppAccentColorMode.Custom, color));
        foreach (string key in new[] { "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush",
            "AccentTextFillColorTertiaryBrush", "SystemControlForegroundAccentBrush", "SystemControlHyperlinkTextBrush",
            "NavigationViewSelectionIndicatorForeground", "ProgressBarForeground", "ProgressRingForegroundThemeBrush",
            "ToggleSwitchStrokeOn", "ToggleSwitchStrokeOnPointerOver", "ToggleSwitchStrokeOnPressed",
            "ClashUploadForeground", "ClashDownloadForeground" })
        {
            foreach (bool light in new[] { false, true })
            {
                uint foreground = ForTheme(resources.Local[key], light);
                Assert.Equal(0xFF000000u, foreground & 0xFF000000u);
                foreach (uint background in light ? new[] { 0xFFFFFFFFu, 0xFFF3F3F3u, 0xFFF0F0F0u }
                    : new[] { 0xFF000000u, 0xFF202020u, 0xFF333333u })
                {
                    double ratio = Contrast(foreground, background);
                    Assert.True(ratio >= 4.5, $"{color} {key} on {background:X8} has contrast {ratio:F3}.");
                }
            }
        }
    }

    [Fact]
    public void TrafficPalette_GridOfAccentsKeepsBothDirectionsDistinctOnNormalAndHoverSurfaces()
    {
        int[] steps = [0, 24, 64, 93, 124, 146, 180, 215, 255];
        foreach (int r in steps)
            foreach (int g in steps)
                foreach (int b in steps)
                    foreach (int opacity in new[] { 0, 32, 128, 255 })
                        foreach (bool light in new[] { false, true })
                        {
                            var pair = ClashSharpUi::ClashSharp.Service.AccentContrast.TrafficFor(
                                global::Windows.UI.Color.FromArgb((byte)opacity, (byte)r, (byte)g, (byte)b), light);
                            Assert.True(pair.Upload.R - pair.Upload.B >= 48);
                            Assert.True(pair.Download.B - pair.Download.R >= 48);
                            foreach (var color in new[] { pair.Upload, pair.Download })
                            {
                                uint value = ClashSharpUi::ClashSharp.Service.WinUiAccentResourceStore.ToArgb(color);
                                Assert.Equal(255, color.A);
                                Assert.True(Contrast(value, light ? 0xFFDEDEDEu : 0xFF404040u) >= 4.5);
                            }
                        }
    }

    [Fact]
    public void AChangedLightThemeCannotBeAcknowledgedAsTheCompleteConfiguredPalette()
    {
        ResourceStore resources = new();
        AccentColorRuntime runtime = AppThemeService.CreateAccentRuntime(resources);
        AccentColorConfiguration custom = new(AppAccentColorMode.Custom, "#804477AA");
        runtime.Apply(custom);
        AccentResourceValue installed = resources.Local["AccentButtonForeground"];
        resources.Local["AccentButtonForeground"] = installed with { LightArgb = 0xFFFFFFFF };

        Assert.Throws<InvalidOperationException>(() => runtime.CaptureConfiguration());

        resources.Local["AccentButtonForeground"] = installed;
        Assert.Equal(custom, runtime.CaptureConfiguration());
    }

    /// <summary>
    /// Verifies translucent secondary on-accent text, composited exactly as drawn, stays readable on every
    /// accent fill state while keeping the Fluent 70% opacity wherever that is already readable.
    /// </summary>
    [Theory]
    [InlineData("#FFFFFFFF")]
    [InlineData("#FFFFFF00")]
    [InlineData("#FF00FFFF")]
    [InlineData("#FF808080")]
    [InlineData("#FF0078D4")]
    [InlineData("#FF000000")]
    [InlineData("#FFEF5350")]
    [InlineData("#FF2E7D32")]
    [InlineData("#804477AA")]
    public void SecondaryTextOnAccentRemainsReadableAcrossInteractionStates(string color)
    {
        ResourceStore resources = new();
        AppThemeService.CreateAccentRuntime(resources).Apply(new(AppAccentColorMode.Custom, color));
        string[] fills = ["AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush"];
        foreach (bool light in new[] { false, true })
        {
            uint surface = light ? 0xFFFFFFFFu : 0xFF202020u;
            uint secondary = ForTheme(resources.Local["TextOnAccentFillColorSecondaryBrush"], light);
            uint primary = ForTheme(resources.Local["TextOnAccentFillColorPrimaryBrush"], light);
            Assert.Equal(primary & 0x00FFFFFF, secondary & 0x00FFFFFF);
            Assert.InRange(secondary >> 24, 0xB3u, 0xFFu);
            foreach (string fill in fills)
            {
                uint visibleFill = Composite(ForTheme(resources.Local[fill], light), surface);
                double ratio = Contrast(Composite(secondary, visibleFill), visibleFill);
                Assert.True(ratio >= 4.5, $"{color} secondary text on {fill} (light={light}) has contrast {ratio:F3}.");
            }
        }
    }

    /// <summary>Verifies the secondary brush keeps the Fluent hierarchy on a high-contrast accent instead of always becoming opaque.</summary>
    [Fact]
    public void SecondaryTextOnAccentKeepsFluentOpacityWhenAlreadyReadable()
    {
        ResourceStore resources = new();
        AppThemeService.CreateAccentRuntime(resources).Apply(new(AppAccentColorMode.Custom, "#FF000000"));

        Assert.Equal(new(0xB3FFFFFF, true), resources.Local["TextOnAccentFillColorSecondaryBrush"]);
    }

    /// <summary>Verifies the default blue, which fails at 70% opacity, receives a raised but still translucent secondary brush.</summary>
    [Fact]
    public void SecondaryTextOnAccentRaisesOpacityOnTheDefaultBlue()
    {
        ResourceStore resources = new();
        AppThemeService.CreateAccentRuntime(resources).Apply(new(AppAccentColorMode.Custom, "#FF0078D4"));
        uint secondary = resources.Local["TextOnAccentFillColorSecondaryBrush"].Argb;

        Assert.True(Contrast(Composite(0xB3FFFFFF, 0xFF0078D4), 0xFF0078D4) < 4.5);
        Assert.InRange(secondary >> 24, 0xB4u, 0xFFu);
    }

    private static uint Composite(uint top, uint bottom)
    {
        double alpha = (top >> 24) / 255d;
        uint Channel(int shift) => (uint)Math.Round(((bottom >> shift) & 255) + ((((top >> shift) & 255) - (double)((bottom >> shift) & 255)) * alpha));
        return 0xFF000000 | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }

    private static uint ForTheme(AccentResourceValue value, bool light) => light ? value.LightArgb ?? value.Argb : value.Argb;

    private static double Contrast(uint first, uint second)
    {
        static double Luminance(uint value)
        {
            static double Channel(uint channel)
            {
                double linear = channel / 255d;
                return linear <= 0.04045 ? linear / 12.92 : Math.Pow((linear + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel((value >> 16) & 255)
                + 0.7152 * Channel((value >> 8) & 255) + 0.0722 * Channel(value & 255);
        }
        double left = Luminance(first), right = Luminance(second);
        return (Math.Max(left, right) + 0.05) / (Math.Min(left, right) + 0.05);
    }

    [Fact]
    public void CustomAccent_InstallsTheCompleteProductionPaletteWithIndependentArgbExpectations()
    {
        ResourceStore resources = new();
        AccentColorRuntime runtime = AppThemeService.CreateAccentRuntime(resources);
        Assert.Equal(0, resources.ReadCount);
        Assert.Equal(0, resources.WriteCount);
        AccentColorConfiguration custom = new(AppAccentColorMode.Custom, "#804477AA");

        runtime.Apply(custom);

        Assert.Equal(custom, runtime.CaptureConfiguration());
        Assert.Equal(AppThemeService.ManagedResourceKeys.Order(StringComparer.Ordinal), resources.Local.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(AppThemeService.ManagedResourceKeys.Count, resources.WriteCount);
        Assert.Equal(7, resources.Local.Count(pair => !pair.Value.IsBrush));
        Assert.Equal(new(0x804477AA, false), resources.Local["SystemAccentColor"]);
        Assert.Equal(new(0x807CA0C4, false), resources.Local["SystemAccentColorLight1"]);
        Assert.Equal(new(0x80A2BBD4, false), resources.Local["SystemAccentColorLight2"]);
        Assert.Equal(new(0x80C7D6E6, false), resources.Local["SystemAccentColorLight3"]);
        Assert.Equal(new(0x80335980, false), resources.Local["SystemAccentColorDark1"]);
        Assert.Equal(new(0x8025415E, false), resources.Local["SystemAccentColorDark2"]);
        Assert.Equal(new(0x80182A3C, false), resources.Local["SystemAccentColorDark3"]);
        Assert.Equal(new(0x804477AA, true), resources.Local["AccentButtonBackground"]);
        Assert.Equal(new(0x804477AA, true), resources.Local["ComboBoxItemPillFillBrush"]);
        Assert.Equal(new(0x804477AA, true), resources.Local["ListViewItemSelectionIndicatorBrush"]);
        Assert.Equal(new(0x805A87B4, true, 0x803C6996), resources.Local["AccentButtonBackgroundPointerOver"]);
        Assert.Equal(new(0x807198BE, true, 0x80345A81), resources.Local["AccentButtonBackgroundPressed"]);
        Assert.Equal(new(0x5C4477AA, true), resources.Local["AccentButtonBackgroundDisabled"]);
        Assert.Equal(new(0x00FFFFFF, true), resources.Local["AccentButtonBorderBrush"]);
        Assert.Equal(new(0xFFFFFFFF, true, 0xFF000000), resources.Local["AccentButtonForeground"]);
        Assert.Equal(new(0x5CFFFFFF, true, 0x5C000000), resources.Local["AccentButtonForegroundDisabled"]);
        Assert.Equal(new(0x807198BE, true, 0x80345A81), resources.Local["ToggleSwitchFillOnPressed"]);
        Assert.Equal(new(0xFFFFFFFF, true, 0xFF000000), resources.Local["TextOnAccentFillColorPrimaryBrush"]);
    }

    [Fact]
    public void FollowSystem_RemovesEveryProductionOverrideAndRetainsTheConfiguredCustomColor()
    {
        ResourceStore resources = new();
        AccentResourceValue unrelated = new(0xFF123456, true);
        AccentResourceValue systemAccent = new(0xFF00CC88, false);
        resources.Local.Add("UnrelatedResource", unrelated);
        resources.Merged.Add("SystemAccentColor", systemAccent);
        AccentColorRuntime runtime = AppThemeService.CreateAccentRuntime(resources);
        runtime.Apply(new(AppAccentColorMode.Custom, "#804477AA"));
        AccentColorConfiguration followSystem = new(AppAccentColorMode.FollowSystem, "#804477AA");

        runtime.Apply(followSystem);

        Assert.Equal(followSystem, runtime.CaptureConfiguration());
        Assert.Equal(new KeyValuePair<string, AccentResourceValue>("UnrelatedResource", unrelated), Assert.Single(resources.Local));
        Assert.Equal(new KeyValuePair<string, AccentResourceValue>("SystemAccentColor", systemAccent), Assert.Single(resources.Merged));
        Assert.Equal(AppThemeService.ManagedResourceKeys.Order(StringComparer.Ordinal), resources.Removed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CustomAccentReachesCheckBoxesRadioButtonsSlidersAndHyperlinks()
    {
        ResourceStore resources = new();
        AccentColorRuntime runtime = AppThemeService.CreateAccentRuntime(resources);
        runtime.Apply(new(AppAccentColorMode.Custom, "#FF2EB82E"));

        AccentResourceValue fill = resources.Local["AccentFillColorDefaultBrush"];
        foreach (string key in new[] { "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundStrokeChecked",
            "CheckBoxCheckBackgroundFillIndeterminate", "RadioButtonOuterEllipseCheckedFill", "SliderTrackValueFill",
            "SliderThumbBackground", "ListViewItemCheckBoxSelectedBrush", "SelectorBarItemPillFill" })
        {
            Assert.Equal(fill, resources.Local[key]);
        }
        Assert.Equal(resources.Local["AccentTextFillColorPrimaryBrush"], resources.Local["HyperlinkButtonForeground"]);
        Assert.Equal(resources.Local["TextOnAccentFillColorPrimaryBrush"], resources.Local["CheckBoxCheckGlyphForegroundChecked"]);
        Assert.All(AccentControlResourceAliases.Map, alias => Assert.True(resources.Local.ContainsKey(alias.Key), alias.Key));
        Assert.Equal(AppThemeService.ManagedResourceKeys.Count, resources.Local.Count);

        runtime.Apply(new(AppAccentColorMode.FollowSystem, "#FF2EB82E"));

        Assert.Empty(resources.Local);
        Assert.Contains("CheckBoxCheckBackgroundFillChecked", resources.Removed);
    }

    private sealed class ResourceStore : IAccentResourceStore
    {
        public Dictionary<string, AccentResourceValue> Local { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, AccentResourceValue> Merged { get; } = new(StringComparer.Ordinal);
        public List<string> Removed { get; } = [];
        public int ReadCount { get; private set; }
        public int WriteCount { get; private set; }

        public IReadOnlyDictionary<string, AccentResourceValue?> CaptureLocalOverrides(IReadOnlyCollection<string> ownedKeys)
        {
            ReadCount++;
            return Local.Where(pair => ownedKeys.Contains(pair.Key, StringComparer.Ordinal))
                .ToDictionary(pair => pair.Key, pair => (AccentResourceValue?)pair.Value, StringComparer.Ordinal);
        }

        public void WriteOverride(string key, AccentResourceValue value) { WriteCount++; Local[key] = value; }
        public void RemoveOverride(string key) { Removed.Add(key); Local.Remove(key); }
    }
}
