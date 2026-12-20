[Clash#](../../../README.md) · [User guide](./README.md)

# Subscriptions, profiles and nodes

The subscription supplies profiles. The active profile defines your groups and rules. Choosing a node in a manual group affects traffic routed through that group.

## Getting started

1. Add a subscription under **Proxies › Links**. Both Add buttons are disabled while Clash# downloads and validates the profile. If the download fails, choose **Retry import** to reuse the same link.
2. Under **Proxies › Profiles**, select the imported profile and choose **Set active**.
3. Select **Rule takeover** on **Master Control**.
4. Select a node under **Proxies › Nodes**; a latency test can be run first.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/links.night.webp"><img src="../../assets/screenshots/en/links.png" width="49%" alt="Subscription links"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/profiles.night.webp"><img src="../../assets/screenshots/en/profiles.png" width="49%" alt="Profiles"></picture>
</p>

## From profile to node

Set `Atlas` as the active profile, then choose `Singapore 01` in a manual group under Nodes. If a connection still takes an unexpected route, check the order of matches under Rules.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/select.night.webp"><img src="../../assets/guide/en/select.day.webp" width="100%" alt="Activating Atlas and switching to Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/nodes.night.webp"><img src="../../assets/screenshots/en/nodes.png" width="49%" alt="Nodes"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/rules.night.webp"><img src="../../assets/screenshots/en/rules.png" width="49%" alt="Rules"></picture>
</p>

## Retry a failed download

The local server returns HTTP 503 on the first request for `Atlas`. Once it recovers, select **Retry import** on the same entry. The profile appears under Profiles after the download passes validation.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/import.night.webp"><img src="../../assets/guide/en/import.day.webp" width="100%" alt="Retrying the same subscription after HTTP 503"></picture>
</p>

When switching from another client, keep a copy of your profiles and subscriptions. Once you have verified the imported profile, exit the previous client and check the port, system proxy and TUN status again. Two clients taking over traffic at once can conflict.

On each launch, Clash# shows a startup guide summarizing the checks for subscription, transparent proxy service, startup restore and stale proxy settings. It can be turned off under **Settings › Startup**.

The local mixed port defaults to `10000` and serves both HTTP and SOCKS. Programs that do not read the system proxy can use `127.0.0.1:10000` directly. The port can be changed under **Settings › Proxy**.

Closing the main window minimizes Clash# to the tray by default, and it keeps running. *Safe exit* in the tray menu is the intended way to quit; on exit, the core stops and the system proxy is restored by default.

With tray colors enabled, open Status to check what the icon means.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/tray-menu.night.webp"><img src="../../assets/screenshots/en/tray-menu.png" width="760" alt="The tray menu"></picture>
</p>

## Pages

| Page | Purpose |
| :--- | :--- |
| **Master Control** | Mode switching; tiles show core status, rates, traffic, latency, subscription usage, public IP, and more. |
| **Proxies** | Nodes, profiles (with version history), subscription links, and rules. |
| **Triggers** | Automation tasks, evaluated from top to bottom. |
| **Connections** | Active connections with their process, matched rule, and proxy route. |
| **Statistics** | Long-term totals by profile, node, and time; system logs are also reached from here. |
| **Settings** | Language and appearance, startup, proxy, Windows integration, MCP server and permissions, notifications, tray, Mainland China features and data backup. |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/connections.night.webp"><img src="../../assets/screenshots/en/connections.png" width="49%" alt="Connections"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/about.night.webp"><img src="../../assets/screenshots/en/about.png" width="49%" alt="App information and versions"></picture>
</p>

---

[Installation, updates and removal](./installer.md) · [User guide](./README.md) · [Dashboard tiles](./tiles.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/subscriptions.md) · [繁體中文](../zh-Hant/subscriptions.md) · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
