using System;
using System.Collections.Generic;
using System.Linq;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace ClashSharp.Service;

/// <summary>Applies the configured app display style to the active window.</summary>
internal static class AppThemeService
{
    /// <summary>Application resource keys overridden for custom accent colors.</summary>
    private static readonly string[] AccentColorResourceKeys =
    [
        "SystemAccentColor",
        "SystemAccentColorLight1",
        "SystemAccentColorLight2",
        "SystemAccentColorLight3",
        "SystemAccentColorDark1",
        "SystemAccentColorDark2",
        "SystemAccentColorDark3",
    ];

    /// <summary>Application brush keys overridden for custom accent colors.</summary>
    private static readonly string[] AccentBrushResourceKeys =
    [
        "ClashUploadForeground",
        "ClashDownloadForeground",
        "AccentFillColorDefaultBrush",
        "AccentFillColorSecondaryBrush",
        "AccentFillColorTertiaryBrush",
        "AccentFillColorDisabledBrush",
        "AccentTextFillColorPrimaryBrush",
        "AccentTextFillColorSecondaryBrush",
        "AccentTextFillColorTertiaryBrush",
        "AccentTextFillColorDisabledBrush",
        "AccentButtonBackground",
        "AccentButtonBackgroundPointerOver",
        "AccentButtonBackgroundPressed",
        "AccentButtonBackgroundDisabled",
        "AccentButtonBorderBrush",
        "AccentButtonBorderBrushPointerOver",
        "AccentButtonBorderBrushPressed",
        "AccentButtonBorderBrushDisabled",
        "AccentButtonForeground",
        "AccentButtonForegroundPointerOver",
        "AccentButtonForegroundPressed",
        "AccentButtonForegroundDisabled",
        "SystemControlBackgroundAccentBrush",
        "SystemControlDisabledAccentBrush",
        "SystemControlForegroundAccentBrush",
        "SystemControlHighlightAccentBrush",
        "SystemControlHighlightAltAccentBrush",
        "SystemControlHyperlinkTextBrush",
        "ToggleSwitchFillOn",
        "ToggleSwitchFillOnPointerOver",
        "ToggleSwitchFillOnPressed",
        "ToggleSwitchFillOnDisabled",
        "ToggleSwitchStrokeOn",
        "ToggleSwitchStrokeOnPointerOver",
        "ToggleSwitchStrokeOnPressed",
        "ToggleSwitchStrokeOnDisabled",
        "ToggleSwitchKnobFillOn",
        "ToggleSwitchKnobFillOnPointerOver",
        "ToggleSwitchKnobFillOnPressed",
        "ToggleSwitchKnobFillOnDisabled",
        "ToggleButtonBackgroundChecked",
        "ToggleButtonBackgroundCheckedPointerOver",
        "ToggleButtonBackgroundCheckedPressed",
        "ToggleButtonForegroundChecked",
        "ToggleButtonForegroundCheckedPointerOver",
        "ToggleButtonForegroundCheckedPressed",
        "TextOnAccentFillColorPrimaryBrush",
        "NavigationViewSelectionIndicatorForeground",
        "ComboBoxItemPillFillBrush",
        "ListViewItemSelectionIndicatorBrush",
        "ProgressBarForeground",
        "ProgressRingForegroundThemeBrush",
        "AccentFillColorSelectedTextBackgroundBrush",
        "TextOnAccentFillColorSecondaryBrush",
    ];

    /// <summary>Every key the accent runtime overrides and restores, including control aliases.</summary>
    internal static IReadOnlyList<string> ManagedResourceKeys { get; } = AccentColorResourceKeys
        .Concat(AccentBrushResourceKeys)
        .Concat(AccentControlResourceAliases.Map.Keys)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    private static readonly AccentColorRuntime AccentRuntime = CreateAccentRuntime(new WinUiAccentResourceStore());

    /// <summary>Composes the complete application palette with the resource dictionary boundary.</summary>
    internal static AccentColorRuntime CreateAccentRuntime(IAccentResourceStore resources) =>
        new(resources, ManagedResourceKeys, CreateAccentPalette);

    /// <summary>Applies <paramref name="mode"/> to the main window root when available.</summary>
    public static void Apply(AppThemeMode mode)
    {
        if (App.MainWindow?.Content is not FrameworkElement root)
        {
            return;
        }

        Apply(root, mode);
    }

