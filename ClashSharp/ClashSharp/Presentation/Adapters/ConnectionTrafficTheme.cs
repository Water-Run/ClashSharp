using System.Runtime.InteropServices;
using ClashSharp.Service;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace ClashSharp.Presentation.Adapters;

/// <summary>Keeps system traffic colors fresh while the page is visible. Custom overrides remain independently owned.</summary>
internal sealed class ConnectionTrafficTheme
{
    private readonly UISettings _settings = new();
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool _listening;

    internal void Start()
    {
        if (_listening) { return; }
        _settings.ColorValuesChanged += OnColorsChanged;
        _listening = true;
        RefreshSystemColors();
    }

    internal void Stop()
    {
        if (!_listening) { return; }
        _listening = false;
        _settings.ColorValuesChanged -= OnColorsChanged;
    }

    private void OnColorsChanged(UISettings sender, object args) => _dispatcher.TryEnqueue(RefreshSystemColors);

    private void RefreshSystemColors()
    {
        if (!_listening) { return; }
        try
        {
            ApplySystemColors(Microsoft.UI.Xaml.Application.Current.Resources, _settings.GetColorValue(UIColorType.Accent));
        }
        catch (COMException)
        {
            // If Windows is changing sessions, retain the last legible palette until the next notification.
        }
    }

    internal static void ApplySystemColors(ResourceDictionary resources, Color accent)
    {
        // Change the base brushes in place. Never shadow the app's custom palette or Windows high contrast.
        foreach (string theme in new[] { "Light", "Default" })
        {
            if (!resources.ThemeDictionaries.TryGetValue(theme, out object? entry) || entry is not ResourceDictionary palette
                || !palette.TryGetValue("ClashUploadForeground", out object? up) || up is not SolidColorBrush upload
                || !palette.TryGetValue("ClashDownloadForeground", out object? down) || down is not SolidColorBrush download)
            {
                continue;
            }
            var colors = AccentContrast.TrafficFor(accent, lightTheme: theme == "Light");
            upload.Color = colors.Upload;
            download.Color = colors.Download;
        }
    }
}
