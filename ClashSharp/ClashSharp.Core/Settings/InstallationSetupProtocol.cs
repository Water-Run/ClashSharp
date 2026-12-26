namespace ClashSharp.Settings;

/// <summary>Bounded current-package handoffs for native setup and removal.</summary>
public static class InstallationSetupProtocol
{
    /// <summary>Command accepted only with one canonical request identifier.</summary>
    public const string BootstrapArgument = "--complete-installation";
    /// <summary>Atomic application-data request value.</summary>
    public const string RequestKey = "ClashSharp.InstallSetup.Request.v1";
    /// <summary>Atomic application-data completion value.</summary>
    public const string ReceiptKey = "ClashSharp.InstallSetup.Receipt.v1";
    /// <summary>One-shot request for the package to release its own native network changes.</summary>
    public const string RemovalRequestKey = "ClashSharp.NetworkRemoval.Request.v1";
    /// <summary>Confirmation from the same package after verified restoration.</summary>
    public const string RemovalReceiptKey = "ClashSharp.NetworkRemoval.Receipt.v1";
    /// <summary>LocalState ownership record. Only the package reads its contents.</summary>
    public const string NetworkJournalFileName = "WindowsNetworkMutationJournal.json";
    /// <summary>WinINet ownership record in the same LocalState directory as the diagnostic journal.</summary>
    public const string ProxyJournalFileName = "WindowsProxyMutationJournal.json";
    /// <summary>One user-requested foreground taskbar confirmation, independent of proxy permissions.</summary>
    public const string TaskbarRequestKey = "ClashSharp.InstallSetup.Taskbar.v1";
    /// <summary>Last taskbar request already offered to Windows, preventing repeated prompts.</summary>
    public const string TaskbarReceiptKey = "ClashSharp.InstallSetup.TaskbarHandled.v1";
    /// <summary>Maximum warning bits accepted in a native setup receipt.</summary>
    public const int KnownWarningBits = 3;
}
