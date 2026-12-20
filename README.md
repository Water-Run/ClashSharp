<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**A native Mihomo proxy client for Windows**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#installation)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

**English** · [简体中文](./README-zh.md) · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[Tiles](#tiles) · [The notification area](#the-notification-area) · [A standalone installer manager](#a-standalone-installer-manager) · [Installation](#installation) · [Getting started](#getting-started)

<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/home.night.webp"><img src="./docs/assets/guide/en/home.day.webp" width="100%" alt="Clash# centered on a Windows 11 desktop with live tiles"></picture>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 is in pre-release testing. There is no public release yet. CI artifacts are test builds. See [Installation](#installation) for the download and verification steps.

Clash# uses [Mihomo](https://github.com/MetaCubeX/mihomo) to route traffic. Built with C#, .NET 10 and WinUI 3, it ships as an MSIX package with its own installer for setup, repair, upgrades and removal.

These captures use a local subscription server, sample nodes and test traffic in Windows 11 Sandbox. The images follow your browser’s color preference, except for the theme comparison. With reduced motion enabled, animations appear as stills.

## Why Clash#

| | |
| :--- | :--- |
| **Native Windows experience** | WinUI 3 controls, Windows notifications, a notification area menu and the Windows system proxy. [Read more](#native-windows-experience) |
| **Windows integration in one step** | Setup configures package trust and the optional Mihomo service. Proxy recovery runs on exit, after a crash or at the next startup. [Read more](#windows-integration-in-one-step) |
| **Ready for agents** | A local MCP server lets an agent read and, only if you allow it, change the real state. Every permission is a separate switch. [Read more](#agents-with-your-consent-mcp) |
| **A standalone installer manager** | `Setup.exe` installs, repairs, updates and removes the app. It can resume an interrupted operation. [Read more](#a-standalone-installer-manager) |
| **Automation that explains itself** | Triggers run ordered actions once all their conditions hold. [Read more](#triggers) |
| **Mainland China features** | Optional display conventions for region names, flags and text, applied to the interface only. [Read more](#mainland-china-features) |
| **Your data is portable** | Export and import settings, profiles and subscriptions; export logs; keep long-term statistics. [Read more](#your-data-is-portable) |

## Native Windows experience

Follow live traffic on the dashboard tiles, act on Windows notifications and switch proxy modes from the system tray.

### Tiles

Master Control presents live information in a grid of tiles. The default layout shows 12 of the 74 available tiles. They cover core status, transfer rates, traffic totals, the current node, latency, active connections, subscription usage and expiry.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/wall.night.webp"><img src="./docs/assets/guide/en/wall.day.webp" width="100%" alt="The 12 tiles in the default layout"></picture>
</p>

Each speed graph shows the last 60 samples. Put the graphs next to session traffic to compare the current rate with the amount transferred since launch. Subscription usage comes from the provider’s quota report.

Open a **reading** for details. Use an **action** tile to check connectivity, look up your public IP address or open settings. A **switch** changes the feature directly.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/types.night.webp"><img src="./docs/assets/guide/en/types.day.webp" width="100%" alt="Information, action and switch tiles side by side"></picture>
</p>

#### Move a tile

Drag the node tile past latency and active connections. The other tiles make room as you move. Release the mouse button to place the tile, or press <kbd>Esc</kbd> before releasing to cancel.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/drag.night.webp"><img src="./docs/assets/guide/en/drag.day.webp" width="100%" alt="Dragging the node past two tiles as they move aside"></picture>
</p>

#### Inspect a value or run a check

Open the subscription usage tile to see the amount used, total allowance and remaining quota. You can go straight to Links from the details. The rate and session traffic tiles lead to Statistics, active connections to Connections, and DNS mode to Profiles.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/detail.night.webp"><img src="./docs/assets/guide/en/detail.day.webp" width="792" alt="Opening Links from subscription usage details"></picture>
</p>

The connection test checks each destination over the current network path. This sandbox has no internet access, so all three checks fail. Click a result to try it again.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/action.night.webp"><img src="./docs/assets/guide/en/action.day.webp" width="792" alt="Testing three destinations offline and inspecting the results"></picture>
</p>

#### Switch a feature on or off

The system proxy tile reports the current Windows setting. The transparent proxy tile also acts as a switch. After a change, check the line below the main value to see what is actually running.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/toggle.night.webp"><img src="./docs/assets/guide/en/toggle.day.webp" width="100%" alt="Switching the transparent proxy and checking the running state"></picture>
</p>

Here the system proxy reading shares a grid with eight switches. Watch the text and background change as connection sampling and URL masking are toggled independently. The blue comes from the Windows accent color.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/checks.night.webp"><img src="./docs/assets/guide/en/checks.day.webp" width="100%" alt="Toggling connection sampling and URL masking"></picture>
</p>

#### Unpin a tile

Right-click latency and choose **Unpin from dashboard**. The next tiles fill the gap. Unpinning only changes the layout. You can select the tile again in the editor. With touch or a pen, swipe to scroll and press and hold for the menu.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/unpin.night.webp"><img src="./docs/assets/guide/en/unpin.day.webp" width="100%" alt="Unpinning the latency tile from its context menu"></picture>
</p>

### Edit tiles and layouts

Open **Edit tiles** and start with a preset. Choose Default, Extended, Minimal, Technical, General or All tiles. Tick the items you want, or use **Show all tiles** and **Hide all tiles** to change the whole list. **Restore recommended layout** selects the original 12 tiles.

Choose **Technical** and save. The dashboard now has 21 tiles. Scroll to see the rest of the layout.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/preset.night.webp"><img src="./docs/assets/guide/en/preset.day.webp" width="100%" alt="Applying the 21-tile Technical preset"></picture>
</p>

To add one tile to the default layout, search for `DNS` and select DNS mode. The count changes from 12 to 13. Use **Save as template** to name this selection, here `Work`. To apply the selection to the dashboard, click **Save** at the bottom of the editor.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/filter.night.webp"><img src="./docs/assets/guide/en/filter.day.webp" width="720" alt="Finding DNS mode and naming the selection"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/tiles-editor.night.webp"><img src="./docs/assets/screenshots/en/tiles-editor.png" width="49%" alt="The tile editor"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/tiles-technical.night.webp"><img src="./docs/assets/screenshots/en/tiles-technical.png" width="49%" alt="The Technical layout"></picture>
</p>

You can delete a saved template or restore the built-in presets. Exported settings include both the current layout and your templates.

<details>
<summary>See all 74 tiles</summary>

This view joins consecutive sections of the layout. Rates, memory use and traffic totals reflect the instant each section was captured.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/grid.night.webp"><img src="./docs/assets/guide/en/grid.day.webp" width="100%" alt="All tiles, including rates, connections, subscription, DNS, notifications and system settings"></picture>
</p>

</details>

### Notifications

Clash# sends notifications through Windows. Banner and notification center behavior follows your Windows settings.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/toast.night.webp"><img src="./docs/assets/screenshots/en/toast.png" width="356" alt="A Windows notification from Clash#"></picture>
</p>

Clash# tells you what changed, which object it concerned and what to do next, and it stays quiet otherwise. *Enable system notifications* turns them all on or off, and the level decides how much you hear:

| Level | You are notified about |
| :--- | :--- |
| **Critical only** | The core stopped unexpectedly, the transparent-proxy service became unavailable, a takeover could not be applied or verified, a startup check needs action, or the active subscription has expired or used up its data. |
| **Default** | The above, plus mode and transparent-proxy changes, profile and node selection, failed imports or updates, test timeouts, trigger messages, and an active subscription that expires within three days or has used 90% of its data. |
| **More** | Everything above, plus successful imports, updates, exports and saved settings. |

Each subscription reminder comes once per stage and starts over after a renewal or a quota reset. A failure notification carries the same reason and support code as the page, so you do not need to open the window to know why. Passive checks, canceled actions and sampling never notify.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/notify.night.webp"><img src="./docs/assets/guide/en/notify.day.webp" width="100%" alt="Choosing a notification level and inspecting its contents"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/settings-notifications.night.webp"><img src="./docs/assets/screenshots/en/settings-notifications.png" width="100%" alt="Notification settings"></picture>
</p>

</details>

### The notification area

Right-click the Clash# icon in the notification area to check status, switch modes, open a page or exit safely. In Persian, submenus open to the left.

Turn on **Enable tray color status indicator** under **Settings › Taskbar tray** to see which proxy is active.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/states.night.png"><img src="./docs/assets/guide/en/states.day.png" width="100%" alt="Gray for inactive, green for system proxy and purple for TUN"></picture>
</p>

Purple takes priority when TUN is active. Gray also appears when the runtime state is unknown. Open Status to check the mode and traffic figures.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/popups.night.webp"><img src="./docs/assets/guide/en/popups.day.webp" width="594" alt="Status, mode and page submenus in the tray"></picture>
</p>

Use Mode to switch routing or Pages to open a view. Move frequent commands to the top of the menu for quicker access.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/traysettings.night.webp"><img src="./docs/assets/guide/en/traysettings.day.webp" width="765" alt="Editing the tray menu and reordering entries"></picture>
</p>

By default, closing the window leaves the core running. Open the taskbar overflow and double-click Clash# to bring the window back. Choose **Safe exit** to quit.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/return.night.webp"><img src="./docs/assets/guide/en/return.day.webp" width="100%" alt="Closing the window and reopening it from the tray"></picture>
</p>

### Theme and accent color

Follow Windows or choose a light or dark theme for the app. Keep the system accent or pick a custom color. The same accent appears on selected controls and switches.

<p align="center">
<img src="./docs/assets/screenshots/en/master.png" alt="Clash# Master Control in the light theme" width="49%" />&nbsp;<img src="./docs/assets/screenshots/en/master-dark.png" alt="Clash# Master Control in the dark theme" width="49%" />
</p>

<p align="center">
<picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/theme.still.webp"><img src="./docs/assets/guide/en/theme.webp" width="100%" alt="Switching themes and returning to the Windows setting"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/accent.night.webp"><img src="./docs/assets/guide/en/accent.day.webp" width="738" alt="Opening the custom accent color picker"></picture>
</p>

### Windows mechanisms, used as designed

| Windows mechanism | What Clash# does with it |
| :--- | :--- |
| **Fluent design and materials** | Native WinUI 3 controls and Fluent icons. It follows the system light or dark theme and the system accent color, high-contrast themes and text scaling. |
| **Notifications** | Real Windows notifications with one switch and three levels, and click-through back to the app. Windows' own permission and Focus settings always apply. |
| **Notification area** | A tray icon whose color shows the current state, with a menu for the common actions. |
| **Startup** | Launch at sign-in uses Windows' own startup registration. A separate sign-in cleanup can restore the proxy without waiting for the app. |
| **Services** | Transparent proxy runs in a Windows service managed by the Service Control Manager, with supervision and automatic restart of the core. |
| **Credential protection** | The Agent token and the controller credentials are protected by Windows data protection. |
| **Process lifetime** | Child processes live in a job object, so a stopped app never leaves a core behind. |
| **Windows proxy settings** | Takes over the system proxy and puts back exactly what it replaced. |
| **MSIX packaging** | Provides the application identity, per-user registration and Start menu entry. |
| **Languages** | Eight interface languages that switch immediately, including right-to-left Persian. |

### Eight languages

The interface switches language immediately; a few texts that Windows supplies, such as color names, follow at the next start. Persian mirrors the pages, dialogs and tray menu right to left.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hans/master-dark.png"><img src="./docs/assets/screenshots/zh-Hans/master.png" width="24%" alt="简体中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hant/master-dark.png"><img src="./docs/assets/screenshots/zh-Hant/master.png" width="24%" alt="繁體中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/en/master-dark.png"><img src="./docs/assets/screenshots/en/master.png" width="24%" alt="English"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ru/master-dark.png"><img src="./docs/assets/screenshots/ru/master.png" width="24%" alt="Русский"></picture><br>
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fr/master.night.webp"><img src="./docs/assets/screenshots/fr/master.png" width="24%" alt="Français"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/de/master.night.webp"><img src="./docs/assets/screenshots/de/master.png" width="24%" alt="Deutsch"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/fa/master-dark.png"><img src="./docs/assets/screenshots/fa/master.png" width="24%" alt="فارسی"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ko/master-dark.png"><img src="./docs/assets/screenshots/ko/master.png" width="24%" alt="한국어"></picture>
</p>

## Windows integration in one step

### Modes

Clash# names each mode after its effect on the network:

| Clash# | Common name | Behavior |
| :--- | :--- | :--- |
| **Disabled** | Off | Stops the core and restores the system proxy. |
| **Standby** | Direct | The core runs; traffic goes direct by default. |
| **Rule takeover** | Rule | Traffic is routed by the rules in the profile. |
| **Full takeover** | Global | All traffic goes through the selected proxy. |

Transparent proxy (TUN) is controlled by *Transparent proxy* under **Settings › Proxy** and is on by default. When it is on and the Mihomo service is available, takeover runs through TUN and also covers programs that do not read the system proxy. When the service is not deployed, takeover runs through the Windows system proxy instead.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/mode.night.webp"><img src="./docs/assets/guide/en/mode.day.webp" width="846" alt="Switching from Standby to Rule takeover and checking the core and system proxy"></picture>
</p>

> [!CAUTION]
> Transparent proxy takes over routing and DNS for the entire computer. Clash# is designed for one computer with one interactive user and does not isolate traffic between user sessions.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/settings-proxy.night.webp"><img src="./docs/assets/screenshots/en/settings-proxy.png" width="100%" alt="Proxy settings"></picture>
</p>

### Recovery you do not have to think about

| Situation | What Clash# does |
| :--- | :--- |
| You exit the app | Stops the core and restores the system proxy that Clash# owns (configurable). |
| The app crashes | A recovery process restores the system proxy immediately. |
| Windows shuts down first | The leftover setting is detected and cleared at the next launch, or at sign-in if the startup cleanup is registered. |
| The core stops unexpectedly | You are notified, and the service restarts the core within a budget. |
| A takeover cannot be verified | The failed change is kept and reported rather than claimed as applied; the next action you take resolves it. |

### Startup checks and native repair

Before proxy mode starts, Clash# checks for an external mihomo process, an occupied port, a Windows manual proxy and other TUN or VPN adapters, and offers fixes for what can be handled safely. **Settings › Windows integration** diagnoses WSL, terminals and Microsoft Store apps separately, which do not read the system proxy, and applies or reverts a fix for each one.

Check the subscription, service, proxy recovery at sign-in and leftover settings in the startup report. If only one kind of app has trouble connecting, open Windows integration to check the corresponding repair.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/guide.night.webp"><img src="./docs/assets/guide/en/guide.day.webp" width="49%" alt="Four checks in the startup report"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/bridge.night.webp"><img src="./docs/assets/guide/en/bridge.day.webp" width="49%" alt="Network repairs in Windows integration"></picture>
</p>

Terminal repair keeps your existing `NO_PROXY` exclusions. A `*` bypasses the proxy for every address. Reopen the terminal after making changes. The localhost bridge supports WSL 1 and mirrored networking. Clash# leaves the bridge unchanged if it detects NAT or cannot identify the network mode.

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/settings-startup.night.webp"><img src="./docs/assets/screenshots/en/settings-startup.png" width="100%" alt="Startup settings"></picture>
</p>

</details>

## Agents with your consent (MCP)

A local MCP server connects an agent to the real status, settings, profiles, diagnostics and retained history. It is off by default and listens only on loopback (`http://127.0.0.1:20000/mcp`). Each permission is a separate switch, proxy control needs its own grant, and the agent cannot change its own permissions.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/mcp.night.webp"><img src="./docs/assets/guide/en/mcp.day.webp" width="100%" alt="Individual permissions for the local MCP server"></picture>
</p>

1. Open **Settings › MCP server**, enable the server and choose the permissions to grant. Only status reading is preselected.
2. Select **Apply changes** and confirm that the actual state is **Running**.
3. Use **Copy client configuration** to supply the endpoint and authorization header to a client that supports Streamable HTTP. The copy is excluded from Windows clipboard history and cloud synchronization.

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/settings-mcp.night.webp"><img src="./docs/assets/screenshots/en/settings-mcp.png" width="100%" alt="MCP server settings"></picture>
</p>

</details>

See the [connection and permission guide](./docs/guides/native-agent.md) for permission combinations and troubleshooting.

## A standalone installer manager

`Setup.exe` installs Clash# for the current Windows account and requests administrator approval for machine-wide changes. It supports eight languages. Before starting, you can change the language in the upper-right corner.

Run Setup from the extracted folder. Review the options, install, then launch Clash# from the completion screen. The recordings use signed test builds in an isolated environment. Some waiting time has been cut.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/entry.night.webp"><img src="./docs/assets/guide/en/entry.day.webp" width="49%" alt="Setup options on the Windows desktop"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/finished.night.webp"><img src="./docs/assets/guide/en/finished.day.webp" width="49%" alt="Launching the app after installation"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/install.night.webp"><img src="./docs/assets/guide/en/install.day.webp" width="100%" alt="Running Setup and launching Clash#"></picture>
</p>

Keep the extracted folder. After exiting Clash#, reopen `Setup.exe` to repair or uninstall it. To update, run Setup from the new version’s folder. If an operation is interrupted, reopen the same installer and follow the recovery prompt.

**Update** — Open Setup from the newer package and check the installed and target versions. The rehearsal uses two internal builds, moving from `1.0.0.0` to `1.0.0.1`.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/upgrade.night.webp"><img src="./docs/assets/guide/en/upgrade.day.webp" width="747" alt="Rehearsing an upgrade with a newer test package"></picture>
</p>

**Repair** — Exit Clash# and reopen Setup for the installed version. Choose Repair. Once it finishes, you can launch the app again from the same window.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/repair.night.webp"><img src="./docs/assets/guide/en/repair.day.webp" width="747" alt="Running a repair with the installed version"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/installer.night.webp"><img src="./docs/assets/screenshots/en/installer.png" width="738" alt="First installation"></picture>
</p>

</details>

## Triggers

A trigger runs an ordered list of actions once all of its conditions hold. Conditions cover entering the app, starting the proxy, notifications of a chosen level, traffic in a time window, traffic of the current run, rate, active connections, runtime and system time. Actions include switching the mode, closing connections, turning transparent proxy, connection sampling or launch at sign-in on or off, sending a notification and exiting. Each trigger shows when it last fired.

To get a reminder when traffic reaches a limit, select session traffic as the condition, set a threshold and add a notification action. With that action alone, the current proxy mode stays unchanged.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/trigger.night.webp"><img src="./docs/assets/guide/en/trigger.day.webp" width="100%" alt="Choosing a trigger condition"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/triggers.night.webp"><img src="./docs/assets/screenshots/en/triggers.png" width="100%" alt="Triggers"></picture>
</p>

</details>

## Mainland China features

Optional display conventions for people who use Clash# in mainland China, found under **Settings › Mainland China features**. They change only what the interface displays: profiles, logs, search, copied text and exported data are never modified, and nothing here blocks network access.

*Built-in review filter* picks how far the conventions go; each option includes the ones before it:

| Option | What the interface shows |
| :--- | :--- |
| **Flag replacement only** | Taiwan appears with the flag of the People's Republic of China; Hong Kong and Macau keep their regional flags. |
| **Flag replacement and text completion only** | Region names also follow the convention, for example "China Hong Kong", "China Macau" and "China Taiwan". |
| **Flag replacement, text completion, and keyword filtering** | A short list of sensitive Chinese terms is also masked in displayed text. |

The default is flag replacement and text completion, and **Disabled** turns everything off. A separate switch, *Mask marked URLs in displayed text*, also masks addresses on a built-in list; it is off by default.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/region.night.webp"><img src="./docs/assets/guide/en/region.day.webp" width="100%" alt="Choosing how region names and flags appear"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/settings-china.night.webp"><img src="./docs/assets/screenshots/en/settings-china.png" width="100%" alt="Mainland China feature settings"></picture>
</p>

</details>

## Your data is portable

**Settings › Data** exports Clash# settings to a single file, optionally including proxy configuration and subscriptions, and imports it again. Logs are exported separately as an SQLite database. Traffic, connection, node-health and rule-hit statistics are kept locally, by profile, node and time, with a clean-up preview before anything is deleted. Raw per-connection records are kept for 90 days and then removed automatically; total and daily traffic and the per-profile, per-node and per-rule statistics stay until you clear them.

Keep backups private. They may contain subscription URLs and credentials. Clash# checks the file structure before asking you to confirm the import. If startup cannot verify the runtime configuration, back up your data before choosing to start over. Clash# sets the original folder aside and creates a new one with the defaults.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/backup.night.webp"><img src="./docs/assets/guide/en/backup.day.webp" width="756" alt="Choosing what to include in a backup"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/statistics.night.webp"><img src="./docs/assets/screenshots/en/statistics.png" width="49%" alt="Statistics"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/settings-data.night.webp"><img src="./docs/assets/screenshots/en/settings-data.png" width="49%" alt="Data settings"></picture>
</p>

## Installation

**Requirements:** Windows 11 x64, or Windows Server 2025 with Desktop Experience.

When a version is published, its ZIP archive, `SHA256SUMS.txt` and release notes appear together on [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases).

1. Download `ClashSharp-1.0.0-win-x64.zip` and `SHA256SUMS.txt` from the same release. [Verify the archive and signature](./SECURITY.md#verifying-a-download).
2. Extract the entire ZIP to a local folder. Keep `Setup.exe`, `payload` and the other files together. Open `Setup.exe` from the account that will use Clash#. The .NET runtime is included.
3. Choose the installation options and confirm the administrator prompt. On a machine without a Clash# certificate, Setup adds the package certificate to Windows Trusted People.

The package uses a long-lived self-signed certificate. Windows may display an unknown publisher or a SmartScreen warning on first run. Stop if the signature is missing, the checksum differs or you cannot verify the publisher. You do not need to add a certificate to Trusted Root Certification Authorities.

**Before uninstalling**, export any data you want to keep under **Settings › Data**, then choose **Safe exit** from the tray menu. By default, Setup removes certificates it added when no longer needed. To keep them, turn off **Remove certificates installed by Clash# on uninstall**. Windows continues to trust the retained certificates. A later installation treats them as pre-existing.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/maintenance.night.webp"><img src="./docs/assets/screenshots/en/maintenance.png" width="702" alt="Maintenance and certificate removal options"></picture>
</p>

The recording turns certificate removal off, then on again before uninstalling. Setup removes only certificates it installed that are no longer in use.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/remove.night.webp"><img src="./docs/assets/guide/en/remove.day.webp" width="747" alt="Toggling certificate removal, restoring the default and uninstalling"></picture>
</p>

> [!WARNING]
> Uninstallation should go through `Setup.exe`. Removing the app only from Windows *Settings › Apps* leaves machine-level resources such as the Mihomo service in place.

## Getting started

The subscription supplies profiles. The active profile defines your groups and rules. Choosing a node in a manual group affects traffic routed through that group.

1. Add a subscription under **Proxies › Links**. Both Add buttons are disabled while Clash# downloads and validates the profile. If the download fails, choose **Retry import** to reuse the same link.
2. Under **Proxies › Profiles**, select the imported profile and choose **Set active**.
3. Select **Rule takeover** on **Master Control**.
4. Select a node under **Proxies › Nodes**; a latency test can be run first.

### Retry a failed download

The local server returns HTTP 503 on the first request for `Atlas`. Once it recovers, select **Retry import** on the same entry. The profile appears under Profiles after the download passes validation.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/import.night.webp"><img src="./docs/assets/guide/en/import.day.webp" width="100%" alt="Retrying the same subscription after HTTP 503"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/links.night.webp"><img src="./docs/assets/screenshots/en/links.png" width="49%" alt="Subscription links"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/profiles.night.webp"><img src="./docs/assets/screenshots/en/profiles.png" width="49%" alt="Profiles"></picture>
</p>

### From profile to node

Set `Atlas` as the active profile, then choose `Singapore 01` in a manual group under Nodes. If a connection still takes an unexpected route, check the order of matches under Rules.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/select.night.webp"><img src="./docs/assets/guide/en/select.day.webp" width="100%" alt="Activating Atlas and switching to Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/nodes.night.webp"><img src="./docs/assets/screenshots/en/nodes.png" width="49%" alt="Nodes"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/rules.night.webp"><img src="./docs/assets/screenshots/en/rules.png" width="49%" alt="Rules"></picture>
</p>

When switching from another client, keep a copy of your profiles and subscriptions. Once you have verified the imported profile, exit the previous client and check the port, system proxy and TUN status again. Two clients taking over traffic at once can conflict.

On each launch, Clash# shows a startup guide summarizing the checks for subscription, transparent proxy service, startup restore and stale proxy settings. It can be turned off under **Settings › Startup**.

The local mixed port defaults to `10000` and serves both HTTP and SOCKS. Programs that do not read the system proxy can use `127.0.0.1:10000` directly. The port can be changed under **Settings › Proxy**.

Closing the main window minimizes Clash# to the tray by default, and it keeps running. *Safe exit* in the tray menu is the intended way to quit; on exit, the core stops and the system proxy is restored by default.

With tray colors enabled, open Status to check what the icon means.

<table>
<tr>
<td align="center" valign="middle" rowspan="3" width="27%"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/tray-menu.night.webp"><img src="./docs/assets/screenshots/en/tray-menu.png" width="174" alt="The tray menu"></picture></td>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="Gray tray icon" /></td>
<td><strong>Disabled or Standby</strong><br>Check the core and mode first. The core can run in Standby.</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="Green tray icon" /></td>
<td><strong>System proxy</strong><br>Windows system proxy is active. Apps with their own proxy settings may need separate setup.</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="Purple tray icon" /></td>
<td><strong>Transparent proxy</strong><br>TUN is active. Check the running state on the transparent proxy tile.</td>
</tr>
</table>

### Pages

| Page | Purpose |
| :--- | :--- |
| **Master Control** | Mode switching; tiles show core status, rates, traffic, latency, subscription usage, public IP, and more. |
| **Proxies** | Nodes, profiles (with version history), subscription links, and rules. |
| **Triggers** | Automation tasks, evaluated from top to bottom. |
| **Connections** | Active connections with their process, matched rule, and proxy route. |
| **Statistics** | Long-term totals by profile, node, and time; system logs are also reached from here. |
| **Settings** | Language and appearance, startup, proxy, Windows integration, MCP server and permissions, notifications, tray, Mainland China features and data backup. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/connections.night.webp"><img src="./docs/assets/screenshots/en/connections.png" width="49%" alt="Connections"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/about.night.webp"><img src="./docs/assets/screenshots/en/about.png" width="49%" alt="App information and versions"></picture>
</p>

## FAQ

<details>
<summary><b>WSL, a terminal, or a Microsoft Store app cannot reach the network through the proxy</b></summary>
<br />

Some programs do not use the Windows system proxy automatically. **Settings › Windows integration** offers separate checks for WSL, terminals and Microsoft Store. Reopen the terminal after changing environment variables. The Store fix only adjusts the loopback exemption for Microsoft Store.
</details>

<details>
<summary><b>A conflict is reported at startup</b></summary>
<br />

The conflict check covers four cases: an external mihomo process, an occupied proxy port, an enabled Windows manual proxy, and other TUN or VPN adapters. The dialog explains each item and offers a fix where one can be applied safely. TUN and VPN adapters are only reported; Clash# does not disable them. The check can be run again at any time under **Settings › Startup**. Ending a process stops the external core immediately. If other applications depend on it, save your work and exit the original client normally.
</details>

<details>
<summary><b>The system proxy remains on after an abnormal exit</b></summary>
<br />

When Clash# exits abnormally, the recovery process immediately restores the system proxy still owned by Clash#. If the computer shut down before that, Clash# checks for and clears the leftover setting at its next launch. *Proxy recovery at sign-in* under **Settings › Windows integration** can also be registered so that the same cleanup runs at Windows sign-in, without waiting for Clash# to start.
</details>

<details>
<summary><b>Transparent proxy does not start with my subscription</b></summary>
<br />

The transparent-proxy service runs the core with its own GeoData files and a fixed set of safe options, so it never takes download addresses, extra listening ports or credentials from a profile. Clash# leaves out the harmless GeoData download address (`geox-url`) automatically and tells you, with a support code, if a profile sets something that cannot be hosted, such as a DNS listener or an extra port. Remove that entry, or turn off transparent proxy to use the system proxy instead.
</details>

<details>
<summary><b>An action failed and every later action fails too</b></summary>
<br />

A failed proxy change is kept and reported instead of being claimed as applied. Changing the mode or the transparent-proxy switch retries it automatically as part of your action. The **Retry** link in the notice on **Settings** does the same without changing anything else.
</details>

<details>
<summary><b>Backup and updates</b></summary>
<br />

**Settings › Data** exports Clash# settings to a single file, optionally including proxy configuration and subscriptions, for later import. Logs can be exported separately as an SQLite database; importing logs is not supported.

**About** shows the app version, build and core version. It checks GitHub Releases for stable versions. To update, download and run the new installer.
</details>

## Building from source

See the [development documentation](./docs/README.md) for current implementation status, candidate validation and the development plan.

Building requires Windows x64, PowerShell 7, and the .NET SDK version specified in [`global.json`](./global.json).

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

Building the installer package is described in [Installer/README.md](./ClashSharp/Installer/README.md) (Chinese).

<details>
<summary><b>Repository layout</b></summary>
<br />

| Path | Contents |
| :--- | :--- |
| `ClashSharp/ClashSharp` | WinUI 3 application |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | Domain model, application logic, and Windows and storage adapters |
| `ClashSharp/ClashSharp.MihomoService` | Windows service that runs the core for transparent proxy |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | Recovery process that restores the system proxy after an abnormal exit |
| `ClashSharp/ClashSharp.Installer*` | WPF installer and its transaction logic |
| `ClashSharp/SandboxTest` | Package smoke tests in Windows Sandbox |
| `docs/` | Design and development records (Chinese) |

</details>

Coding conventions are described in [CodingStyle.md](./CodingStyle.md).

## License

The proxy core is [mihomo](https://github.com/MetaCubeX/mihomo) by MetaCubeX, released under GPL-3.0. GeoIP and GeoSite data come from [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat).

Clash# is released under the [AGPL-3.0](./LICENSE) license.
