using System;
using System.IO;
using System.Runtime.InteropServices;
using ClashSharp.Model;
using DrawingIcon = System.Drawing.Icon;
using DrawingSystemIcons = System.Drawing.SystemIcons;

namespace ClashSharp.Service;

/// <summary>Owns the native notification-area icon and minimal Clash# tray menu.</summary>
public sealed class SystemTrayService : IDisposable
{
    /// <summary>Tray callback message sent to the owner window.</summary>
    public const uint TrayCallbackMessage = 0x8001;

    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint WmRbuttonup = 0x0205;
    private const uint WmLbuttondblclk = 0x0203;
    private const uint MfString = 0x00000000;
    private const uint MfGrayed = 0x00000001;
    private const uint MfChecked = 0x00000008;
    private const uint MfPopup = 0x00000010;
    private const uint MfSeparator = 0x00000800;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCommand = 0x0100;
    private const uint TpmLayoutRtl = 0x8000;

    private const uint ModeDisabledCommandId = 1001;
    private const uint ModeStandbyCommandId = 1002;
    private const uint ModeRuleTakeoverCommandId = 1003;
    private const uint ModeFullTakeoverCommandId = 1004;
    private const uint TransparentProxyCommandId = 1101;
    private const uint SettingsCommandId = 1201;
    private const uint SafeExitCommandId = 1301;
    private const uint PageCommandBaseId = 1400;

    /// <summary>Owner window handle receiving tray callback messages.</summary>
    private readonly nint _ownerWindowHandle;

    /// <summary>Callback that builds current menu state.</summary>
    private readonly Func<TrayMenuState> _getState;

    /// <summary>Callback that returns whether the three-state color indicator is enabled.</summary>
    private readonly Func<bool> _getColorStatusIndicatorEnabled;

    /// <summary>Callback that opens a shell page by navigation tag.</summary>
    private readonly Action<string> _openPage;

    /// <summary>Callback that safely exits the app.</summary>
    private readonly Action _safeExit;

    /// <summary>Callback that applies a Clash# mode.</summary>
    private readonly Action<ClashSharpMode> _applyMode;

    /// <summary>Callback that toggles transparent proxy preference.</summary>
    private readonly Action<bool> _setTransparentProxy;

    /// <summary>Loaded tray icon resource.</summary>
    private DrawingIcon _icon;

    /// <summary>True after the service is disposed.</summary>
    private bool _disposed;

    /// <summary>True after the shell most recently confirmed an add or modify operation.</summary>
    private bool _isAvailable;

    /// <summary>Gets whether the most recent shell operation confirmed the tray entry.</summary>
    public bool IsAvailable => !_disposed && _isAvailable;

    /// <summary>Initializes a system tray service.</summary>
    public SystemTrayService(
        nint ownerWindowHandle,
        Func<TrayMenuState> getState,
        Func<bool> getColorStatusIndicatorEnabled,
        Action<string> openPage,
        Action safeExit,
        Action<ClashSharpMode> applyMode,
        Action<bool> setTransparentProxy)
    {
        if (ownerWindowHandle == 0)
        {
            throw new ArgumentException("Owner window handle must be non-zero.", nameof(ownerWindowHandle));
        }

        _ownerWindowHandle = ownerWindowHandle;
        _getState = getState ?? throw new ArgumentNullException(nameof(getState));
        _getColorStatusIndicatorEnabled = getColorStatusIndicatorEnabled
            ?? throw new ArgumentNullException(nameof(getColorStatusIndicatorEnabled));
        _openPage = openPage ?? throw new ArgumentNullException(nameof(openPage));
        _safeExit = safeExit ?? throw new ArgumentNullException(nameof(safeExit));
        _applyMode = applyMode ?? throw new ArgumentNullException(nameof(applyMode));
        _setTransparentProxy = setTransparentProxy ?? throw new ArgumentNullException(nameof(setTransparentProxy));
        _icon = LoadTrayIcon(TrayIconVisualState.Default);
        SystemTrayInitializationPolicy.Complete(
            _icon,
            AddTrayIcon,
            TryRefreshTrayIcon,
            RemoveTrayIcon);
        _isAvailable = true;
    }

