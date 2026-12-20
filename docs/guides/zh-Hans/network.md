[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 接管模式与网络恢复

## 模式

Clash# 以模式对网络的作用为其命名：

| Clash# | 常见名称 | 行为 |
| :--- | :--- | :--- |
| **未启用** | 关闭 | 停止内核，还原系统代理。 |
| **待命** | 直连 | 内核运行，流量默认直连。 |
| **按规则接管** | 规则 | 按配置中的规则分流。 |
| **接管所有** | 全局 | 全部流量经由所选代理。 |

透明代理（TUN）由 **设置 › 代理** 中的“透明代理”控制，默认开启。开启且 Mihomo 服务可用时，接管通过 TUN 完成，不读取系统代理的程序同样受其覆盖；服务未部署时，接管改由 Windows 系统代理完成。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/mode.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/mode.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/mode.night.webp"><img src="../../assets/guide/zh-Hans/mode.day.webp" width="100%" alt="从待命切换到按规则接管，核对内核和系统代理状态"></picture>
</p>

> [!CAUTION]
> 透明代理接管整台计算机的路由与 DNS。Clash# 按“一台计算机、一个交互用户”设计，不提供多用户会话之间的流量隔离。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-proxy.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-proxy.png" width="100%" alt="代理设置"></picture>
</p>

## 无需操心的恢复

| 情形 | Clash# 的做法 |
| :--- | :--- |
| 你退出应用 | 停止内核，并还原归 Clash# 所有的系统代理（可配置）。 |
| 应用崩溃 | 恢复进程立即还原系统代理。 |
| Windows 先于恢复而关机 | 下次启动时检测并清理残留；若注册了启动清理，则在登录时清理。 |
| 内核意外停止 | 通知你，并由服务在限额内重启内核。 |
| 接管无法验证 | 失败的变更会被保留并如实报告，而不是当作已应用；你的下一次操作会处理它。 |

## 启动检查与原生修正

启动代理前，Clash# 会检查外部 mihomo 进程、端口占用、Windows 手动代理以及其他 TUN／VPN 网卡，并对可安全处理的项目提供修复。**设置 › Windows 集成** 分别诊断不读取系统代理的 WSL、终端与 Microsoft Store 应用，并逐项应用或撤销修正。

先在“启动检查”中查看订阅、服务、登录时的恢复和代理残留。遇到只有某一类程序无法联网时，再打开“Windows 集成”，检查对应的修正项。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/guide.night.webp"><img src="../../assets/guide/zh-Hans/guide.day.webp" width="100%" alt="启动检查的四项结果"></picture>
</p>

终端修正会保留 `NO_PROXY` 里的内网例外。若其中有 `*`，请先确认是否要让所有地址都绕过代理。修改后重新打开终端。WSL 的本地代理桥接支持 WSL 1 和镜像网络，检测到 NAT 或无法识别网络模式时会保留原设置。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/bridge.night.webp"><img src="../../assets/guide/zh-Hans/bridge.day.webp" width="100%" alt="Windows 集成中的网络修正项"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-startup.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-startup.png" width="100%" alt="启动设置"></picture>
</p>

</details>

[常见问题](./faq.md)

---

[通知与系统托盘](./desktop.md) · [使用指南](./README.md) · [外观与语言](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · **简体中文** · [繁體中文](../zh-Hant/network.md) · [한국어](../ko/network.md) · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
