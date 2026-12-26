using System;
using System.Net.Http;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.Presentation.Adapters;
using ClashSharp.Service;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Composition;

/// <summary>Builds the explicit dependency graph for the about page.</summary>
internal static class AboutPageComposition
{
    private static readonly HttpClient ReleaseHttpClient = GitHubReleaseUpdateChecker.CreateHttpClient();

    /// <summary>Creates dependencies from the AppHost-owned page context.</summary>
    public static Dependencies Create(PageCompositionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        string applicationVersion = ApplicationVersion.Current;
        AboutViewModel viewModel = new(
            new DisplayPageLocalizationAdapter(context.Localization, context.CreateDisplayFormatter()),
            new AboutCoreAdapter(context.MihomoCore),
            new GitHubReleaseUpdateChecker(ReleaseHttpClient, applicationVersion),
            new WindowsUriLauncher(),
            context.ErrorSink, context.Notifications,
            ApplicationVersion.SourceRevision, ApplicationVersion.BuildTimestamp);

        return new Dependencies(
            viewModel,
            context.Localization.GetString,
            () =>
            {
                CoreConfigurationState configuration = context.CoreConfiguration.GetState();
                return new ProxyInformation(
                    context.Settings.MixedPort,
                    configuration.ConfigPath,
                    context.MihomoCore.IsBinaryAvailable,
                    context.MihomoCore.BinaryPath);
            }, context.ErrorSink);
    }

    /// <summary>Injected dependencies used by the about view.</summary>
    internal sealed class Dependencies
    {
        public Dependencies(
            AboutViewModel viewModel,
            Func<string, string> getString,
            Func<ProxyInformation> readProxyInformation,
            IApplicationErrorSink errorSink)
        {
            ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            ErrorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
            GetString = getString ?? throw new ArgumentNullException(nameof(getString));
            ReadProxyInformation = readProxyInformation
                ?? throw new ArgumentNullException(nameof(readProxyInformation));
        }

        public AboutViewModel ViewModel { get; }

        public IApplicationErrorSink ErrorSink { get; }

        public Func<string, string> GetString { get; }

        public Func<ProxyInformation> ReadProxyInformation { get; }
    }

    /// <summary>Immutable proxy and core information displayed by the about view.</summary>
    internal sealed record ProxyInformation(
        int MixedPort,
        string ConfigPath,
        bool IsCoreBinaryAvailable,
        string CoreBinaryPath);
}
