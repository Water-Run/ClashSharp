[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 触发器

触发器在全部条件满足后，按顺序执行一组动作。条件包括进入程序、启动代理、某级别的通知、单位时间内流量、本次运行流量、速率、活动连接数、运行时间与系统时间。动作包括切换模式、关闭连接、开关透明代理、连接采样或登录时启动、发送通知与退出程序。每个触发器会显示最近一次触发的时间。

例如，希望在本次运行的用量达到指定值时收到提醒，可以先选择“本次运行流量”条件，设定阈值，再添加发送通知的动作。这样设置只会提醒，不会改变代理模式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/trigger.night.webp"><img src="../../assets/guide/zh-Hans/trigger.day.webp" width="100%" alt="在触发器编辑器中选择条件"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/triggers.night.webp"><img src="../../assets/screenshots/zh-Hans/triggers.png" width="100%" alt="触发器"></picture>
</p>

## 条件的判定

同一触发器内的多个条件须同时满足。除进入程序、启动代理与通知在发生时立即判定外，其余条件约每 30 秒检查一次。只持续几秒的速率峰值可能落在两次检查之间。

| 条件 | 何时触发 | 何时可再次触发 |
| :--- | :--- | :--- |
| **进入程序时**、**启动代理时**、**出现某级别通知** | 事件发生时 | 下一次发生时 |
| **上传速率**、**下载速率**、**活动连接数**、**单位时间内流量** | 达到阈值时 | 回落到阈值以下，再次达到时 |
| **本次运行流量**、**运行时间** | 达到阈值时 | 重新启动 Clash# 后 |
| **消耗总流量** | 累计达到阈值时 | 修改该触发器后 |
| **系统时间** | 到达指定时间后 | 次日 |

速率持续高于阈值时只触发一次，不会每 30 秒重复提醒。系统时间按“当天已过指定时间”判断：设为 09:00 而 10:00 才打开 Clash#，仍会触发。

> [!NOTE]
> 事件只在发生的那一刻成立。把“进入程序时”与“启动代理时”放进同一个触发器，两者不会同时成立，它也就永远不会执行。应拆成两个触发器。

## 动作的执行

动作严格按列表顺序执行。**退出程序** 只能放在最后，它之后的动作不会有机会运行。多个触发器同时满足时，自上而下依次处理，动作冲突时以上方为准。

切换模式与开关透明代理会影响整台计算机的联网。先只加一个“发送通知”，确认触发时机符合预期，再换成实际动作，可以少走弯路。

## 几种组合

| 目的 | 条件 | 动作 |
| :--- | :--- | :--- |
| 夜间停止代理 | 系统时间 23:30 | 切换代理模式，选择未启用 |
| 避免流量超支 | 单位时间内流量达到阈值 | 发送通知，切换代理模式，选择待命 |
| 启动后清理旧连接 | 启动代理时 | 断开连接 |

触发器没有按预期执行时，先打开 **触发器日志**，其中记录了触发时间与每个动作的结果。随后检查 **设置 › 触发器** 中的总开关。

了解更多有关通知级别的内容，参阅 [通知与系统托盘](./desktop.md)。

了解更多有关流量统计来源的内容，参阅 [备份、日志与统计](./data.md)。

---

[经你许可的 Agent（MCP）](./agent.md) · [使用指南](./README.md) · [中国大陆特色功能](./regions.md)

<div align="center" dir="ltr">

[English](../en/triggers.md) · **简体中文** · [繁體中文](../zh-Hant/triggers.md) · [한국어](../ko/triggers.md) · [Русский](../ru/triggers.md) · [فارسی](../fa/triggers.md)

</div>
