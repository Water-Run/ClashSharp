[Clash#](../../../README.md) · [User guide](./README.md)

# Dashboard tiles

Master Control presents live information in a grid of tiles. The default layout shows 12 of the 74 available tiles. They cover core status, transfer rates, traffic totals, the current node, latency, active connections, subscription usage and expiry.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/wall.night.webp"><img src="../../assets/guide/en/wall.day.webp" width="100%" alt="The 12 tiles in the default layout"></picture>
</p>

Each speed graph shows the last 60 samples. Put the graphs next to session traffic to compare the current rate with the amount transferred since launch. Subscription usage comes from the provider’s quota report.

Open a **reading** for details. Use an **action** tile to check connectivity, look up your public IP address or open settings. A **switch** changes the feature directly.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/types.night.webp"><img src="../../assets/guide/en/types.day.webp" width="100%" alt="Information, action and switch tiles side by side"></picture>
</p>

## Move a tile

Drag the node tile past latency and active connections. The other tiles make room as you move. Release the mouse button to place the tile, or press <kbd>Esc</kbd> before releasing to cancel.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/drag.night.webp"><img src="../../assets/guide/en/drag.day.webp" width="100%" alt="Dragging the node past two tiles as they move aside"></picture>
</p>

## Add a tile

Open **Edit tiles**, search for `DNS`, select **DNS mode** and click **Save** at the bottom. Scroll down on the dashboard to see the thirteenth tile in the last row.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/add.night.webp"><img src="../../assets/guide/en/add.day.webp" width="100%" alt="Select DNS mode in the tile editor and save it to the dashboard."></picture>
</p>

## Inspect a value or run a check

Open the subscription usage tile to see the amount used, total allowance and remaining quota. You can go straight to Links from the details. The rate and session traffic tiles lead to Statistics, active connections to Connections, and DNS mode to Profiles.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/detail.night.webp"><img src="../../assets/guide/en/detail.day.webp" width="100%" alt="Opening Links from subscription usage details"></picture>
</p>

Click **Connection test** to check each site over the current network path. The targets here are Microsoft, GitHub and Baidu. All three returned HTTP 200, so the tile shows **3/3 reachable**. Click an individual result to retry it.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/action.night.webp"><img src="../../assets/guide/en/action.day.webp" width="100%" alt="All three sites return HTTP 200 in the connection test"></picture>
</p>

## Switch a feature on or off

The system proxy tile reports the current Windows setting. The transparent proxy tile also acts as a switch. After a change, check the line below the main value to see what is actually running.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/toggle.night.webp"><img src="../../assets/guide/en/toggle.day.webp" width="100%" alt="Switching the transparent proxy and checking the running state"></picture>
</p>

Here the system proxy reading shares a grid with eight switches. Watch the text and background change as connection sampling and URL masking are toggled independently. The blue comes from the Windows accent color.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/checks.night.webp"><img src="../../assets/guide/en/checks.day.webp" width="100%" alt="Toggling connection sampling and URL masking"></picture>
</p>

## Unpin a tile

Right-click latency and choose **Unpin from dashboard**. The next tiles fill the gap. Unpinning only changes the layout. You can select the tile again in the editor. With touch or a pen, swipe to scroll and press and hold for the menu.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/unpin.night.webp"><img src="../../assets/guide/en/unpin.day.webp" width="100%" alt="Unpinning the latency tile from its context menu"></picture>
</p>

## Edit tiles and layouts

Open **Edit tiles** and start with a preset. Choose Default, Extended, Minimal, Technical, General or All tiles. Tick the items you want, or use **Show all tiles** and **Hide all tiles** to change the whole list. **Restore recommended layout** selects the original 12 tiles.

Choose **Technical** and save. The dashboard now has 21 tiles. Scroll to see the rest of the layout.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/preset.night.webp"><img src="../../assets/guide/en/preset.day.webp" width="100%" alt="Applying the 21-tile Technical preset"></picture>
</p>

The six built-in templates compare as follows:

| Template | Tiles | Focus |
| :--- | :--- | :--- |
| **Default** | 12 | Live traffic, current node, subscription and takeover state. |
| **Extended** | 24 | Adds total traffic, public IP, core status, and node and rule counts to the default. |
| **Minimal** | 6 | Node, latency, profile, upload and download rates, and subscription usage. |
| **Technical** | 21 | Core, service, proxy address and six DNS tiles. Suited to troubleshooting. |
| **General** | 12 | Connection state, total traffic, subscription and app updates. |
| **All tiles** | 74 | Everything. |

You can save up to 16 templates, with names of 1 to 40 characters.

To add one tile to the default layout, search for `DNS` and select DNS mode. The count changes from 12 to 13. Use **Save as template** to name this selection, here `Work`. To apply the selection to the dashboard, click **Save** at the bottom of the editor.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/filter.night.webp"><img src="../../assets/guide/en/filter.day.webp" width="100%" alt="Finding DNS mode and naming the selection"></picture>
</p>

You can delete a saved template or restore the built-in presets. Exported settings include both the current layout and your templates.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/tiles-editor.night.webp"><img src="../../assets/screenshots/en/tiles-editor.png" width="49%" alt="The tile editor"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/tiles-technical.night.webp"><img src="../../assets/screenshots/en/tiles-technical.png" width="49%" alt="The Technical layout"></picture>
</p>

<details>
<summary>See all 74 tiles</summary>

This view joins consecutive sections of the layout. Rates, memory use and traffic totals reflect the instant each section was captured.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/grid.night.webp"><img src="../../assets/guide/en/grid.day.webp" width="100%" alt="All tiles, including rates, connections, subscription, DNS, notifications and system settings"></picture>
</p>

</details>

To learn more about traffic, connections and how statistics are counted, see [Backups, logs and statistics](./data.md).

To learn more about modes and transparent proxy, see [Proxy modes and recovery](./network.md).

---

[Subscriptions, profiles and nodes](./subscriptions.md) · [User guide](./README.md) · [Notifications and the system tray](./desktop.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/tiles.md) · [繁體中文](../zh-Hant/tiles.md) · [한국어](../ko/tiles.md) · [Русский](../ru/tiles.md) · [فارسی](../fa/tiles.md)

</div>