    /// <summary>Applies <paramref name="mode"/> to a specific root element.</summary>
    public static void Apply(FrameworkElement root, AppThemeMode mode)
    {
        root.RequestedTheme = mode switch
        {
            AppThemeMode.Light => ElementTheme.Light,
            AppThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
    }

    /// <summary>Applies the configured accent color behavior to application resources.</summary>
    /// <param name="mode">Accent color behavior.</param>
    /// <param name="colorValue">Custom accent color in #AARRGGBB format.</param>
    public static void ApplyAccentColor(AppAccentColorMode mode, string colorValue)
    {
        AccentRuntime.Apply(new(mode, NormalizeAccentColorValue(colorValue)));
        if (App.MainWindow?.Content is FrameworkElement root) { RefreshAccentBindings(root); }
    }

    internal static void RefreshAccentBindings(FrameworkElement root)
    {
        // ThemeResource expressions retain resolved brushes until a theme transition.
        // Refresh existing controls in this dispatcher turn without changing the preference.
        ElementTheme requested = root.RequestedTheme;
        try { root.RequestedTheme = root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark; }
        finally { root.RequestedTheme = requested; }
    }

    /// <summary>Reads accent configuration after verifying the complete normal-theme resource pairs.</summary>
    public static AccentColorConfiguration ReadAccentConfiguration() => AccentRuntime.CaptureConfiguration();

    /// <summary>Builds a complete palette before any application resource is changed.</summary>
    private static IReadOnlyDictionary<string, AccentResourceValue> CreateAccentPalette(AccentColorConfiguration configuration)
    {
        Dictionary<string, AccentResourceValue> resources = new(StringComparer.Ordinal);
        if (configuration.Mode == AppAccentColorMode.FollowSystem) { return resources; }
        static AccentResourceValue Brush(Color color) => new(WinUiAccentResourceStore.ToArgb(color), true);
        static AccentResourceValue ColorValue(Color color) => new(WinUiAccentResourceStore.ToArgb(color), false);
        static AccentResourceValue PairBrush(Color dark, Color light)
        {
            uint first = WinUiAccentResourceStore.ToArgb(dark), second = WinUiAccentResourceStore.ToArgb(light);
            return new(first, true, first == second ? null : second);
        }
        static AccentResourceValue Foreground(Color fill) => PairBrush(
            AccentContrast.ForegroundFor(fill, lightTheme: false), AccentContrast.ForegroundFor(fill, lightTheme: true));
        static AccentResourceValue Disabled(AccentResourceValue value) => value with
        {
            Argb = (value.Argb & 0x00FFFFFF) | 0x5C000000,
            LightArgb = value.LightArgb is uint light ? (light & 0x00FFFFFF) | 0x5C000000 : null,
        };
        Color accentColor = ParseAccentColorOrDefault(configuration.ColorValue);
        Color white = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
        Color black = Color.FromArgb(0xFF, 0, 0, 0);
        Color light1 = Blend(accentColor, white, 0.30);
        Color light2 = Blend(accentColor, white, 0.50);
        Color light3 = Blend(accentColor, white, 0.70);
        Color dark1 = Blend(accentColor, black, 0.25);
        Color dark2 = Blend(accentColor, black, 0.45);
        Color dark3 = Blend(accentColor, black, 0.65);
        AccentResourceValue accentBrush = Brush(accentColor);
        // Built-in check marks and switch knobs share TextOnAccentFillColorPrimaryBrush
        // across interaction states, so every fill variant must remain readable with it.
        AccentResourceValue InteractionBrush(double amount) => PairBrush(
            AccentContrast.InteractionFillFor(accentColor, lightTheme: false, amount),
            AccentContrast.InteractionFillFor(accentColor, lightTheme: true, amount));
        AccentResourceValue hoverBrush = InteractionBrush(0.12);
        AccentResourceValue pressedBrush = InteractionBrush(0.24);
        AccentResourceValue disabledAccentBrush = Brush(Color.FromArgb(0x5C, accentColor.R, accentColor.G, accentColor.B));
        AccentResourceValue foreground = Foreground(accentColor);
        AccentResourceValue accentText = PairBrush(
            AccentContrast.TextFor(accentColor, lightTheme: false), AccentContrast.TextFor(accentColor, lightTheme: true));
        AccentResourceValue transparentBrush = Brush(Color.FromArgb(0, 0xFF, 0xFF, 0xFF));

        var lightTraffic = AccentContrast.TrafficFor(accentColor, lightTheme: true);
        var darkTraffic = AccentContrast.TrafficFor(accentColor, lightTheme: false);
        resources["ClashUploadForeground"] = PairBrush(darkTraffic.Upload, lightTraffic.Upload);
        resources["ClashDownloadForeground"] = PairBrush(darkTraffic.Download, lightTraffic.Download);
        resources["SystemAccentColor"] = ColorValue(accentColor);
        resources["SystemAccentColorLight1"] = ColorValue(light1);
        resources["SystemAccentColorLight2"] = ColorValue(light2);
        resources["SystemAccentColorLight3"] = ColorValue(light3);
        resources["SystemAccentColorDark1"] = ColorValue(dark1);
        resources["SystemAccentColorDark2"] = ColorValue(dark2);
        resources["SystemAccentColorDark3"] = ColorValue(dark3);

        resources["AccentFillColorDefaultBrush"] = accentBrush;
        resources["AccentFillColorSecondaryBrush"] = hoverBrush;
        resources["AccentFillColorTertiaryBrush"] = pressedBrush;
        resources["AccentFillColorDisabledBrush"] = disabledAccentBrush;
        resources["AccentTextFillColorPrimaryBrush"] = accentText;
        resources["AccentTextFillColorSecondaryBrush"] = accentText;
        resources["AccentTextFillColorTertiaryBrush"] = accentText;
        resources["AccentTextFillColorDisabledBrush"] = Disabled(accentText);
        resources["AccentButtonBackground"] = accentBrush;
        resources["AccentButtonBackgroundPointerOver"] = hoverBrush;
        resources["AccentButtonBackgroundPressed"] = pressedBrush;
        resources["AccentButtonBackgroundDisabled"] = disabledAccentBrush;
        resources["AccentButtonBorderBrush"] = transparentBrush;
        resources["AccentButtonBorderBrushPointerOver"] = transparentBrush;
        resources["AccentButtonBorderBrushPressed"] = transparentBrush;
        resources["AccentButtonBorderBrushDisabled"] = transparentBrush;
        resources["AccentButtonForeground"] = foreground;
        resources["AccentButtonForegroundPointerOver"] = foreground;
        resources["AccentButtonForegroundPressed"] = foreground;
        resources["AccentButtonForegroundDisabled"] = Disabled(foreground);
        resources["SystemControlBackgroundAccentBrush"] = accentBrush;
        resources["SystemControlDisabledAccentBrush"] = disabledAccentBrush;
        resources["SystemControlForegroundAccentBrush"] = accentText;
        resources["SystemControlHighlightAccentBrush"] = accentBrush;
        resources["SystemControlHighlightAltAccentBrush"] = accentBrush;
        resources["SystemControlHyperlinkTextBrush"] = accentText;
        resources["ToggleSwitchFillOn"] = accentBrush;
        resources["ToggleSwitchFillOnPointerOver"] = hoverBrush;
        resources["ToggleSwitchFillOnPressed"] = pressedBrush;
        resources["ToggleSwitchFillOnDisabled"] = disabledAccentBrush;
        resources["ToggleSwitchStrokeOn"] = accentText;
        resources["ToggleSwitchStrokeOnPointerOver"] = accentText;
        resources["ToggleSwitchStrokeOnPressed"] = accentText;
        resources["ToggleSwitchStrokeOnDisabled"] = Disabled(accentText);
        resources["ToggleSwitchKnobFillOn"] = foreground;
        resources["ToggleSwitchKnobFillOnPointerOver"] = foreground;
        resources["ToggleSwitchKnobFillOnPressed"] = foreground;
        resources["ToggleSwitchKnobFillOnDisabled"] = Disabled(foreground);
        resources["ToggleButtonBackgroundChecked"] = accentBrush;
        resources["ToggleButtonBackgroundCheckedPointerOver"] = hoverBrush;
        resources["ToggleButtonBackgroundCheckedPressed"] = pressedBrush;
        resources["ToggleButtonForegroundChecked"] = foreground;
        resources["ToggleButtonForegroundCheckedPointerOver"] = foreground;
        resources["ToggleButtonForegroundCheckedPressed"] = foreground;
        resources["TextOnAccentFillColorPrimaryBrush"] = foreground;
        // Indicators are drawn directly on page/card surfaces rather than on accent fills.
        resources["NavigationViewSelectionIndicatorForeground"] = accentText;
        resources["ProgressBarForeground"] = accentText;
        resources["ProgressRingForegroundThemeBrush"] = accentText;
        resources["ComboBoxItemPillFillBrush"] = accentBrush;
        resources["ListViewItemSelectionIndicatorBrush"] = accentBrush;
        resources["AccentFillColorSelectedTextBackgroundBrush"] = accentBrush;
        // Fluent draws secondary on-accent text at 70% opacity, which falls below 4.5:1 on mid-tone
        // accents (about 3:1 on the default blue). Raise the opacity only as far as each theme needs.
        uint SecondaryForeground(bool lightTheme)
        {
            Color onAccent = AccentContrast.ForegroundFor(accentColor, lightTheme);
            byte alpha = AccentContrast.SecondaryForegroundAlphaFor(onAccent, lightTheme, accentColor,
                AccentContrast.InteractionFillFor(accentColor, lightTheme, 0.12),
                AccentContrast.InteractionFillFor(accentColor, lightTheme, 0.24));
            return (WinUiAccentResourceStore.ToArgb(onAccent) & 0x00FFFFFF) | ((uint)alpha << 24);
        }
        uint darkSecondary = SecondaryForeground(lightTheme: false), lightSecondary = SecondaryForeground(lightTheme: true);
        resources["TextOnAccentFillColorSecondaryBrush"] = new(darkSecondary, true, darkSecondary == lightSecondary ? null : lightSecondary);
        // Control resources (check boxes, radio buttons, sliders, hyperlinks, selection marks...) alias the
        // base accent resources inside the framework dictionaries; mirror each alias onto the app palette.
        foreach ((string control, string source) in AccentControlResourceAliases.Map)
        {
            if (!resources.ContainsKey(control) && resources.TryGetValue(source, out AccentResourceValue value))
            {
                resources[control] = value;
            }
        }
        return resources;
    }

    /// <summary>Returns whether requested accent settings differ from the currently applied app resources.</summary>
    public static bool IsAccentColorRestartPending(AppAccentColorMode mode, string colorValue)
    {
        try
        {
            AccentColorConfiguration installed = ReadAccentConfiguration();
            return mode != installed.Mode || (mode == AppAccentColorMode.Custom
                && !StringComparer.OrdinalIgnoreCase.Equals(NormalizeAccentColorValue(colorValue), installed.ColorValue));
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception)) { return true; }
    }

