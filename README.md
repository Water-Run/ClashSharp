<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**A native Mihomo proxy client for Windows**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](./docs/guides/en/installer.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

**English** · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[Installation](./docs/guides/en/installer.md) · [Getting started](./docs/guides/en/subscriptions.md) · [User guide](./docs/guides/en/README.md) · [FAQ](./docs/guides/en/faq.md) · [Building from source](./docs/guides/en/build.md)

<a href="./docs/guides/en/README.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/home.night.webp"><img src="./docs/assets/guide/en/home.day.webp" width="100%" alt="Clash# centered on a Windows 11 desktop with live tiles"></picture></a>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 is in pre-release testing. The first release will be available only as a standalone installer on [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases). CI builds are for testing. See [Installation](./docs/guides/en/installer.md) for verification steps.

Clash# is a proxy client for Windows. It uses [Mihomo](https://github.com/MetaCubeX/mihomo) to handle proxy traffic.

## Native to Windows

Clash# is a native Windows app. It is written in C# with .NET 10 and WinUI 3, follows Fluent design and is packaged as MSIX. Many of its features are also designed specifically for Windows:

- Dashboard tiles, similar to Windows quick settings, for status and common actions
- An icon and menu in the notification area, and Windows notifications
- Proxy conflict checks at startup, and system proxy restoration on exit, crash or shutdown, so that a restart does not leave you offline
- Network diagnostics and repair for WSL, terminals and Microsoft Store
- A transparent proxy (TUN) that runs as a Windows service
- A separate installer for installation, updates, repair and removal

The recordings below were made on Windows 11 with a demo subscription and demo nodes. Click one to open the matching guide.

## Interface

### Theme and accent color

The window uses the Mica material, with WinUI 3 controls and Fluent icons. Light and dark follow Windows by default, and either can be fixed in **Settings**. High-contrast themes and text scaling also apply.

<p align="center">
<a href="./docs/guides/en/appearance.md"><picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/theme.still.webp"><img src="./docs/assets/guide/en/theme.webp" width="100%" alt="Switching themes and returning to the Windows setting"></picture></a>
</p>

The accent color comes from Windows or from a color picker. Selection marks, switches and tiles share it.

<p align="center">
<a href="./docs/guides/en/appearance.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/accent.night.webp"><img src="./docs/assets/guide/en/accent.day.webp" width="100%" alt="Opening the custom accent color picker"></picture></a>
</p>

There are eight interface languages, and switching takes effect immediately. In Persian, the pages, dialogs and tray menu are laid out right to left.

To learn more about themes, languages and units, see [Appearance and languages](./docs/guides/en/appearance.md).

### Tiles

Tiles on Master Control show information, run an action or act as a switch. 12 of the 74 tiles are shown by default. Examples are live rates, the current node, subscription usage, system proxy status and DNS mode.

Drag a tile to move it, and its neighbors make room in turn. Press <kbd>Esc</kbd> before releasing the mouse to cancel.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/drag.night.webp"><img src="./docs/assets/guide/en/drag.day.webp" width="100%" alt="Dragging the node past two tiles as they move aside"></picture></a>
</p>

Click a switch tile to toggle it. Clicking *Transparent proxy*, for example, fills the tile with the accent color, and the running state below shows whether the setting has actually taken effect.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/toggle.night.webp"><img src="./docs/assets/guide/en/toggle.day.webp" width="100%" alt="Switching the transparent proxy and checking the running state"></picture></a>
</p>

*Edit tiles* lets you search for and select tiles, or choose a layout template. You can also right-click a tile on the dashboard to unpin it.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/add.night.webp"><img src="./docs/assets/guide/en/add.day.webp" width="100%" alt="Select DNS mode in the tile editor and save it to the dashboard."></picture></a>
</p>

To learn more about tiles and layout templates, see [Dashboard tiles](./docs/guides/en/tiles.md).

### Notification area

By default, closing the main window hides Clash# in the notification area and leaves the core running. Double-click the icon to bring the window back. To stop Clash#, choose *Safe exit* from the menu.

<p align="center">
<a href="./docs/guides/en/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/return.night.webp"><img src="./docs/assets/guide/en/return.day.webp" width="100%" alt="Closing the window and reopening it from the tray"></picture></a>
</p>

The icon color shows how traffic is taken over: gray for Disabled or Standby, green for the system proxy and purple for the transparent proxy. It is also gray when the running state cannot be confirmed.

<p align="center">
<a href="./docs/guides/en/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/states.night.png"><img src="./docs/assets/guide/en/states.day.png" width="100%" alt="Gray for inactive, green for system proxy and purple for TUN"></picture></a>
</p>

The right-click menu is drawn by Windows. It shows the status, switches modes, opens pages and toggles the transparent proxy. Its items and their order are set under **Settings › Taskbar tray**.

<p align="center">
<a href="./docs/guides/en/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/popups.night.webp"><img src="./docs/assets/guide/en/popups.day.webp" width="100%" alt="Opening Status, Mode and Pages from the Clash# icon beside the Windows clock"></picture></a>
</p>

### Notifications

Notifications are sent through Windows and follow its notification permission and Focus settings. Clicking one returns to Clash#.

<p align="center">
<a href="./docs/guides/en/desktop.md"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/toast.night.webp"><img src="./docs/assets/screenshots/en/toast.png" width="498" alt="A Windows notification from Clash#"></picture></a>
</p>

*Enable system notifications* is the main switch. The level sets what is reported:

| Level | Notifications |
| :--- | :--- |
| **Critical only** | The core stops unexpectedly, the transparent proxy service is unavailable, a takeover fails, a startup check needs action, or the active subscription has expired or run out of data. |
| **Default** | Also mode changes, profile and node selection, failed imports or updates, trigger messages, and an active subscription that expires within three days or has used 90% of its data. |
| **More** | Also successful imports, updates, exports and saved settings. |

To learn more about the tray and notification levels, see [Notifications and the system tray](./docs/guides/en/desktop.md).

## Network takeover

### Modes

Clash# names each mode after its effect on the network. The common names correspond as follows:

| Clash# | Common name | Behavior |
| :--- | :--- | :--- |
| **Disabled** | Off | Stops the core and restores the system proxy. |
| **Standby** | Direct | The core runs; traffic goes direct by default. |
| **Rule takeover** | Rule | Traffic is routed by the rules in the profile. |
| **Full takeover** | Global | All traffic goes through the selected proxy. |

<p align="center">
<a href="./docs/guides/en/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/mode.night.webp"><img src="./docs/assets/guide/en/mode.day.webp" width="100%" alt="Switching from Standby to Rule takeover and checking the core and system proxy"></picture></a>
</p>

Takeover uses either the transparent proxy or the Windows system proxy. The transparent proxy is TUN mode. It runs in a Windows service, is on by default and also covers programs that do not read the system proxy. If the service is not deployed, the system proxy is used instead.

> [!CAUTION]
> The transparent proxy takes over routing and DNS for the entire computer. Clash# is designed for one computer with one interactive user and does not isolate traffic between user sessions.

### Restoring the system proxy

If a client that uses the system proxy does not exit normally, Windows keeps pointing to a local port that nothing listens on. The usual symptom is having no internet access after a restart. Clash# records the original settings before a takeover and restores them in these cases:

| Situation | Handling |
| :--- | :--- |
| Clash# exits | Stops the core and restores the system proxy. |
| Clash# crashes or is forcibly ended | A separate recovery process restores the proxy right away. |
| Windows shuts down, restarts or signs out | The proxy is restored as the session ends. |
| Power loss, or no time to restore | *Proxy recovery at sign-in* cleans up when you sign in to Windows, without starting Clash#. If it is not registered, cleanup happens the next time Clash# starts. |

Only values that Clash# wrote and that are still in place are restored. Proxy settings changed by another program in the meantime are kept. *Restore system proxy on exit* turns off restoration on exit and shutdown.

### Startup checks

Before starting the proxy, Clash# checks for an external mihomo process, a port already in use, a manual Windows proxy and other TUN or VPN adapters, and offers repairs where they are safe. TUN and VPN adapters are only reported, never disabled.

The guide shown after startup summarizes the subscription, the transparent proxy service, proxy recovery at sign-in and leftover proxy settings.

<p align="center">
<a href="./docs/guides/en/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/guide.night.webp"><img src="./docs/assets/guide/en/guide.day.webp" width="100%" alt="Four checks in the startup report"></picture></a>
</p>

### WSL, terminals and Microsoft Store

These programs do not automatically use the Windows system proxy. **Settings › Windows integration** can diagnose, apply and reset a repair for each:

<p align="center">
<a href="./docs/guides/en/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/bridge.night.webp"><img src="./docs/assets/guide/en/bridge.day.webp" width="100%" alt="Network repairs in Windows integration"></picture></a>
</p>

| Target | Repair | Notes |
| :--- | :--- | :--- |
| **Terminals** | Sets `HTTP_PROXY`, `HTTPS_PROXY`, `ALL_PROXY` and `NO_PROXY` for the current user. | Existing `NO_PROXY` exclusions are kept. Reopen the terminal for it to take effect. |
| **WSL** | Sets the same variables and passes them to WSL through `WSLENV`. | Supports WSL 1, and WSL 2 with mirrored networking. Nothing is changed when NAT is detected. |
| **Microsoft Store** | Adds a loopback exemption so that it can reach the local proxy. | Applies to Microsoft Store only, not to other apps. |

Terminals and WSL need no repair while the transparent proxy is on.

To learn more about the system proxy, transparent proxy and recovery, see [Proxy modes and recovery](./docs/guides/en/network.md).

### Windows mechanisms in use

| Mechanism | Purpose |
| :--- | :--- |
| **Windows service** | Runs the transparent proxy, supervises the core and restarts it a limited number of times. |
| **Startup tasks** | *Start at sign-in* and *Proxy recovery at sign-in* are registered separately and do not depend on each other. |
| **Job objects** | The core ends with the process that owns it and is not left in the background. |
| **Data protection (DPAPI)** | Encrypts the stored MCP access token. |
| **Clipboard options** | An MCP configuration containing the token is kept out of clipboard history and cloud sync when copied. |
| **MSIX** | Provides the app identity, Start menu entry and per-user registration. |

## Installation

Clash# requires Windows 11 x64, or Windows Server 2025 with Desktop Experience. .NET does not need to be installed.

1. Once a release is available, download the package from [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) and [verify its checksum and signature](./SECURITY.md#verifying-a-download).
2. Extract the entire ZIP to a local folder and run `Setup.exe` from the account that will use Clash#.
3. Choose the installation options and confirm the administrator prompt.

<p align="center">
<a href="./docs/guides/en/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/install.night.webp"><img src="./docs/assets/guide/en/install.day.webp" width="100%" alt="Running Setup and launching Clash#"></picture></a>
</p>

The package uses a self-signed certificate, so Windows may report an unknown publisher or show SmartScreen on first run. Setup adds the required certificate to Trusted People; you do not need to import it.

Run `Setup.exe` again to repair or uninstall. Run the `Setup.exe` of a newer version to update. Existing settings and data are kept after an update.

<p align="center">
<a href="./docs/guides/en/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/upgrade.night.webp"><img src="./docs/assets/guide/en/upgrade.day.webp" width="100%" alt="Rehearsing an upgrade with a newer test package"></picture></a>
</p>

> [!WARNING]
> Uninstall through `Setup.exe`. Removing the app only from Windows *Settings › Apps* leaves machine-level resources such as the Mihomo service behind.

To learn more about installing, updating and uninstalling, see [Installation, updates and removal](./docs/guides/en/installer.md).

## Getting started

Clash# requires a Clash subscription.

1. Add the subscription under **Proxies › Links**.
2. Select the imported profile under **Proxies › Profiles** and choose *Set active*.
3. Select a node under **Proxies › Nodes**. You can test latency first.
4. Select **Rule takeover** on **Master Control**.

<p align="center">
<a href="./docs/guides/en/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/select.night.webp"><img src="./docs/assets/guide/en/select.day.webp" width="100%" alt="Activating Atlas and switching to Singapore 01"></picture></a>
</p>

The local mixed port defaults to `10000` and serves both HTTP and SOCKS. It can be changed under **Settings › Proxy**.

To learn more about subscriptions, strategy groups and automatic updates, see [Subscriptions, profiles and nodes](./docs/guides/en/subscriptions.md).

## Other features

| | |
| :--- | :--- |
| **[Triggers](./docs/guides/en/triggers.md)** | Run actions, such as switching modes or sending a notification, when conditions on traffic, time or connection count are met. |
| **[MCP server](./docs/guides/en/agent.md)** | Lets local agents read status, run diagnostics and control the proxy. It is off by default, listens only on the loopback address and grants each permission separately. |
| **[Backup, logs and statistics](./docs/guides/en/data.md)** | Import and export settings and subscriptions, and view traffic by profile, node and time. |
| **[Mainland China features](./docs/guides/en/regions.md)** | Adjust how region names and flags are displayed. This affects the interface only, not profiles or network access. |

To learn more about each feature, see the [user guide](./docs/guides/en/README.md). For common problems, see the [FAQ](./docs/guides/en/faq.md). To learn more about building Clash#, see [Building from source](./docs/guides/en/build.md).

## License

The proxy core is [mihomo](https://github.com/MetaCubeX/mihomo) by MetaCubeX, released under GPL-3.0. GeoIP and ASN data come from [DB-IP Lite](https://db-ip.com/db/lite.php) under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). GeoSite uses [v2fly/domain-list-community](https://github.com/v2fly/domain-list-community) under MIT.

Clash# is released under the [AGPL-3.0](./LICENSE) license.
