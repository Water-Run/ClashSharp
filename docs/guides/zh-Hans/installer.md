[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 安装、更新与卸载

**系统要求**：Windows 11 x64，或带桌面体验的 Windows Server 2025。

Clash# 1.0.0 仅通过独立安装器分发。它支持系统代理，也可按需安装透明代理（TUN）服务。请保留完整的解压目录，日后用 `Setup.exe` 更新、修复或卸载。

正式发布后，可从 [GitHub Releases](https://github.com/Water-Run/ClashSharp/releases) 下载 Windows x64 安装包。每个版本的 ZIP、`SHA256SUMS.txt` 和发布说明放在一起。

## 运行前核对来源

1. 下载 `ClashSharp-1.0.0-win-x64.zip` 和同一版本的 `SHA256SUMS.txt`。[核对摘要和签名](../../../SECURITY.md#verifying-a-download)。
2. 将 ZIP 完整解压到本地目录，保留 `Setup.exe`、`payload` 和其他随附文件的相对位置。在准备使用 Clash# 的账户下双击 `Setup.exe`。无需预装 .NET。
3. 选择安装选项，按提示确认管理员授权。没有预装 Clash# 证书的电脑也可使用完整安装包，安装器会将所需的软件包证书放入 Windows 的“受信任的人”证书存储区。

安装包使用长期自签名证书。首次运行时，Windows 可能显示“未知发布者”或 SmartScreen 提示。签名缺失、摘要不符或发布者身份无法确认时，请停止安装。无需手动将证书加入受信任的根证书颁发机构。

## 安装与首次启动

`Setup.exe` 为当前 Windows 账户安装应用，在配置机器级组件时请求管理员授权。安装器提供八种界面语言，默认跟随 Windows 显示语言，开始操作前可在右上角切换。

从完整解压的目录打开安装器。核对安装选项，安装完成后选择启动 Clash#。以下画面使用隔离环境中的签名测试包，省略了部分等待时间。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/entry.night.webp"><img src="../../assets/guide/zh-Hans/entry.day.webp" width="49%" alt="Windows 桌面上的安装选项"></picture>&nbsp;<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/finished.night.webp"><img src="../../assets/guide/zh-Hans/finished.day.webp" width="49%" alt="安装完成后的启动入口"></picture>
</p>

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/install.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/install.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/install.night.webp"><img src="../../assets/guide/zh-Hans/install.day.webp" width="100%" alt="从运行安装器到启动 Clash#"></picture>
</p>

<details>
<summary>查看完整窗口</summary>

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/installer.night.webp"><img src="../../assets/screenshots/zh-Hans/installer.png" width="100%" alt="首次安装"></picture>
</p>

## 安装器做了什么

| 组成 | 位置与范围 |
| :--- | :--- |
| **Clash# 应用** | 以 MSIX 包安装给当前 Windows 账户，由 Windows 管理。 |
| **Mihomo 服务** | 安装到整台计算机，供透明代理使用。可在安装选项中取消，此时只能以系统代理方式接管。 |
| **软件包证书** | 放入“受信任的人”。不会写入受信任的根证书颁发机构。 |
| **快捷方式与启动项** | 桌面快捷方式、登录时启动与登录时代理恢复，均为可选项。 |

服务在同一时间只供一个 Windows 账户使用。计算机上另有账户安装过 Clash# 时，可在安装器中把服务切换到当前账户。原账户的应用与配置会保留，但不能继续使用该服务。

</details>

## 独立的安装管理器

安装、修复与卸载都会记录进度。断电或强行关闭后，用同一个安装器重新打开，它会先核对当前状态，再提供“继续”。在此之前，Clash# 不会启动内核与透明代理。

安装器不会降级。本机版本比安装包新时，只能卸载，或改用同版本及更新的安装包修复。

安装后保留完整的安装目录。应用退出后，再次运行 `Setup.exe` 可以修复或卸载。更新时运行新版本目录中的安装器。操作中断后，用原安装器重新打开，按提示继续。

**更新**　打开新版本目录中的安装器，核对本机版本和目标版本。演示使用两个内部构建，从 `1.0.0.0` 更新到 `1.0.0.1`。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/upgrade.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/upgrade.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/upgrade.night.webp"><img src="../../assets/guide/zh-Hans/upgrade.day.webp" width="100%" alt="用较新的测试包模拟升级"></picture>
</p>

**修复**　退出 Clash#，重新打开当前版本的安装器，选择修复。完成后可以从同一个窗口再次启动应用。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/repair.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/repair.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/repair.night.webp"><img src="../../assets/guide/zh-Hans/repair.day.webp" width="100%" alt="使用当前安装包完成修复"></picture>
</p>

**卸载前**，在 **设置 › 数据** 导出要保留的内容，再从托盘选择“安全退出”。卸载时默认移除安装器添加且不再使用的证书。需要保留时，关闭“卸载时移除 Clash# 安装的证书”。保留后 Windows 会继续信任该证书，重新安装时按已有证书处理。

在 **设置 › Windows 集成** 中应用过的 WSL、终端与 Microsoft Store 修正也应先行还原。无法确认已还原时，安装器会停止卸载，避免留下指向已不存在的代理的环境变量。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/maintenance.night.webp"><img src="../../assets/screenshots/zh-Hans/maintenance.png" width="100%" alt="已安装状态与证书清理选项"></picture>
</p>

下图先切换一次证书清理选项，再恢复默认值并卸载。安装器只清理自己安装且已无其他用途的证书。

当前版本会在卸载前提示导出数据。选择“暂不卸载”可返回，确认后才开始移除。下面的录屏早于这一步。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/remove.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/remove.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/remove.night.webp"><img src="../../assets/guide/zh-Hans/remove.day.webp" width="100%" alt="先关闭再重新打开证书清理开关，按默认选项卸载"></picture>
</p>

> [!WARNING]
> 独立版请通过 `Setup.exe` 卸载。只从 Windows 的“设置 › 应用”移除应用包，可能会留下 Mihomo 服务等系统组件。

若 Windows 中断了安装或更新，请等系统完成正在处理的应用操作，再从原完整目录打开同一份 `Setup.exe`，按提示继续。若再次失败，请保留诊断代码。不要手动删除共享运行库或安装记录。

了解更多有关核对下载来源与证书指纹的内容，参阅 [安全说明](../../../SECURITY.md#verifying-a-download)。

了解更多有关首次启动之后如何添加订阅的内容，参阅 [订阅、配置与节点](./subscriptions.md)。

---

[使用指南](./README.md) · [订阅、配置与节点](./subscriptions.md)

<div align="center" dir="ltr">

[English](../en/installer.md) · **简体中文** · [繁體中文](../zh-Hant/installer.md) · [한국어](../ko/installer.md) · [Русский](../ru/installer.md) · [فارسی](../fa/installer.md)

</div>
