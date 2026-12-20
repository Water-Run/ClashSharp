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
> Clash# 1.0.0 is in pre-release testing. There is no public release yet. CI artifacts are test builds. See [Installation](./docs/guides/en/installer.md) for the download and verification steps.

Clash# uses [Mihomo](https://github.com/MetaCubeX/mihomo) to route traffic. Built with C#, .NET 10 and WinUI 3, it ships as an MSIX package with its own installer for setup, repair, upgrades and removal.

The examples use a local subscription and sample nodes. Select an image to open its guide.

## [Dashboard tiles](./docs/guides/en/tiles.md)

Drag the node tile and the tiles beside it move out of the way.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/drag.night.webp"><img src="./docs/assets/guide/en/drag.day.webp" width="100%" alt="Dragging the node past two tiles as they move aside"></picture></a>
</p>

Select DNS mode in the tile editor and save it to the dashboard.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/add.night.webp"><img src="./docs/assets/guide/en/add.day.webp" width="100%" alt="Select DNS mode in the tile editor and save it to the dashboard."></picture></a>
</p>

Click the connection test tile to check three sites.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/action.night.webp"><img src="./docs/assets/guide/en/action.day.webp" width="100%" alt="All three sites return HTTP 200 in the connection test"></picture></a>
</p>

Switch the transparent proxy on or off and check its running state.

<p align="center">
<a href="./docs/guides/en/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/toggle.night.webp"><img src="./docs/assets/guide/en/toggle.day.webp" width="100%" alt="Switching the transparent proxy and checking the running state"></picture></a>
</p>

**[Explore all 74 tiles, gestures and layout presets](./docs/guides/en/tiles.md)**

## [Subscriptions, profiles and nodes](./docs/guides/en/subscriptions.md)

Import a subscription, set a profile active and choose a node for the proxy group.

<p align="center">
<a href="./docs/guides/en/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/select.night.webp"><img src="./docs/assets/guide/en/select.day.webp" width="100%" alt="Activating Atlas and switching to Singapore 01"></picture></a>
</p>

**[Add a subscription and choose a node](./docs/guides/en/subscriptions.md)**

## [Notifications and the system tray](./docs/guides/en/desktop.md)

After closing the window, use the icon beside the Windows clock to check status, switch modes or return to the dashboard.

<p align="center">
<a href="./docs/guides/en/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/states.night.png"><img src="./docs/assets/guide/en/states.day.png" width="100%" alt="Gray for inactive, green for system proxy and purple for TUN"></picture></a>
</p>

<p align="center">
<a href="./docs/guides/en/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/popups.night.webp"><img src="./docs/assets/guide/en/popups.day.webp" width="100%" alt="Opening Status, Mode and Pages from the Clash# icon beside the Windows clock"></picture></a>
</p>

**[Explore the tray menu, icon colors and notifications](./docs/guides/en/desktop.md)**

## [Installation](./docs/guides/en/installer.md)

On Windows 11 x64, run `Setup.exe` from the extracted folder and launch Clash# from the completion screen.

<p align="center">
<a href="./docs/guides/en/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/en/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/en/install.night.webp"><img src="./docs/assets/guide/en/install.day.webp" width="100%" alt="Running Setup and launching Clash#"></picture></a>
</p>

**[Install, verify certificates, update, repair or remove Clash#](./docs/guides/en/installer.md)**

## [More features](./docs/guides/en/README.md)

| | |
| :--- | :--- |
| **[Proxy modes and recovery](./docs/guides/en/network.md)** | System proxy, TUN, conflicts, recovery and network diagnostics for WSL, terminals and Microsoft Store apps. |
| **[Appearance and languages](./docs/guides/en/appearance.md)** | Follow the Windows theme and accent color, or choose from eight interface languages. |
| **[Agents with your consent (MCP)](./docs/guides/en/agent.md)** | Grant local agents separate permissions for status, diagnostics and control. |
| **[Triggers](./docs/guides/en/triggers.md)** | Run actions when traffic, time or connection count meets a condition. |
| **[Mainland China features](./docs/guides/en/regions.md)** | Choose how region names, flags and text are displayed. |
| **[Backups, logs and statistics](./docs/guides/en/data.md)** | Move settings and subscriptions, and review usage, connections and rule matches. |

[FAQ](./docs/guides/en/faq.md) · [Building from source](./docs/guides/en/build.md) · [User guide](./docs/guides/en/README.md)

## License

The proxy core is [mihomo](https://github.com/MetaCubeX/mihomo) by MetaCubeX, released under GPL-3.0. GeoIP and GeoSite data come from [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat).

Clash# is released under the [AGPL-3.0](./LICENSE) license.
