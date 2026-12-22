[Clash#](../../../README.md) · [User guide](./README.md)

# FAQ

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
<summary><b>Region names or flags differ from my profile</b></summary>
<br />

**Settings › Mainland China features** adjusts the names and flags of some regions in the interface to mainland China conventions. Flag replacement and text completion are on by default if the Windows country or region was mainland China during installation, and off elsewhere. The feature affects only the display. It does not change profiles, logs, search, copied text or exported data, and you can change it in the same place.
</details>

<details>
<summary><b>A program set to 127.0.0.1:10000 cannot connect</b></summary>
<br />

Look at the tray icon first. Purple means that transparent proxy is running and the local mixed port is not listening. Set the program back to a direct connection. Gray means Disabled or Standby, so check on Master Control whether the core is running. If the icon is green and the program still cannot connect, check whether the port under **Settings › Proxy** has been changed.
</details>

<details>
<summary><b>Latency looks fine, but web pages do not open</b></summary>
<br />

A latency test only confirms that the node's server can be reached. It does not visit websites through the proxy. The server can be reachable while the account has expired, the data has run out or the exit is restricted. Check site by site with the connection test on Master Control, then compare with another node.
</details>

<details>
<summary><b>Other devices on the local network cannot use this proxy</b></summary>
<br />

This is a deliberate limit. Clash# always listens on `127.0.0.1`, and `allow-lan` in a profile has no effect. To provide a proxy for several devices, set one up on a router or similar device.
</details>

<details>
<summary><b>Backup and updates</b></summary>
<br />

**Settings › Data** exports Clash# settings to a single file, optionally including proxy configuration and subscriptions, for later import. Logs can be exported separately as an SQLite database; importing logs is not supported.

**About** shows the app version, build and core version. It checks GitHub Releases for stable versions. To update, download and run the new installer.
</details>

To learn more about takeover methods and recovery, see [Proxy modes and recovery](./network.md).

To learn more about subscription updates and failures, see [Subscriptions, profiles and nodes](./subscriptions.md).

To learn more about installing, repairing and uninstalling, see [Installation, updates and removal](./installer.md).

If the problem remains, report it in [GitHub Issues](https://github.com/Water-Run/ClashSharp/issues). Include the support code shown in the app, but not your subscription link or token.

---

[Backups, logs and statistics](./data.md) · [User guide](./README.md) · [Building from source](./build.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/faq.md) · [繁體中文](../zh-Hant/faq.md) · [한국어](../ko/faq.md) · [Русский](../ru/faq.md) · [فارسی](../fa/faq.md)

</div>
