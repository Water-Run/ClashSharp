[Clash#](../../../README.md) · [User guide](./README.md)

# Notifications and the system tray

After closing the window, use the icon beside the Windows clock to check status, switch modes or return to the dashboard.

## The notification area

Right-click Clash# beside the Windows clock to open Status, Mode or Pages. If the icon is hidden, open the taskbar overflow first. Windows draws this menu and may use a light background on a dark desktop.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/popups.night.webp"><img src="../../assets/guide/en/popups.day.webp" width="100%" alt="Opening Status, Mode and Pages from the Clash# icon beside the Windows clock"></picture>
</p>

Turn on **Enable tray color status indicator** under **Settings › Taskbar tray** to see which proxy is active.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/states.night.png"><img src="../../assets/guide/en/states.day.png" width="100%" alt="Gray for inactive, green for system proxy and purple for TUN"></picture>
</p>

Purple takes priority when TUN is active. Gray also appears when the runtime state is unknown. Open Status to check the mode and traffic figures.

<table>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="Gray tray icon" /></td><td><strong>Disabled or Standby</strong><br>Check the core and mode first. The core can run in Standby.</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="Green tray icon" /></td><td><strong>System proxy</strong><br>Windows system proxy is active. Apps with their own proxy settings may need separate setup.</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="Purple tray icon" /></td><td><strong>Transparent proxy</strong><br>TUN is active. Check the running state on the transparent proxy tile.</td></tr>
</table>

Use Mode to switch routing or Pages to open a view. Move frequent commands to the top of the menu for quicker access.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/traysettings.night.webp"><img src="../../assets/guide/en/traysettings.day.webp" width="100%" alt="Editing the tray menu and reordering entries"></picture>
</p>

The tray menu has six features: Status, Mode switch, Page navigation, Transparent proxy, Settings and Safe exit. All of them are shown by default. Clear a feature under **Visible features** to hide it. At least one must remain. Right-click an option, or press <kbd>Shift</kbd>+<kbd>F10</kbd>, to change its position.

By default, closing the window leaves the core running. Open the taskbar overflow and double-click Clash# to bring the window back. Choose **Safe exit** to quit.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/return.night.webp"><img src="../../assets/guide/en/return.day.webp" width="100%" alt="Closing the window and reopening it from the tray"></picture>
</p>

**Close behavior** under **Settings › Taskbar tray** decides what the close button does:

| Option | Behavior |
| :--- | :--- |
| **Minimize** | The default. Only the window is put away, and the proxy keeps running. |
| **Exit with confirmation** | Asks first, then exits. |
| **Exit without confirmation** | Exits immediately. |

The system proxy stops working once the app exits. Whichever option you choose, exiting first stops the core and restores the system proxy, unless you have turned off **Restore system proxy on exit**.

## Notifications

Clash# sends notifications through Windows. Banner and notification center behavior follows your Windows settings.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/toast.night.webp"><img src="../../assets/screenshots/en/toast.png" width="498" alt="A Windows notification from Clash#"></picture>
</p>

Clash# tells you what changed, which object it concerned and what to do next, and it stays quiet otherwise. *Enable system notifications* turns them all on or off, and the level decides how much you hear:

| Level | You are notified about |
| :--- | :--- |
| **Critical only** | The core stopped unexpectedly, the transparent-proxy service became unavailable, a takeover could not be applied or verified, a startup check needs action, or the active subscription has expired or used up its data. |
| **Default** | The above, plus mode and transparent-proxy changes, profile and node selection, failed imports or updates, test timeouts, trigger messages, and an active subscription that expires within three days or has used 90% of its data. |
| **More** | Everything above, plus successful imports, updates, exports and saved settings. |

Each subscription reminder comes once per stage and starts over after a renewal or a quota reset. A failure notification carries the same reason and support code as the page, so you do not need to open the window to know why. Passive checks, canceled actions and sampling never notify.

While Clash# is in the foreground, important results appear in the window and are not repeated as Windows notifications. The same action may therefore send a notification at one time and not at another, depending on whether the window was visible.

If you receive no notifications at all, check three places in order: **Enable system notifications** in Clash#, the Clash# switch in Windows under **Settings › System › Notifications**, and Do not disturb and Focus in Windows. Windows controls the last two, and Clash# does not work around them.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/notify.night.webp"><img src="../../assets/guide/en/notify.day.webp" width="100%" alt="Choosing a notification level and inspecting its contents"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-notifications.night.webp"><img src="../../assets/screenshots/en/settings-notifications.png" width="100%" alt="Notification settings"></picture>
</p>

</details>

## Windows mechanisms, used as designed

| Windows mechanism | What Clash# does with it |
| :--- | :--- |
| **Fluent design and materials** | Native WinUI 3 controls and Fluent icons. It follows the system light or dark theme and the system accent color, high-contrast themes and text scaling. |
| **Notifications** | Real Windows notifications with one switch and three levels, and click-through back to the app. Windows' own permission and Focus settings always apply. |
| **Notification area** | A tray icon whose color shows the current state, with a menu for the common actions. |
| **Startup** | Launch at sign-in uses Windows' own startup registration. A separate sign-in cleanup can restore the proxy without waiting for the app. |
| **Services** | Transparent proxy runs in a Windows service managed by the Service Control Manager, with supervision and automatic restart of the core. |
| **Credential protection** | The Agent access token is stored encrypted with Windows data protection (DPAPI). Only the current Windows account can decrypt it. |
| **Process lifetime** | Child processes live in a job object, so a stopped app never leaves a core behind. |
| **Windows proxy settings** | Takes over the system proxy and puts back exactly what it replaced. |
| **MSIX packaging** | Provides the application identity, per-user registration and Start menu entry. |
| **Languages** | Eight interface languages that switch immediately, including right-to-left Persian. |

To learn more about the system proxy, transparent proxy and recovery, see [Proxy modes and recovery](./network.md).

To learn more about sending notifications when conditions are met, see [Triggers](./triggers.md).

---

[Dashboard tiles](./tiles.md) · [User guide](./README.md) · [Proxy modes and recovery](./network.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/desktop.md) · [繁體中文](../zh-Hant/desktop.md) · [한국어](../ko/desktop.md) · [Русский](../ru/desktop.md) · [فارسی](../fa/desktop.md)

</div>
