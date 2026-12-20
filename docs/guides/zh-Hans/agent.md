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

权限组合与排障见[连接与权限指南](../native-agent.zh-CN.md)。

---

[外观与语言](./appearance.md) · [使用指南](./README.md) · [触发器](./triggers.md)

<div align="center" dir="ltr">

[English](../en/agent.md) · **简体中文** · [繁體中文](../zh-Hant/agent.md) · [한국어](../ko/agent.md) · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
