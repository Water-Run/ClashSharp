[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 通知与系统托盘

关闭主窗口后，可以在任务栏右下角查看状态、切换模式或返回主控。

## 通知区域

右键单击任务栏时钟旁的 Clash# 图标，依次展开“状态”“模式”和“页面”。图标收在隐藏区域时，先单击向上的箭头。Windows 负责绘制菜单，深色桌面下也可能显示浅色菜单。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/popups.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/popups.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/popups.night.webp"><img src="../../assets/guide/zh-Hans/popups.day.webp" width="100%" alt="从任务栏时钟旁的 Clash# 图标打开状态、模式和页面子菜单"></picture>
</p>

在 **设置 › 任务栏托盘** 中打开“启用托盘色彩状态指示”，就能从图标看出当前的接管方式。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/states.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/states.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/states.night.png"><img src="../../assets/guide/zh-Hans/states.day.png" width="100%" alt="灰色未接管、绿色系统代理和紫色透明代理"></picture>
</p>

透明代理生效时优先显示紫色。状态暂时无法确认时，图标也会显示为灰色。展开“状态”可以查看模式和流量。

<table>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Inactive.svg" width="44" alt="灰色托盘图标" /></td><td><strong>未启用或待命</strong><br>先确认内核是否运行，再查看当前模式。</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.SystemProxy.svg" width="44" alt="绿色托盘图标" /></td><td><strong>系统代理</strong><br>Windows 系统代理正在接管。只使用自带代理设置的程序需要单独配置。</td></tr>
<tr><td width="76" align="center"><img src="../../../ClashSharp/ClashSharp/Assets/Tray/Logo.Tun.svg" width="44" alt="紫色托盘图标" /></td><td><strong>透明代理</strong><br>TUN 正在接管。可以在主控的“透明代理”磁贴核对运行状态。</td></tr>
</table>

展开“模式”可以直接切换，展开“页面”可以进入对应位置。把常用项移到前面，下次打开菜单就能看到。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/traysettings.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/traysettings.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/traysettings.night.webp"><img src="../../assets/guide/zh-Hans/traysettings.day.webp" width="100%" alt="编辑托盘菜单的可见项和顺序"></picture>
</p>

托盘菜单有六项功能：状态、模式切换、页面跳转、透明代理、设置与安全退出，默认全部显示。在“显示的功能”中取消勾选即可隐藏，至少保留一项。右键单击选项，或按 <kbd>Shift</kbd>+<kbd>F10</kbd>，可以调整顺序。

按窗口右上角的关闭按钮，默认会收起窗口，内核继续运行。展开任务栏的隐藏图标，双击 Clash# 即可回来。需要停止运行时，从菜单选择“安全退出”。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/return.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/return.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/return.night.webp"><img src="../../assets/guide/zh-Hans/return.day.webp" width="100%" alt="关闭主窗口，再从通知区域双击恢复"></picture>
</p>

关闭按钮的行为由 **设置 › 任务栏托盘** 中的“关闭主窗口”决定：

| 选项 | 行为 |
| :--- | :--- |
| **最小化到托盘** | 默认。只收起窗口，代理照常运行。 |
| **退出前确认** | 询问后退出。 |
| **直接退出** | 立即退出，不再询问。 |

系统代理随应用退出而失效。无论选择哪一项，退出时都会先停止内核并还原系统代理，除非你关闭了“退出时还原系统代理”。

## 通知

Clash# 通过 Windows 发送通知。横幅和通知中心的显示方式遵循系统通知设置。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/toast.night.webp"><img src="../../assets/screenshots/zh-Hans/toast.png" width="498" alt="Clash# 发出的 Windows 通知"></picture>
</p>

Clash# 告诉你发生了什么变化、涉及哪个对象、接下来该做什么，其余时间保持安静。“启用系统通知”是总开关，级别决定通知的多少：

| 级别 | 会通知的内容 |
| :--- | :--- |
| **仅重要** | 内核意外停止、透明代理服务不可用、接管未能应用或验证、启动检查需要处理，以及当前订阅已到期或流量已用完。 |
| **默认** | 上述内容，加上模式与透明代理变化、配置与节点选择、导入或更新失败、测试超时、触发器消息，以及当前订阅三天内到期或流量已用到 90%。 |
| **详细** | 以上全部，加上导入、更新、导出与设置保存成功。 |

订阅提醒每个阶段只发一次，续费或流量重置后重新开始。失败通知带有与页面相同的原因和支持代码，不必打开窗口也能知道原因。被动检查、已取消的操作与采样不会产生通知。

Clash# 位于前台时，重要结果直接显示在窗口中，不再重复发送 Windows 通知。因此同一操作有时有通知，有时没有，取决于当时窗口是否可见。

收不到任何通知时，依次检查三处：Clash# 的“启用系统通知”、Windows **设置 › 系统 › 通知** 中 Clash# 的开关，以及 Windows 的“请勿打扰”与专注。后两处由 Windows 掌管，Clash# 不会绕过。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/notify.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/notify.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/notify.night.webp"><img src="../../assets/guide/zh-Hans/notify.day.webp" width="100%" alt="选择通知级别并展开通知内容"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-notifications.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-notifications.png" width="100%" alt="通知设置"></picture>
</p>

</details>

## 按 Windows 本来的方式使用系统机制

| Windows 机制 | Clash# 如何使用 |
| :--- | :--- |
| **Fluent 设计与材质** | 原生 WinUI 3 控件与 Fluent 图标，跟随系统的浅色／深色主题与系统主题色，支持高对比度主题与文本缩放。 |
| **通知** | 真正的 Windows 通知，一个总开关加三个级别，点击后回到应用。Windows 自身的通知许可与专注设置始终生效。 |
| **通知区域** | 托盘图标以颜色表示当前状态，菜单提供常用操作。 |
| **开机启动** | 登录时启动使用 Windows 自己的启动注册；另有独立的登录清理项，可不等应用启动就还原代理。 |
| **服务** | 透明代理运行在由服务控制管理器管理的 Windows 服务中，对内核进行监督并在失败时自动重启。 |
| **凭据保护** | Agent 的访问令牌使用 Windows 数据保护（DPAPI）加密保存，仅当前 Windows 账户可以解密。 |
| **进程生命周期** | 子进程放入作业对象，应用停止后不会遗留内核进程。 |
| **Windows 代理设置** | 接管系统代理，并原样还原被它替换的内容。 |
| **MSIX 打包** | 提供应用标识、开始菜单入口和当前用户的安装注册。 |
| **界面语言** | 八种界面语言即时切换，含从右到左布局的波斯语。 |

了解更多有关系统代理、透明代理与恢复过程的内容，参阅 [接管模式与网络恢复](./network.md)。

了解更多有关按条件自动发送通知的内容，参阅 [触发器](./triggers.md)。

---

[主控磁贴](./tiles.md) · [使用指南](./README.md) · [接管模式与网络恢复](./network.md)

<div align="center" dir="ltr">

[English](../en/desktop.md) · **简体中文** · [繁體中文](../zh-Hant/desktop.md) · [한국어](../ko/desktop.md) · [Русский](../ru/desktop.md) · [فارسی](../fa/desktop.md)

</div>
