<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Windows 原生Mihomo代理客户端**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](./docs/guides/zh-Hans/installer.md)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · **简体中文** · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[安装](./docs/guides/zh-Hans/installer.md) · [快速上手](./docs/guides/zh-Hans/subscriptions.md) · [使用指南](./docs/guides/zh-Hans/README.md) · [常见问题](./docs/guides/zh-Hans/faq.md) · [从源码构建](./docs/guides/zh-Hans/build.md)

<a href="./docs/guides/zh-Hans/README.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/home.night.webp"><img src="./docs/assets/guide/zh-Hans/home.day.webp" width="100%" alt="Windows 11 桌面上居中的 Clash# 主控与实时磁贴"></picture></a>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 目前处于发布前验证阶段，尚未正式发布。CI 产物用于测试。安装包的来源和校验方式见[安装](./docs/guides/zh-Hans/installer.md)。

Clash# 使用 [Mihomo](https://github.com/MetaCubeX/mihomo) 处理代理流量。应用以 C#、.NET 10 和 WinUI 3 构建，通过 MSIX 分发，随附的安装器负责安装、修复、升级和卸载。

演示使用本地订阅与示例节点。点击画面可进入相应指南。

## [主控磁贴](./docs/guides/zh-Hans/tiles.md)

拖动“节点”，相邻磁贴会依次让位。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/drag.night.webp"><img src="./docs/assets/guide/zh-Hans/drag.day.webp" width="100%" alt="将节点拖到活动连接之后，邻近磁贴依次让位"></picture></a>
</p>

在“编辑磁贴”中勾选 DNS 模式，保存后它就出现在主控。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/add.night.webp"><img src="./docs/assets/guide/zh-Hans/add.day.webp" width="100%" alt="在“编辑磁贴”中勾选 DNS 模式，保存后它就出现在主控。"></picture></a>
</p>

单击“连接测试”，查看三个站点的响应。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/action.night.webp"><img src="./docs/assets/guide/zh-Hans/action.day.webp" width="100%" alt="连接测试中三个站点均返回 HTTP 200"></picture></a>
</p>

单击“透明代理”，直接切换并查看运行状态。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/toggle.night.webp"><img src="./docs/assets/guide/zh-Hans/toggle.day.webp" width="100%" alt="切换透明代理并核对运行状态"></picture></a>
</p>

**[查看全部 74 块磁贴、操作方式与布局模板](./docs/guides/zh-Hans/tiles.md)**

## [订阅、配置与节点](./docs/guides/zh-Hans/subscriptions.md)

订阅导入后，选用其中的配置，再为代理组选择节点。

<p align="center">
<a href="./docs/guides/zh-Hans/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/select.night.webp"><img src="./docs/assets/guide/zh-Hans/select.day.webp" width="100%" alt="启用 Atlas 配置并切换到 Singapore 01"></picture></a>
</p>

**[从添加订阅到选择节点](./docs/guides/zh-Hans/subscriptions.md)**

## [通知与系统托盘](./docs/guides/zh-Hans/desktop.md)

关闭主窗口后，可以在任务栏右下角查看状态、切换模式或返回主控。

<p align="center">
<a href="./docs/guides/zh-Hans/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/states.night.png"><img src="./docs/assets/guide/zh-Hans/states.day.png" width="100%" alt="灰色未接管、绿色系统代理和紫色透明代理"></picture></a>
</p>

<p align="center">
<a href="./docs/guides/zh-Hans/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/popups.night.webp"><img src="./docs/assets/guide/zh-Hans/popups.day.webp" width="100%" alt="从任务栏时钟旁的 Clash# 图标打开状态、模式和页面子菜单"></picture></a>
</p>

**[查看托盘菜单、图标颜色与通知级别](./docs/guides/zh-Hans/desktop.md)**

## [安装](./docs/guides/zh-Hans/installer.md)

在 Windows 11 x64 上运行解压目录中的 `Setup.exe`，完成安装后即可启动 Clash#。

<p align="center">
<a href="./docs/guides/zh-Hans/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/install.night.webp"><img src="./docs/assets/guide/zh-Hans/install.day.webp" width="100%" alt="从运行安装器到启动 Clash#"></picture></a>
</p>

**[查看安装、证书、更新、修复和卸载步骤](./docs/guides/zh-Hans/installer.md)**

## [更多功能](./docs/guides/zh-Hans/README.md)

| | |
| :--- | :--- |
| **[接管模式与网络恢复](./docs/guides/zh-Hans/network.md)** | 系统代理与 TUN、冲突检查、异常恢复，以及 WSL、终端和 Microsoft Store 的网络诊断。 |
| **[外观与语言](./docs/guides/zh-Hans/appearance.md)** | 跟随 Windows 的深浅色和主题色，支持八种界面语言。 |
| **[经你许可的 Agent（MCP）](./docs/guides/zh-Hans/agent.md)** | 按权限向本机 Agent 提供运行状态、诊断和控制。 |
| **[触发器](./docs/guides/zh-Hans/triggers.md)** | 按流量、时间或连接数等条件自动执行操作。 |
| **[中国大陆特色功能](./docs/guides/zh-Hans/regions.md)** | 设置地区名称、旗帜与文本显示规则。 |
| **[备份、日志与统计](./docs/guides/zh-Hans/data.md)** | 导入导出设置和订阅，查看流量、连接与规则命中记录。 |

[常见问题](./docs/guides/zh-Hans/faq.md) · [从源码构建](./docs/guides/zh-Hans/build.md) · [使用指南](./docs/guides/zh-Hans/README.md)

## 许可

代理内核为 MetaCubeX 的 [mihomo](https://github.com/MetaCubeX/mihomo)，以 GPL-3.0 发布。GeoIP 与 GeoSite 数据来自 [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat)。

Clash# 以 [AGPL-3.0](./LICENSE) 许可发布。
