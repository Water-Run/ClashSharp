[Clash#](../../../README.md) · [User guide](./README.md)

# Backups, logs and statistics

**Settings › Data** exports Clash# settings to a single file, optionally including proxy configuration and subscriptions, and imports it again. Logs are exported separately as an SQLite database. Traffic, connection, node-health and rule-hit statistics are kept locally, by profile, node and time, with a clean-up preview before anything is deleted. Raw per-connection records are kept for 90 days and then removed automatically; total and daily traffic and the per-profile, per-node and per-rule statistics stay until you clear them.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/backup.night.webp"><img src="../../assets/guide/en/backup.day.webp" width="100%" alt="Choosing what to include in a backup"></picture>
</p>

Keep backups private. They may contain subscription URLs and credentials. Clash# checks the file structure before asking you to confirm the import. If startup cannot verify the runtime configuration, back up your data before choosing to start over. Clash# sets the original folder aside and creates a new one with the defaults.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/statistics.night.webp"><img src="../../assets/screenshots/en/statistics.png" width="49%" alt="Statistics"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-data.night.webp"><img src="../../assets/screenshots/en/settings-data.png" width="49%" alt="Data settings"></picture>
</p>

---

[Mainland China features](./regions.md) · [User guide](./README.md) · [FAQ](./faq.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/data.md) · [繁體中文](../zh-Hant/data.md) · [한국어](../ko/data.md) · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
