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
<summary><b>Backup and updates</b></summary>
<br />

**Settings › Data** exports Clash# settings to a single file, optionally including proxy configuration and subscriptions, for later import. Logs can be exported separately as an SQLite database; importing logs is not supported.

**About** shows the app version, build and core version. It checks GitHub Releases for stable versions. To update, download and run the new installer.
</details>

[Proxy modes and recovery](./network.md) · [Mainland China features](./regions.md) · [Backups, logs and statistics](./data.md) · [Installation, updates and removal](./installer.md)

---

[Backups, logs and statistics](./data.md) · [User guide](./README.md) · [Building from source](./build.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/faq.md) · [繁體中文](../zh-Hant/faq.md) · [한국어](../ko/faq.md) · [Русский](../ru/faq.md) · [فارسی](../fa/faq.md)

</div>
