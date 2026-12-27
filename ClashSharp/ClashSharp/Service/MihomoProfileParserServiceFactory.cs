using System;

namespace ClashSharp.Service;

public sealed partial class MihomoProfileParserService
{
    /// <summary>Shared singleton instance created once at type initialization.</summary>
    /// <value>A non-null <see cref="MihomoProfileParserService"/> instance.</value>
    public static MihomoProfileParserService Instance { get; } = MihomoProfileParserServiceFactory.CreateDefault();
}

/// <summary>Creates mihomo profile parser service instances with production dependencies.</summary>
internal static class MihomoProfileParserServiceFactory
{
    /// <summary>Creates the default profile parser service.</summary>
    /// <returns>A parser service wired to region display and localization resources.</returns>
    public static MihomoProfileParserService CreateDefault()
    {
        return new MihomoProfileParserService(
            new MihomoProfileTextSource(RuntimeDataServices.Configuration),
            RegionDisplayService.Instance.Resolve,
            LocalizationService.Instance.GetString);
    }
}

internal sealed class MihomoProfileTextSource(
    ICoreConfigurationStore coreConfiguration) : IMihomoProfileTextSource
{
    public (string? Text, string? ConfigurationIdentity) ReadActiveProfile()
    {
        var observed = coreConfiguration.ObserveRuntimeConfigurationIntegrity();
        if (!observed.IsKnown || observed.AppliedPlan is not { } plan
            || string.IsNullOrWhiteSpace(plan.ProfileId) || StringComparer.Ordinal.Equals(plan.ProfileId, ProfileCatalogIds.BuiltInDirect))
        {
            return default;
        }

        return coreConfiguration.TryReadProfileConfigurationText(plan.ProfileId, out string? text)
            && coreConfiguration.ObserveRuntimeConfigurationIntegrity() == observed
            ? (text, observed.StatisticsIdentity) : default;
    }
}
