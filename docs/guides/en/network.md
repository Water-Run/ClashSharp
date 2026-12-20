[Clash#](../../../README.md) · [User guide](./README.md)

# Proxy modes and recovery

## Modes

Clash# names each mode after its effect on the network:

| Clash# | Common name | Behavior |
| :--- | :--- | :--- |
| **Disabled** | Off | Stops the core and restores the system proxy. |
| **Standby** | Direct | The core runs; traffic goes direct by default. |
| **Rule takeover** | Rule | Traffic is routed by the rules in the profile. |
| **Full takeover** | Global | All traffic goes through the selected proxy. |

Transparent proxy (TUN) is controlled by *Transparent proxy* under **Settings › Proxy** and is on by default. When it is on and the Mihomo service is available, takeover runs through TUN and also covers programs that do not read the system proxy. When the service is not deployed, takeover runs through the Windows system proxy instead.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/mode.night.webp"><img src="../../assets/guide/en/mode.day.webp" width="100%" alt="Switching from Standby to Rule takeover and checking the core and system proxy"></picture>
</p>

> [!CAUTION]
> Transparent proxy takes over routing and DNS for the entire computer. Clash# is designed for one computer with one interactive user and does not isolate traffic between user sessions.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-proxy.night.webp"><img src="../../assets/screenshots/en/settings-proxy.png" width="100%" alt="Proxy settings"></picture>
</p>

## Recovery you do not have to think about

| Situation | What Clash# does |
| :--- | :--- |
| You exit the app | Stops the core and restores the system proxy that Clash# owns (configurable). |
| The app crashes | A recovery process restores the system proxy immediately. |
| Windows shuts down first | The leftover setting is detected and cleared at the next launch, or at sign-in if the startup cleanup is registered. |
| The core stops unexpectedly | You are notified, and the service restarts the core within a budget. |
| A takeover cannot be verified | The failed change is kept and reported rather than claimed as applied; the next action you take resolves it. |

## Startup checks and native repair

Before proxy mode starts, Clash# checks for an external mihomo process, an occupied port, a Windows manual proxy and other TUN or VPN adapters, and offers fixes for what can be handled safely. **Settings › Windows integration** diagnoses WSL, terminals and Microsoft Store apps separately, which do not read the system proxy, and applies or reverts a fix for each one.

Check the subscription, service, proxy recovery at sign-in and leftover settings in the startup report. If only one kind of app has trouble connecting, open Windows integration to check the corresponding repair.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/guide.night.webp"><img src="../../assets/guide/en/guide.day.webp" width="100%" alt="Four checks in the startup report"></picture>
</p>

Terminal repair keeps your existing `NO_PROXY` exclusions. A `*` bypasses the proxy for every address. Reopen the terminal after making changes. The localhost bridge supports WSL 1 and mirrored networking. Clash# leaves the bridge unchanged if it detects NAT or cannot identify the network mode.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/bridge.night.webp"><img src="../../assets/guide/en/bridge.day.webp" width="100%" alt="Network repairs in Windows integration"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-startup.night.webp"><img src="../../assets/screenshots/en/settings-startup.png" width="100%" alt="Startup settings"></picture>
</p>

</details>

[FAQ](./faq.md)

---

[Notifications and the system tray](./desktop.md) · [User guide](./README.md) · [Appearance and languages](./appearance.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/network.md) · [繁體中文](../zh-Hant/network.md) · [한국어](../ko/network.md) · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
