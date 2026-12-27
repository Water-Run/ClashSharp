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
> Clash# 1.0.0 尚未正式发布。首发仅通过 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 提供独立安装器。CI 产物仅供测试。下载与校验方法见[安装指南](./docs/guides/zh-Hans/installer.md)。

Clash# 是 Windows 上的代理客户端，使用 [Mihomo](https://github.com/MetaCubeX/mihomo) 处理代理流量。

## Windows 原生

Clash# 是 Windows 原生的。这不止是技术上使用 C#、.NET 10 与 WinUI 3 开发，页面遵循 Fluent 设计，以 MSIX 打包，还包括大量对应 Windows 特定设计的功能：

- 主控页使用类似 Windows 快捷设置的磁贴，呈现状态与常用操作
- 通知区域的图标与菜单，以及 Windows 系统通知
- 启动时的代理冲突检查；退出、崩溃或关机时还原系统代理，避免重新开机后无法上网
- WSL、终端与 Microsoft Store 的网络诊断和修正
- 以 Windows 服务运行的透明代理（TUN）
- 独立的安装程序，负责安装、更新、修复与卸载

以下画面取自 Windows 11，订阅与节点为演示数据。单击画面可打开对应的指南。

## 界面

### 主题与主题色

窗口使用 Mica 材质，控件与图标来自 WinUI 3 和 Fluent。深浅色默认跟随 Windows，也可在 **设置** 中固定为其中一种。高对比度主题与文本缩放同样有效。

<p align="center">
<a href="./docs/guides/zh-Hans/appearance.md"><picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/theme.still.webp"><img src="./docs/assets/guide/zh-Hans/theme.webp" width="100%" alt="切换明暗主题并恢复跟随系统"></picture></a>
</p>

主题色可沿用系统设置，或由取色器指定。选中标记、开关与磁贴使用同一颜色。

<p align="center">
<a href="./docs/guides/zh-Hans/appearance.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/accent.night.webp"><img src="./docs/assets/guide/zh-Hans/accent.day.webp" width="100%" alt="从系统主题色切换到自定义取色器"></picture></a>
</p>

界面语言共八种，切换后立即生效。波斯语的页面、对话框与托盘菜单为从右到左布局。

了解更多有关主题、语言与单位的内容，参阅 [外观与语言](./docs/guides/zh-Hans/appearance.md)。

### 磁贴

主控的磁贴分为信息、操作与开关三类。默认显示 12 块，共 74 块可选，譬如实时速率、当前节点、订阅用量、系统代理状态与 DNS 模式。

拖动磁贴可调整顺序，相邻磁贴依次让位。松开鼠标前按 <kbd>Esc</kbd> 可取消。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/drag.night.webp"><img src="./docs/assets/guide/zh-Hans/drag.day.webp" width="100%" alt="将节点拖到活动连接之后，邻近磁贴依次让位"></picture></a>
</p>

开关类磁贴单击即可切换。譬如单击“透明代理”，磁贴变为主题色，下方的“当前运行”显示该设置是否已实际生效。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/toggle.night.webp"><img src="./docs/assets/guide/zh-Hans/toggle.day.webp" width="100%" alt="切换透明代理并核对运行状态"></picture></a>
</p>

在“编辑磁贴”中可搜索和勾选磁贴，或选用布局模板。不需要的磁贴也可在主控中右键单击，取消固定。

<p align="center">
<a href="./docs/guides/zh-Hans/tiles.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/add.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/add.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/add.night.webp"><img src="./docs/assets/guide/zh-Hans/add.day.webp" width="100%" alt="在“编辑磁贴”中勾选 DNS 模式，保存后它就出现在主控。"></picture></a>
</p>

了解更多有关磁贴与布局模板的内容，参阅 [主控磁贴](./docs/guides/zh-Hans/tiles.md)。

### 通知区域

关闭主窗口时，Clash# 默认收起到通知区域，内核继续运行。双击图标可恢复窗口。需要停止运行时，使用菜单中的“安全退出”。

<p align="center">
<a href="./docs/guides/zh-Hans/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/return.night.webp"><img src="./docs/assets/guide/zh-Hans/return.day.webp" width="100%" alt="关闭主窗口，再从通知区域双击恢复"></picture></a>
</p>

图标颜色表示当前的接管方式：灰色为未启用或待命，绿色为系统代理，紫色为透明代理。运行状态无法确认时也显示为灰色。

<p align="center">
<a href="./docs/guides/zh-Hans/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/states.night.png"><img src="./docs/assets/guide/zh-Hans/states.day.png" width="100%" alt="灰色未接管、绿色系统代理和紫色透明代理"></picture></a>
</p>

右键菜单可查看状态、切换模式、跳转页面与开关透明代理，由 Windows 绘制。菜单的项目和顺序在 **设置 › 任务栏托盘** 中调整。

