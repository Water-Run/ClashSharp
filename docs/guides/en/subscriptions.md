[Clash#](../../../README.md) · [User guide](./README.md)

# Subscriptions, profiles and nodes

The subscription supplies profiles. The active profile defines your groups and rules. Choosing a node in a manual group affects traffic routed through that group.

## Getting started

1. Add a subscription under **Proxies › Links**. Both Add buttons are disabled while Clash# downloads and validates the profile. If the download fails, choose **Retry import** to reuse the same link.
2. Under **Proxies › Profiles**, select the imported profile and choose **Set active**.
3. Select **Rule takeover** on **Master Control**.
4. Select a node under **Proxies › Nodes**; a latency test can be run first.

You can paste an `install-config` link from Clash, Clash Verge or Clash Nyanpasu into **Profiles** or **Links**. The first confirmation reveals the subscription address and any suggested name. Check the destination before confirming again. The download starts only after you confirm the expanded address.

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

## Strategy groups

Rules decide which strategy group handles a connection, and the group decides which node is used. Rules are matched from top to bottom and matching stops at the first hit, so their order matters as much as their content.

| Type | Who picks the node |
| :--- | :--- |
| **Manual selection** | You do. The choice is saved separately for each profile and survives a restart. |
| **Auto latency test** | The core tests the nodes regularly and uses the one with the lowest latency. |
| **Failover** | The first available node in the list is used. |
| **Load balancing** | Connections are spread over several nodes. |

In **Auto latency test** and **Failover** groups, select the pin next to the list to keep the current node. Select the crossed-out pin to resume automatic selection. The pinned name and the current route can differ if a node is unavailable.

With the core running, the latency test requests `https://www.gstatic.com/generate_204` through each node and expects HTTP 204. With the core stopped, it measures the TCP connection to the node's server. Each probe has a three-second timeout. One timeout leaves the other results intact. Use the connection test on Master Control to check a particular site.

## Retry a failed download

The local server returns HTTP 503 on the first request for `Atlas`. Once it recovers, select **Retry import** on the same entry. The profile appears under Profiles after the download passes validation.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/import.night.webp"><img src="../../assets/guide/en/import.day.webp" width="100%" alt="Retrying the same subscription after HTTP 503"></picture>
</p>

The Links page shows why a download failed. Common cases:

| Message | What to do |
| :--- | :--- |
| The server denied access | Check the link, the authorization and the expiry date. |
| The link has expired or does not exist | Get a new link from your provider. |
| Too many requests | Try again later. A shorter update interval only makes this worse. |
| The content could not be read as UTF-8 | The link probably returns a web page or another format instead of a Clash / Mihomo profile. |
| A secure connection could not be established | Check the system clock first. Certificates fail validation when the time is wrong. |

Subscriptions are downloaded through the Windows system proxy first. If the system proxy points to this computer and refuses the connection, Clash# retries directly, so subscriptions can still be updated while the core is stopped. A single subscription can be up to 4 MB.

## Automatic updates and version history

Automatic updates and the update interval are set separately for each subscription. The interval can be 1 to 8760 hours. While the app is running, it checks every 15 minutes whether a subscription is due. After a failed update, it retries after 5 minutes and doubles the wait each time, up to 6 hours.

On HTTP 429 or 503, a valid `Retry-After` can extend the wait to at most 24 hours. **Links** shows the earliest time for the next automatic check. You can still retry manually.

Clash# keeps the running core and open connections when the resulting configuration is unchanged and the network checks pass. It keeps the previous version if a download is incomplete or the replacement would remove the default proxy route.

A new profile is downloaded first and then validated. It replaces the old one only after everything passes, so a failure along the way does not affect the profile in use. Up to 20 versions are kept for each profile. Open the profile history on the Profiles page, compare the node and rule counts, and restore the one you need.

If you do not have a subscription link, import a file, or drag a YAML file onto the Profiles page.

For a local profile with `type: file`, select the main YAML file. You can select its referenced YAML proxy or rule files at the same time, or use **Choose referenced files** to add them one folder at a time. You can select up to 64 files in total. Clash# only reads files you select and saves the nodes and rules inside the profile. Remote subscriptions cannot read local provider files.

With transparent proxy enabled, the app downloads and checks HTTP proxy lists each time you apply the profile. All lists together have a 4 MiB download limit and a 30-second deadline. Use YAML lists at public URLs. On the Proxies page you can refresh one HTTP source. While TUN is active, Clash# checks for due sources every 15 minutes. Each source’s positive `interval` is in seconds. An omitted or zero interval disables independent refresh. If an update fails, the last working snapshot stays in use. For encrypted lists, other formats or a specific download proxy, use system proxy mode.

## Moving from another client

When switching from another client, keep a copy of your profiles and subscriptions. Once you have verified the imported profile, exit the previous client and check the port, system proxy and TUN status again. Two clients taking over traffic at once can conflict.

## Everyday use

On each launch, Clash# shows a startup guide summarizing the checks for subscription, transparent proxy service, startup restore and stale proxy settings. It can be turned off under **Settings › Startup**.

The local mixed port defaults to `10000`, serves both HTTP and SOCKS, and can be changed under **Settings › Proxy**. In Standby, or when takeover runs through the system proxy, programs that do not read the system proxy can use `127.0.0.1:10000` directly. The port does not listen while transparent proxy is running, and programs need no setup at all.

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

To learn more about modes, the system proxy and transparent proxy, see [Proxy modes and recovery](./network.md).

To learn more about traffic, connection and rule-hit records, see [Backups, logs and statistics](./data.md).

---

[Installation, updates and removal](./installer.md) · [User guide](./README.md) · [Dashboard tiles](./tiles.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/subscriptions.md) · [繁體中文](../zh-Hant/subscriptions.md) · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
