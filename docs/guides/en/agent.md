[Clash#](../../../README.md) · [User guide](./README.md)

# Agents with your consent (MCP)

A local MCP server connects an agent to the real status, settings, profiles, diagnostics and retained history. It is off by default and listens only on loopback (`http://127.0.0.1:20000/mcp`). Each permission is a separate switch, proxy control needs its own grant, and the agent cannot change its own permissions.

<p align="center">
<picture><source media="(prefers-color-scheme: dark) and (prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/mcp.night.still.webp"><source media="(prefers-reduced-motion: reduce)" srcset="../../assets/guide/en/mcp.day.still.webp"><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/mcp.night.webp"><img src="../../assets/guide/en/mcp.day.webp" width="100%" alt="Individual permissions for the local MCP server"></picture>
</p>

1. Open **Settings › MCP server**, enable the server and choose the permissions to grant. Only status reading is preselected.
2. Select **Apply changes** and confirm that the actual state is **Running**.
3. Use **Copy client configuration** to supply the endpoint and authorization header to a client that supports Streamable HTTP. The copy is excluded from Windows clipboard history and cloud synchronization.

<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="../../assets/guide/en/settings-mcp.night.webp"><img src="../../assets/screenshots/en/settings-mcp.png" width="100%" alt="MCP server settings"></picture>
</p>

See the [connection and permission guide](../native-agent.md) for permission combinations and troubleshooting.

---

[Appearance and languages](./appearance.md) · [User guide](./README.md) · [Triggers](./triggers.md)

<div align="center" dir="ltr">

**English** · [简体中文](../zh-Hans/agent.md) · [繁體中文](../zh-Hant/agent.md) · [한국어](../ko/agent.md) · [Русский](../ru/agent.md) · [فارسی](../fa/agent.md)

</div>
