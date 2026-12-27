[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 订阅、配置与节点

订阅决定能下载哪些配置。当前配置决定可用的代理组和规则。手动选择的节点只影响使用该组的流量。

## 快速上手

1. 在 **代理 › 链接** 添加订阅。下载和校验期间，两个“添加”入口都会暂时停用。下载失败可选择“重试导入”，无需重复添加链接。
2. 在 **代理 › 配置** 选择导入的配置，点击“设为当前”。
3. 在 **主控** 中选择 **按规则接管**。
4. 在 **代理 › 节点** 中选择节点，可先进行延迟测试。

在“配置”或“链接”页可以粘贴 Clash、Clash Verge 或 Clash Nyanpasu 的 `install-config` 安装链接。第一次确认只展开订阅地址和建议名称。核对目标站点后再次确认，才会开始下载。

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

## 策略组

规则决定一条连接交给哪个策略组，策略组决定使用哪个节点。规则自上而下匹配，命中第一条后不再继续，因此顺序与内容同样重要。

| 类型 | 节点由谁决定 |
| :--- | :--- |
| **手动选择** | 由你指定。选择按配置分别保存，重启后仍然有效。 |
| **自动测速** | 内核定期测试，使用延迟最低的节点。 |
| **故障切换** | 按顺序使用第一个可用的节点。 |
| **负载均衡** | 把连接分配到多个节点。 |

在“自动测速”和“故障切换”组中，点击下拉框旁的图钉可固定当前节点。点击带斜线的图钉可恢复自动选择。节点不可用时，固定的节点名与当前出口可能不同。

内核运行时，延迟测试通过每个节点请求 `https://www.gstatic.com/generate_204`，预期返回 HTTP 204。内核停止时，只测到节点服务器的 TCP 连接。单次探测限时 3 秒，超时的节点会单独标记。要确认某个网站能否访问，请在主控中运行“连接测试”。

## 链接下载失败时

演示订阅 `Atlas` 第一次请求收到 HTTP 503。等本地服务器恢复后，直接在原条目上点 **重试导入**。下载并校验成功后，在“配置”中就能找到它。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/import.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/import.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/import.night.webp"><img src="../../assets/guide/zh-Hans/import.day.webp" width="100%" alt="本地订阅首次返回 503，重试导入成功"></picture>
</p>

“链接”页会给出失败原因。常见的几种：

| 提示 | 处理 |
| :--- | :--- |
| 订阅服务器拒绝访问 | 核对链接、授权与订阅有效期。 |
| 订阅链接已失效或不存在 | 从订阅提供方获取新链接。 |
| 订阅请求过于频繁 | 稍后再试。缩短更新间隔只会让情况更糟。 |
| 无法按 UTF-8 读取 | 链接返回的多半不是 Clash／Mihomo 配置，而是网页或其他格式。 |
| 无法建立安全连接 | 先检查系统时间。时间错误会使证书校验失败。 |

下载订阅时先使用 Windows 系统代理。若系统代理指向本机且拒绝连接，则改为直连重试，所以内核未运行时仍可更新订阅。单个订阅的上限为 4 MB。

## 自动更新与历史版本

每个订阅单独设置“自动更新”与“更新间隔”，间隔可为 1 到 8760 小时。应用运行期间，每 15 分钟检查一次有无到期的订阅。更新失败后，从 5 分钟开始重试，每次间隔加倍，最长 6 小时。

服务器返回 HTTP 429 或 503 时，有效的 `Retry-After` 可以延长等待时间，最多延长到 24 小时。“链接”页显示下次自动检查的最早时间。你仍可手动重试。

更新生成的运行配置没有变化且网络状态复核通过时，Clash# 会保留正在运行的内核和现有连接。若下载不完整或新配置会移除原有默认代理路由，Clash# 会保留上一版。

新配置先下载，再校验，全部通过后才替换旧配置。中途失败时，正在使用的配置不受影响。每个配置最多保留 20 个历史版本，可在“配置”页打开配置历史，按节点数与规则数辨认后恢复。

没有订阅链接时，可从文件导入，或把 YAML 文件直接拖入“配置”页。

本地配置使用 `type: file` 时，先选择主 YAML 文件。引用的节点或规则文件可以一起选，也可以在提示中点 **选择引用文件**，按文件夹分次补选。合计最多 64 个文件。应用只读取你选中的文件，将节点和规则存入同一份配置。远程订阅不能引用电脑上的文件。

透明代理每次应用配置时，由应用下载并校验 HTTP 节点列表，再交给服务使用。只接受公开地址上的 YAML 节点列表，所有列表合计最多 4 MiB，下载共用 30 秒。可在节点页单独刷新一个 HTTP 节点源。TUN 运行时，应用每 15 分钟检查一次到期来源。节点源自身的 `interval` 以秒为单位，省略或填 0 表示不单独定时刷新。更新失败时继续使用上次有效的快照。依赖专用下载代理、加密列表或其他格式时，可改用系统代理模式。

## 从其他客户端迁移

从其他客户端迁移时，先保留原配置和订阅。确认新配置可用后，再退出原客户端并重新检查端口、系统代理和 TUN 状态。两套客户端同时接管网络可能引起冲突。

## 日常使用

Clash# 每次启动时显示启动提示，汇总订阅、透明代理服务、启动还原与代理残留的检查结果。该提示可在 **设置 › 启动时** 中关闭。

本地混合端口默认为 `10000`，HTTP 与 SOCKS 共用，可在 **设置 › 代理** 中修改。内核处于待命，或以系统代理方式接管时，不读取系统代理的程序可直接使用 `127.0.0.1:10000`。透明代理运行时该端口不监听，程序无需任何设置。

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

了解更多有关模式、系统代理与透明代理的内容，参阅 [接管模式与网络恢复](./network.md)。

了解更多有关流量、连接与规则命中记录的内容，参阅 [备份、日志与统计](./data.md)。

---

[安装、更新与卸载](./installer.md) · [使用指南](./README.md) · [主控磁贴](./tiles.md)

<div align="center" dir="ltr">

[English](../en/subscriptions.md) · **简体中文** · [繁體中文](../zh-Hant/subscriptions.md) · [한국어](../ko/subscriptions.md) · [Русский](../ru/subscriptions.md) · [فارسی](../fa/subscriptions.md)

</div>