    /// <summary>Refreshes menu check marks and enabled states.</summary>
    public bool RefreshMenu()
    {
        return RefreshTrayIcon();
    }

    /// <summary>Refreshes the tray icon according to current proxy mode, TUN, and color-indicator settings.</summary>
    /// <returns><see langword="true"/> only when notification-area reachability was confirmed.</returns>
    public bool RefreshTrayIcon()
    {
        if (_disposed)
        {
            return false;
        }

        return TryEnsureAvailable();
    }

    /// <summary>Revalidates the icon before callers hide the only visible application window.</summary>
    /// <returns><see langword="true"/> only when the shell confirms the icon is available.</returns>
    public bool TryEnsureAvailable()
    {
        if (_disposed)
        {
            return false;
        }

        _isAvailable = SystemTrayAvailabilityPolicy.TryEnsureAvailable(
            TryRefreshTrayIcon,
            TryAddCurrentTrayIcon);
        return _isAvailable;
    }

    private bool TryRefreshTrayIcon()
    {
        return TryReplaceTrayIcon(NimModify);
    }

    /// <summary>Re-adds an Explorer-lost icon using the visual state resolved at recovery time.</summary>
    private bool TryAddCurrentTrayIcon()
    {
        return TryReplaceTrayIcon(NimAdd);
    }

    private bool TryReplaceTrayIcon(uint operation)
    {
        TrayIconVisualState visualState = ResolveCurrentVisualState();
        DrawingIcon? nextIcon = null;
        try
        {
            nextIcon = LoadTrayIcon(visualState);
            NOTIFYICONDATA data = CreateNotifyIconData(nextIcon);
            if (!Shell_NotifyIcon(operation, ref data))
            {
                return false;
            }

            DrawingIcon previousIcon = _icon;
            _icon = nextIcon;
            nextIcon = null;
            TryDisposeIcon(previousIcon);
            return true;
        }
        finally
        {
            TryDisposeIcon(nextIcon);
        }
    }

    private TrayIconVisualState ResolveCurrentVisualState()
    {
        TrayMenuState state = _getState();
        return TrayIconVisualStateResolver.Resolve(
            state,
            _getColorStatusIndicatorEnabled());
    }

    /// <summary>Handles one owner-window message when it belongs to the tray icon.</summary>
    /// <param name="message">Window message id.</param>
    /// <param name="wParam">Message WPARAM.</param>
    /// <param name="lParam">Message LPARAM.</param>
    /// <returns>True when the message was handled.</returns>
    public bool TryHandleWindowMessage(uint message, nint wParam, nint lParam)
    {
        if (_disposed || !_isAvailable || message != TrayCallbackMessage)
        {
            return false;
        }

        uint mouseMessage = unchecked((uint)lParam.ToInt64());
        if (mouseMessage == WmLbuttondblclk)
        {
            _openPage("MasterControl");
            return true;
        }

        if (mouseMessage == WmRbuttonup)
        {
            ShowContextMenu();
            return true;
        }

        return true;
    }

    /// <summary>Shows the native context menu.</summary>
    private void ShowContextMenu()
    {
        TrayMenuState state = _getState();
        nint menu = CreatePopupMenu();
        if (menu == 0) { return; }
        uint commandId;
        try
        {
            PopulateMenu(menu, state);
            if (!GetCursorPos(out POINT point)) { return; }
            _ = SetForegroundWindow(_ownerWindowHandle);
            uint layout = state.IsRightToLeft ? TpmLayoutRtl : 0;
            commandId = TrackPopupMenu(menu, TpmRightButton | TpmReturnCommand | layout,
                point.x, point.y, 0, _ownerWindowHandle, nint.Zero);
        }
        finally
        {
            _ = DestroyMenu(menu);
            // End the notification-area modal loop as documented for TrackPopupMenu.
            if (!_disposed) { _ = PostMessage(_ownerWindowHandle, 0, 0, 0); }
        }

        // The nested menu loop can deliver shutdown or shell-restart messages.
        if (IsAvailable && commandId != 0) { HandleMenuCommand(commandId, state); }
    }

