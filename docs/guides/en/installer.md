[Clash#](../../../README.md) · [User guide](./README.md)

# Installation, updates and removal

**Requirements:** Windows 11 x64, or Windows Server 2025 with Desktop Experience.

When a version is published, its ZIP archive, `SHA256SUMS.txt` and release notes appear together on [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases).

## Verify the package before running it

1. Download `ClashSharp-1.0.0-win-x64.zip` and `SHA256SUMS.txt` from the same release. [Verify the archive and signature](../../../SECURITY.md#verifying-a-download).
2. Extract the entire ZIP to a local folder. Keep `Setup.exe`, `payload` and the other files together. Open `Setup.exe` from the account that will use Clash#. The .NET runtime is included.
3. Choose the installation options and confirm the administrator prompt. On a machine without a Clash# certificate, Setup adds the package certificate to Windows Trusted People.

The package uses a long-lived self-signed certificate. Windows may display an unknown publisher or a SmartScreen warning on first run. Stop if the signature is missing, the checksum differs or you cannot verify the publisher. You do not need to add a certificate to Trusted Root Certification Authorities.

## Install and launch Clash#

`Setup.exe` installs Clash# for the current Windows account and requests administrator approval for machine-wide changes. It supports eight languages. Before starting, you can change the language in the upper-right corner.

Run Setup from the extracted folder. Review the options, install, then launch Clash# from the completion screen. The recordings use signed test builds in an isolated environment. Some waiting time has been cut.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/entry.night.webp"><img src="../../assets/guide/en/entry.day.webp" width="49%" alt="Setup options on the Windows desktop"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/finished.night.webp"><img src="../../assets/guide/en/finished.day.webp" width="49%" alt="Launching the app after installation"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/install.night.webp"><img src="../../assets/guide/en/install.day.webp" width="100%" alt="Running Setup and launching Clash#"></picture>
</p>

<details>
<summary>View full windows</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/installer.night.webp"><img src="../../assets/screenshots/en/installer.png" width="100%" alt="First installation"></picture>
</p>

</details>

## A standalone installer manager

Keep the extracted folder. After exiting Clash#, reopen `Setup.exe` to repair or uninstall it. To update, run Setup from the new version’s folder. If an operation is interrupted, reopen the same installer and follow the recovery prompt.

**Update** — Open Setup from the newer package and check the installed and target versions. The rehearsal uses two internal builds, moving from `1.0.0.0` to `1.0.0.1`.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/upgrade.night.webp"><img src="../../assets/guide/en/upgrade.day.webp" width="100%" alt="Rehearsing an upgrade with a newer test package"></picture>
</p>

**Repair** — Exit Clash# and reopen Setup for the installed version. Choose Repair. Once it finishes, you can launch the app again from the same window.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/repair.night.webp"><img src="../../assets/guide/en/repair.day.webp" width="100%" alt="Running a repair with the installed version"></picture>
</p>

**Before uninstalling**, export any data you want to keep under **Settings › Data**, then choose **Safe exit** from the tray menu. By default, Setup removes certificates it added when no longer needed. To keep them, turn off **Remove certificates installed by Clash# on uninstall**. Windows continues to trust the retained certificates. A later installation treats them as pre-existing.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/maintenance.night.webp"><img src="../../assets/screenshots/en/maintenance.png" width="100%" alt="Maintenance and certificate removal options"></picture>
</p>

The recording turns certificate removal off, then on again before uninstalling. Setup removes only certificates it installed that are no longer in use.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/remove.night.webp"><img src="../../assets/guide/en/remove.day.webp" width="100%" alt="Toggling certificate removal, restoring the default and uninstalling"></picture>
</p>

> [!WARNING]
> Uninstallation should go through `Setup.exe`. Removing the app only from Windows *Settings › Apps* leaves machine-level resources such as the Mihomo service in place.

---

[User guide](./README.md) · [Subscriptions, profiles and nodes](./subscriptions.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/installer.md) · [繁體中文](../zh-Hant/installer.md) · [한국어](../ko/installer.md) · [Русский](../ru/installer.md) · [فارسی](../fa/installer.md)

</div>
