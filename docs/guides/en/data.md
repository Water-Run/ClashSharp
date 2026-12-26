[Clash#](../../../README.md) · [User guide](./README.md)

# Backups, logs and statistics

## Backup and restore

**Settings › Data** offers three export ranges:

| Range | Content | Can be imported |
| :--- | :--- | :--- |
| **Clash# settings only** | App settings, display preferences, proxy behavior and tile layout. | Yes |
| **Clash# settings and proxy configuration** | The above, plus the subscription list, profiles and provider files. | Yes |
| **System log SQLite** | The log database, to be viewed with a tool such as `sqlite3`. | No |

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/backup.night.webp"><img src="../../assets/guide/en/backup.day.webp" width="100%" alt="Choosing what to include in a backup"></picture>
</p>

Keep backups private. They may contain subscription URLs and credentials. Clash# checks the file structure before asking you to confirm the import. If startup cannot verify the runtime configuration, back up your data before choosing to start over. Clash# sets the original folder aside and creates a new one with the defaults.

Export the current state first. A settings-only import keeps your subscriptions and profiles. A backup that includes proxy configuration replaces the full set of subscriptions, profiles and history. Entries added after the backup will be absent. Backups exclude triggers, statistics and the MCP server's switch, permissions and token.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/statistics.night.webp"><img src="../../assets/screenshots/en/statistics.png" width="49%" alt="Statistics"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-data.night.webp"><img src="../../assets/screenshots/en/settings-data.png" width="49%" alt="Data settings"></picture>
</p>

## Where statistics come from

Background connection sampling is on by default. Every 30 seconds it reads the active connections from the core and writes them to a local database. The interval can be set to 3 to 300 seconds under **Settings › Proxy**.

Sampling means that connection and rule records are approximate. A connection that starts and ends between two samples leaves no record, and a rule's hit count is the number of times it was sampled, not the number of times it matched. A shorter interval gives finer records at the cost of a faster-growing database. With sampling off, no new connection, traffic or rule records are written.

| Data | Kept for |
| :--- | :--- |
| Individual connection records | 90 days, then deleted automatically |
| Total and daily traffic, and totals by profile, node and rule | Until you clear them |

All records stay on this computer.

## Cleaning up local records

Clean up on the system log page. The expected number of items is shown before anything is deleted:

| Method | Effect |
| :--- | :--- |
| **Clean by date** | Deletes logs, connections, traffic snapshots, node health and rule hits older than the given number of days, from 1 to 3650. |
| **Clean by size** | Deletes from the oldest records and compacts the database, aiming to get below the target size. |
| **Clean by count** | Limits only the number of log entries. Statistics are unaffected. |
| **Clean all** | Deletes all of the records above. |

## Resetting settings and clearing data

**Restore all settings** only returns settings to their defaults. Profiles, subscriptions, triggers, logs and statistics are kept.

**Clear all data** deletes all of these as well and restarts the app. This cannot be undone, so export what you want to keep first.

To learn more about profile version history, see [Subscriptions, profiles and nodes](./subscriptions.md).

To learn more about what to keep before uninstalling, see [Installation, updates and removal](./installer.md).

---

[Mainland China features](./regions.md) · [User guide](./README.md) · [FAQ](./faq.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/data.md) · [繁體中文](../zh-Hant/data.md) · [한국어](../ko/data.md) · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