    /// <summary>Parses an accent color value, returning Windows blue when parsing fails.</summary>
    /// <param name="value">Hex color text.</param>
    /// <returns>Parsed color or the default Windows accent blue.</returns>
    public static Color ParseAccentColorOrDefault(string value)
    {
        return TryParseAccentColor(value, out Color color)
            ? color
            : Color.FromArgb(0xFF, 0x00, 0x78, 0xD4);
    }

    /// <summary>Formats a color for persistence as #AARRGGBB.</summary>
    /// <param name="color">Color to format.</param>
    /// <returns>Uppercase ARGB hex color.</returns>
    public static string FormatAccentColor(Color color)
    {
        return $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    /// <summary>Attempts to parse a 6- or 8-digit accent color.</summary>
    /// <param name="value">Hex color text.</param>
    /// <param name="color">Parsed color when successful.</param>
    /// <returns>True when parsing succeeded.</returns>
    private static bool TryParseAccentColor(string value, out Color color)
    {
        color = Color.FromArgb(0xFF, 0x00, 0x78, 0xD4);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string normalized = value.Trim();
        if (normalized.StartsWith('#'))
        {
            normalized = normalized[1..];
        }

        if (normalized.Length == 6)
        {
            normalized = $"FF{normalized}";
        }

        if (normalized.Length != 8)
        {
            return false;
        }

        try
        {
            byte alpha = Convert.ToByte(normalized[0..2], 16);
            byte red = Convert.ToByte(normalized[2..4], 16);
            byte green = Convert.ToByte(normalized[4..6], 16);
            byte blue = Convert.ToByte(normalized[6..8], 16);
            color = Color.FromArgb(alpha, red, green, blue);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>Normalizes a color value to #AARRGGBB, falling back to Windows blue.</summary>
    private static string NormalizeAccentColorValue(string value)
    {
        return FormatAccentColor(ParseAccentColorOrDefault(value));
    }

    /// <summary>Blends <paramref name="source"/> toward <paramref name="target"/>.</summary>
    /// <param name="source">Starting color.</param>
    /// <param name="target">Target color.</param>
    /// <param name="amount">Blend amount in the range [0, 1].</param>
    /// <returns>Blended color.</returns>
    private static Color Blend(Color source, Color target, double amount)
    {
        static byte Channel(byte source, byte target, double amount)
        {
            return (byte)Math.Clamp(Math.Round(source + ((target - source) * amount)), byte.MinValue, byte.MaxValue);
        }

        return Color.FromArgb(
            source.A,
            Channel(source.R, target.R, amount),
            Channel(source.G, target.G, amount),
            Channel(source.B, target.B, amount));
    }
}