<p align="center">
<a href="./docs/guides/zh-Hans/desktop.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/popups.night.webp"><img src="./docs/assets/guide/zh-Hans/popups.day.webp" width="100%" alt="从任务栏时钟旁的 Clash# 图标打开状态、模式和页面子菜单"></picture></a>
</p>

### 通知

通知经由 Windows 发送，遵循系统的通知许可与专注设置，单击后回到 Clash#。

<p align="center">
<a href="./docs/guides/zh-Hans/desktop.md"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/toast.night.webp"><img src="./docs/assets/screenshots/zh-Hans/toast.png" width="498" alt="Clash# 发出的 Windows 通知"></picture></a>
</p>

“启用系统通知”是总开关，级别决定通知的范围：

| 级别 | 通知的内容 |
| :--- | :--- |
| **仅重要** | 内核意外停止、透明代理服务不可用、接管失败、启动检查需要处理，以及当前订阅到期或流量用尽。 |
| **默认** | 另包括模式变化、配置与节点选择、导入或更新失败、触发器消息，以及当前订阅三天内到期或流量已用 90%。 |
| **详细** | 另包括导入、更新、导出与保存设置成功。 |

了解更多有关托盘与通知级别的内容，参阅 [通知与系统托盘](./docs/guides/zh-Hans/desktop.md)。

## 网络接管

### 模式

Clash# 的模式以其对网络的作用命名，与常见名称的对应如下：

| Clash# | 常见名称 | 行为 |
| :--- | :--- | :--- |
| **未启用** | 关闭 | 停止内核，还原系统代理。 |
| **待命** | 直连 | 内核运行，流量默认直连。 |
| **按规则接管** | 规则 | 按配置中的规则分流。 |
| **接管所有** | 全局 | 全部流量经由所选代理。 |

<p align="center">
<a href="./docs/guides/zh-Hans/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/mode.night.webp"><img src="./docs/assets/guide/zh-Hans/mode.day.webp" width="100%" alt="从待命切换到按规则接管，核对内核和系统代理状态"></picture></a>
</p>

接管通过透明代理或 Windows 系统代理完成。透明代理即 TUN 模式，由 Windows 服务运行，默认开启，不读取系统代理的程序同样受其接管。服务未部署时，改用系统代理。

> [!CAUTION]
> 透明代理接管整台计算机的路由与 DNS。Clash# 按一台计算机、一个交互用户设计，不隔离多个用户会话之间的流量。

### 还原系统代理

使用系统代理的客户端若未正常退出，Windows 的代理设置仍会指向一个已无程序监听的本地端口，常见的表现是重新开机后无法上网。Clash# 在接管前记录原有设置，并在以下情形还原：

| 情形 | 处理 |
| :--- | :--- |
| 退出 Clash# | 停止内核，还原系统代理。 |
| Clash# 崩溃或被强制结束 | 独立的恢复进程随即还原。 |
| Windows 关机、重启或注销 | 在会话结束时还原。 |
| 断电等未及还原的情形 | 由“登录时代理恢复”在登录 Windows 时清理，无需启动 Clash#。未注册该项时，在下次启动 Clash# 时清理。 |

还原只涉及仍为 Clash# 所写入的值。其他程序在此期间修改的代理设置会保留。退出与关机时的还原可通过“退出时还原系统代理”关闭。

### 启动检查

启动代理前，Clash# 检查外部 mihomo 进程、端口占用、Windows 手动代理，以及其他 TUN 或 VPN 网卡，并对可安全处理的项目提供修复。TUN 与 VPN 网卡仅作提示，不会被停用。

启动后的提示汇总订阅、透明代理服务、登录时代理恢复与代理残留的状态。

<p align="center">
<a href="./docs/guides/zh-Hans/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/guide.night.webp"><img src="./docs/assets/guide/zh-Hans/guide.day.webp" width="100%" alt="启动检查的四项结果"></picture></a>
</p>

### WSL、终端与 Microsoft Store

这几类程序不会自动采用 Windows 系统代理。**设置 › Windows 集成** 对其分别提供诊断、应用与还原：

<p align="center">
<a href="./docs/guides/zh-Hans/network.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/bridge.night.webp"><img src="./docs/assets/guide/zh-Hans/bridge.day.webp" width="100%" alt="Windows 集成中的网络修正项"></picture></a>
</p>

| 对象 | 修正 | 说明 |
| :--- | :--- | :--- |
| **终端** | 设置当前用户的 `HTTP_PROXY`、`HTTPS_PROXY`、`ALL_PROXY` 与 `NO_PROXY`。 | 保留 `NO_PROXY` 中已有的例外。重新打开终端后生效。 |
| **WSL** | 设置上述变量，并通过 `WSLENV` 传入 WSL。 | 支持 WSL 1，以及使用镜像网络的 WSL 2。检测到 NAT 时不作修改。 |
| **Microsoft Store** | 添加本地回环豁免，使其可访问本机代理。 | 仅限 Microsoft Store，不涉及其他应用。 |

