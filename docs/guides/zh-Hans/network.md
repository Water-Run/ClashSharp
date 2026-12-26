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

## 系统代理与透明代理

两种接管方式的差别在于由谁决定流量走向。系统代理把地址写进 Windows 的代理设置，是否采用由每个程序自己决定。透明代理建立一块虚拟网卡并接管路由，程序不需要配合，也感知不到。

| | 系统代理 | 透明代理（TUN） |
| :--- | :--- | :--- |
| **覆盖范围** | 读取系统代理的程序，例如浏览器 | 整台计算机 |
| **内核运行于** | Clash# 的子进程 | Mihomo 服务 |
| **本地混合端口** | 监听 `127.0.0.1:10000` | 不监听 |
| **DNS** | 不改动系统解析 | 发往 53 端口的查询由内核处理 |
| **始终绕过** | `localhost`、`127.*`、`[::1]` 与不含点的本地名称 | 由配置中的规则决定 |

> [!IMPORTANT]
> 透明代理运行时，`127.0.0.1:10000` 不可用。程序里手动填写过这个地址的，应改为直接连接，或关闭透明代理。

## Clash# 会覆盖的配置字段

启动内核时，Clash# 以当前配置为基础另行生成一份运行配置，原文件不会改写。下列字段由应用决定，配置中的同名设置不生效：

| 字段 | 取值 |
| :--- | :--- |
| `mode` | 由所选模式决定。待命对应 `direct`，按规则接管对应 `rule`，接管所有对应 `global`。 |
| `mixed-port` | 取自 **设置 › 代理**。 |
| `allow-lan` · `bind-address` | 固定为 `false` 与 `127.0.0.1`。局域网内的其他设备不能把这台计算机当作代理。 |
| `external-controller` · `secret` | 由应用生成，仅限本机访问。 |
| `log-level` | 固定为 `info`。 |
| `tun` | 仅在透明代理启用时写入。 |

透明代理会补齐缺少的 DNS 参数，默认使用 `fake-ip` 和内置上游，并去掉独立的 `dns.listen` 监听。系统代理模式下，配置里的 DNS 监听仅绑定到本机回环地址。这些调整只影响运行配置。

## 无需操心的恢复

| 情形 | Clash# 的做法 |
| :--- | :--- |
| 你退出应用 | 停止内核，并还原归 Clash# 所有的系统代理（可配置）。 |
| 应用崩溃 | 恢复进程立即还原系统代理。 |
| Windows 先于恢复而关机 | 下次启动时检测并清理残留；若注册了启动清理，则在登录时清理。 |
| 内核意外停止 | 通知你，并由服务在限额内重启内核。 |
| 接管无法验证 | 失败的变更会被保留并如实报告，而不是当作已应用；你的下一次操作会处理它。 |

还原的前提是分清哪些值属于 Clash#。接管前，Clash# 记下 Windows 代理设置的原值，包括代理地址、例外列表与自动配置脚本（PAC），再记下自己写入的值。还原时逐项比较：仍是 Clash# 写入的，恢复为原值；已被你或其他程序改动的，保持不动。

主程序运行期间，另有一个恢复进程等待它结束。正常退出时，恢复进程不做任何事。主程序崩溃或被强制结束时，由恢复进程完成还原。注销和关机时 Windows 会同时结束这两个进程，因此 Clash# 在收到会话结束的通知时先行还原。这一步也没赶上的，由登录时的恢复任务或下一次启动处理。

透明代理的内核意外退出后，服务依次等待 0.25 秒、1 秒和 3 秒，各重启一次。三次都用完即停止重试并报告失败，不会无限循环。

## 启动检查与原生修正

启动代理前，Clash# 会检查外部 mihomo 进程、端口占用、Windows 手动代理以及其他 TUN／VPN 网卡，并对可安全处理的项目提供修复。**设置 › Windows 集成** 分别诊断不读取系统代理的 WSL、终端与 Microsoft Store 应用，并逐项应用或撤销修正。

| 检查结果 | 可用的操作 |
| :--- | :--- |
| 另一个 mihomo 核心正在运行 | **结束进程**。会中断正在使用该内核的连接，建议优先从原客户端正常退出。 |
| 代理端口被占用 | **重新检查**。先关闭占用端口的程序，或在 **设置 › 代理** 中更换端口。 |
| Windows 手动代理已开启 | **关闭代理**。 |
| 检测到其他 TUN 或 VPN 网卡 | 仅提示。是否停用由你决定，Clash# 不会改动它们。 |

先在“启动检查”中查看订阅、服务、登录时的恢复和代理残留。遇到只有某一类程序无法联网时，再打开“Windows 集成”，检查对应的修正项。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/guide.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/guide.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/guide.night.webp"><img src="../../assets/guide/zh-Hans/guide.day.webp" width="100%" alt="启动检查的四项结果"></picture>
</p>

终端修正会保留 `NO_PROXY` 里的内网例外。若其中有 `*`，请先确认是否要让所有地址都绕过代理。修改后重新打开终端。WSL 的本地代理桥接支持 WSL 1 和镜像网络，检测到 NAT 或无法识别网络模式时会保留原设置。

| 对象 | 应用修正时的改动 |
| :--- | :--- |
| **终端** | 为当前用户设置 `HTTP_PROXY`、`HTTPS_PROXY` 与 `ALL_PROXY`，指向本地混合端口，并在 `NO_PROXY` 中补上本机地址。 |
| **WSL** | 除上述变量外，再写入 `WSLENV`，使它们传入 Linux 环境。 |
| **Microsoft Store** | 为商店应用添加回环访问豁免。只涉及商店本身，不会放行其他应用。 |

撤销修正时，各变量恢复为应用之前的值。透明代理启用时不需要终端与 WSL 修正，此时点击应用会撤销先前写入的环境变量，因为它们指向的端口已不再监听。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/bridge.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/bridge.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/bridge.night.webp"><img src="../../assets/guide/zh-Hans/bridge.day.webp" width="100%" alt="Windows 集成中的网络修正项"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-startup.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-startup.png" width="100%" alt="启动设置"></picture>
</p>

</details>

了解更多有关托盘颜色与通知级别的内容，参阅 [通知与系统托盘](./desktop.md)。

了解更多有关冲突、残留代理与配置不兼容的处理办法，参阅 [常见问题](./faq.md)。

---

[通知与系统托盘](./desktop.md) · [使用指南](./README.md) · [外观与语言](./appearance.md)

<div align="center" dir="ltr">

[English](../en/network.md) · **简体中文** · [繁體中文](../zh-Hant/network.md) · [한국어](../ko/network.md) · [Русский](../ru/network.md) · [فارسی](../fa/network.md)

</div>
