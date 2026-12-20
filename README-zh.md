<div align="center">

<img src="./ClashSharp/ClashSharp/Assets/Logo.svg" alt="Clash# logo" width="112" />

# Clash#

**Windows 原生Mihomo代理客户端**

[![CI](https://img.shields.io/github/actions/workflow/status/Water-Run/ClashSharp/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/Water-Run/ClashSharp/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/License-AGPL--3.0-2ea043?style=flat-square)](./LICENSE)
[![Windows 11](https://img.shields.io/badge/Windows%2011-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#安装)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)](./global.json)

[English](./README.md) · **简体中文** · [繁體中文](./README-zh-Hant.md) · [한국어](./README-ko.md) · [Русский](./README-ru.md) · [فارسی](./README-fa.md)

[磁贴](#磁贴) · [通知区域](#通知区域) · [独立的安装管理器](#独立的安装管理器) · [安装](#安装) · [快速上手](#快速上手)

<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/home.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/home.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/home.night.webp"><img src="./docs/assets/guide/zh-Hans/home.day.webp" width="100%" alt="Windows 11 桌面上居中的 Clash# 主控与实时磁贴"></picture>

</div>

> [!IMPORTANT]
> Clash# 1.0.0 目前处于发布前验证阶段，尚未正式发布。CI 产物用于测试。安装包的来源和校验方式见[安装](#安装)。

Clash# 使用 [Mihomo](https://github.com/MetaCubeX/mihomo) 处理代理流量。应用以 C#、.NET 10 和 WinUI 3 构建，通过 MSIX 分发，随附的安装器负责安装、修复、升级和卸载。

画面取自 Windows 11 沙盒。订阅、节点与流量来自本机演示环境。除主题对照外，配图会跟随浏览器的配色偏好。启用“减少动态效果”后，动图会显示为静帧。

## 为什么选择 Clash#

| | |
| :--- | :--- |
| **Windows 原生体验** | 应用使用 WinUI 3 控件，接入 Windows 通知中心、任务栏托盘和系统代理设置。 [详细了解](#windows-原生体验) |
| **Windows 功能一步到位** | 安装器可同时配置软件包证书和可选的 Mihomo 服务。应用在退出、异常中断和再次启动时处理代理恢复。 [详细了解](#windows-功能一步到位) |
| **为 Agent 而备** | 本机 MCP 服务器让 Agent 读取真实状态，并且仅在你允许时才能修改。每项权限都是独立开关。[详细了解](#经你许可的-agentmcp) |
| **独立的安装管理器** | `Setup.exe` 负责安装、修复、升级和卸载。操作中断后，可以从已记录的步骤继续。 [详细了解](#独立的安装管理器) |
| **会解释自己的自动化** | 触发器在全部条件满足后按顺序执行动作。[详细了解](#触发器) |
| **中国大陆特色功能** | 可选的地区名称、旗帜与文本显示规范，仅作用于界面。[详细了解](#中国大陆特色功能) |
| **数据可携带** | 设置、配置与订阅可导出导入；日志可导出；统计数据长期留存。[详细了解](#数据可携带) |

## Windows 原生体验

主控磁贴、系统通知和托盘菜单都能直接操作。你可以在主窗口查看实时流量，也可以在任务栏切换接管模式。

### 磁贴

主控沿用 Windows 磁贴的布局。默认显示 12 块磁贴，共有 74 块可选，涵盖内核状态、实时速率、累计流量、当前节点、延迟、活动连接、订阅余量和到期时间等信息。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/wall.night.webp"><img src="./docs/assets/guide/zh-Hans/wall.day.webp" width="100%" alt="缺省布局中的 12 块磁贴"></picture>
</p>

速率磁贴上的折线记录最近 60 次采样。把它和本次运行流量放在一起，可以同时看到此刻的速度和从启动到现在的用量。订阅用量则按服务端返回的额度计算。

**读数**可以展开看详情。**操作**磁贴用于测试连接、查询公网 IP 或打开设置。**开关**直接改变一项功能的状态。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/types.night.webp"><img src="./docs/assets/guide/zh-Hans/types.day.webp" width="100%" alt="信息、操作和开关磁贴的对照"></picture>
</p>

#### 拖动一块磁贴

按住“节点”向右拖，经过“延迟”和“活动连接”时，另外两块磁贴会依次让位。松开鼠标确定位置。在松手前按 <kbd>Esc</kbd>，可以取消这次移动。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/drag.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/drag.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/drag.night.webp"><img src="./docs/assets/guide/zh-Hans/drag.day.webp" width="100%" alt="将节点拖到活动连接之后，邻近磁贴依次让位"></picture>
</p>

#### 从读数进入详情

单击“订阅用量”，可以查看已用流量、总额和余量，再从详情进入“链接”。 例如，速率和本次运行流量通往“统计数据”，活动连接通往“连接”，DNS 模式通往“配置”。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/detail.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/detail.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/detail.night.webp"><img src="./docs/assets/guide/zh-Hans/detail.day.webp" width="792" alt="从订阅用量详情打开链接页"></picture>
</p>

单击“连接测试”会立即按当前网络路径逐项检查。这里的沙盒没有外网，三个目标均不可达，单击结果可以重试。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/action.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/action.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/action.night.webp"><img src="./docs/assets/guide/zh-Hans/action.day.webp" width="792" alt="在离线环境执行连接测试并查看逐项结果"></picture>
</p>

#### 在主控切换功能

“系统代理”显示 Windows 当前的代理状态。“透明代理”可以直接开关。切换时留意主值下方的“当前运行”，可以核对所选设置是否已生效。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/toggle.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/toggle.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/toggle.night.webp"><img src="./docs/assets/guide/zh-Hans/toggle.day.webp" width="100%" alt="切换透明代理并核对运行状态"></picture>
</p>

下面把系统代理读数和八个开关排成三行。依次切换“连接采样”和“URL 文本遮罩”，磁贴的文字和底色随状态一起变化。图中的蓝色来自 Windows 主题色。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/checks.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/checks.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/checks.night.webp"><img src="./docs/assets/guide/zh-Hans/checks.day.webp" width="100%" alt="连接采样与 URL 文本遮罩的开关变化"></picture>
</p>

#### 取消固定

右键单击“延迟”，选择 **从主控取消固定**。后面的磁贴会自动补位。取消固定只影响布局，可以在“编辑磁贴”中重新勾选。触摸或用笔操作时，滑动滚动页面，长按打开菜单。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/unpin.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/unpin.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/unpin.night.webp"><img src="./docs/assets/guide/zh-Hans/unpin.day.webp" width="100%" alt="从右键菜单取消固定延迟磁贴"></picture>
</p>

### 编辑磁贴与布局

打开 **编辑磁贴**，在“布局模板”中选择缺省、较多、极简、技术向、广泛大众或全部磁贴，再勾选要显示的项目。“全部显示”和“全部隐藏”可以批量选择。“恢复推荐布局”会重新选中缺省的 12 块磁贴。

选择 **技术向** 后保存，主控会展开为 21 块磁贴。滚动页面可以继续查看下方的项目。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/preset.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/preset.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/preset.night.webp"><img src="./docs/assets/guide/zh-Hans/preset.day.webp" width="100%" alt="切换到含 21 块磁贴的技术向模板"></picture>
</p>

也可以只加一项。回到缺省布局，搜索 `DNS`，勾选“DNS 模式”，计数随即从 12 变成 13。“保存为模板”可以给这组选择取名，例如 `Work`。要把当前选择用到主控，再点编辑器底部的“保存”。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/filter.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/filter.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/filter.night.webp"><img src="./docs/assets/guide/zh-Hans/filter.day.webp" width="720" alt="搜索 DNS 模式并为所选布局命名"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/tiles-editor.night.webp"><img src="./docs/assets/screenshots/zh-Hans/tiles-editor.png" width="49%" alt="磁贴编辑器"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/tiles-technical.night.webp"><img src="./docs/assets/screenshots/zh-Hans/tiles-technical.png" width="49%" alt="技术向布局"></picture>
</p>

自定义模板可以单独删除。“恢复默认模板”可找回内置模板。导出设置时，当前布局和模板都会保留。

<details>
<summary>展开查看全部 74 块磁贴</summary>

这是分段滚动后拼接的完整布局。速率、内存和累计流量取自各自截图的时刻。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/grid.night.webp"><img src="./docs/assets/guide/zh-Hans/grid.day.webp" width="100%" alt="全部磁贴布局，从速率、连接与订阅到 DNS、通知和系统设置"></picture>
</p>

</details>

### 通知

Clash# 通过 Windows 发送通知。横幅和通知中心的显示方式遵循系统通知设置。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/toast.night.webp"><img src="./docs/assets/screenshots/zh-Hans/toast.png" width="356" alt="Clash# 发出的 Windows 通知"></picture>
</p>

Clash# 告诉你发生了什么变化、涉及哪个对象、接下来该做什么，其余时间保持安静。“启用系统通知”是总开关，级别决定通知的多少：

| 级别 | 会通知的内容 |
| :--- | :--- |
| **仅重要** | 内核意外停止、透明代理服务不可用、接管未能应用或验证、启动检查需要处理，以及当前订阅已到期或流量已用完。 |
| **默认** | 上述内容，加上模式与透明代理变化、配置与节点选择、导入或更新失败、测试超时、触发器消息，以及当前订阅三天内到期或流量已用到 90%。 |
| **详细** | 以上全部，加上导入、更新、导出与设置保存成功。 |

订阅提醒每个阶段只发一次，续费或流量重置后重新开始。失败通知带有与页面相同的原因和支持代码，不必打开窗口也能知道原因。被动检查、已取消的操作与采样不会产生通知。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/notify.night.webp"><img src="./docs/assets/guide/zh-Hans/notify.day.webp" width="100%" alt="选择通知级别并展开通知内容"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/settings-notifications.night.webp"><img src="./docs/assets/screenshots/zh-Hans/settings-notifications.png" width="100%" alt="通知设置"></picture>
</p>

</details>

### 通知区域

右键单击通知区域的 Clash# 图标，可以查看状态、切换模式、打开页面或安全退出。波斯语菜单从右向左排列。

在 **设置 › 任务栏托盘** 中打开“启用托盘色彩状态指示”，就能从图标看出当前的接管方式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/states.night.png"><img src="./docs/assets/guide/zh-Hans/states.day.png" width="100%" alt="灰色未接管、绿色系统代理和紫色透明代理"></picture>
</p>

透明代理生效时优先显示紫色。状态暂时无法确认时，图标也会显示为灰色。展开“状态”可以查看模式和流量。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/popups.night.webp"><img src="./docs/assets/guide/zh-Hans/popups.day.webp" width="594" alt="展开托盘的状态、模式和页面菜单"></picture>
</p>

展开“模式”可以直接切换，展开“页面”可以进入对应位置。把常用项移到前面，下次打开菜单就能看到。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/traysettings.night.webp"><img src="./docs/assets/guide/zh-Hans/traysettings.day.webp" width="765" alt="编辑托盘菜单的可见项和顺序"></picture>
</p>

按窗口右上角的关闭按钮，默认会收起窗口，内核继续运行。展开任务栏的隐藏图标，双击 Clash# 即可回来。需要停止运行时，从菜单选择“安全退出”。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/return.night.webp"><img src="./docs/assets/guide/zh-Hans/return.day.webp" width="100%" alt="关闭主窗口，再从通知区域双击恢复"></picture>
</p>

### 外观与主题色

主题可以跟随 Windows，也可以单独选浅色或深色。主题色可以沿用系统设置，或在取色器里单独指定。切换后，同一组控件的选中标记和开关会随之变化。

<p align="center">
<img src="./docs/assets/screenshots/zh-Hans/master.png" alt="浅色主题下的 Clash# 主控页" width="49%" />&nbsp;<img src="./docs/assets/screenshots/zh-Hans/master-dark.png" alt="深色主题下的 Clash# 主控页" width="49%" />
</p>

<p align="center">
<picture><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/theme.still.webp"><img src="./docs/assets/guide/zh-Hans/theme.webp" width="100%" alt="切换明暗主题并恢复跟随系统"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/accent.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/accent.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/accent.night.webp"><img src="./docs/assets/guide/zh-Hans/accent.day.webp" width="738" alt="从系统主题色切换到自定义取色器"></picture>
</p>

### 按 Windows 本来的方式使用系统机制

| Windows 机制 | Clash# 如何使用 |
| :--- | :--- |
| **Fluent 设计与材质** | 原生 WinUI 3 控件与 Fluent 图标，跟随系统的浅色／深色主题与系统主题色，支持高对比度主题与文本缩放。 |
| **通知** | 真正的 Windows 通知，一个总开关加三个级别，点击后回到应用。Windows 自身的通知许可与专注设置始终生效。 |
| **通知区域** | 托盘图标以颜色表示当前状态，菜单提供常用操作。 |
| **开机启动** | 登录时启动使用 Windows 自己的启动注册；另有独立的登录清理项，可不等应用启动就还原代理。 |
| **服务** | 透明代理运行在由服务控制管理器管理的 Windows 服务中，对内核进行监督并在失败时自动重启。 |
| **凭据保护** | Agent 令牌与控制器凭据由 Windows 数据保护机制保护。 |
| **进程生命周期** | 子进程放入作业对象，应用停止后不会遗留内核进程。 |
| **Windows 代理设置** | 接管系统代理，并原样还原被它替换的内容。 |
| **MSIX 打包** | 提供应用标识、开始菜单入口和当前用户的安装注册。 |
| **界面语言** | 八种界面语言即时切换，含从右到左布局的波斯语。 |

### 八种语言

界面文字即时切换语言，颜色名称等少数由 Windows 提供的文字在下次启动后跟随；波斯语会把页面、对话框和托盘菜单镜像为从右到左。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hans/master-dark.png"><img src="./docs/assets/screenshots/zh-Hans/master.png" width="24%" alt="简体中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/zh-Hant/master-dark.png"><img src="./docs/assets/screenshots/zh-Hant/master.png" width="24%" alt="繁體中文"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/en/master-dark.png"><img src="./docs/assets/screenshots/en/master.png" width="24%" alt="English"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ru/master-dark.png"><img src="./docs/assets/screenshots/ru/master.png" width="24%" alt="Русский"></picture><br>
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/fr/master.night.webp"><img src="./docs/assets/screenshots/fr/master.png" width="24%" alt="Français"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/de/master.night.webp"><img src="./docs/assets/screenshots/de/master.png" width="24%" alt="Deutsch"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/fa/master-dark.png"><img src="./docs/assets/screenshots/fa/master.png" width="24%" alt="فارسی"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/screenshots/ko/master-dark.png"><img src="./docs/assets/screenshots/ko/master.png" width="24%" alt="한국어"></picture>
</p>

## Windows 功能一步到位

### 模式

Clash# 以模式对网络的作用为其命名：

| Clash# | 常见名称 | 行为 |
| :--- | :--- | :--- |
| **未启用** | 关闭 | 停止内核，还原系统代理。 |
| **待命** | 直连 | 内核运行，流量默认直连。 |
| **按规则接管** | 规则 | 按配置中的规则分流。 |
| **接管所有** | 全局 | 全部流量经由所选代理。 |

透明代理（TUN）由 **设置 › 代理** 中的“透明代理”控制，默认开启。开启且 Mihomo 服务可用时，接管通过 TUN 完成，不读取系统代理的程序同样受其覆盖；服务未部署时，接管改由 Windows 系统代理完成。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/mode.night.webp"><img src="./docs/assets/guide/zh-Hans/mode.day.webp" width="846" alt="从待命切换到按规则接管，核对内核和系统代理状态"></picture>
</p>

> [!CAUTION]
> 透明代理接管整台计算机的路由与 DNS。Clash# 按“一台计算机、一个交互用户”设计，不提供多用户会话之间的流量隔离。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/settings-proxy.night.webp"><img src="./docs/assets/screenshots/zh-Hans/settings-proxy.png" width="100%" alt="代理设置"></picture>
</p>

### 无需操心的恢复

| 情形 | Clash# 的做法 |
| :--- | :--- |
| 你退出应用 | 停止内核，并还原归 Clash# 所有的系统代理（可配置）。 |
| 应用崩溃 | 恢复进程立即还原系统代理。 |
| Windows 先于恢复而关机 | 下次启动时检测并清理残留；若注册了启动清理，则在登录时清理。 |
| 内核意外停止 | 通知你，并由服务在限额内重启内核。 |
| 接管无法验证 | 失败的变更会被保留并如实报告，而不是当作已应用；你的下一次操作会处理它。 |

### 启动检查与原生修正

启动代理前，Clash# 会检查外部 mihomo 进程、端口占用、Windows 手动代理以及其他 TUN／VPN 网卡，并对可安全处理的项目提供修复。**设置 › Windows 集成** 分别诊断不读取系统代理的 WSL、终端与 Microsoft Store 应用，并逐项应用或撤销修正。

先在“启动检查”中查看订阅、服务、登录时的恢复和代理残留。遇到只有某一类程序无法联网时，再打开“Windows 集成”，检查对应的修正项。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/guide.night.webp"><img src="./docs/assets/guide/zh-Hans/guide.day.webp" width="49%" alt="启动检查的四项结果"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/bridge.night.webp"><img src="./docs/assets/guide/zh-Hans/bridge.day.webp" width="49%" alt="Windows 集成中的网络修正项"></picture>
</p>

终端修正会保留 `NO_PROXY` 里的内网例外。若其中有 `*`，请先确认是否要让所有地址都绕过代理。修改后重新打开终端。WSL 的本地代理桥接支持 WSL 1 和镜像网络，检测到 NAT 或无法识别网络模式时会保留原设置。

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/settings-startup.night.webp"><img src="./docs/assets/screenshots/zh-Hans/settings-startup.png" width="100%" alt="启动设置"></picture>
</p>

</details>

## 经你许可的 Agent（MCP）

本机 MCP 服务器将 Agent 接入真实的状态、设置、配置、诊断及留存历史。它默认关闭，仅监听回环地址（`http://127.0.0.1:20000/mcp`）。各项权限独立开关，代理状态控制需要另外授权，Agent 无法修改自己的权限。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/mcp.night.webp"><img src="./docs/assets/guide/zh-Hans/mcp.day.webp" width="100%" alt="展开 MCP 权限查看独立开关"></picture>
</p>

1. 打开 **设置 › MCP 服务器**，启用服务器并选择授权范围。仅预选状态读取。
2. 点击 **应用更改**，确认实际状态为 **正在运行**。
3. 点击 **复制客户端配置**，将端点及认证头配置到支持 Streamable HTTP 的客户端。这份复制内容会被排除在 Windows 剪贴板历史和云同步之外。

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/settings-mcp.night.webp"><img src="./docs/assets/screenshots/zh-Hans/settings-mcp.png" width="100%" alt="MCP 服务器设置"></picture>
</p>

</details>

权限组合与排障见[连接与权限指南](./docs/guides/native-agent.zh-CN.md)。

## 独立的安装管理器

`Setup.exe` 为当前 Windows 账户安装应用，在配置机器级组件时请求管理员授权。安装器提供八种界面语言，默认跟随 Windows 显示语言，开始操作前可在右上角切换。

从完整解压的目录打开安装器。核对安装选项，安装完成后选择启动 Clash#。以下画面使用隔离环境中的签名测试包，省略了部分等待时间。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/entry.night.webp"><img src="./docs/assets/guide/zh-Hans/entry.day.webp" width="49%" alt="Windows 桌面上的安装选项"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/finished.night.webp"><img src="./docs/assets/guide/zh-Hans/finished.day.webp" width="49%" alt="安装完成后的启动入口"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/install.night.webp"><img src="./docs/assets/guide/zh-Hans/install.day.webp" width="100%" alt="从运行安装器到启动 Clash#"></picture>
</p>

安装后保留完整的安装目录。应用退出后，再次运行 `Setup.exe` 可以修复或卸载。更新时运行新版本目录中的安装器。操作中断后，用原安装器重新打开，按提示继续。

**更新**　打开新版本目录中的安装器，核对本机版本和目标版本。演示使用两个内部构建，从 `1.0.0.0` 更新到 `1.0.0.1`。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/upgrade.night.webp"><img src="./docs/assets/guide/zh-Hans/upgrade.day.webp" width="747" alt="用较新的测试包模拟升级"></picture>
</p>

**修复**　退出 Clash#，重新打开当前版本的安装器，选择修复。完成后可以从同一个窗口再次启动应用。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/repair.night.webp"><img src="./docs/assets/guide/zh-Hans/repair.day.webp" width="747" alt="使用当前安装包完成修复"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/installer.night.webp"><img src="./docs/assets/screenshots/zh-Hans/installer.png" width="738" alt="首次安装"></picture>
</p>

</details>

## 触发器

触发器在全部条件满足后，按顺序执行一组动作。条件包括进入程序、启动代理、某级别的通知、单位时间内流量、本次运行流量、速率、活动连接数、运行时间与系统时间。动作包括切换模式、关闭连接、开关透明代理、连接采样或登录时启动、发送通知与退出程序。每个触发器会显示最近一次触发的时间。

例如，希望在本次运行的用量达到指定值时收到提醒，可以先选择“本次运行流量”条件，设定阈值，再添加发送通知的动作。这样设置只会提醒，不会改变代理模式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/trigger.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/trigger.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/trigger.night.webp"><img src="./docs/assets/guide/zh-Hans/trigger.day.webp" width="100%" alt="在触发器编辑器中选择条件"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/triggers.night.webp"><img src="./docs/assets/screenshots/zh-Hans/triggers.png" width="100%" alt="触发器"></picture>
</p>

</details>

## 中国大陆特色功能

面向在中国大陆使用 Clash# 的可选显示规范，位于 **设置 › 中国大陆特色功能**。它们只改变界面的显示：配置、日志、搜索、复制内容与导出数据不会被修改，也不会阻止任何网络访问。

“内置审核过滤”决定规范的范围，后一项包含前一项的全部内容：

| 选项 | 界面显示 |
| :--- | :--- |
| **仅旗帜替换** | 台湾显示为中华人民共和国国旗；香港与澳门保留各自的区旗。 |
| **仅旗帜替换和文本补全** | 地区名称也遵循同一规范，例如“中国香港”“中国澳门”“中国台湾”。 |
| **旗帜替换, 文本补全和关键字过滤** | 显示文本中的一小批敏感中文词汇也会被遮盖。 |

默认为旗帜替换和文本补全，选择 **不启用** 即全部关闭。另有独立开关“遮罩显示文本中的已标记 URL”，会遮盖内置名单中的地址，默认关闭。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/region.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/region.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/region.night.webp"><img src="./docs/assets/guide/zh-Hans/region.day.webp" width="100%" alt="选择地区名称与旗帜的显示方式"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/settings-china.night.webp"><img src="./docs/assets/screenshots/zh-Hans/settings-china.png" width="100%" alt="中国大陆特色功能设置"></picture>
</p>

</details>

## 数据可携带

**设置 › 数据** 可将 Clash# 设置导出为单个文件（可选包含代理配置与订阅），并再次导入。日志可单独导出为 SQLite 数据库。流量、连接、节点健康与规则命中统计保存在本机，按配置、节点与时间汇总，清理前提供预览。逐条的原始连接记录保留 90 天后自动删除；总流量、每日流量以及按配置、节点和规则的统计会一直保留，直到你手动清理。

备份可能包含订阅地址和凭据，请妥善保管。程序会在确认导入前检查文件结构。若启动时无法核实运行配置，请先备份现有数据，再选择“保留现有数据并重新开始”。原目录会被移到一旁，新目录使用默认设置。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/backup.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/backup.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/backup.night.webp"><img src="./docs/assets/guide/zh-Hans/backup.day.webp" width="756" alt="导出数据前选择备份范围"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/statistics.night.webp"><img src="./docs/assets/screenshots/zh-Hans/statistics.png" width="49%" alt="统计数据"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/settings-data.night.webp"><img src="./docs/assets/screenshots/zh-Hans/settings-data.png" width="49%" alt="数据设置"></picture>
</p>

## 安装

**系统要求**：Windows 11 x64，或带桌面体验的 Windows Server 2025。

正式发布后，可从 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 下载 Windows x64 安装包。每个版本的 ZIP、`SHA256SUMS.txt` 和发布说明放在一起。

1. 下载 `ClashSharp-1.0.0-win-x64.zip` 和同一版本的 `SHA256SUMS.txt`。[核对摘要和签名](./SECURITY.md#verifying-a-download)。
2. 将 ZIP 完整解压到本地目录，保留 `Setup.exe`、`payload` 和其他随附文件的相对位置。在准备使用 Clash# 的账户下双击 `Setup.exe`。无需预装 .NET。
3. 选择安装选项，按提示确认管理员授权。没有预装 Clash# 证书的电脑也可使用完整安装包，安装器会将所需的软件包证书放入 Windows 的“受信任的人”证书存储区。

安装包使用长期自签名证书。首次运行时，Windows 可能显示“未知发布者”或 SmartScreen 提示。签名缺失、摘要不符或发布者身份无法确认时，请停止安装。无需手动将证书加入受信任的根证书颁发机构。

**卸载前**，在 **设置 › 数据** 导出要保留的内容，再从托盘选择“安全退出”。卸载时默认移除安装器添加且不再使用的证书。需要保留时，关闭“卸载时移除 Clash# 安装的证书”。保留后 Windows 会继续信任该证书，重新安装时按已有证书处理。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/maintenance.night.webp"><img src="./docs/assets/screenshots/zh-Hans/maintenance.png" width="702" alt="已安装状态与证书清理选项"></picture>
</p>

下图先切换一次证书清理选项，再恢复默认值并卸载。安装器只清理自己安装且已无其他用途的证书。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/remove.night.webp"><img src="./docs/assets/guide/zh-Hans/remove.day.webp" width="747" alt="先关闭再重新打开证书清理开关，按默认选项卸载"></picture>
</p>

> [!WARNING]
> 卸载应通过 `Setup.exe` 进行。仅在 Windows 的“设置 › 应用”中移除时，Mihomo 服务等机器级资源不会同步清理。

## 快速上手

订阅决定能下载哪些配置。当前配置决定可用的代理组和规则。手动选择的节点只影响使用该组的流量。

1. 在 **代理 › 链接** 添加订阅。下载和校验期间，两个“添加”入口都会暂时停用。下载失败可选择“重试导入”，无需重复添加链接。
2. 在 **代理 › 配置** 选择导入的配置，点击“设为当前”。
3. 在 **主控** 中选择 **按规则接管**。
4. 在 **代理 › 节点** 中选择节点，可先进行延迟测试。

### 链接下载失败时

演示订阅 `Atlas` 第一次请求收到 HTTP 503。等本地服务器恢复后，直接在原条目上点 **重试导入**。下载并校验成功后，在“配置”中就能找到它。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/import.night.webp"><img src="./docs/assets/guide/zh-Hans/import.day.webp" width="100%" alt="本地订阅首次返回 503，重试导入成功"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/links.night.webp"><img src="./docs/assets/screenshots/zh-Hans/links.png" width="49%" alt="订阅链接"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/profiles.night.webp"><img src="./docs/assets/screenshots/zh-Hans/profiles.png" width="49%" alt="配置"></picture>
</p>

### 从配置到节点

把 `Atlas` 设为当前配置，再进入“节点”，在可手动选择的组内切换到 `Singapore 01`。如果切换后某条连接仍未走预期的节点，可以到“规则”核对匹配顺序。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/select.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="./docs/assets/guide/zh-Hans/select.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/select.night.webp"><img src="./docs/assets/guide/zh-Hans/select.day.webp" width="100%" alt="启用 Atlas 配置并切换到 Singapore 01"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/nodes.night.webp"><img src="./docs/assets/screenshots/zh-Hans/nodes.png" width="49%" alt="节点"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/rules.night.webp"><img src="./docs/assets/screenshots/zh-Hans/rules.png" width="49%" alt="规则"></picture>
</p>

从其他客户端迁移时，先保留原配置和订阅。确认新配置可用后，再退出原客户端并重新检查端口、系统代理和 TUN 状态。两套客户端同时接管网络可能引起冲突。

Clash# 每次启动时显示启动提示，汇总订阅、透明代理服务、启动还原与代理残留的检查结果。该提示可在 **设置 › 启动时** 中关闭。

本地混合端口默认为 `10000`，HTTP 与 SOCKS 共用。不读取系统代理的程序可直接使用 `127.0.0.1:10000`。端口可在 **设置 › 代理** 中修改。

关闭主窗口时，Clash# 默认最小化到托盘并继续运行。退出应使用托盘菜单中的“安全退出”；退出时默认停止内核并还原系统代理。

启用托盘色彩指示后，可以用菜单里的“状态”核对图标。

<table>
<tr>
<td align="center" valign="middle" rowspan="3" width="27%"><picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/tray-menu.night.webp"><img src="./docs/assets/screenshots/zh-Hans/tray-menu.png" width="174" alt="托盘菜单"></picture></td>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="灰色托盘图标" /></td>
<td><strong>未启用或待命</strong><br>先确认内核是否运行，再查看当前模式。</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="绿色托盘图标" /></td>
<td><strong>系统代理</strong><br>Windows 系统代理正在接管。只使用自带代理设置的程序需要单独配置。</td>
</tr>
<tr>
<td align="center" valign="middle" width="76"><img src="./ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="紫色托盘图标" /></td>
<td><strong>透明代理</strong><br>TUN 正在接管。可以在主控的“透明代理”磁贴核对运行状态。</td>
</tr>
</table>

### 页面

| 页面 | 用途 |
| :--- | :--- |
| **主控** | 切换模式；以磁贴显示内核状态、速率、流量、延迟、订阅用量、公网 IP 等信息。 |
| **代理** | 节点、配置（含历史版本）、订阅链接与规则。 |
| **触发器** | 自动化任务，自上而下依次评估。 |
| **连接** | 活动连接及其所属进程、命中规则与代理路径。 |
| **统计数据** | 按配置、节点与时间汇总的长期统计；系统日志亦由此进入。 |
| **设置** | 语言与外观、启动、代理、Windows 集成、MCP 服务器与权限、通知、托盘、中国大陆特色功能与数据备份。 |

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/connections.night.webp"><img src="./docs/assets/screenshots/zh-Hans/connections.png" width="49%" alt="连接"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="./docs/assets/guide/zh-Hans/about.night.webp"><img src="./docs/assets/screenshots/zh-Hans/about.png" width="49%" alt="应用信息与版本"></picture>
</p>

## 常见问题

<details>
<summary><b>WSL、终端或 Microsoft Store 应用无法通过代理访问网络</b></summary>
<br />

部分程序不会自动采用 Windows 系统代理。**设置 › Windows 集成** 可分别诊断 WSL、终端和 Microsoft Store。终端修正影响新进程，修改后请重新打开终端。商店修正只处理 Microsoft Store 的本地回环访问，不会给所有应用放行。
</details>

<details>
<summary><b>启动时提示冲突</b></summary>
<br />

冲突检查涵盖四类情况：外部 mihomo 进程、代理端口被占用、Windows 手动代理已开启、存在其他 TUN 或 VPN 网卡。对话框逐项说明，并对可安全处理的项目提供修复操作。TUN 与 VPN 网卡仅作提示，Clash# 不会将其停用。可随时在 **设置 › 启动时** 中重新检查。 “结束进程”会立即停止对应的外部内核。若其他程序仍在通过该客户端联网，先保存工作并从原客户端正常退出。
</details>

<details>
<summary><b>异常退出后，系统代理仍处于开启状态</b></summary>
<br />

Clash# 异常退出时，恢复进程会立即还原仍归 Clash# 所有的系统代理。若计算机在此之前已关闭，Clash# 将在下次启动时检查并清理残留。另可在 **设置 › Windows 集成** 中注册“登录时代理恢复”，让同样的清理在 Windows 登录时执行，而不必等待 Clash# 启动。
</details>

<details>
<summary><b>透明代理无法用于我的订阅</b></summary>
<br />

透明代理服务使用自带的 GeoData 文件与一组固定的安全选项运行内核，因此不会采纳配置里的下载地址、额外监听端口或凭据。Clash# 会自动略去无害的 GeoData 下载地址（`geox-url`）；若配置设置了无法托管的内容（例如 DNS 监听或额外端口），会给出提示和支持代码。请移除该项，或关闭透明代理改用系统代理。
</details>

<details>
<summary><b>一次操作失败后，之后的操作也都失败</b></summary>
<br />

失败的代理变更会被保留并如实报告，而不是当作已应用。切换模式或透明代理开关时，会将它作为你本次操作的一部分自动重试。**设置** 页提示中的 **重试** 链接可在不改变其他内容的情况下完成同样的事。
</details>

<details>
<summary><b>地区名称或旗帜与配置不一致</b></summary>
<br />

**设置 › 中国大陆特色功能** 默认启用旗帜替换与文本补全，按中国大陆的规范调整界面中部分地区的名称与旗帜。该功能仅作用于界面显示，不修改配置、日志、搜索、复制内容与导出数据，可在同一处关闭。
</details>

<details>
<summary><b>备份与更新</b></summary>
<br />

**设置 › 数据** 可将 Clash# 设置导出为单个文件（可选包含代理配置与订阅），供日后导入。日志可单独导出为 SQLite 数据库，不支持导入日志。

**关于** 页显示应用版本、构建信息和内核版本，并检查 GitHub Releases 上的稳定版本。检查失败时会显示暂时无法确认。更新需要下载并运行新版安装器。
</details>

## 从源码构建

当前实现状态、候选验证与开发计划见[开发文档](./docs/README.md)。

构建需要 Windows x64、PowerShell 7，以及 [`global.json`](./global.json) 指定的 .NET SDK 版本。

```powershell
dotnet restore ClashSharp/ClashSharp.slnx --locked-mode
dotnet build   ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64 --no-restore
dotnet test    ClashSharp/ClashSharp.Tests/ClashSharp.Tests.csproj -c Release -p:Platform=x64 --no-build
```

安装包的构建说明见 [Installer/README.md](./ClashSharp/Installer/README.md)。

<details>
<summary><b>仓库结构</b></summary>
<br />

| 路径 | 内容 |
| :--- | :--- |
| `ClashSharp/ClashSharp` | WinUI 3 主程序 |
| `ClashSharp/ClashSharp.Core` · `.Application` · `.Infrastructure` | 领域模型、应用逻辑，以及 Windows 与存储适配 |
| `ClashSharp/ClashSharp.MihomoService` | 为透明代理运行内核的 Windows 服务 |
| `ClashSharp/ClashSharp.RecoveryWatchdog` | 异常退出后还原系统代理的恢复进程 |
| `ClashSharp/ClashSharp.Installer*` | WPF 安装器及其事务逻辑 |
| `ClashSharp/SandboxTest` | 在 Windows 沙盒中进行的软件包冒烟测试 |
| `docs/` | 设计与开发记录 |

</details>

编码约定见 [CodingStyle.md](./CodingStyle.md)。

## 许可

代理内核为 MetaCubeX 的 [mihomo](https://github.com/MetaCubeX/mihomo)，以 GPL-3.0 发布。GeoIP 与 GeoSite 数据来自 [meta-rules-dat](https://github.com/MetaCubeX/meta-rules-dat)。

Clash# 以 [AGPL-3.0](./LICENSE) 许可发布。
