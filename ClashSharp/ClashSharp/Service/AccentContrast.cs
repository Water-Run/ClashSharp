using System;
using Windows.UI;

namespace ClashSharp.Service;

/// <summary>Chooses readable text for custom accent fills and normal-theme content surfaces.</summary>
internal static class AccentContrast
{
    private static readonly Color Black = Color.FromArgb(255, 0, 0, 0);
    private static readonly Color White = Color.FromArgb(255, 255, 255, 255);

    /// <summary>Retains white text when it meets normal-text contrast; otherwise chooses black.</summary>
    internal static Color ForegroundFor(Color fill, bool lightTheme)
    {
        // The picker emits opaque colors. Retained/imported alpha values are assessed after
        // compositing on the corresponding normal-theme content surface.
        Color surface = lightTheme ? White : Color.FromArgb(255, 32, 32, 32);
        Color visible = Blend(surface, fill, fill.A / 255d);
        return Contrast(White, visible) >= 4.5 ? White : Black;
    }

    /// <summary>Gives hover and press a visible variation while retaining the base fill's shared on-accent foreground.</summary>
    internal static Color InteractionFillFor(Color accent, bool lightTheme, double amount)
    {
        Color foreground = ForegroundFor(accent, lightTheme);
        Color candidate = Blend(accent, foreground, amount);
        Color surface = lightTheme ? White : Color.FromArgb(255, 32, 32, 32);
        if (Contrast(foreground, Blend(surface, candidate, accent.A / 255d)) < 4.5)
        {
            candidate = Blend(accent, foreground.Equals(White) ? Black : White, amount);
        }
        return Color.FromArgb(accent.A, candidate.R, candidate.G, candidate.B);
    }

    /// <summary>The Fluent secondary on-accent opacity, used whenever it is already readable.</summary>
    internal const byte FluentSecondaryForegroundAlpha = 0xB3;

    /// <summary>
    /// Returns the lowest secondary on-accent opacity, starting at the Fluent default, that keeps
    /// normal-text contrast on every given accent fill state.
    /// </summary>
    /// <param name="foreground">Opaque on-accent foreground chosen by <see cref="ForegroundFor"/>.</param>
    /// <param name="lightTheme">Selects the normal-theme surface under translucent fills.</param>
    /// <param name="fills">Default, hover and pressed fills the text can appear on.</param>
    /// <returns>An alpha that keeps at least 4.5:1 on every fill; fully opaque when nothing lower does.</returns>
    /// <remarks>
    /// Secondary text keeps a visible hierarchy only where contrast allows it. A small margin above 4.5
    /// absorbs per-channel rounding when the compositor blends the translucent text.
    /// </remarks>
    internal static byte SecondaryForegroundAlphaFor(Color foreground, bool lightTheme, params ReadOnlySpan<Color> fills)
    {
        const double target = 4.55;
        Color surface = lightTheme ? White : Color.FromArgb(255, 32, 32, 32);
        for (int alpha = FluentSecondaryForegroundAlpha; alpha < 255; alpha++)
        {
            bool readable = true;
            foreach (Color fill in fills)
            {
                Color visible = Blend(surface, fill, fill.A / 255d);
                if (Contrast(Blend(visible, foreground, alpha / 255d), visible) < target)
                {
                    readable = false;
                    break;
                }
            }

            if (readable) { return (byte)alpha; }
        }

        return 255;
    }

    /// <summary>Uses the selected hue for paired counters without reversing the warm/cool direction cues.</summary>
    internal static (Color Upload, Color Download) TrafficFor(Color accent, bool lightTheme)
    {
        Color warm = lightTheme ? Color.FromArgb(255, 164, 64, 11) : Color.FromArgb(255, 255, 176, 128);
        Color cool = lightTheme ? Color.FromArgb(255, 9, 93, 170) : Color.FromArgb(255, 117, 197, 255);
        int min = Math.Min(accent.R, Math.Min(accent.G, accent.B));
        int range = Math.Max(accent.R, Math.Max(accent.G, accent.B)) - min;
        if (range == 0 || accent.A == 0) { return (warm, cool); }

        // Normalize the hue independently of its brightness. Fade towards the stable
        // direction colors for near-neutral or translucent imported accents.
        double strength = Math.Min(1d, range / 64d) * (accent.A / 255d);
        double warmth = (accent.R - accent.B) / (double)range;
        Color TrafficText(Color anchor, double affinity)
        {
            int low = Math.Min(anchor.R, Math.Min(anchor.G, anchor.B));
            int span = Math.Max(anchor.R, Math.Max(anchor.G, anchor.B)) - low;
            byte Channel(int value) => (byte)(low + span * (value - min) / range);
            Color hue = Color.FromArgb(255, Channel(accent.R), Channel(accent.G), Channel(accent.B));
            Color tinted = Blend(anchor, hue, strength * (0.40 + 0.25 * affinity));
            // Include the darker light-theme and brighter dark-theme list hover backgrounds.
            Color surface = lightTheme ? Color.FromArgb(255, 222, 222, 222) : Color.FromArgb(255, 64, 64, 64);
            return ReadableText(tinted, lightTheme, surface);
        }
        return (TrafficText(warm, warmth), TrafficText(cool, -warmth));
    }

    /// <summary>Preserves the accent hue where possible while giving text sufficient contrast on normal content surfaces.</summary>
    internal static Color TextFor(Color accent, bool lightTheme)
    {
        Color text = Color.FromArgb(255, accent.R, accent.G, accent.B);
        // Conservative normal-theme surfaces also cover the nearby card/popup shades.
        Color surface = lightTheme ? Color.FromArgb(255, 240, 240, 240) : Color.FromArgb(255, 51, 51, 51);
        return ReadableText(text, lightTheme, surface);
    }

    private static Color ReadableText(Color text, bool lightTheme, Color surface)
    {
        if (Contrast(text, surface) >= 4.5) { return text; }
        Color endpoint = lightTheme ? Black : White;
        Color readable = endpoint;
        double low = 0, high = 1;
        for (int iteration = 0; iteration < 16; iteration++)
        {
            double amount = (low + high) / 2;
            Color candidate = Blend(text, endpoint, amount);
            if (Contrast(candidate, surface) >= 4.5) { readable = candidate; high = amount; }
            else { low = amount; }
        }
        return readable;
    }

    private static Color Blend(Color first, Color second, double amount)
    {
        static byte Channel(byte start, byte end, double value) => (byte)Math.Round(start + (end - start) * value);
        return Color.FromArgb(255, Channel(first.R, second.R, amount), Channel(first.G, second.G, amount), Channel(first.B, second.B, amount));
    }

    private static double Contrast(Color first, Color second)
    {
        static double Luminance(Color color)
        {
            static double Channel(byte value)
            {
                double channel = value / 255d;
                return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }
        double left = Luminance(first), right = Luminance(second);
        return (Math.Max(left, right) + 0.05) / (Math.Min(left, right) + 0.05);
    }
}
