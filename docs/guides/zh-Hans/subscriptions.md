[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 订阅、配置与节点

订阅决定能下载哪些配置。当前配置决定可用的代理组和规则。手动选择的节点只影响使用该组的流量。

## 快速上手

1. 在 **代理 › 链接** 添加订阅。下载和校验期间，两个“添加”入口都会暂时停用。下载失败可选择“重试导入”，无需重复添加链接。
2. 在 **代理 › 配置** 选择导入的配置，点击“设为当前”。
3. 在 **主控** 中选择 **按规则接管**。
4. 在 **代理 › 节点** 中选择节点，可先进行延迟测试。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/links.night.webp"><img src="../../assets/screenshots/zh-Hans/links.png" width="49%" alt="订阅链接"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/profiles.night.webp"><img src="../../assets/screenshots/zh-Hans/profiles.png" width="49%" alt="配置"></picture>
</p>

## 从配置到节点

把 `Atlas` 设为当前配置，再进入“节点”，在可手动选择的组内切换到 `Singapore 01`。如果切换后某条连接仍未走预期的节点，可以到“规则”核对匹配顺序。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/select.night.webp"><img src="../../assets/guide/zh-Hans/select.day.webp" width="100%" alt="启用 Atlas 配置并切换到 Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/nodes.night.webp"><img src="../../assets/screenshots/zh-Hans/nodes.png" width="49%" alt="节点"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/rules.night.webp"><img src="../../assets/screenshots/zh-Hans/rules.png" width="49%" alt="规则"></picture>
</p>

## 链接下载失败时

演示订阅 `Atlas` 第一次请求收到 HTTP 503。等本地服务器恢复后，直接在原条目上点 **重试导入**。下载并校验成功后，在“配置”中就能找到它。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/import.night.webp"><img src="../../assets/guide/zh-Hans/import.day.webp" width="100%" alt="本地订阅首次返回 503，重试导入成功"></picture>
</p>

从其他客户端迁移时，先保留原配置和订阅。确认新配置可用后，再退出原客户端并重新检查端口、系统代理和 TUN 状态。两套客户端同时接管网络可能引起冲突。

Clash# 每次启动时显示启动提示，汇总订阅、透明代理服务、启动还原与代理残留的检查结果。该提示可在 **设置 › 启动时** 中关闭。

本地混合端口默认为 `10000`，HTTP 与 SOCKS 共用。不读取系统代理的程序可直接使用 `127.0.0.1:10000`。端口可在 **设置 › 代理** 中修改。

关闭主窗口时，Clash# 默认最小化到托盘并继续运行。退出应使用托盘菜单中的“安全退出”；退出时默认停止内核并还原系统代理。

启用托盘色彩指示后，可以用菜单里的“状态”核对图标。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/tray-menu.night.webp"><img src="../../assets/screenshots/zh-Hans/tray-menu.png" width="760" alt="托盘菜单"></picture>
</p>

## 页面

| 页面 | 用途 |
| :--- | :--- |
| **主控** | 切换模式；以磁贴显示内核状态、速率、流量、延迟、订阅用量、公网 IP 等信息。 |
| **代理** | 节点、配置（含历史版本）、订阅链接与规则。 |
| **触发器** | 自动化任务，自上而下依次评估。 |
| **连接** | 活动连接及其所属进程、命中规则与代理路径。 |
| **统计数据** | 按配置、节点与时间汇总的长期统计；系统日志亦由此进入。 |
| **设置** | 语言与外观、启动、代理、Windows 集成、MCP 服务器与权限、通知、托盘、中国大陆特色功能与数据备份。 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/connections.night.webp"><img src="../../assets/screenshots/zh-Hans/connections.png" width="49%" alt="连接"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/about.night.webp"><img src="../../assets/screenshots/zh-Hans/about.png" width="49%" alt="应用信息与版本"></picture>
</p>

---

[安装、更新与卸载](./installer.md) · [使用指南](./README.md) · [主控磁贴](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · **简体中文** · [繁體中文](../zh-Hant/subscriptions.md) · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
