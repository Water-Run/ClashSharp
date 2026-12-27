namespace ClashSharp.Service;

public sealed partial class TrayStatusService
{
    /// <summary>Shared tray status service instance.</summary>
    public static TrayStatusService Instance { get; } = TrayStatusServiceFactory.CreateDefault();
}

/// <summary>Creates application-wired tray status services.</summary>
internal static class TrayStatusServiceFactory
{
    public static TrayStatusService CreateDefault()
    {
        return new TrayStatusService(
            new TrayStatusRuntimeAdapter(
                MihomoControllerClient.Instance.GetTrayProxyDataAsync,
                RuntimeDataServices.Configuration.ObserveRuntimeConfigurationIntegrity),
            new TrayStatusHealthStorageAdapter(RuntimeDataServices.Logs),
            MainlandChinaTextDisplayService.Instance.Apply);
    }
}

/// <summary>Adapts log storage node health rows to tray status latency data.</summary>
internal sealed class TrayStatusHealthStorageAdapter(ILogStorage logStorage) : ITrayStatusHealthStorage
{
    public NodeLatencyObservation? ReadNodeLatency(string nodeName, string profileId, string? configurationIdentity)
    {
        if (string.IsNullOrWhiteSpace(profileId) || configurationIdentity is null or "unknown") { return null; }
        return logStorage.ReadNodeLatency(nodeName, profileId, configurationIdentity);
    }
}
