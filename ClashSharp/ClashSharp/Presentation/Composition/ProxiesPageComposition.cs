using System;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Presentation.Adapters;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Composition;

/// <summary>Builds the explicit dependency graph for the proxies page.</summary>
internal static class ProxiesPageComposition
{
    /// <summary>Creates dependencies from the AppHost-owned page context.</summary>
    public static Dependencies Create(PageCompositionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ProxiesViewModel viewModel = new(
            new ProxiesLocalizationAdapter(context.Localization),
            new ProxyNodeCatalogAdapter(context.ProxyNodes),
            new ProxyLatencyTesterAdapter(context.ProxyLatency, context.Notifications),
            new ProxyRuntimeControllerAdapter(context.MihomoController, context.ProxySelections, context.Profiles, context.Notifications),
            new ProxiesLogAdapter(context.LogStorage),
            context.ErrorSink,
            new ModelDisplayMapper(context.MainlandChinaTextDisplay.Apply, context.CreateDisplayFormatter()));

        return new Dependencies(viewModel, context.ErrorSink, changed => new DataGenerationSubscription(context.Settings, changed));
    }

    /// <summary>Injected dependencies used by the proxies view.</summary>
    internal sealed class Dependencies
    {
        public Dependencies(ProxiesViewModel viewModel, IApplicationErrorSink errorSink, Func<Action, IDisposable> subscribeToDataChanges)
        {
            ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            ErrorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
            SubscribeToDataChanges = subscribeToDataChanges ?? throw new ArgumentNullException(nameof(subscribeToDataChanges));
        }

        public ProxiesViewModel ViewModel { get; }

        public IApplicationErrorSink ErrorSink { get; }
        public Func<Action, IDisposable> SubscribeToDataChanges { get; }
    }
}