透明代理开启时，终端与 WSL 无需修正。

了解更多有关系统代理、透明代理与恢复过程的内容，参阅 [接管模式与网络恢复](./docs/guides/zh-Hans/network.md)。

### 使用的 Windows 机制

| 机制 | 用途 |
| :--- | :--- |
| **Windows 服务** | 运行透明代理，监督内核，并在限额内自动重启。 |
| **启动任务** | “登录时启动”与“登录时代理恢复”各自注册，互不依赖。 |
| **作业对象** | 内核随所属进程一同结束，不会遗留在后台。 |
| **数据保护（DPAPI）** | 加密保存 MCP 的访问令牌。 |
| **剪贴板选项** | 复制含令牌的 MCP 配置时，不写入剪贴板历史，也不参与云同步。 |
| **MSIX** | 提供应用标识、开始菜单入口与按用户的安装注册。 |

## 安装

系统要求为 Windows 11 x64，或带桌面体验的 Windows Server 2025。无需预装 .NET。

1. 正式发布后，从 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 下载安装包，并[核对摘要与签名](./SECURITY.md#verifying-a-download)。
2. 将 ZIP 完整解压到本地目录，在准备使用 Clash# 的账户下运行 `Setup.exe`。
3. 选择安装选项，并确认管理员授权。

<p align="center">
<a href="./docs/guides/zh-Hans/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/install.night.webp"><img src="./docs/assets/guide/zh-Hans/install.day.webp" width="100%" alt="从运行安装器到启动 Clash#"></picture></a>
</p>

安装包使用自签名证书，首次运行时 Windows 可能提示“未知发布者”或显示 SmartScreen。安装程序会将所需证书放入“受信任的人”，无需手动导入。

再次运行 `Setup.exe` 可修复或卸载，运行新版本的 `Setup.exe` 可更新。现有设置与数据在更新后保留。

<p align="center">
<a href="./docs/guides/zh-Hans/installer.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/upgrade.night.webp"><img src="./docs/assets/guide/zh-Hans/upgrade.day.webp" width="100%" alt="用较新的测试包模拟升级"></picture></a>
</p>

> [!WARNING]
> 卸载应通过 `Setup.exe` 进行。仅在 Windows 的“设置 › 应用”中移除时，Mihomo 服务等机器级资源会遗留。

了解更多有关安装、更新与卸载的内容，参阅 [安装、更新与卸载](./docs/guides/zh-Hans/installer.md)。

## 快速上手

使用 Clash# 需要一个 Clash 订阅。

1. 在 **代理 › 链接** 中添加订阅。
2. 在 **代理 › 配置** 中选择导入的配置，单击“设为当前”。
3. 在 **代理 › 节点** 中选择节点，可先测试延迟。
4. 在 **主控** 中选择 **按规则接管**。

<p align="center">
<a href="./docs/guides/zh-Hans/subscriptions.md"><picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/select.night.webp"><img src="./docs/assets/guide/zh-Hans/select.day.webp" width="100%" alt="启用 Atlas 配置并切换到 Singapore 01"></picture></a>
</p>

本地混合端口默认为 `10000`，HTTP 与 SOCKS 共用，可在 **设置 › 代理** 中修改。

了解更多有关订阅、策略组与自动更新的内容，参阅 [订阅、配置与节点](./docs/guides/zh-Hans/subscriptions.md)。

## 其他功能

| | |
| :--- | :--- |
| **[触发器](./docs/guides/zh-Hans/triggers.md)** | 在流量、时间或连接数等条件满足时执行操作，譬如切换模式或发送通知。 |
| **[MCP 服务器](./docs/guides/zh-Hans/agent.md)** | 供本机 Agent 读取状态、诊断与控制代理。默认关闭，仅监听回环地址，各项权限独立授予。 |
| **[备份、日志与统计](./docs/guides/zh-Hans/data.md)** | 导入与导出设置和订阅，按配置、节点与时间查看流量统计。 |
| **[中国大陆特色功能](./docs/guides/zh-Hans/regions.md)** | 调整地区名称与旗帜的显示。仅作用于界面，不修改配置，也不影响网络访问。 |

了解更多有关各项功能的内容，参阅 [使用指南](./docs/guides/zh-Hans/README.md)。遇到问题时，参阅 [常见问题](./docs/guides/zh-Hans/faq.md)。了解更多有关编译的内容，参阅 [从源码构建](./docs/guides/zh-Hans/build.md)。

## 许可

代理内核为 MetaCubeX 的 [mihomo](https://github.com/MetaCubeX/mihomo)，以 GPL-3.0 发布。GeoIP 和 ASN 使用 [DB-IP Lite](https://db-ip.com/db/lite.php)（[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)），GeoSite 使用 [v2fly/domain-list-community](https://github.com/v2fly/domain-list-community)（MIT）。

Clash# 以 [AGPL-3.0](./LICENSE) 许可发布。
