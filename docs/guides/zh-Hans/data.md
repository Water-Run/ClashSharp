[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 备份、日志与统计

## 备份与还原

**设置 › 数据** 提供三种导出范围：

| 范围 | 内容 | 可否导入 |
| :--- | :--- | :--- |
| **仅 Clash# 设置** | 应用设置、显示偏好、代理行为与磁贴布局。 | 可以 |
| **Clash# 设置和代理配置** | 在上一项之外，加上订阅目录、配置文件与 provider 文件。 | 可以 |
| **系统日志 SQLite** | 日志数据库，需用 `sqlite3` 等工具查看。 | 不可以 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/backup.night.webp"><img src="../../assets/guide/zh-Hans/backup.day.webp" width="100%" alt="导出数据前选择备份范围"></picture>
</p>

备份可能包含订阅地址和凭据，请妥善保管。程序会在确认导入前检查文件结构。若启动时无法核实运行配置，请先备份现有数据，再选择“保留现有数据并重新开始”。原目录会被移到一旁，新目录使用默认设置。

导入前请先导出当前状态。仅导入设置会保留现有订阅和配置。导入含代理配置的备份会整体替换订阅、配置和历史，备份之后新增的内容不会合并。备份不包含触发器、统计数据，以及 MCP 服务器的开关、授权与令牌。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/statistics.night.webp"><img src="../../assets/screenshots/zh-Hans/statistics.png" width="49%" alt="统计数据"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-data.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-data.png" width="49%" alt="数据设置"></picture>
</p>

## 统计从何而来

后台连接采样默认开启，每 30 秒读取一次内核的活动连接并写入本机数据库。间隔可在 **设置 › 代理** 中设为 3 到 300 秒。

采样意味着连接与规则记录是近似的。开始与结束都落在两次采样之间的连接不会留下记录，规则命中次数统计的是采样到的次数，而非实际匹配的次数。缩短间隔可使记录更细，代价是数据库增长更快。关闭采样后，不再写入新的连接、流量与规则记录。

| 数据 | 保留时间 |
| :--- | :--- |
| 逐条的连接记录 | 90 天，之后自动删除 |
| 总流量、每日流量，以及按配置、节点与规则的汇总 | 直到你手动清理 |

所有记录只保存在本机。

## 清理本地记录

在系统日志页中清理，执行前会给出预计清理的数量：

| 方式 | 作用 |
| :--- | :--- |
| **按日期清理** | 删除早于指定天数的日志、连接、流量快照、节点健康与规则命中记录。可设为 1 到 3650 天。 |
| **按大小清理** | 从最旧的记录开始删除并压缩数据库，尽量降到目标大小以下。 |
| **按条数清理** | 只限制日志条数，统计不受影响。 |
| **全部清理** | 删除上述全部记录。 |

## 还原设置与清除数据

**还原所有设置** 只把设置恢复为默认值，配置、订阅、触发器、日志与统计都会保留。

**清除所有数据** 会删除上述全部内容并重新启动应用，无法撤销。先导出需要保留的部分。

了解更多有关配置历史版本的内容，参阅 [订阅、配置与节点](./subscriptions.md)。

了解更多有关卸载前需要保留哪些内容的说明，参阅 [安装、更新与卸载](./installer.md)。

---

[中国大陆特色功能](./regions.md) · [使用指南](./README.md) · [常见问题](./faq.md)

<div align="center" dir="ltr">

[English](../en/data.md) · **简体中文** · [繁體中文](../zh-Hant/data.md) · [한국어](../ko/data.md) · [Русский](../ru/data.md) · [فارسی](../fa/data.md)

</div>