    private static nint AttachSubmenu(nint parent, string title)
    {
        nint submenu = CreatePopupMenu();
        if (submenu == 0) { throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()); }
        try
        {
            AppendItem(parent, MfPopup, submenu, title);
            return submenu; // The parent now owns the submenu, including during population failures.
        }
        catch
        {
            _ = DestroyMenu(submenu);
            throw;
        }
    }

    private static void AppendItem(nint menu, uint flags, nint id, string label)
    {
        if (!AppendMenu(menu, flags, id, label))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private static void PopulateMenu(nint menu, TrayMenuState state)
    {
        for (int index = 0; index < state.VisibleFeatureIds.Count; index++)
        {
            if (state.HasSeparatorBeforeFeature(index))
            {
                AppendItem(menu, MfSeparator, nint.Zero, string.Empty);
            }

            switch (state.VisibleFeatureIds[index])
            {
                case "status":
                    nint statusMenu = AttachSubmenu(menu, state.StatusMenuLabel);
                    foreach (TrayStatusMenuItem statusItem in state.StatusItems)
                    {
                        uint statusFlags = MfString | (statusItem.IsEnabled ? 0 : MfGrayed);
                        AppendItem(statusMenu, statusFlags, nint.Zero, statusItem.Label);
                    }

                    break;
                case "mode":
                    nint modeMenu = AttachSubmenu(menu, state.ModeMenuLabel);
                    foreach (TrayModeMenuItem modeItem in state.ModeItems)
                    {
                        AppendItem(modeMenu, MfString | (modeItem.IsChecked ? MfChecked : 0), new nint(MapModeCommand(modeItem.Mode)), modeItem.Label);
                    }

                    break;
                case "pages":
                    nint pageMenu = AttachSubmenu(menu, state.PagesMenuLabel);
                    for (int pageIndex = 0; pageIndex < state.PageItems.Count; pageIndex++)
                    {
                        TrayPageMenuItem pageItem = state.PageItems[pageIndex];
                        AppendItem(pageMenu, MfString, new nint(PageCommandBaseId + (uint)pageIndex), pageItem.Label);
                    }

                    break;
                case "transparent-proxy":
                    uint transparentFlags = MfString
                        | (state.TransparentProxyItem.IsChecked ? MfChecked : 0)
                        | (state.TransparentProxyItem.IsEnabled ? 0 : MfGrayed);
                    AppendItem(menu, transparentFlags, new nint(TransparentProxyCommandId), state.TransparentProxyItem.Label);
                    break;
                case "settings":
                    AppendItem(menu, MfString, new nint(SettingsCommandId), state.SettingsLabel);
                    break;
                case "safe-exit":
                    AppendItem(menu, MfString, new nint(SafeExitCommandId), state.SafeExitLabel);
                    break;
            }
        }
    }

    /// <summary>Disposes the tray icon and removes it from the notification area.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _isAvailable = false;
        try
        {
            RemoveTrayIcon();
        }
        catch (Exception exception) when (
            ClashSharp.ApplicationModel.Startup.StartupCompletionFailurePolicy.IsRecoverable(exception))
        {
            // Notification-area removal is best effort during application teardown.
        }

        TryDisposeIcon(_icon);
    }

    /// <summary>Adds the tray icon.</summary>
    private bool AddTrayIcon()
    {
        NOTIFYICONDATA data = CreateNotifyIconData();
        return Shell_NotifyIcon(NimAdd, ref data);
    }

    /// <summary>Removes the tray icon.</summary>
    private void RemoveTrayIcon()
    {
        NOTIFYICONDATA data = CreateNotifyIconData();
        Shell_NotifyIcon(NimDelete, ref data);
    }

    /// <summary>Builds notification icon data for Shell_NotifyIcon.</summary>
    private NOTIFYICONDATA CreateNotifyIconData()
    {
        return CreateNotifyIconData(_icon);
    }

    private NOTIFYICONDATA CreateNotifyIconData(DrawingIcon icon)
    {
        return new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _ownerWindowHandle,
            uID = 1,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = TrayCallbackMessage,
            hIcon = icon.Handle,
            szTip = "Clash#",
        };
    }

    private static void TryDisposeIcon(DrawingIcon? icon)
    {
        if (icon is null)
        {
            return;
        }

        try
        {
            icon.Dispose();
        }
        catch (Exception exception) when (
            ClashSharp.ApplicationModel.Startup.StartupCompletionFailurePolicy.IsRecoverable(exception))
        {
            // Icon replacement is best effort and must preserve the usable tray service.
        }
    }

    /// <summary>Handles one popup menu command.</summary>
    private void HandleMenuCommand(uint commandId, TrayMenuState state)
    {
        switch (commandId)
        {
            case ModeDisabledCommandId:
                _applyMode(ClashSharpMode.Disabled);
                break;
            case ModeStandbyCommandId:
                _applyMode(ClashSharpMode.Standby);
                break;
            case ModeRuleTakeoverCommandId:
                _applyMode(ClashSharpMode.RuleTakeover);
                break;
            case ModeFullTakeoverCommandId:
                _applyMode(ClashSharpMode.FullTakeover);
                break;
            case TransparentProxyCommandId:
                if (state.TransparentProxyItem.IsEnabled)
                {
                    _setTransparentProxy(!state.TransparentProxyItem.IsChecked);
                }

                break;
            case SettingsCommandId:
                _openPage("Settings");
                break;
            case SafeExitCommandId:
                _safeExit();
                break;
            default:
                string? pageTag = MapPageCommand(commandId, state);
                if (pageTag is not null)
                {
                    _openPage(pageTag);
                }

                break;
        }
    }

    /// <summary>Maps a mode to a popup menu command id.</summary>
    private static uint MapModeCommand(ClashSharpMode mode)
    {
        return mode switch
        {
            ClashSharpMode.Disabled => ModeDisabledCommandId,
            ClashSharpMode.Standby => ModeStandbyCommandId,
            ClashSharpMode.RuleTakeover => ModeRuleTakeoverCommandId,
            ClashSharpMode.FullTakeover => ModeFullTakeoverCommandId,
            _ => ModeDisabledCommandId,
        };
    }

    private static string? MapPageCommand(uint commandId, TrayMenuState state)
    {
        if (commandId < PageCommandBaseId)
        {
            return null;
        }

        int index = (int)(commandId - PageCommandBaseId);
        return index >= 0 && index < state.PageItems.Count
            ? state.PageItems[index].Tag
            : null;
    }

    /// <summary>Loads a pre-rendered multi-resolution tray icon derived from the SVG source.</summary>
    private static DrawingIcon LoadTrayIcon(TrayIconVisualState visualState)
    {
        string fileName = visualState switch
        {
            TrayIconVisualState.Default => "Logo.SystemProxy.ico",
            TrayIconVisualState.SystemProxy => "Logo.SystemProxy.ico",
            TrayIconVisualState.Tun => "Logo.Tun.ico",
            _ => "Logo.Inactive.ico",
        };
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Tray", fileName);
        if (!File.Exists(iconPath))
        {
            return (DrawingIcon)DrawingSystemIcons.Application.Clone();
        }

        using DrawingIcon icon = new(iconPath);
        return (DrawingIcon)icon.Clone();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool AppendMenu(nint hMenu, uint uFlags, nint uIDNewItem, string lpNewItem);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool DestroyMenu(nint hMenu);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint TrackPopupMenu(nint hMenu, uint uFlags, int x, int y, int nReserved, nint hWnd, nint prcRect);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }
}
