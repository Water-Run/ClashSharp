[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 主控磁贴

主控沿用 Windows 磁贴的布局。默认显示 12 块磁贴，共有 74 块可选，涵盖内核状态、实时速率、累计流量、当前节点、延迟、活动连接、订阅余量和到期时间等信息。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/wall.night.webp"><img src="../../assets/guide/zh-Hans/wall.day.webp" width="100%" alt="缺省布局中的 12 块磁贴"></picture>
</p>

速率磁贴上的折线记录最近 60 次采样。把它和本次运行流量放在一起，可以同时看到此刻的速度和从启动到现在的用量。订阅用量则按服务端返回的额度计算。

**读数**可以展开看详情。**操作**磁贴用于测试连接、查询公网 IP 或打开设置。**开关**直接改变一项功能的状态。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/types.night.webp"><img src="../../assets/guide/zh-Hans/types.day.webp" width="100%" alt="信息、操作和开关磁贴的对照"></picture>
</p>

## 拖动一块磁贴

按住“节点”向右拖，经过“延迟”和“活动连接”时，另外两块磁贴会依次让位。松开鼠标确定位置。在松手前按 <kbd>Esc</kbd>，可以取消这次移动。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/drag.night.webp"><img src="../../assets/guide/zh-Hans/drag.day.webp" width="100%" alt="将节点拖到活动连接之后，邻近磁贴依次让位"></picture>
</p>

## 添加一块磁贴

打开 **编辑磁贴**，搜索 `DNS`，勾选 **DNS 模式**，点击底部的 **保存**。回到主控后向下滚动，新增的第 13 块磁贴位于最后一行。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/add.night.webp"><img src="../../assets/guide/zh-Hans/add.day.webp" width="100%" alt="在“编辑磁贴”中勾选 DNS 模式，保存后它就出现在主控。"></picture>
</p>

## 从读数进入详情

单击“订阅用量”，可以查看已用流量、总额和余量，再从详情进入“链接”。各磁贴通往对应的页面，例如，速率和本次运行流量通往“统计数据”，活动连接通往“连接”，DNS 模式通往“配置”。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/detail.night.webp"><img src="../../assets/guide/zh-Hans/detail.day.webp" width="100%" alt="从订阅用量详情打开链接页"></picture>
</p>

单击 **连接测试**，Clash# 会沿当前网络路径逐站检查。这里在设置中选用了 Microsoft、GitHub 和百度。三个站点均返回 HTTP 200，磁贴显示 **3/3 可访问**。单击某一条结果可以单独重试。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/action.night.webp"><img src="../../assets/guide/zh-Hans/action.day.webp" width="100%" alt="连接测试中三个站点均返回 HTTP 200"></picture>
</p>

## 在主控切换功能

“系统代理”显示 Windows 当前的代理状态。“透明代理”可以直接开关。切换时留意主值下方的“当前运行”，可以核对所选设置是否已生效。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/toggle.night.webp"><img src="../../assets/guide/zh-Hans/toggle.day.webp" width="100%" alt="切换透明代理并核对运行状态"></picture>
</p>

下面把系统代理读数和八个开关排成三行。依次切换“连接采样”和“URL 文本遮罩”，磁贴的文字和底色随状态一起变化。图中的蓝色来自 Windows 主题色。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/checks.night.webp"><img src="../../assets/guide/zh-Hans/checks.day.webp" width="100%" alt="连接采样与 URL 文本遮罩的开关变化"></picture>
</p>

## 取消固定

右键单击“延迟”，选择 **从主控取消固定**。后面的磁贴会自动补位。取消固定只影响布局，可以在“编辑磁贴”中重新勾选。触摸或用笔操作时，滑动滚动页面，长按打开菜单。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/unpin.night.webp"><img src="../../assets/guide/zh-Hans/unpin.day.webp" width="100%" alt="从右键菜单取消固定延迟磁贴"></picture>
</p>

## 编辑磁贴与布局

打开 **编辑磁贴**，在“布局模板”中选择缺省、较多、极简、技术向、广泛大众或全部磁贴，再勾选要显示的项目。“全部显示”和“全部隐藏”可以批量选择。“恢复推荐布局”会重新选中缺省的 12 块磁贴。

选择 **技术向** 后保存，主控会展开为 21 块磁贴。滚动页面可以继续查看下方的项目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/preset.night.webp"><img src="../../assets/guide/zh-Hans/preset.day.webp" width="100%" alt="切换到含 21 块磁贴的技术向模板"></picture>
</p>

六种内置模板的取舍如下：

| 模板 | 磁贴 | 侧重 |
| :--- | :--- | :--- |
| **缺省** | 12 | 实时流量、当前节点、订阅与接管状态。 |
| **较多** | 24 | 在缺省之上增加累计流量、公网 IP、内核状态、节点与规则数量。 |
| **极简** | 6 | 节点、延迟、配置、上下行速率与订阅用量。 |
| **技术向** | 21 | 内核、服务、代理地址与六块 DNS 磁贴。适合排查问题。 |
| **广泛大众** | 12 | 连接状态、累计流量、订阅与应用更新。 |
| **全部磁贴** | 74 | 全部显示。 |

模板最多保存 16 个，名称为 1 到 40 个字符。

也可以只加一项。回到缺省布局，搜索 `DNS`，勾选“DNS 模式”，计数随即从 12 变成 13。“保存为模板”可以给这组选择取名，例如 `Work`。要把当前选择用到主控，再点编辑器底部的“保存”。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/filter.night.webp"><img src="../../assets/guide/zh-Hans/filter.day.webp" width="100%" alt="搜索 DNS 模式并为所选布局命名"></picture>
</p>

自定义模板可以单独删除。“恢复默认模板”可找回内置模板。导出设置时，当前布局和模板都会保留。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/tiles-editor.night.webp"><img src="../../assets/screenshots/zh-Hans/tiles-editor.png" width="49%" alt="磁贴编辑器"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/tiles-technical.night.webp"><img src="../../assets/screenshots/zh-Hans/tiles-technical.png" width="49%" alt="技术向布局"></picture>
</p>

<details>
<summary>展开查看全部 74 块磁贴</summary>

这是分段滚动后拼接的完整布局。速率、内存和累计流量取自各自截图的时刻。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/grid.night.webp"><img src="../../assets/guide/zh-Hans/grid.day.webp" width="100%" alt="全部磁贴布局，从速率、连接与订阅到 DNS、通知和系统设置"></picture>
</p>

</details>

了解更多有关流量、连接与统计口径的内容，参阅 [备份、日志与统计](./data.md)。

了解更多有关模式与透明代理的内容，参阅 [接管模式与网络恢复](./network.md)。

---

[订阅、配置与节点](./subscriptions.md) · [使用指南](./README.md) · [通知与系统托盘](./desktop.md)

<div align="center" dir="ltr">

[English](../en/tiles.md) · **简体中文** · [繁體中文](../zh-Hant/tiles.md) · [한국어](../ko/tiles.md) · [Русский](../ru/tiles.md) · [فارسی](../fa/tiles.md)

</div>
