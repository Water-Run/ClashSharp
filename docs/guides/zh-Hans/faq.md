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

透明代理使用随包的 GeoData。Clash# 会忽略 `geox-url`，并从运行配置中移除 `dns.listen`，无需改动订阅原文。若仍无法启用，请检查配置是否使用了本地密钥文件、额外监听端口，或[不支持的节点列表](./subscriptions.md)。排查期间可关闭透明代理，改用系统代理。
</details>

<details>
<summary><b>一次操作失败后，之后的操作也都失败</b></summary>
<br />

失败的代理变更会被保留并如实报告，而不是当作已应用。切换模式或透明代理开关时，会将它作为你本次操作的一部分自动重试。**设置** 页提示中的 **重试** 链接可在不改变其他内容的情况下完成同样的事。
</details>

<details>
<summary><b>地区名称或旗帜与配置不一致</b></summary>
<br />

**设置 › 中国大陆特色功能** 会按中国大陆的规范调整界面中部分地区的名称与旗帜。安装时，Windows 的国家或地区为中国大陆的，默认启用旗帜替换与文本补全，其他地区默认不启用。该功能仅作用于界面显示，不修改配置、日志、搜索、复制内容与导出数据，可在同一处更改。
</details>

<details>
<summary><b>程序中填写的 127.0.0.1:10000 无法连接</b></summary>
<br />

先看托盘图标。紫色表示透明代理正在运行，此时本地混合端口不监听，把程序改回直接连接即可。灰色表示未启用或待命，先在主控确认内核是否运行。绿色时仍无法连接，核对 **设置 › 代理** 中的端口是否改动过。
</details>

<details>
<summary><b>延迟正常，网页却打不开</b></summary>
<br />

延迟正常只能证明当次探测成功。内核停止时只检查服务器连接，内核运行时只访问固定测试地址。目标网站可能匹配了其他规则，也可能受出口限制。请用主控中的“连接测试”逐站验证，并在“连接”中核对实际节点。
</details>

<details>
<summary><b>局域网内的其他设备无法使用这个代理</b></summary>
<br />

这是有意的限制。Clash# 固定监听 `127.0.0.1`，配置中的 `allow-lan` 不生效。需要为多台设备提供代理时，应在路由器等设备上部署。
</details>

<details>
<summary><b>备份与更新</b></summary>
<br />

**设置 › 数据** 可将 Clash# 设置导出为单个文件（可选包含代理配置与订阅），供日后导入。日志可单独导出为 SQLite 数据库，不支持导入日志。

**关于** 页显示应用版本、构建信息和内核版本，并检查 GitHub Releases 上的稳定版本。检查失败时会显示暂时无法确认。更新需要下载并运行新版安装器。
</details>

了解更多有关接管方式与恢复过程的内容，参阅 [接管模式与网络恢复](./network.md)。

了解更多有关订阅更新与失败原因的内容，参阅 [订阅、配置与节点](./subscriptions.md)。

了解更多有关安装、修复与卸载的内容，参阅 [安装、更新与卸载](./installer.md)。

仍未解决时，可在 [GitHub Issues](https://github.com/Water-Run/ClashSharp/issues) 反馈。附上界面显示的支持代码，不要附上订阅链接与令牌。

---

[备份、日志与统计](./data.md) · [使用指南](./README.md) · [从源码构建](./build.md)

<div align="center" dir="ltr">

[English](../en/faq.md) · **简体中文** · [繁體中文](../zh-Hant/faq.md) · [한국어](../ko/faq.md) · [Русский](../ru/faq.md) · [فارسی](../fa/faq.md)

</div>
