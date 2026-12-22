[Clash#](../../../README-zh.md) · [使用指南](./README.md)

# 经你许可的 Agent（MCP）

本机 MCP 服务器将 Agent 接入真实的状态、设置、配置、诊断及留存历史。它默认关闭，仅监听回环地址（`http://127.0.0.1:20000/mcp`）。各项权限独立开关，代理状态控制需要另外授权，Agent 无法修改自己的权限。

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/zh-Hans/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/mcp.night.webp"><img src="../../assets/guide/zh-Hans/mcp.day.webp" width="100%" alt="展开 MCP 权限查看独立开关"></picture>
</p>

1. 打开 **设置 › MCP 服务器**，启用服务器并选择授权范围。仅预选状态读取。
2. 点击 **应用更改**，确认实际状态为 **正在运行**。
3. 点击 **复制客户端配置**，将端点及认证头配置到支持 Streamable HTTP 的客户端。这份复制内容会被排除在 Windows 剪贴板历史和云同步之外。

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/zh-Hans/settings-mcp.night.webp"><img src="../../assets/screenshots/zh-Hans/settings-mcp.png" width="100%" alt="MCP 服务器设置"></picture>
</p>

## 权限

八项权限各自独立，可随时调整。更改在点击 **应用更改** 后生效，已连接的客户端在下一次调用时即按新权限检查。

| 权限 | 允许的操作 |
| :--- | :--- |
| **读取状态** | 查看程序、内核与代理的当前状态。唯一默认选中的一项。 |
| **读取配置** | 查看设置与配置摘要，不含密码等敏感内容。 |
| **修改配置** | 保存设置或配置文件。涉及联网的更改还需要“控制代理状态”。 |
| **读取诊断** | 读取本次运行的脱敏日志。 |
| **读取历史摘要** | 查看配置版本、日志时间与流量汇总，不含日志正文。 |
| **读取历史详情** | 读取指定的历史版本摘要与日志正文。 |
| **读取敏感配置** | 读取原始配置，其中可能含有密码。需同时具备对应的读取权限。 |
| **控制代理状态** | 切换模式、启用配置与选择节点。 |

> [!CAUTION]
> 授予“控制代理状态”前先考虑一点：Agent 自身往往也要经过这条代理联网。它关闭代理之后，可能就没有机会再打开了。

## 访问控制

- 服务器只监听本机。局域网内的其他设备无法连接。
- 每个请求都要携带令牌。令牌经 Windows 数据保护加密后保存。怀疑泄露时，点击 **更换令牌**，旧令牌立即失效。
- Agent 不能修改 MCP 服务器的开关与授权，也就无法给自己添加权限。
- 服务器随 Clash# 退出而停止，收在托盘时照常工作。
- 导出的备份不含 MCP 的开关、授权与令牌。

Agent 连接的是 `20000` 端口，代理使用的是 `10000` 端口，两者用途不同，不能互换。

了解更多有关权限组合、失败重试与连接排障的内容，参阅 [通过 Agent 使用 Clash#](../native-agent.zh-CN.md)。

了解更多有关不借助 Agent 的自动化的内容，参阅 [触发器](./triggers.md)。

---

[外观与语言](./appearance.md) · [使用指南](./README.md) · [触发器](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · **简体中文** · [繁體中文](../zh-Hant/agent.md) · [한국어](../ko/agent.md) · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
