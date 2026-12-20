[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 常见问题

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

[接管模式与网络恢复](./network.md) · [中国大陆特色功能](./regions.md) · [备份、日志与统计](./data.md) · [安装、更新与卸载](./installer.md)

---

[备份、日志与统计](./data.md) · [使用指南](./README.md) · [从源码构建](./build.md)

<div align="center" dir="ltr">

[English](../en/faq.md) · **简体中文** · [繁體中文](../zh-Hant/faq.md) · [한국어](../ko/faq.md) · [Русский](../ru/faq.md) · [فارسی](../fa/faq.md)

</div>
