[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 备份、日志与统计

**设置 › 数据** 可将 Clash# 设置导出为单个文件（可选包含代理配置与订阅），并再次导入。日志可单独导出为 SQLite 数据库。流量、连接、节点健康与规则命中统计保存在本机，按配置、节点与时间汇总，清理前提供预览。逐条的原始连接记录保留 90 天后自动删除；总流量、每日流量以及按配置、节点和规则的统计会一直保留，直到你手动清理。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/backup.night.webp"><img src="../../assets/guide/zh-Hans/backup.day.webp" width="100%" alt="导出数据前选择备份范围"></picture>
</p>

备份可能包含订阅地址和凭据，请妥善保管。程序会在确认导入前检查文件结构。若启动时无法核实运行配置，请先备份现有数据，再选择“保留现有数据并重新开始”。原目录会被移到一旁，新目录使用默认设置。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/statistics.night.webp"><img src="../../assets/screenshots/zh-Hans/statistics.png" width="49%" alt="统计数据"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-data.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-data.png" width="49%" alt="数据设置"></picture>
</p>

---

[中国大陆特色功能](./regions.md) · [使用指南](./README.md) · [常见问题](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · **简体中文** · [繁體中文](../zh-Hant/data.md) · [한국어](../ko/data.md) · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
